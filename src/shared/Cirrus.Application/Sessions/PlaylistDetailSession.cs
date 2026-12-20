using Cirrus.Application.Models;
using Cirrus.Application.Controllers;
using Cirrus.Application.Exceptions;
using Cirrus.Application.Primitives;
using Cirrus.Application.Snapshots;
using Cirrus.Base.Extensions;
using Cirrus.Base.Services.Abstract;
using Cirrus.Models.Business.Playback;
using Cirrus.Models.Business.Playlist;
using Cirrus.Models.Business.Track;
using Cirrus.Models.Network.Response.Artist;
using Cirrus.Models.Network.Track;
using Cirrus.Network;
using Cirrus.Network.Exceptions;
using Cirrus.Playback.PlaybackQueueProviders;

namespace Cirrus.Application.Sessions;

/// <summary>
/// Manages loading, caching, progressive track resolution, featured artists, subscription,
/// and playback operations for a playlist detail page.
/// </summary>
public sealed class PlaylistDetailSession : PageSession<PlaylistDetailSnapshot>, ITrackListSession
{
    private const int TrackFetchChunkSize = 200;
    private const int MaxFeaturedArtists = 15;

    private readonly List<OnlineTrack> _orderedTracks = [];
    private readonly List<ArtistReference> _featuredArtists = [];
    private readonly HashSet<ulong> _removedTrackIds = [];
    private readonly HashSet<ulong> _removingTrackIds = [];

    private OnlinePlaylist? _playlist;
    private bool _isLoadingTracks;

    private PlaylistDetailSession(ulong playlistId)
    {
        PlaylistId = playlistId;
    }

    /// <summary>
    /// Creates a new detail session for the specified playlist.
    /// </summary>
    public static PlaylistDetailSession Create(ulong playlistId) => new(playlistId);

    /// <summary>
    /// The target playlist ID.
    /// </summary>
    public ulong PlaylistId { get; }

    protected override void OnLoadStartingLocked()
    {
        _isLoadingTracks = false;
        _removedTrackIds.Clear();
    }

    protected override void OnLoadFailedLocked(Exception exception) => _isLoadingTracks = false;

    protected override void OnLoadCompletedLocked() => _isLoadingTracks = false;

    /// <summary>
    /// Loads the playlist details, tracks (cache-first with chunked remote resolution), and featured artists.
    /// </summary>
    protected override async Task LoadCoreAsync(CancellationToken cancellationToken)
    {
        var cacheService = ICacheService.GetService();
        var currentUserId = AccountController.Current.CurrentUser?.UserId;

        OnlinePlaylist? cachedPlaylist = null;
        if (cacheService is not null)
        {
            var cachedMap = await cacheService
                .GetPlaylistsAsync([PlaylistId], cancellationToken)
                .ConfigureAwait(false);
            cachedMap.TryGetValue(PlaylistId, out cachedPlaylist);
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (cachedPlaylist is not null)
        {
            lock (StateLock)
            {
                _playlist = cachedPlaylist;
                _isLoadingTracks = cachedPlaylist.TrackIds.Count > 0;
            }
            PublishSnapshot();

            using var cachedTracksCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var trackLoadingTask = LoadPlaylistTracksAsync(
                cachedPlaylist,
                currentUserId,
                cacheService,
                cachedTracksCts.Token
            );

            OnlinePlaylist? onlinePlaylist;
            try
            {
                onlinePlaylist = await FetchOnlinePlaylistAsync(cancellationToken).ConfigureAwait(false);
                if (onlinePlaylist is not null)
                {
                    lock (StateLock)
                    {
                        ApplyRemovedTrackIdsLocked(onlinePlaylist);
                        _playlist = onlinePlaylist;
                    }
                    PublishSnapshot();

                    if (ShouldCachePlaylist(onlinePlaylist, currentUserId) && cacheService is not null)
                    {
                        await cacheService.SavePlaylistsAsync([onlinePlaylist], cancellationToken).ConfigureAwait(false);
                    }
                }
            }
            catch
            {
                // The refresh failed: the cached tracks still finish loading (or stop, if this load was cancelled)
                // before the failure is reported, so the task never outlives this load or its token source.
                try
                {
                    await trackLoadingTask.ConfigureAwait(false);
                }
                catch
                {
                    // Secondary to the refresh failure rethrown below.
                }
                throw;
            }

            if (onlinePlaylist is not null)
            {
                if (!cachedPlaylist.TrackIds.SequenceEqual(onlinePlaylist.TrackIds))
                {
                    await cachedTracksCts.CancelAsync().ConfigureAwait(false);
                    try
                    {
                        await trackLoadingTask.ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (cachedTracksCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                    {
                        // Expected when superseded by fresh track list.
                    }

                    lock (StateLock)
                    {
                        _orderedTracks.Clear();
                        _isLoadingTracks = onlinePlaylist.TrackIds.Count > 0;
                    }
                    PublishSnapshot();

                    await LoadPlaylistTracksAsync(
                        onlinePlaylist,
                        currentUserId,
                        cacheService,
                        cancellationToken
                    ).ConfigureAwait(false);
                }
                else
                {
                    await trackLoadingTask.ConfigureAwait(false);
                }
            }
            else
            {
                await trackLoadingTask.ConfigureAwait(false);
            }
        }
        else
        {
            var onlinePlaylist = await FetchOnlinePlaylistAsync(cancellationToken).ConfigureAwait(false);
            if (onlinePlaylist is null)
            {
                bool hasContent;
                lock (StateLock)
                {
                    hasContent = _playlist is not null;
                }
                if (!hasContent)
                {
                    throw new PageContentNotFoundException(PageContentKind.Playlist, PlaylistId);
                }
                return;
            }

            lock (StateLock)
            {
                ApplyRemovedTrackIdsLocked(onlinePlaylist);
                _playlist = onlinePlaylist;
                _orderedTracks.Clear();
                _featuredArtists.Clear();
                _isLoadingTracks = onlinePlaylist.TrackIds.Count > 0;
            }
            PublishSnapshot();

            if (ShouldCachePlaylist(onlinePlaylist, currentUserId) && cacheService is not null)
            {
                await cacheService.SavePlaylistsAsync([onlinePlaylist], cancellationToken).ConfigureAwait(false);
            }

            await LoadPlaylistTracksAsync(
                onlinePlaylist,
                currentUserId,
                cacheService,
                cancellationToken
            ).ConfigureAwait(false);
        }

        cancellationToken.ThrowIfCancellationRequested();
        lock (StateLock)
        {
            _isLoadingTracks = false;
        }
        PublishSnapshot();

        await LoadFeaturedArtistsAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Starts playback from the beginning of the loaded playlist tracks.
    /// </summary>
    public bool PlayAll() => PlayFromIndex(-1);

    /// <summary>
    /// Starts playback of the playlist beginning at the specified track ID.
    /// </summary>
    public bool PlayFromTrack(ulong trackId)
    {
        int startIndex;
        lock (StateLock)
        {
            startIndex = _orderedTracks.FindIndex(t => t.TrackId == trackId);
        }
        return PlayFromIndex(startIndex);
    }

    /// <summary>
    /// Starts NetEase Heartbeat / Intelligent Radio mode seeded from this personal Liked Music playlist.
    /// </summary>
    public async Task<bool> StartIntelligentStationAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        ulong startingTrackId;
        string? playlistTitle;
        string? artworkUrl;
        lock (StateLock)
        {
            if (_playlist is null || _orderedTracks.Count == 0)
            {
                return false;
            }
            startingTrackId = _orderedTracks[Random.Shared.Next(0, _orderedTracks.Count)].TrackId;
            playlistTitle = _playlist.Title;
            artworkUrl = _playlist.CoverImageUrl;
        }

        var response = await Client.Playlist
            .GetIntelligentListAsync(startingTrackId, PlaylistId)
            .ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var tracks = response.Tracks
            .Select(static t => t.ToBusinessModel())
            .OfType<IAudioTrack<ulong>>()
            .ToArray();

        if (tracks.Length == 0)
        {
            return false;
        }

        return PlaybackController.Current.PlayQueue(
            new PrefetchedIntelligentQueueProvider<ulong>(
                tracks,
                PlaybackSource.ForIntelligentStation(PlaylistId, playlistTitle, artworkUrl)
            )
        );
    }

    /// <summary>
    /// Inserts the specified track to play next in the active playback queue.
    /// </summary>
    public async Task<bool> PlayNextAsync(ulong trackId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        OnlineTrack? track;
        lock (StateLock)
        {
            track = _orderedTracks.FirstOrDefault(t => t.TrackId == trackId);
        }
        if (track is null) return false;

        return await PlaybackController.Current.EnqueueNextAsync(track, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Appends the specified track to the end of the active playback queue.
    /// </summary>
    public async Task<bool> PlayLastAsync(ulong trackId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        OnlineTrack? track;
        lock (StateLock)
        {
            track = _orderedTracks.FirstOrDefault(t => t.TrackId == trackId);
        }
        if (track is null) return false;

        return await PlaybackController.Current.EnqueueLastAsync(track, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Subscribes or unsubscribes the signed-in user to/from this playlist.
    /// </summary>
    public async Task<bool> SetSubscriptionAsync(bool subscribe, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var currentUserId = AccountController.Current.CurrentUser?.UserId;
        if (currentUserId is null) return false;

        lock (StateLock)
        {
            if (_playlist is null || _playlist.CreatorId == currentUserId || _playlist.IsSubscribed == subscribe)
            {
                return false;
            }
        }

        // The library controller performs the request and keeps the library (and pages listing it) in step.
        if (!await LibraryController.Current.SetPlaylistSubscriptionAsync(PlaylistId, subscribe, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        OnlinePlaylist? updatedPlaylist;
        lock (StateLock)
        {
            if (_playlist is not null)
            {
                _playlist.IsSubscribed = subscribe;
            }
            updatedPlaylist = _playlist;
        }

        PublishSnapshot();

        if (subscribe && updatedPlaylist is not null && ICacheService.GetService() is { } cacheService)
        {
            await cacheService.SavePlaylistsAsync([updatedPlaylist], cancellationToken).ConfigureAwait(false);
        }

        return true;
    }

    /// <summary>
    /// Removes tracks from this playlist when it is one of the signed-in user's own normal playlists,
    /// updating the displayed track list and library count in place.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="trackIds"/> is empty.</exception>
    public async Task<bool> RemoveTracksAsync(
        IReadOnlyList<ulong> trackIds,
        CancellationToken cancellationToken = default)
    {
        var ids = trackIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            throw new ArgumentException("At least one track is required.", nameof(trackIds));
        }
        cancellationToken.ThrowIfCancellationRequested();

        var currentUserId = AccountController.Current.CurrentUser?.UserId;
        if (currentUserId is null) return false;

        lock (StateLock)
        {
            if (_playlist is null ||
                _playlist.CreatorId != currentUserId ||
                _playlist.Type != PlaylistType.Normal ||
                ids.Any(_removingTrackIds.Contains))
            {
                return false;
            }
            foreach (var id in ids)
            {
                _removingTrackIds.Add(id);
            }
        }

        var succeeded = false;
        try
        {
            succeeded = await LibraryController.Current
                .RemoveTracksFromPlaylistAsync(PlaylistId, ids, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            var removedSet = succeeded ? ids.ToHashSet() : null;
            lock (StateLock)
            {
                foreach (var id in ids)
                {
                    _removingTrackIds.Remove(id);
                }
                if (removedSet is not null)
                {
                    foreach (var id in ids)
                    {
                        _removedTrackIds.Add(id);
                    }
                    _orderedTracks.RemoveAll(t => removedSet.Contains(t.TrackId));
                    if (_playlist is not null)
                    {
                        var removedCount = _playlist.TrackIds.Count(removedSet.Contains);
                        _playlist.TrackIds = _playlist.TrackIds.Where(id => !removedSet.Contains(id)).ToList();
                        _playlist.TrackCount = Math.Max(0, _playlist.TrackCount - (removedCount > 0 ? removedCount : ids.Count));
                    }
                }
            }
        }

        if (!succeeded)
        {
            return false;
        }

        PublishSnapshot();
        return true;
    }

    /// <summary>
    /// Returns the canonical web share URL for this playlist.
    /// </summary>
    public string GetPlaylistShareUrl() => $"https://music.163.com/playlist?id={PlaylistId}";

    /// <summary>
    /// Returns the canonical web share URL for the specified track.
    /// </summary>
    public static string GetTrackShareUrl(ulong trackId) => $"https://music.163.com/song?id={trackId}";

    private bool PlayFromIndex(int startIndex)
    {

        IAudioTrack<ulong>[] tracks;
        string? playlistTitle;
        string? artworkUrl;
        lock (StateLock)
        {
            if (_orderedTracks.Count == 0)
            {
                return false;
            }
            tracks = _orderedTracks.Cast<IAudioTrack<ulong>>().ToArray();
            playlistTitle = _playlist?.Title;
            artworkUrl = _playlist?.CoverImageUrl;
        }

        return PlaybackController.Current.PlayTracks(
            tracks,
            startIndex,
            PlaybackSource.ForPlaylist(PlaylistId, playlistTitle, artworkUrl)
        );
    }

    private async Task<OnlinePlaylist?> FetchOnlinePlaylistAsync(CancellationToken cancellationToken)
    {
        var response = await Client.Playlist.GetDetailsAsync(PlaylistId).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return response.Playlist?.ToBusinessModel();
    }

    private async Task LoadPlaylistTracksAsync(
        OnlinePlaylist playlist,
        ulong? currentUserId,
        ICacheService? cacheService,
        CancellationToken cancellationToken
    )
    {
        var trackIds = playlist.TrackIds;
        if (trackIds.Count == 0)
        {
            lock (StateLock)
            {
                _orderedTracks.Clear();
            }
            PublishSnapshot();
            return;
        }

        var loadedTracks = cacheService is null
            ? new Dictionary<ulong, OnlineTrack>()
            : await cacheService.GetOnlineTracksAsync(trackIds, cancellationToken).ConfigureAwait(false);

        cancellationToken.ThrowIfCancellationRequested();

        // IDs this load requested but the service did not resolve; they are skipped instead of ending the list.
        HashSet<ulong> unresolvedTrackIds = [];
        ApplyVisibleTracks(trackIds, loadedTracks, unresolvedTrackIds);

        var cacheMiss = trackIds
            .Where(id => !loadedTracks.ContainsKey(id))
            .Distinct()
            .ToList();
        List<OnlineTrack> tracksToCache = [];

        foreach (var chunk in cacheMiss.Chunk(TrackFetchChunkSize))
        {
            cancellationToken.ThrowIfCancellationRequested();
            List<TrackDetail> fetchedTracks;
            try
            {
                var response = await Client.Track.GetDetailsAsync(chunk.ToList()).ConfigureAwait(false);
                fetchedTracks = response.Tracks;
            }
            catch (UnsuccessfulResponseException ex) when (ex.StatusCode is 404)
            {
                // Treated as none of the requested IDs resolving.
                fetchedTracks = [];
            }

            cancellationToken.ThrowIfCancellationRequested();

            foreach (var detail in fetchedTracks)
            {
                var track = detail.ToBusinessModel();
                loadedTracks[track.TrackId] = track;
                tracksToCache.Add(track);
            }

            // Anything the service did not return in a successful answer has no track entity.
            foreach (var trackId in chunk)
            {
                if (!loadedTracks.ContainsKey(trackId))
                {
                    unresolvedTrackIds.Add(trackId);
                }
            }

            ApplyVisibleTracks(trackIds, loadedTracks, unresolvedTrackIds);
        }

        if (tracksToCache.Count > 0 &&
            ShouldCachePlaylist(playlist, currentUserId) &&
            cacheService is not null)
        {
            await cacheService.SaveOnlineTracksAsync(tracksToCache, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Publishes the tracks that can be shown in playlist order: unresolved IDs are skipped,
    /// and the list stops at the first ID still being resolved so that order never shifts while loading.
    /// </summary>
    private void ApplyVisibleTracks(
        IReadOnlyList<ulong> trackIds,
        IReadOnlyDictionary<ulong, OnlineTrack> loadedTracks,
        IReadOnlySet<ulong> unresolvedTrackIds
    )
    {
        List<OnlineTrack> visible = new(trackIds.Count);
        foreach (var trackId in trackIds)
        {
            if (loadedTracks.TryGetValue(trackId, out var track))
            {
                visible.Add(track);
            }
            else if (!unresolvedTrackIds.Contains(trackId))
            {
                break;
            }
        }

        lock (StateLock)
        {
            _orderedTracks.Clear();
            foreach (var track in visible)
            {
                if (!_removedTrackIds.Contains(track.TrackId))
                {
                    _orderedTracks.Add(track);
                }
            }
        }

        PublishSnapshot();
    }

    private void ApplyRemovedTrackIdsLocked(OnlinePlaylist playlist)
    {
        if (_removedTrackIds.Count == 0)
        {
            return;
        }
        var removedCount = playlist.TrackIds.Count(_removedTrackIds.Contains);
        if (removedCount == 0)
        {
            return;
        }
        playlist.TrackIds = playlist.TrackIds.Where(id => !_removedTrackIds.Contains(id)).ToList();
        playlist.TrackCount = Math.Max(0, playlist.TrackCount - removedCount);
    }

    private async Task LoadFeaturedArtistsAsync(CancellationToken cancellationToken)
    {
        ulong[] artistIds;
        lock (StateLock)
        {
            artistIds = _orderedTracks
                .SelectMany(static t => t.Artists)
                .Where(static a => a.ArtistId > 0)
                .DistinctBy(static a => a.ArtistId)
                .TakeAtMost(MaxFeaturedArtists)
                .Select(static a => a.ArtistId)
                .ToArray();
        }

        if (artistIds.Length == 0)
        {
            return;
        }

        try
        {
            var batchResponse = await Client.Advanced.SendMultipleRequestsAsync(
                artistIds.Select(static id => ((string, string, object?))("artist", "details", id)).ToArray()
            ).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            var artists = batchResponse
                .OfType<ArtistDetailsApiResponse>()
                .Select(static r => r.Artist)
                .Where(static a => a is not null)
                .Select(static a => new ArtistReference(
                    a!.ArtistId,
                    a.Name,
                    a.AvatarImageUrl
                ))
                .ToArray();

            lock (StateLock)
            {
                _featuredArtists.Clear();
                _featuredArtists.AddRange(artists);
            }

            PublishSnapshot();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // Non-critical footer data: ignore transient batch failures.
        }
    }

    private static bool ShouldCachePlaylist(OnlinePlaylist playlist, ulong? currentUserId) =>
        currentUserId is not null && (playlist.CreatorId == currentUserId || playlist.IsSubscribed);

    protected override PlaylistDetailSnapshot BuildSnapshotLocked()
    {
        var currentUserId = AccountController.Current.CurrentUser?.UserId;
        var playlist = _playlist;
        var isPersonalLikelist = playlist is not null &&
                                 currentUserId == playlist.CreatorId &&
                                 playlist.Type == PlaylistType.Likelist;
        var canRemoveTracks = currentUserId is not null &&
                              playlist is not null &&
                              playlist.CreatorId == currentUserId &&
                              playlist.Type == PlaylistType.Normal;

        var trackItems = new TrackItem[_orderedTracks.Count];
        double totalDurationMs = 0d;
        for (var i = 0; i < _orderedTracks.Count; i++)
        {
            var track = _orderedTracks[i];
            trackItems[i] = TrackItem.FromOnlineTrack(track, i + 1);
            totalDurationMs += Math.Max(0d, track.Duration.TotalMilliseconds);
        }

        return new PlaylistDetailSnapshot(
            PlaylistId: PlaylistId,
            IsLoading: IsLoading,
            IsLoadingTracks: _isLoadingTracks,
            IsPersonalLikelist: isPersonalLikelist,
            IsIntelligentListSupported: isPersonalLikelist,
            IsSubscribable: currentUserId is not null &&
                            playlist is not null &&
                            playlist.CreatorId != currentUserId &&
                            !playlist.IsSubscribed,
            IsSubscribed: currentUserId is not null &&
                          playlist is not null &&
                          playlist.IsSubscribed,
            CanRemoveTracks: canRemoveTracks,
            Playlist: playlist is not null ? PlaylistMetadata.FromOnlinePlaylist(playlist) : null,
            Tracks: trackItems,
            TotalDurationMilliseconds: totalDurationMs,
            FeaturedArtists: _featuredArtists.ToArray(),
            ErrorMessage: ErrorMessage
        );
    }
}
