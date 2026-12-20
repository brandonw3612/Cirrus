using Cirrus.Application.Actions;
using Cirrus.Application.Controllers;
using Cirrus.Application.Models;
using Cirrus.Application.Primitives;
using Cirrus.Application.Snapshots;
using Cirrus.Base.Services.Abstract;
using Cirrus.Models.Business.Album;
using Cirrus.Models.Business.Playback;
using Cirrus.Models.Business.Playlist;
using Cirrus.Models.Business.Track;
using Cirrus.Models.Network.Response;
using Cirrus.Models.Network.Response.Account;
using Cirrus.Network;

namespace Cirrus.Application.Sessions;

/// <summary>
/// Manages the For You page: today's recommended tracks and playlists, and the latest releases
/// of the artists the signed-in user subscribes to.
/// </summary>
/// <remarks>
/// Every section is cached locally: the daily sections until NetEase refreshes them at 06:00 China Standard Time,
/// and the releases for a few hours. A load shows the cache first and requests only the sections not cached,
/// in one batch request. <see cref="RefreshAsync"/> requests every section, at most once per cooldown.
/// </remarks>
public sealed class ForYouSession : PageSession<ForYouSnapshot>, ITrackListSession
{
    /// <summary>
    /// Count of releases requested in the one request. A release carries every track of its album,
    /// so the response grows with this count (about 20 KB per release).
    /// </summary>
    public const int NewReleaseLimit = 30;

    /// <summary>
    /// Shortest time between two refreshes that bypass the cache, shared by every session.
    /// </summary>
    private static readonly TimeSpan RefreshCooldown = TimeSpan.FromMinutes(1);

    private static readonly Lock RefreshCooldownLock = new();
    private static DateTimeOffset _lastRefreshTime = DateTimeOffset.MinValue;

    private readonly List<OnlineTrack> _dailyMixTracks = [];
    private readonly List<OnlinePlaylistBrief> _dailyPlaylists = [];
    private readonly List<NewRelease> _newReleases = [];
    private bool _isSignedIn;
    private bool _isRefreshRequested;

    private ForYouSession()
    {
    }

    /// <summary>
    /// Creates a new For You page session.
    /// </summary>
    public static ForYouSession Create() => new();

    /// <summary>
    /// Requests every section again instead of showing the cache, unless a refresh ran within the cooldown,
    /// in which case only the sections not cached are requested, as in <see cref="PageSession{TSnapshot}.LoadAsync"/>.
    /// </summary>
    public Task<ForYouSnapshot> RefreshAsync(CancellationToken cancellationToken = default)
    {
        lock (StateLock)
        {
            _isRefreshRequested = true;
        }
        return LoadAsync(cancellationToken);
    }

    protected override async Task LoadCoreAsync(CancellationToken cancellationToken)
    {
        var isSignedIn = AccountController.Current.IsLoggedIn;
        bool isRefreshRequested;
        lock (StateLock)
        {
            isRefreshRequested = _isRefreshRequested;
            _isRefreshRequested = false;
            _isSignedIn = isSignedIn;
            if (!isSignedIn)
            {
                _dailyMixTracks.Clear();
                _dailyPlaylists.Clear();
                _newReleases.Clear();
            }
        }
        if (!isSignedIn)
        {
            return;
        }

        var isRefreshing = isRefreshRequested && TryStartRefresh();
        var cached = await ReadCacheAsync(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        lock (StateLock)
        {
            // A refresh keeps what is shown until the new sections arrive, and fills in from the cache only when empty.
            if (cached.DailyMixTracks is { } tracks && (!isRefreshing || _dailyMixTracks.Count == 0))
            {
                _dailyMixTracks.Clear();
                _dailyMixTracks.AddRange(tracks);
            }
            if (cached.DailyPlaylists is { } playlists && (!isRefreshing || _dailyPlaylists.Count == 0))
            {
                _dailyPlaylists.Clear();
                _dailyPlaylists.AddRange(playlists);
            }
            if (cached.NewReleases is { } releases && (!isRefreshing || _newReleases.Count == 0))
            {
                _newReleases.Clear();
                _newReleases.AddRange(releases);
            }
        }
        PublishSnapshot();

        var sections = new Sections(
            DailyMixTracks: isRefreshing || cached.DailyMixTracks is null,
            DailyPlaylists: isRefreshing || cached.DailyPlaylists is null,
            NewReleases: isRefreshing || cached.NewReleases is null
        );
        if (sections is { DailyMixTracks: false, DailyPlaylists: false, NewReleases: false })
        {
            return;
        }

        var (fetched, failures) = await FetchAsync(sections).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        lock (StateLock)
        {
            if (fetched.DailyMixTracks is { } tracks)
            {
                _dailyMixTracks.Clear();
                _dailyMixTracks.AddRange(tracks);
            }
            if (fetched.DailyPlaylists is { } playlists)
            {
                _dailyPlaylists.Clear();
                _dailyPlaylists.AddRange(playlists);
            }
            if (fetched.NewReleases is { } releases)
            {
                _newReleases.Clear();
                _newReleases.AddRange(releases);
            }
        }
        PublishSnapshot();
        await WriteCacheAsync(fetched).ConfigureAwait(false);

        if (failures.Count > 0)
        {
            throw new InvalidOperationException($"Failed to load {string.Join("; ", failures)}.");
        }
    }

    // MARK: - ITrackListSession (Daily Tracks)

    public bool PlayAll() => PlayDailyMixFromIndex(-1);

    public bool PlayFromTrack(ulong trackId)
    {
        int startIndex;
        lock (StateLock)
        {
            startIndex = _dailyMixTracks.FindIndex(t => t.TrackId == trackId);
        }
        return PlayDailyMixFromIndex(startIndex);
    }

    public async Task<bool> PlayNextAsync(ulong trackId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var track = FindDailyMixTrack(trackId);
        if (track is null) return false;
        return await PlaybackController.Current.EnqueueNextAsync(track, cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> PlayLastAsync(ulong trackId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var track = FindDailyMixTrack(trackId);
        if (track is null) return false;
        return await PlaybackController.Current.EnqueueLastAsync(track, cancellationToken).ConfigureAwait(false);
    }

    // MARK: - Release & Playlist Playback / Share URLs

    /// <summary>
    /// Plays the tracks of a release from the page, without requesting its album.
    /// </summary>
    /// <returns><see langword="false"/> if the page has no such release or it has no tracks.</returns>
    public bool PlayNewRelease(ulong albumId)
    {
        IAudioTrack<ulong>[] tracks;
        string? releaseTitle;
        string? artworkUrl;
        lock (StateLock)
        {
            var release = _newReleases.Find(r => r.AlbumId == albumId);
            if (release is not { Tracks.Length: > 0 }) return false;
            tracks = release.Tracks.Cast<IAudioTrack<ulong>>().ToArray();
            releaseTitle = release.Title;
            artworkUrl = release.ArtworkImageUrl;
        }
        return PlaybackController.Current.PlayTracks(
            tracks,
            source: PlaybackSource.ForAlbum(albumId, releaseTitle, artworkUrl)
        );
    }

    public Task PlayPlaylistAsync(ulong playlistId, CancellationToken cancellationToken = default) =>
        PlaybackActions.PlayPlaylistAsync(playlistId, cancellationToken);

    public static string GetAlbumShareUrl(ulong albumId) => $"https://music.163.com/album?id={albumId}";
    public static string GetPlaylistShareUrl(ulong playlistId) => $"https://music.163.com/playlist?id={playlistId}";
    public static string GetTrackShareUrl(ulong trackId) => $"https://music.163.com/song?id={trackId}";

    protected override ForYouSnapshot BuildSnapshotLocked() => new(
        IsLoading: IsLoading,
        IsSignedIn: _isSignedIn,
        DailyMixTracks: _dailyMixTracks.Select(static (t, i) => TrackItem.FromOnlineTrack(t, i + 1)).ToArray(),
        DailyPlaylists: _dailyPlaylists.Select(RecommendedPlaylistItem.FromBusinessModel).ToArray(),
        NewReleases: _newReleases.Select(NewReleaseItem.FromBusinessModel).ToArray(),
        ErrorMessage: ErrorMessage
    );

    // MARK: - Loading

    private readonly record struct Sections(bool DailyMixTracks, bool DailyPlaylists, bool NewReleases);

    private readonly record struct SectionData(
        OnlineTrack[]? DailyMixTracks,
        OnlinePlaylistBrief[]? DailyPlaylists,
        NewRelease[]? NewReleases
    );

    /// <summary>
    /// Starts a refresh that bypasses the cache, unless another one started within the cooldown.
    /// </summary>
    private static bool TryStartRefresh()
    {
        var now = DateTimeOffset.UtcNow;
        lock (RefreshCooldownLock)
        {
            if (now - _lastRefreshTime < RefreshCooldown) return false;
            _lastRefreshTime = now;
            return true;
        }
    }

    private static async Task<SectionData> ReadCacheAsync(CancellationToken cancellationToken)
    {
        if (ICacheService.GetService() is not { } cacheService) return default;
        try
        {
            var dailyMixTask = cacheService.GetDailyMixAsync(cancellationToken);
            var dailyPlaylistsTask = cacheService.GetDailyPlaylistsAsync(cancellationToken);
            var newReleasesTask = cacheService.GetNewReleasesAsync(cancellationToken);
            return new(
                await dailyMixTask.ConfigureAwait(false),
                await dailyPlaylistsTask.ConfigureAwait(false),
                await newReleasesTask.ConfigureAwait(false)
            );
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // A broken cache should not prevent the network load.
            return default;
        }
    }

    private static async Task WriteCacheAsync(SectionData fetched)
    {
        if (ICacheService.GetService() is not { } cacheService) return;
        try
        {
            if (fetched.DailyMixTracks is { } tracks)
            {
                await cacheService.SaveDailyMixAsync(tracks).ConfigureAwait(false);
            }
            if (fetched.DailyPlaylists is { } playlists)
            {
                await cacheService.SaveDailyPlaylistsAsync(playlists).ConfigureAwait(false);
            }
            if (fetched.NewReleases is { } releases)
            {
                await cacheService.SaveNewReleasesAsync(releases).ConfigureAwait(false);
            }
        }
        catch
        {
            // Ignore local cache write errors.
        }
    }

    /// <summary>
    /// Requests the specified sections: one section directly, or several in a single batch request.
    /// A section that failed is <see langword="null"/>, and its reason is in the failures.
    /// </summary>
    private static async Task<(SectionData Data, List<string> Failures)> FetchAsync(Sections sections)
    {
        List<(string ContainerRoute, string ApiRoute, object? Parameter)> requests = [];
        if (sections.DailyMixTracks) requests.Add(("account", "daily-mix", null));
        if (sections.DailyPlaylists) requests.Add(("account", "daily-playlists", null));
        if (sections.NewReleases) requests.Add(("account", "subscribed-artists-new-works", ((int?)NewReleaseLimit, (long?)null)));

        MusicApiResponse?[] responses = requests.Count == 1
            ? [await FetchSingleAsync(sections).ConfigureAwait(false)]
            : await Client.Advanced.SendMultipleRequestsAsync(requests.ToArray()).ConfigureAwait(false);

        List<string> failures = [];
        var index = 0;
        var dailyMix = sections.DailyMixTracks
            ? Accept<DailyMixApiResponse>(responses, index++, "daily tracks", failures)
            : null;
        var dailyPlaylists = sections.DailyPlaylists
            ? Accept<DailyPlaylistsApiResponse>(responses, index++, "daily playlists", failures)
            : null;
        var newWorks = sections.NewReleases
            ? Accept<SubscribedArtistsNewWorksApiResponse>(responses, index, "new releases", failures)
            : null;

        SectionData data = new(
            dailyMix?.Tracks.Select(static t => t.ToBusinessModel()).ToArray(),
            dailyPlaylists?.Playlists.Select(static p => p.ToBusinessModel()).ToArray(),
            newWorks is null ? null : DeduplicateReleases(newWorks.Works.Select(static w => w.ToBusinessModel())).ToArray()
        );
        return (data, failures);
    }

    /// <summary>
    /// Returns the response of a section if it succeeded; otherwise adds the reason to the failures.
    /// </summary>
    private static TResponse? Accept<TResponse>(MusicApiResponse?[] responses, int index, string section, List<string> failures)
        where TResponse : MusicApiResponse
    {
        var response = index < responses.Length ? responses[index] : null;
        switch (response)
        {
            case TResponse { StatusCode: 200 } accepted:
                return accepted;
            case null:
                failures.Add($"{section} (no response)");
                return null;
            default:
                var message = string.IsNullOrWhiteSpace(response.ResponseMessage) ? string.Empty : $": {response.ResponseMessage}";
                failures.Add($"{section} (code {response.StatusCode}{message})");
                return null;
        }
    }

    /// <remarks>
    /// A single section goes through its own API rather than a batch, which keeps the request settings of that API.
    /// </remarks>
    private static async Task<MusicApiResponse> FetchSingleAsync(Sections sections)
    {
        if (sections.DailyMixTracks) return await Client.Account.GetDailyMixAsync().ConfigureAwait(false);
        if (sections.DailyPlaylists) return await Client.Account.GetDailyPlaylistsAsync().ConfigureAwait(false);
        return await Client.Account.GetSubscribedArtistsNewWorksAsync(NewReleaseLimit).ConfigureAwait(false);
    }

    /// <summary>
    /// Keeps the latest release of each album, and of each title by the same artist,
    /// since NetEase may publish several editions of an album under one title.
    /// </summary>
    private static IEnumerable<NewRelease> DeduplicateReleases(IEnumerable<NewRelease> releases)
    {
        HashSet<ulong> albumIds = [];
        HashSet<(ulong ArtistId, string Title)> titles = [];
        foreach (var release in releases.OrderByDescending(static r => r.PublishTime))
        {
            var title = release.Title.Trim().ToLowerInvariant();
            if (!albumIds.Add(release.AlbumId) || !titles.Add((release.ArtistId, title))) continue;
            yield return release;
        }
    }

    private bool PlayDailyMixFromIndex(int startIndex)
    {
        IAudioTrack<ulong>[] tracks;
        lock (StateLock)
        {
            if (_dailyMixTracks.Count == 0) return false;
            tracks = _dailyMixTracks.Cast<IAudioTrack<ulong>>().ToArray();
        }
        return PlaybackController.Current.PlayTracks(tracks, startIndex, PlaybackSource.ForDailyMix());
    }

    private OnlineTrack? FindDailyMixTrack(ulong trackId)
    {
        lock (StateLock)
        {
            return _dailyMixTracks.Find(t => t.TrackId == trackId);
        }
    }
}