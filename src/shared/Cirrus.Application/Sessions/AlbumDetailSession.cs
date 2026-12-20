using Cirrus.Application.Models;
using Cirrus.Application.Controllers;
using Cirrus.Application.Exceptions;
using Cirrus.Application.Primitives;
using Cirrus.Application.Snapshots;
using Cirrus.Base.Extensions;
using Cirrus.Base.Services;
using Cirrus.Base.Services.Abstract;
using Cirrus.Models.Business.Album;
using Cirrus.Models.Business.Playback;
using Cirrus.Models.Business.Track;
using Cirrus.Models.Network.Response.Artist;
using Cirrus.Models.Network.Track;
using Cirrus.Network;
using Cirrus.Network.Exceptions;

namespace Cirrus.Application.Sessions;

/// <summary>
/// Manages loading, caching, multi-disc track grouping, featured artists, subscription,
/// and playback operations for an album detail page.
/// </summary>
public sealed class AlbumDetailSession : PageSession<AlbumDetailSnapshot>, ITrackListSession
{
    private const int TrackFetchChunkSize = 200;
    private const int MaxFeaturedArtists = 15;

    private readonly List<OnlineTrack> _orderedTracks = [];
    private readonly List<ArtistReference> _featuredArtists = [];

    private OnlineAlbum? _album;
    private bool _isLoadingTracks;

    private AlbumDetailSession(ulong albumId)
    {
        AlbumId = albumId;
    }

    /// <summary>
    /// Creates a new detail session for the specified album.
    /// </summary>
    public static AlbumDetailSession Create(ulong albumId) => new(albumId);

    /// <summary>
    /// The target album ID.
    /// </summary>
    public ulong AlbumId { get; }

    protected override void OnLoadStartingLocked() => _isLoadingTracks = false;

    protected override void OnLoadFailedLocked(Exception exception) => _isLoadingTracks = false;

    protected override void OnLoadCompletedLocked() => _isLoadingTracks = false;

    /// <summary>
    /// Loads the album details, tracks (cache-first), dynamic subscription status, and featured artists.
    /// </summary>
    protected override async Task LoadCoreAsync(CancellationToken cancellationToken)
    {
        var cacheService = ICacheService.GetService();
        OnlineAlbum? nativeAlbum = null;
        List<OnlineTrack>? fetchedTracksDirectly = null;

        if (cacheService is not null)
        {
            nativeAlbum = await cacheService.GetAlbumAsync(AlbumId, cancellationToken).ConfigureAwait(false);
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (nativeAlbum is null || nativeAlbum.TrackIds.Length == 0)
        {
            var detailResponse = await Client.Album.GetDetailsAsync(AlbumId).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            if (detailResponse.Album is not { } albumDetail)
            {
                bool hasContent;
                lock (StateLock)
                {
                    hasContent = _album is not null;
                }
                if (!hasContent)
                {
                    throw new PageContentNotFoundException(PageContentKind.Album, AlbumId);
                }
                return;
            }

            nativeAlbum = albumDetail.ToBusinessModel();
            fetchedTracksDirectly = detailResponse.Tracks
                .Select(static t => t.ToBusinessModel())
                .ToList();
            nativeAlbum.TrackIds = fetchedTracksDirectly.Select(static t => t.TrackId).ToArray();

            if (cacheService is not null)
            {
                await cacheService.SaveAlbumsAsync([nativeAlbum], cancellationToken).ConfigureAwait(false);
            }
        }

        lock (StateLock)
        {
            _album = nativeAlbum;
            if (fetchedTracksDirectly is not null)
            {
                _orderedTracks.Clear();
                _orderedTracks.AddRange(fetchedTracksDirectly);
                _isLoadingTracks = false;
            }
            else
            {
                _isLoadingTracks = nativeAlbum.TrackIds.Length > 0;
            }
        }
        PublishSnapshot();

        if (fetchedTracksDirectly is null)
        {
            await LoadAlbumTracksAsync(nativeAlbum, cacheService, cancellationToken).ConfigureAwait(false);
        }
        else if (cacheService is not null && nativeAlbum.IsSubscribed && fetchedTracksDirectly.Count > 0)
        {
            await cacheService.SaveOnlineTracksAsync(fetchedTracksDirectly, cancellationToken).ConfigureAwait(false);
        }

        cancellationToken.ThrowIfCancellationRequested();
        lock (StateLock)
        {
            _isLoadingTracks = false;
        }
        PublishSnapshot();

        await LoadDynamicInfoAsync(cacheService, cancellationToken).ConfigureAwait(false);
        await LoadFeaturedArtistsAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Starts playback from the beginning of the loaded album tracks.
    /// </summary>
    public bool PlayAll() => PlayFromIndex(-1);

    /// <summary>
    /// Starts playback of the album beginning at the specified track ID.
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
    /// Adds or removes this album from the signed-in user's library.
    /// </summary>
    public async Task<bool> SetSubscriptionAsync(bool subscribe, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var currentUserId = AccountController.Current.CurrentUser?.UserId;
        if (currentUserId is null) return false;

        lock (StateLock)
        {
            if (_album is null || _album.IsSubscribed == subscribe)
            {
                return false;
            }
        }

        var succeeded = subscribe
            ? await Client.Album.SubscribeAsync(AlbumId).ConfigureAwait(false)
            : await Client.Album.UnsubscribeAsync(AlbumId).ConfigureAwait(false);

        if (!succeeded)
        {
            return false;
        }

        OnlineAlbum? updatedAlbum;
        OnlineTrack[] tracksToCache;
        lock (StateLock)
        {
            if (_album is not null)
            {
                _album.IsSubscribed = subscribe;
            }
            updatedAlbum = _album;
            tracksToCache = subscribe ? _orderedTracks.ToArray() : [];
        }

        PublishSnapshot();

        if (updatedAlbum is not null && ICacheService.GetService() is { } cacheService)
        {
            await cacheService.SaveAlbumsAsync([updatedAlbum], cancellationToken).ConfigureAwait(false);
            if (tracksToCache.Length > 0)
            {
                await cacheService.SaveOnlineTracksAsync(tracksToCache, cancellationToken).ConfigureAwait(false);
            }
        }

        return true;
    }

    /// <summary>
    /// Returns the canonical web share URL for this album.
    /// </summary>
    public string GetAlbumShareUrl() => $"https://music.163.com/album?id={AlbumId}";

    /// <summary>
    /// Returns the canonical web share URL for the specified track.
    /// </summary>
    public static string GetTrackShareUrl(ulong trackId) => $"https://music.163.com/song?id={trackId}";

    private bool PlayFromIndex(int startIndex)
    {

        IAudioTrack<ulong>[] tracks;
        string? albumTitle;
        string? artworkUrl;
        lock (StateLock)
        {
            if (_orderedTracks.Count == 0)
            {
                return false;
            }
            tracks = _orderedTracks.Cast<IAudioTrack<ulong>>().ToArray();
            albumTitle = _album?.Title;
            artworkUrl = _album?.ArtworkImageUrl;
        }

        return PlaybackController.Current.PlayTracks(
            tracks,
            startIndex,
            PlaybackSource.ForAlbum(AlbumId, albumTitle, artworkUrl)
        );
    }

    private async Task LoadAlbumTracksAsync(
        OnlineAlbum album,
        ICacheService? cacheService,
        CancellationToken cancellationToken
    )
    {
        var trackIds = album.TrackIds;
        if (trackIds.Length == 0)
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

        if (trackIds.All(loadedTracks.ContainsKey))
        {
            lock (StateLock)
            {
                _orderedTracks.Clear();
                foreach (var id in trackIds)
                {
                    _orderedTracks.Add(loadedTracks[id]);
                }
            }
            PublishSnapshot();
            return;
        }

        var missingIds = trackIds.Where(id => !loadedTracks.ContainsKey(id)).ToList();
        List<OnlineTrack> fetchedTracks = [];

        foreach (var chunk in missingIds.Chunk(TrackFetchChunkSize))
        {
            cancellationToken.ThrowIfCancellationRequested();
            List<TrackDetail> chunkDetails;
            try
            {
                var response = await Client.Track.GetDetailsAsync(chunk.ToList()).ConfigureAwait(false);
                chunkDetails = response.Tracks;
            }
            catch (UnsuccessfulResponseException ex) when (ex.StatusCode is 404)
            {
                chunkDetails = [];
            }

            cancellationToken.ThrowIfCancellationRequested();

            foreach (var detail in chunkDetails)
            {
                var track = detail.ToBusinessModel();
                loadedTracks[track.TrackId] = track;
                fetchedTracks.Add(track);
            }
        }

        List<OnlineTrack> ordered = new(trackIds.Length);
        foreach (var id in trackIds)
        {
            if (loadedTracks.TryGetValue(id, out var track))
            {
                ordered.Add(track);
            }
        }

        lock (StateLock)
        {
            _orderedTracks.Clear();
            _orderedTracks.AddRange(ordered);
        }
        PublishSnapshot();

        if (fetchedTracks.Count > 0 && album.IsSubscribed && cacheService is not null)
        {
            await cacheService.SaveOnlineTracksAsync(fetchedTracks, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task LoadDynamicInfoAsync(ICacheService? cacheService, CancellationToken cancellationToken)
    {
        try
        {
            var dynamicResponse = await Client.Album.GetDynamicInfoAsync(AlbumId).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            OnlineAlbum? updatedAlbum;
            lock (StateLock)
            {
                if (_album is not null)
                {
                    _album.IsSubscribed = dynamicResponse.IsSubscribing;
                }
                updatedAlbum = _album;
            }

            PublishSnapshot();

            if (updatedAlbum is not null && cacheService is not null)
            {
                await cacheService.SaveAlbumsAsync([updatedAlbum], cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // Non-critical dynamic info: keep cached subscription state on transient failure.
        }
    }

    private async Task LoadFeaturedArtistsAsync(CancellationToken cancellationToken)
    {
        ulong[] artistIds;
        lock (StateLock)
        {
            var ids = new List<ulong>();
            if (_album?.Artists is { } albumArtists)
            {
                ids.AddRange(albumArtists.Where(static a => a.ArtistId > 0).Select(static a => a.ArtistId));
            }
            ids.AddRange(
                _orderedTracks
                    .SelectMany(static t => t.Artists)
                    .Where(static a => a.ArtistId > 0)
                    .Select(static a => a.ArtistId)
            );
            artistIds = ids.Distinct().TakeAtMost(MaxFeaturedArtists).ToArray();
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
                    a.AvatarImageUrl ?? a.SquaredAvatarImageUrl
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

    protected override AlbumDetailSnapshot BuildSnapshotLocked()
    {
        var currentUserId = AccountController.Current.CurrentUser?.UserId;
        var album = _album;

        double totalDurationMs = 0d;
        foreach (var track in _orderedTracks)
        {
            totalDurationMs += Math.Max(0d, track.Duration.TotalMilliseconds);
        }

        var discs = _orderedTracks
            .GroupBy(static t => t.DiscTitle)
            .Select(static group => new AlbumDiscGroup(
                group.Key,
                group.Select(static (track, i) => TrackItem.FromOnlineTrack(track, i + 1)).ToArray()
            ))
            .ToArray();
        var isMultiDisc = discs.Length > 1;

        return new AlbumDetailSnapshot(
            AlbumId: AlbumId,
            IsLoading: IsLoading,
            IsLoadingTracks: _isLoadingTracks,
            IsSubscribable: currentUserId is not null && album is {IsSubscribed: false},
            IsSubscribed: currentUserId is not null && album is {IsSubscribed: true},
            IsMultiDisc: isMultiDisc,
            Album: album is not null ? AlbumMetadata.FromOnlineAlbum(album) : null,
            Discs: discs,
            TotalDurationMilliseconds: totalDurationMs,
            FeaturedArtists: _featuredArtists.ToArray(),
            ErrorMessage: ErrorMessage
        );
    }
}
