using Cirrus.Application.Models;
using Cirrus.Application.Controllers;
using Cirrus.Application.Exceptions;
using Cirrus.Application.Primitives;
using Cirrus.Application.Snapshots;
using Cirrus.Base.Services;
using Cirrus.Models.Business.Album;
using Cirrus.Models.Business.Playback;
using Cirrus.Models.Business.Track;
using Cirrus.Models.Network.Artist;
using Cirrus.Network;

namespace Cirrus.Application.Sessions;

/// <summary>
/// Manages loading, discography categorization, similar artists, follow state,
/// and playback operations for an artist detail page.
/// </summary>
public sealed class ArtistDetailSession : PageSession<ArtistDetailSnapshot>, ITrackListSession
{
    private readonly List<OnlineTrack> _topTracks = [];
    private readonly List<OnlineAlbum> _fullLengthAlbums = [];
    private readonly List<OnlineAlbum> _singleAlbums = [];
    private readonly List<OnlineAlbum> _liveAlbums = [];
    private readonly List<ArtistReference> _similarArtists = [];

    private ArtistDetail? _artist;
    private bool _isFollowing;
    private bool _isLoadingAlbums;

    private ArtistDetailSession(ulong artistId)
    {
        ArtistId = artistId;
    }

    /// <summary>
    /// Creates a new detail session for the specified artist.
    /// </summary>
    public static ArtistDetailSession Create(ulong artistId) => new(artistId);

    /// <summary>
    /// The target artist ID.
    /// </summary>
    public ulong ArtistId { get; }

    protected override void OnLoadStartingLocked() => _isLoadingAlbums = false;

    protected override void OnLoadFailedLocked(Exception exception) => _isLoadingAlbums = false;

    protected override void OnLoadCompletedLocked() => _isLoadingAlbums = false;

    /// <summary>
    /// Loads the artist's details, top tracks, categorized discography, and similar artists.
    /// </summary>
    protected override async Task LoadCoreAsync(CancellationToken cancellationToken)
    {
        var detailResponse = await Client.Artist.GetDetailsAndTracksAsync(ArtistId).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        if (detailResponse.Artist is not { } artistDetail)
        {
            bool hasContent;
            lock (StateLock)
            {
                hasContent = _artist is not null;
            }
            if (!hasContent)
            {
                throw new PageContentNotFoundException(PageContentKind.Artist, ArtistId);
            }
            return;
        }

        var topTracks = detailResponse.Tracks
            .Select(static track => track.ToBusinessModel())
            .ToList();

        lock (StateLock)
        {
            _artist = artistDetail;
            _isFollowing = artistDetail.IsFollowing;
            _topTracks.Clear();
            _topTracks.AddRange(topTracks);
            _fullLengthAlbums.Clear();
            _singleAlbums.Clear();
            _liveAlbums.Clear();
            _isLoadingAlbums = true;
        }
        PublishSnapshot();

        await LoadAlbumsAsync(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        lock (StateLock)
        {
            _isLoadingAlbums = false;
        }
        PublishSnapshot();

        await LoadSimilarArtistsAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Starts playback from the beginning of the artist's top songs.
    /// </summary>
    public bool PlayTopTracks() => PlayTopTracksFromIndex(-1);

    /// <summary>
    /// Starts playback of the artist's top songs beginning at the specified track ID.
    /// </summary>
    public bool PlayFromTopTrack(ulong trackId)
    {
        int startIndex;
        lock (StateLock)
        {
            startIndex = _topTracks.FindIndex(t => t.TrackId == trackId);
        }
        return PlayTopTracksFromIndex(startIndex);
    }

    // The track list of an artist page is its top songs.
    bool ITrackListSession.PlayAll() => PlayTopTracks();

    bool ITrackListSession.PlayFromTrack(ulong trackId) => PlayFromTopTrack(trackId);

    /// <summary>
    /// Inserts the specified top song to play next in the active playback queue.
    /// </summary>
    public async Task<bool> PlayNextAsync(ulong trackId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        OnlineTrack? track;
        lock (StateLock)
        {
            track = _topTracks.FirstOrDefault(t => t.TrackId == trackId);
        }
        if (track is null) return false;

        return await PlaybackController.Current.EnqueueNextAsync(track, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Appends the specified top song to the end of the active playback queue.
    /// </summary>
    public async Task<bool> PlayLastAsync(ulong trackId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        OnlineTrack? track;
        lock (StateLock)
        {
            track = _topTracks.FirstOrDefault(t => t.TrackId == trackId);
        }
        if (track is null) return false;

        return await PlaybackController.Current.EnqueueLastAsync(track, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Resolves and starts playing the specified album through the active playback service.
    /// </summary>
    public async Task PlayAlbumAsync(ulong albumId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var albumResponse = await Client.Album.GetDetailsAsync(albumId).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var tracks = albumResponse.Tracks
            .Select(static t => t.ToBusinessModel())
            .OfType<IAudioTrack<ulong>>()
            .ToArray();

        if (tracks.Length == 0)
        {
            return;
        }

        PlaybackController.Current.PlayTracks(tracks);
    }

    /// <summary>
    /// Follows or unfollows this artist for the signed-in user.
    /// </summary>
    public async Task<bool> SetFollowStatusAsync(bool follow, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (AccountController.Current.CurrentUser?.UserId is null)
        {
            return false;
        }

        lock (StateLock)
        {
            if (_artist is null || _isFollowing == follow)
            {
                return false;
            }
        }

        var succeeded = follow
            ? await Client.Artist.FollowAsync(ArtistId).ConfigureAwait(false)
            : await Client.Artist.UnfollowAsync(ArtistId).ConfigureAwait(false);

        if (!succeeded)
        {
            return false;
        }

        lock (StateLock)
        {
            _isFollowing = follow;
        }
        PublishSnapshot();
        return true;
    }

    /// <summary>
    /// Returns the canonical web share URL for this artist.
    /// </summary>
    public string GetArtistShareUrl() => $"https://music.163.com/artist?id={ArtistId}";

    /// <summary>
    /// Returns the canonical web share URL for the specified album.
    /// </summary>
    public static string GetAlbumShareUrl(ulong albumId) => $"https://music.163.com/album?id={albumId}";

    /// <summary>
    /// Returns the canonical web share URL for the specified track.
    /// </summary>
    public static string GetTrackShareUrl(ulong trackId) => $"https://music.163.com/song?id={trackId}";

    private bool PlayTopTracksFromIndex(int startIndex)
    {

        IAudioTrack<ulong>[] tracks;
        lock (StateLock)
        {
            if (_topTracks.Count == 0)
            {
                return false;
            }
            tracks = _topTracks.Cast<IAudioTrack<ulong>>().ToArray();
        }

        return PlaybackController.Current.PlayTracks(tracks, startIndex);
    }

    private async Task LoadAlbumsAsync(CancellationToken cancellationToken)
    {
        var albumOffset = 0;
        var seenAlbumIds = new HashSet<ulong>();

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var albumResponse = await Client.Artist.GetAlbumsAsync(ArtistId, albumOffset).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            if (albumResponse.Albums.Count == 0)
            {
                break;
            }

            List<OnlineAlbum> pageFullLength = [];
            List<OnlineAlbum> pageSingles = [];
            List<OnlineAlbum> pageLive = [];

            foreach (var rawAlbum in albumResponse.Albums)
            {
                if (!seenAlbumIds.Add(rawAlbum.AlbumId))
                {
                    continue;
                }

                var album = rawAlbum.ToBusinessModel();
                switch (album.AlbumType)
                {
                    case "现场版":
                        pageLive.Add(album);
                        break;
                    case "EP":
                    case "Single":
                    case "EP/Single":
                        pageSingles.Add(album);
                        break;
                    default:
                        pageFullLength.Add(album);
                        break;
                }
            }

            lock (StateLock)
            {
                _fullLengthAlbums.AddRange(pageFullLength);
                _singleAlbums.AddRange(pageSingles);
                _liveAlbums.AddRange(pageLive);
            }
            PublishSnapshot();

            albumOffset += albumResponse.Albums.Count;
            if (!albumResponse.HasMore)
            {
                break;
            }
        }
    }

    private async Task LoadSimilarArtistsAsync(CancellationToken cancellationToken)
    {
        try
        {
            var similarResponse = await Client.Artist.GetSimilarArtistsAsync(ArtistId).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            var similar = similarResponse.Artists
                .Where(static a => a.ArtistId > 0)
                .Select(static a => new ArtistReference(
                    a.ArtistId,
                    a.Name,
                    a.AvatarImageUrl ?? a.SquaredAvatarImageUrl
                ))
                .ToArray();

            lock (StateLock)
            {
                _similarArtists.Clear();
                _similarArtists.AddRange(similar);
            }
            PublishSnapshot();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // Non-critical section (may require authentication on some accounts): ignore failures.
        }
    }

    protected override ArtistDetailSnapshot BuildSnapshotLocked()
    {
        var currentUserId = AccountController.Current.CurrentUser?.UserId;
        var artist = _artist;

        var topTrackItems = new TrackItem[_topTracks.Count];
        for (var i = 0; i < _topTracks.Count; i++)
        {
            topTrackItems[i] = TrackItem.FromOnlineTrack(_topTracks[i], i + 1);
        }

        return new ArtistDetailSnapshot(
            ArtistId: ArtistId,
            IsLoading: IsLoading,
            IsLoadingAlbums: _isLoadingAlbums,
            IsFollowable: currentUserId is not null && artist is not null,
            IsFollowing: currentUserId is not null && artist is not null && _isFollowing,
            Artist: artist is not null ? ArtistMetadata.FromArtistDetail(artist, _isFollowing) : null,
            TopTracks: topTrackItems,
            FullLengthAlbums: _fullLengthAlbums.Select(AlbumReference.FromOnlineAlbum).ToArray(),
            SingleAlbums: _singleAlbums.Select(AlbumReference.FromOnlineAlbum).ToArray(),
            LiveAlbums: _liveAlbums.Select(AlbumReference.FromOnlineAlbum).ToArray(),
            SimilarArtists: _similarArtists.ToArray(),
            ErrorMessage: ErrorMessage
        );
    }
}
