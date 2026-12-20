using Cirrus.Application.Actions;
using Cirrus.Application.Controllers;
using Cirrus.Application.Exceptions;
using Cirrus.Application.Models;
using Cirrus.Application.Primitives;
using Cirrus.Application.Snapshots;
using Cirrus.Base.Services;
using Cirrus.Base.Services.Abstract;
using Cirrus.Models.Business.Playlist;
using Cirrus.Models.Shared.User;
using Cirrus.Network;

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
    public Task PlayPlaylistAsync(ulong playlistId, CancellationToken cancellationToken = default) =>
        PlaybackActions.PlayPlaylistAsync(playlistId, cancellationToken);

    /// <summary>
    /// Loads and starts playing the user's playback record (top chart) if accessible.
    /// </summary>
    public Task PlayTopChartAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (Snapshot.TopChart is not { IsAccessible: true } topChart)
        {
            return Task.CompletedTask;
        }

        return PlaybackActions.PlayUserTopChartAsync(
            UserId,
            nickname: topChart.Nickname,
            fallbackToAllTime: true,
            cancellationToken: cancellationToken
        );
    }

    /// <summary>
    /// Removes a playlist from the current snapshot, for example in response to <see cref="LibraryController.PlaylistRemoved"/>
    /// on the signed-in user's own profile. The library itself is not changed: it is updated by the operation that
    /// removed the playlist.
    /// </summary>
    public bool RemovePlaylist(ulong playlistId)
    {
        bool removed = false;
        lock (StateLock)
        {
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
