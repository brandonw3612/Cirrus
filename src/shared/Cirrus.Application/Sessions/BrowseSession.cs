using System.Runtime.ExceptionServices;
using Cirrus.Application.Actions;
using Cirrus.Application.Controllers;
using Cirrus.Application.Models;
using Cirrus.Application.Primitives;
using Cirrus.Application.Snapshots;
using Cirrus.Models.Business.Playback;
using Cirrus.Models.Business.Track;
using Cirrus.Network;

namespace Cirrus.Application.Sessions;

/// <summary>
/// Manages progressive concurrent loading and playback actions for the Browse discovery page
/// (banners, featured playlists, new tracks, new albums, charts, and top artists).
/// </summary>
public sealed class BrowseSession : PageSession<BrowseSnapshot>, ITrackListSession
{
    public const int DefaultTopArtistLimit = 20;

    private readonly List<BrowseBanner> _banners = [];
    private readonly List<PlaylistReference> _featuredPlaylists = [];
    private readonly List<OnlineTrack> _newTracks = [];
    private readonly List<AlbumReference> _newAlbums = [];
    private readonly List<ChartReference> _charts = [];
    private readonly List<ArtistReference> _topArtists = [];

    private BrowseSession() { }

    /// <summary>
    /// Creates a new Browse page session.
    /// </summary>
    public static BrowseSession Create() => new();

    /// <summary>
    /// Loads all Browse sections concurrently and publishes snapshots progressively as each section completes.
    /// </summary>
    protected override async Task LoadCoreAsync(CancellationToken cancellationToken)
    {
        var succeededCount = 0;
        ExceptionDispatchInfo? firstFailure = null;

        async Task RunSectionAsync(Func<Task> work)
        {
            try
            {
                await work().ConfigureAwait(false);
                Interlocked.Increment(ref succeededCount);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Interlocked.CompareExchange(ref firstFailure, ExceptionDispatchInfo.Capture(ex), null);
            }
        }

        await Task.WhenAll(
            RunSectionAsync(() => LoadBannersAsync(cancellationToken)),
            RunSectionAsync(() => LoadFeaturedPlaylistsAsync(cancellationToken)),
            RunSectionAsync(() => LoadNewTracksAsync(cancellationToken)),
            RunSectionAsync(() => LoadNewAlbumsAsync(cancellationToken)),
            RunSectionAsync(() => LoadChartsAsync(cancellationToken)),
            RunSectionAsync(() => LoadTopArtistsAsync(cancellationToken))
        ).ConfigureAwait(false);

        cancellationToken.ThrowIfCancellationRequested();

        if (Volatile.Read(ref succeededCount) == 0 && firstFailure is not null)
        {
            firstFailure.Throw();
        }
    }

    // MARK: - ITrackListSession (New Tracks)

    public bool PlayAll() => PlayFromIndex(-1);

    public bool PlayFromTrack(ulong trackId)
    {
        int startIndex;
        lock (StateLock)
        {
            startIndex = _newTracks.FindIndex(t => t.TrackId == trackId);
        }
        return PlayFromIndex(startIndex);
    }

    public async Task<bool> PlayNextAsync(ulong trackId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        OnlineTrack? track;
        lock (StateLock)
        {
            track = _newTracks.FirstOrDefault(t => t.TrackId == trackId);
        }
        if (track is null) return false;
        return await PlaybackController.Current.EnqueueNextAsync(track, cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> PlayLastAsync(ulong trackId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        OnlineTrack? track;
        lock (StateLock)
        {
            track = _newTracks.FirstOrDefault(t => t.TrackId == trackId);
        }
        if (track is null) return false;
        return await PlaybackController.Current.EnqueueLastAsync(track, cancellationToken).ConfigureAwait(false);
    }

    // MARK: - Collection & Banner Playback / Share URLs

    public Task PlayAlbumAsync(ulong albumId, CancellationToken cancellationToken = default) =>
        PlaybackActions.PlayAlbumAsync(albumId, cancellationToken);

    public Task PlayPlaylistAsync(ulong playlistId, CancellationToken cancellationToken = default) =>
        PlaybackActions.PlayPlaylistAsync(playlistId, cancellationToken);

    public Task PlayBannerTrackAsync(ulong trackId, CancellationToken cancellationToken = default) =>
        PlaybackActions.PlayTrackAsync(trackId, PlaybackSource.ForBrowseBanner(), cancellationToken);

    public static string GetAlbumShareUrl(ulong albumId) => $"https://music.163.com/album?id={albumId}";
    public static string GetArtistShareUrl(ulong artistId) => $"https://music.163.com/artist?id={artistId}";
    public static string GetPlaylistShareUrl(ulong playlistId) => $"https://music.163.com/playlist?id={playlistId}";
    public static string GetTrackShareUrl(ulong trackId) => $"https://music.163.com/song?id={trackId}";

    private bool PlayFromIndex(int startIndex)
    {
        IAudioTrack<ulong>[] tracks;
        lock (StateLock)
        {
            if (_newTracks.Count == 0) return false;
            tracks = _newTracks.Cast<IAudioTrack<ulong>>().ToArray();
        }
        return PlaybackController.Current.PlayTracks(tracks, startIndex, PlaybackSource.ForBrowseNewTracks());
    }

    private async Task LoadBannersAsync(CancellationToken cancellationToken)
    {
        var response = await Client.Public.GetBannersAsync().ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var banners = response.Banners
            .Select(BrowseBanner.FromNetworkBanner)
            .OfType<BrowseBanner>()
            .ToArray();

        lock (StateLock)
        {
            _banners.Clear();
            _banners.AddRange(banners);
        }
        PublishSnapshot();
    }

    private async Task LoadFeaturedPlaylistsAsync(CancellationToken cancellationToken)
    {
        var response = await Client.Public.GetTopPlaylistsAsync().ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var playlists = response.Playlists
            .Select(static p => PlaylistReference.FromBusinessModel(p.ToBusinessModel()))
            .ToArray();

        lock (StateLock)
        {
            _featuredPlaylists.Clear();
            _featuredPlaylists.AddRange(playlists);
        }
        PublishSnapshot();
    }

    private async Task LoadNewTracksAsync(CancellationToken cancellationToken)
    {
        var response = await Client.Public.GetNewTracksAsync().ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var tracks = response.Tracks
            .Select(static t => t.ToBusinessModel())
            .ToArray();

        lock (StateLock)
        {
            _newTracks.Clear();
            _newTracks.AddRange(tracks);
        }
        PublishSnapshot();
    }

    private async Task LoadNewAlbumsAsync(CancellationToken cancellationToken)
    {
        var response = await Client.Public.GetNewAlbumsAsync().ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var albums = response.Albums
            .Select(static a => AlbumReference.FromOnlineAlbum(a.ToBusinessModel()))
            .ToArray();

        lock (StateLock)
        {
            _newAlbums.Clear();
            _newAlbums.AddRange(albums);
        }
        PublishSnapshot();
    }

    private async Task LoadChartsAsync(CancellationToken cancellationToken)
    {
        var response = await Client.Public.GetChartsAsync().ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var charts = response.Charts
            .Select(static p => ChartReference.FromBusinessModel(p.ToBusinessModel()))
            .ToArray();

        lock (StateLock)
        {
            _charts.Clear();
            _charts.AddRange(charts);
        }
        PublishSnapshot();
    }

    private async Task LoadTopArtistsAsync(CancellationToken cancellationToken)
    {
        var response = await Client.Public.GetTopArtistsAsync(DefaultTopArtistLimit).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var artists = response.Artists
            .Where(static a => a.ArtistId > 0)
            .Select(ArtistReference.FromArtistDetail)
            .ToArray();

        lock (StateLock)
        {
            _topArtists.Clear();
            _topArtists.AddRange(artists);
        }
        PublishSnapshot();
    }

    protected override BrowseSnapshot BuildSnapshotLocked()
    {
        var newTrackItems = new TrackItem[_newTracks.Count];
        for (var i = 0; i < _newTracks.Count; i++)
        {
            newTrackItems[i] = TrackItem.FromOnlineTrack(_newTracks[i], i + 1);
        }

        return new BrowseSnapshot(
            IsLoading: IsLoading,
            Banners: _banners.ToArray(),
            FeaturedPlaylists: _featuredPlaylists.ToArray(),
            NewTracks: newTrackItems,
            NewAlbums: _newAlbums.ToArray(),
            Charts: _charts.ToArray(),
            TopArtists: _topArtists.ToArray(),
            ErrorMessage: ErrorMessage
        );
    }
}
