using Cirrus.Application.Models;
using Cirrus.Application.Controllers;
using Cirrus.Application.Exceptions;
using Cirrus.Application.Primitives;
using Cirrus.Application.Snapshots;
using Cirrus.Base.Extensions;
using Cirrus.Base.Services;
using Cirrus.Base.Services.Abstract;
using Cirrus.Models.Business.Playback;
using Cirrus.Models.Business.Playlist;
using Cirrus.Models.Business.Track;
using Cirrus.Models.Network.Track;
using Cirrus.Models.Shared.User;
using Cirrus.Network;
using Cirrus.Network.Exceptions;

namespace Cirrus.Application.Sessions;

/// <summary>
/// Manages loading, caching, playlist categorization, and playback actions for a user's profile page.
/// </summary>
public sealed class UserDetailSession : PageSession<UserDetailSnapshot>
{
    private const int BucketMusicPreference = 0;
    private const int BucketContributed = 1;
    private const int BucketSubscribed = 2;

    private readonly List<OnlinePlaylist>[] _playlistBuckets = [[], [], []];

    private UserProfile? _profile;
    private UserTopChartReference? _topChart;
    private int _level;
    private long _registeredDays;
    private bool _isPlaybackRecordPublic;
    private bool _isPersonalProfile;

    private UserDetailSession(ulong userId)
    {
        UserId = userId;
        _isPersonalProfile = IsCurrentAccountUser(userId);
    }

    /// <summary>
    /// Creates a new profile session for the specified user.
    /// </summary>
    public static UserDetailSession Create(ulong userId) => new(userId);

    /// <summary>
    /// The target user's ID.
    /// </summary>
    public ulong UserId { get; }

    protected override void OnLoadStartingLocked() =>
        _isPersonalProfile = IsCurrentAccountUser(UserId);

    /// <summary>
    /// Loads the user's profile details and playlists, hydrating from local cache first when viewing the signed-in user.
    /// </summary>
    protected override async Task LoadCoreAsync(CancellationToken cancellationToken)
    {
        var isPersonalProfile = IsCurrentAccountUser(UserId);
        var cacheService = ICacheService.GetService();

        if (isPersonalProfile && cacheService is not null)
        {
            await TryLoadFromCacheAsync(cacheService, cancellationToken).ConfigureAwait(false);
        }

        cancellationToken.ThrowIfCancellationRequested();

        var detailsResponse = await Client.User.GetDetailsAsync(UserId).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        if (detailsResponse is { Profile: { } newProfile })
        {
            lock (StateLock)
            {
                _isPersonalProfile = isPersonalProfile;
                _profile = newProfile;
                _level = detailsResponse.Level;
                _registeredDays = detailsResponse.RegisteredDays;
                _isPlaybackRecordPublic = detailsResponse.IsPlaybackRecordPublic;
                _topChart = new UserTopChartReference(
                    UserId: newProfile.UserId,
                    Nickname: newProfile.Nickname,
                    IsAccessible: detailsResponse.IsPlaybackRecordPublic || isPersonalProfile,
                    PlayedTrackCount: newProfile.TrackCount
                );
            }
            PublishSnapshot();

            if (isPersonalProfile && cacheService is not null)
            {
                await cacheService.SavePersonalProfileAsync(newProfile, cancellationToken).ConfigureAwait(false);
            }

            await LoadRemotePlaylistsAsync(isPersonalProfile, cacheService, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            bool hasContent;
            lock (StateLock)
            {
                hasContent = _profile is not null;
            }
            if (!hasContent)
            {
                throw new PageContentNotFoundException(PageContentKind.User, UserId);
            }
        }
    }

    /// <summary>
    /// Follows or unfollows this user when viewing someone else's profile.
    /// </summary>
    public async Task<bool> SetFollowStatusAsync(bool follow, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (IsCurrentAccountUser(UserId))
        {
            return false;
        }

        var succeeded = follow
            ? await Client.User.FollowAsync(UserId).ConfigureAwait(false)
            : await Client.User.UnfollowAsync(UserId).ConfigureAwait(false);

        if (!succeeded)
        {
            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var detailsResponse = await Client.User.GetDetailsAsync(UserId).ConfigureAwait(false);
        if (detailsResponse is { Profile: { } refreshedProfile })
        {
            lock (StateLock)
            {
                _profile = refreshedProfile;
                _level = detailsResponse.Level;
                _registeredDays = detailsResponse.RegisteredDays;
                _isPlaybackRecordPublic = detailsResponse.IsPlaybackRecordPublic;
                _topChart = new UserTopChartReference(
                    UserId: refreshedProfile.UserId,
                    Nickname: refreshedProfile.Nickname,
                    IsAccessible: detailsResponse.IsPlaybackRecordPublic || _isPersonalProfile,
                    PlayedTrackCount: refreshedProfile.TrackCount
                );
            }
            PublishSnapshot();
        }

        return true;
    }

    /// <summary>
    /// Resolves and starts playing the specified playlist through the active playback service.
    /// </summary>
    public async Task PlayPlaylistAsync(ulong playlistId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var cacheService = ICacheService.GetService();
        List<ulong> trackIds = [];
        var playlistCacheHit = false;

        if (cacheService is not null)
        {
            var cachedPlaylists = await cacheService
                .GetPlaylistsAsync([playlistId], cancellationToken)
                .ConfigureAwait(false);
            if (cachedPlaylists.TryGetValue(playlistId, out var cachedPlaylist) && cachedPlaylist.TrackIds.Count > 0)
            {
                trackIds = cachedPlaylist.TrackIds;
                playlistCacheHit = true;
            }
        }

        if (!playlistCacheHit)
        {
            var playlistResponse = await Client.Playlist.GetDetailsAsync(playlistId).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (playlistResponse.Playlist is null)
            {
                return;
            }
            if (cacheService is not null)
            {
                await cacheService
                    .SavePlaylistsAsync([playlistResponse.Playlist.ToBusinessModel()], cancellationToken)
                    .ConfigureAwait(false);
            }
            if (playlistResponse.Playlist.TrackIds is { } ids)
            {
                trackIds = ids;
            }
        }

        if (trackIds.Count == 0)
        {
            return;
        }

        Dictionary<ulong, OnlineTrack> trackCache = [];
        var cacheMiss = trackIds;
        if (cacheService is not null)
        {
            trackCache = await cacheService.GetOnlineTracksAsync(trackIds, cancellationToken).ConfigureAwait(false);
            cacheMiss = trackIds.Except(trackCache.Keys).TakeAtMost(100).ToList();
        }

        List<TrackDetail> fetchedTracks = [];
        if (cacheMiss.Count > 0)
        {
            try
            {
                var trackResponse = await Client.Track.GetDetailsAsync(cacheMiss).ConfigureAwait(false);
                if (trackResponse.Tracks is { } ts)
                {
                    fetchedTracks = ts;
                }
            }
            catch (UnsuccessfulResponseException ex) when (ex.StatusCode is 404)
            {
                // Ignored, matching Windows PlayCollectionCommand behavior.
            }
        }

        cancellationToken.ThrowIfCancellationRequested();

        var fetchedTrackMap = fetchedTracks.ToDictionary(t => t.TrackId);
        var cacheMissSet = cacheMiss.ToHashSet();
        List<IAudioTrack<ulong>> queue = [];
        List<OnlineTrack> tracksToCache = [];

        foreach (var trackId in trackIds)
        {
            if (trackCache.TryGetValue(trackId, out var cachedTrack))
            {
                queue.Add(cachedTrack);
            }
            else if (fetchedTrackMap.TryGetValue(trackId, out var track))
            {
                var local = track.ToBusinessModel();
                queue.Add(local);
                tracksToCache.Add(local);
            }
            else if (!cacheMissSet.Contains(trackId))
            {
                break;
            }
        }

        if (queue.Count > 0)
        {
            PlaybackController.Current.PlayTracks(queue);
        }

        if (tracksToCache.Count > 0 && cacheService is not null)
        {
            await cacheService.SaveOnlineTracksAsync(tracksToCache, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Loads and starts playing the user's playback record (top chart) if accessible.
    /// </summary>
    public async Task PlayTopChartAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (Snapshot.TopChart is not { IsAccessible: true })
        {
            return;
        }

        var weeklyResponse = await Client.User.GetPlaybackRecordAsync(UserId, recentWeek: true).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var tracks = weeklyResponse.WeeklyTracks
            .Select(r => r.Track?.ToBusinessModel())
            .OfType<IAudioTrack<ulong>>()
            .ToArray();

        if (tracks.Length == 0)
        {
            var allTimeResponse = await Client.User.GetPlaybackRecordAsync(UserId, recentWeek: false).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            tracks = allTimeResponse.AllTimeTracks
                .Select(r => r.Track?.ToBusinessModel())
                .OfType<IAudioTrack<ulong>>()
                .ToArray();
        }

        if (tracks.Length == 0)
        {
            return;
        }

        PlaybackController.Current.PlayTracks(tracks);
    }

    /// <summary>
    /// Removes a playlist from the current snapshot (for example after deletion or unsubscription).
    /// On the signed-in user's own profile, the playlist is also removed from <see cref="LibraryController"/>.
    /// </summary>
    public bool RemovePlaylist(ulong playlistId)
    {
        bool removed = false;
        bool isPersonalProfile;
        lock (StateLock)
        {
            isPersonalProfile = _isPersonalProfile;
            foreach (var bucket in _playlistBuckets)
            {
                if (bucket.RemoveAll(p => p.PlaylistId == playlistId) > 0)
                {
                    removed = true;
                    break;
                }
            }
        }

        if (removed)
        {
            PublishSnapshot();
        }
        if (isPersonalProfile)
        {
            LibraryController.Current.RemovePlaylist(playlistId);
        }
        return removed;
    }

    /// <summary>
    /// Returns the canonical web share URL for this user's profile.
    /// </summary>
    public string GetProfileShareUrl() => $"https://music.163.com/user?id={UserId}";

    /// <summary>
    /// Returns the canonical web share URL for the specified playlist.
    /// </summary>
    public static string GetPlaylistShareUrl(ulong playlistId) => $"https://music.163.com/playlist?id={playlistId}";

    private async Task TryLoadFromCacheAsync(ICacheService cacheService, CancellationToken cancellationToken)
    {
        var cachedProfile = await cacheService.GetPersonalProfileAsync(cancellationToken).ConfigureAwait(false);
        if (cachedProfile is null)
        {
            return;
        }

        List<OnlinePlaylist> cachedPlaylists = [];
        await foreach (var playlist in cacheService.GetPersonalPlaylistsAsync(cancellationToken).ConfigureAwait(false))
        {
            cachedPlaylists.Add(playlist);
        }

        cancellationToken.ThrowIfCancellationRequested();

        lock (StateLock)
        {
            _profile = cachedProfile;
            _topChart = new UserTopChartReference(
                UserId: UserId,
                Nickname: cachedProfile.Nickname,
                IsAccessible: true,
                PlayedTrackCount: cachedProfile.TrackCount
            );
            foreach (var bucket in _playlistBuckets)
            {
                bucket.Clear();
            }
            foreach (var playlist in cachedPlaylists)
            {
                _playlistBuckets[ClassifyPlaylistBucket(playlist)].Add(playlist);
            }
        }

        PublishSnapshot();
    }

    private async Task LoadRemotePlaylistsAsync(
        bool isPersonalProfile,
        ICacheService? cacheService,
        CancellationToken cancellationToken
    )
    {
        var readyCounts = new int[3];
        List<OnlinePlaylist> toCache = [];
        var playlistOffset = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var playlistsResponse = await Client.User.GetPlaylistsAsync(UserId, playlistOffset).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            if (playlistsResponse.Playlists.Count == 0)
            {
                break;
            }

            List<OnlinePlaylist>[] pageBuckets = [[], [], []];
            foreach (var playlist in playlistsResponse.Playlists)
            {
                var onlinePlaylist = playlist.ToBusinessModel();
                toCache.Add(onlinePlaylist);
                pageBuckets[ClassifyPlaylistBucket(onlinePlaylist)].Add(onlinePlaylist);
                playlistOffset++;
            }

            lock (StateLock)
            {
                for (var i = 0; i < 3; i++)
                {
                    var bucket = _playlistBuckets[i];

                    // Remove playlists that moved to a different bucket.
                    for (var j = 0; j < 3; j++)
                    {
                        if (j == i || pageBuckets[j].Count == 0) continue;
                        var otherIds = pageBuckets[j].Select(p => p.PlaylistId).ToHashSet();
                        bucket.RemoveAll(p => otherIds.Contains(p.PlaylistId));
                    }

                    // Reconcile items in order starting at readyCounts[i].
                    foreach (var incoming in pageBuckets[i])
                    {
                        var existingIndices = new List<int>();
                        for (var idx = readyCounts[i]; idx < bucket.Count; idx++)
                        {
                            if (bucket[idx].PlaylistId == incoming.PlaylistId)
                            {
                                existingIndices.Add(idx);
                            }
                        }

                        switch (existingIndices.Count)
                        {
                            case 0:
                                bucket.Insert(readyCounts[i], incoming);
                                break;
                            case 1:
                                var matchIndex = existingIndices[0];
                                if (matchIndex == readyCounts[i] &&
                                    bucket[matchIndex].UpdatedTime == incoming.UpdatedTime)
                                {
                                    break;
                                }
                                bucket.RemoveAt(matchIndex);
                                bucket.Insert(readyCounts[i], incoming);
                                break;
                            default:
                                for (var idx = existingIndices.Count - 1; idx >= 0; idx--)
                                {
                                    bucket.RemoveAt(existingIndices[idx]);
                                }
                                bucket.Insert(readyCounts[i], incoming);
                                break;
                        }

                        readyCounts[i]++;
                    }
                }
            }

            PublishSnapshot();

            if (isPersonalProfile && cacheService is not null)
            {
                await cacheService.SavePersonalPlaylistsAsync(toCache, cancellationToken).ConfigureAwait(false);
            }

            if (!playlistsResponse.HasMore)
            {
                break;
            }
        }

        if (isPersonalProfile)
        {
            LibraryController.Current.ApplyPersonalPlaylists(UserId, toCache);
        }

        bool trimmed = false;
        lock (StateLock)
        {
            for (var i = 0; i < 3; i++)
            {
                var bucket = _playlistBuckets[i];
                if (bucket.Count > readyCounts[i])
                {
                    bucket.RemoveRange(readyCounts[i], bucket.Count - readyCounts[i]);
                    trimmed = true;
                }
            }
        }

        if (trimmed)
        {
            PublishSnapshot();
        }
    }

    private int ClassifyPlaylistBucket(OnlinePlaylist playlist)
    {
        if (playlist.CreatorId == UserId &&
            playlist is { Type: PlaylistType.Likelist or PlaylistType.Annual })
        {
            return BucketMusicPreference;
        }

        if (playlist.CreatorId == UserId ||
            (playlist.Type == PlaylistType.Shared &&
             playlist.SharedCreators.Any(c => c.UserId == UserId)))
        {
            return BucketContributed;
        }

        return BucketSubscribed;
    }

    private static bool IsCurrentAccountUser(ulong userId) =>
        AccountController.Current.CurrentUser is { } currentUser &&
        currentUser.UserId == userId;

    protected override UserDetailSnapshot BuildSnapshotLocked() => new(
        UserId: UserId,
        IsPersonalProfile: _isPersonalProfile,
        IsLoading: IsLoading,
        Profile: _profile,
        Level: _level,
        RegisteredDays: _registeredDays,
        IsPlaybackRecordPublic: _isPlaybackRecordPublic,
        TopChart: _topChart,
        MusicPreferencePlaylists: _playlistBuckets[BucketMusicPreference]
            .Select(PlaylistReference.FromBusinessModel)
            .ToArray(),
        ContributedPlaylists: _playlistBuckets[BucketContributed]
            .Select(PlaylistReference.FromBusinessModel)
            .ToArray(),
        SubscribedPlaylists: _playlistBuckets[BucketSubscribed]
            .Select(PlaylistReference.FromBusinessModel)
            .ToArray(),
        ErrorMessage: ErrorMessage
    );
}
