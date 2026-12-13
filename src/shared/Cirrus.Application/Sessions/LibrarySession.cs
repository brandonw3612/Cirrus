using System.Runtime.ExceptionServices;
using Cirrus.Application.Controllers;
using Cirrus.Application.Models;
using Cirrus.Application.Primitives;
using Cirrus.Application.Snapshots;
using Cirrus.Models.Business.Playback;
using Cirrus.Models.Network.Album;
using Cirrus.Models.Network.Artist;
using Cirrus.Network;

namespace Cirrus.Application.Sessions;

/// <summary>
/// Manages loading, lazy per-category pagination, album playback, and share links
/// for the signed-in user's library page (subscribed albums and followed artists).
/// </summary>
public sealed class LibrarySession : PageSession<LibraryPageSnapshot>
{
    /// <summary>
    /// Default number of items requested per page for subscribed albums and followed artists.
    /// </summary>
    public const int DefaultPageSize = 25;

    private readonly List<AlbumReference> _albums = [];
    private readonly HashSet<ulong> _albumIds = [];
    private int _albumOffset;
    private int _totalAlbumCount;
    private bool _hasMoreAlbums = true;
    private bool _hasLoadedAlbums;
    private bool _isLoadingAlbums;
    private int _albumsGeneration;
    private CancellationTokenSource? _albumsLoadCts;

    private readonly List<ArtistReference> _artists = [];
    private readonly HashSet<ulong> _artistIds = [];
    private int _artistOffset;
    private int _totalArtistCount;
    private bool _hasMoreArtists = true;
    private bool _hasLoadedArtists;
    private bool _isLoadingArtists;
    private int _artistsGeneration;
    private CancellationTokenSource? _artistsLoadCts;

    private int _sessionGeneration;
    private readonly List<CancellationTokenSource> _detachedPaginationCts = [];

    private LibrarySession() { }

    /// <summary>
    /// Creates a new library page session for the signed-in user.
    /// </summary>
    public static LibrarySession Create() => new();

    protected override void OnLoadStartingLocked()
    {
        _sessionGeneration++;
        if (_albumsLoadCts is not null)
        {
            _detachedPaginationCts.Add(_albumsLoadCts);
            _albumsLoadCts = null;
        }
        if (_artistsLoadCts is not null)
        {
            _detachedPaginationCts.Add(_artistsLoadCts);
            _artistsLoadCts = null;
        }

        _isLoadingAlbums = false;
        _isLoadingArtists = false;
    }

    protected override void OnLoadFailedLocked(Exception exception) => ClearFullLoadFlagsLocked();

    protected override void OnLoadCompletedLocked() => ClearFullLoadFlagsLocked();

    protected override void OnCancelLoad()
    {
        CancellationTokenSource? albumsCts;
        CancellationTokenSource? artistsCts;
        lock (StateLock)
        {
            albumsCts = _albumsLoadCts;
            artistsCts = _artistsLoadCts;
        }
        CancelSafely(albumsCts);
        CancelSafely(artistsCts);
    }

    /// <summary>
    /// Loads or refreshes the library page. Fetches the first page of subscribed albums,
    /// and also refreshes the first page of followed artists if that category was already loaded.
    /// </summary>
    protected override async Task LoadCoreAsync(CancellationToken cancellationToken)
    {
        int generation;
        bool reloadArtists;
        CancellationTokenSource[] stalePaginationCts;

        lock (StateLock)
        {
            generation = _sessionGeneration;
            reloadArtists = _hasLoadedArtists;
            stalePaginationCts = _detachedPaginationCts.Count > 0 ? _detachedPaginationCts.ToArray() : [];
            _detachedPaginationCts.Clear();
        }

        foreach (var staleCts in stalePaginationCts)
        {
            CancelSafely(staleCts);
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (AccountController.Current.CurrentUser is null)
        {
            lock (StateLock)
            {
                if (_sessionGeneration != generation)
                {
                    return;
                }
                ResetAlbumsLocked(hasMore: false);
                ResetArtistsLocked(hasMore: false);
                _albumsGeneration = generation;
                _artistsGeneration = generation;
            }
            PublishSnapshot();
            return;
        }

        lock (StateLock)
        {
            if (_sessionGeneration != generation)
            {
                return;
            }
            _isLoadingAlbums = true;
            if (reloadArtists)
            {
                _isLoadingArtists = true;
            }
        }
        PublishSnapshot();

        var albumsResponse = await Client.Account
            .GetSubscribedAlbumsAsync(offset: 0, limit: DefaultPageSize)
            .ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        lock (StateLock)
        {
            if (_sessionGeneration != generation)
            {
                return;
            }

            ResetAlbumsLocked(hasMore: true);
            AppendAlbumsLocked(albumsResponse.Albums, albumsResponse.FullAlbumCount, albumsResponse.HasMore);
            _hasLoadedAlbums = true;
            _albumsGeneration = generation;
            _isLoadingAlbums = false;

            if (!reloadArtists && _artistsGeneration != generation && _artistsLoadCts is null)
            {
                ResetArtistsLocked(hasMore: true);
            }
        }
        PublishSnapshot();

        if (!reloadArtists)
        {
            return;
        }

        var artistsResponse = await Client.Account
            .GetSubscribedArtistsAsync(offset: 0, limit: DefaultPageSize)
            .ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        lock (StateLock)
        {
            if (_sessionGeneration != generation)
            {
                return;
            }

            ResetArtistsLocked(hasMore: true);
            AppendArtistsLocked(artistsResponse.Artists, artistsResponse.FullArtistCount, artistsResponse.HasMore);
            _hasLoadedArtists = true;
            _artistsGeneration = generation;
            _isLoadingArtists = false;
        }
        PublishSnapshot();
    }

    /// <summary>
    /// Ensures the first page of subscribed albums has been loaded, returning immediately if already loaded.
    /// </summary>
    public Task<LibraryPageSnapshot> EnsureAlbumsLoadedAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        bool shouldSkip;
        lock (StateLock)
        {
            shouldSkip = _hasLoadedAlbums || _isLoadingAlbums || !_hasMoreAlbums;
        }
        return shouldSkip ? Task.FromResult(Snapshot) : LoadMoreAlbumsAsync(cancellationToken);
    }

    /// <summary>
    /// Ensures the first page of followed artists has been loaded, returning immediately if already loaded.
    /// </summary>
    public Task<LibraryPageSnapshot> EnsureArtistsLoadedAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        bool shouldSkip;
        lock (StateLock)
        {
            shouldSkip = _hasLoadedArtists || _isLoadingArtists || !_hasMoreArtists;
        }
        return shouldSkip ? Task.FromResult(Snapshot) : LoadMoreArtistsAsync(cancellationToken);
    }

    /// <summary>
    /// Fetches the next page of subscribed albums and appends deduplicated entries to the snapshot.
    /// </summary>
    /// <remarks>
    /// Concurrent calls while an album page request is already in flight return the current snapshot immediately.
    /// </remarks>
    public async Task<LibraryPageSnapshot> LoadMoreAlbumsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (AccountController.Current.CurrentUser is null)
        {
            return Snapshot;
        }

        int generation;
        int offset;
        CancellationTokenSource? loadCts = null;

        lock (StateLock)
        {
            if (!_isLoadingAlbums && _hasMoreAlbums)
            {
                generation = _sessionGeneration;
                offset = _albumOffset;
                loadCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                _albumsLoadCts = loadCts;
                _isLoadingAlbums = true;
                ErrorMessage = null;
            }
            else
            {
                generation = 0;
                offset = 0;
            }
        }
        if (loadCts is null)
        {
            return Snapshot;
        }
        PublishSnapshot();

        var token = loadCts.Token;
        ExceptionDispatchInfo? failure = null;
        try
        {
            var response = await Client.Account
                .GetSubscribedAlbumsAsync(offset: offset, limit: DefaultPageSize)
                .ConfigureAwait(false);
            token.ThrowIfCancellationRequested();

            lock (StateLock)
            {
                if (_sessionGeneration == generation && ReferenceEquals(_albumsLoadCts, loadCts))
                {
                    AppendAlbumsLocked(response.Albums, response.FullAlbumCount, response.HasMore);
                    _hasLoadedAlbums = true;
                    _albumsGeneration = generation;
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
        }
        catch (Exception ex)
        {
            lock (StateLock)
            {
                if (_sessionGeneration == generation && ReferenceEquals(_albumsLoadCts, loadCts))
                {
                    ErrorMessage = ex.Message;
                    failure = ExceptionDispatchInfo.Capture(ex);
                }
            }
        }
        finally
        {
            var shouldPublish = false;
            lock (StateLock)
            {
                if (ReferenceEquals(_albumsLoadCts, loadCts))
                {
                    _isLoadingAlbums = false;
                    _albumsLoadCts = null;
                    shouldPublish = true;
                }
            }

            loadCts.Dispose();

            if (shouldPublish)
            {
                PublishSnapshot();
            }
        }

        failure?.Throw();
        return Snapshot;
    }

    /// <summary>
    /// Fetches the next page of followed artists and appends deduplicated entries to the snapshot.
    /// </summary>
    /// <remarks>
    /// Concurrent calls while an artist page request is already in flight return the current snapshot immediately.
    /// </remarks>
      public async Task<LibraryPageSnapshot> LoadMoreArtistsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (AccountController.Current.CurrentUser is null)
        {
            return Snapshot;
        }

        int generation;
        int offset;
        CancellationTokenSource? loadCts = null;

        lock (StateLock)
        {
            if (!_isLoadingArtists && _hasMoreArtists)
            {
                generation = _sessionGeneration;
                offset = _artistOffset;
                loadCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                _artistsLoadCts = loadCts;
                _isLoadingArtists = true;
                ErrorMessage = null;
            }
            else
            {
                generation = 0;
                offset = 0;
            }
        }
        if (loadCts is null)
        {
            return Snapshot;
        }
        PublishSnapshot();

        var token = loadCts.Token;
        ExceptionDispatchInfo? failure = null;
        try
        {
            var response = await Client.Account
                .GetSubscribedArtistsAsync(offset: offset, limit: DefaultPageSize)
                .ConfigureAwait(false);
            token.ThrowIfCancellationRequested();

            lock (StateLock)
            {
                if (_sessionGeneration == generation && ReferenceEquals(_artistsLoadCts, loadCts))
                {
                    AppendArtistsLocked(response.Artists, response.FullArtistCount, response.HasMore);
                    _hasLoadedArtists = true;
                    _artistsGeneration = generation;
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
        }
        catch (Exception ex)
        {
            lock (StateLock)
            {
                if (_sessionGeneration == generation && ReferenceEquals(_artistsLoadCts, loadCts))
                {
                    ErrorMessage = ex.Message;
                    failure = ExceptionDispatchInfo.Capture(ex);
                }
            }
        }
        finally
        {
            var shouldPublish = false;
            lock (StateLock)
            {
                if (ReferenceEquals(_artistsLoadCts, loadCts))
                {
                    _isLoadingArtists = false;
                    _artistsLoadCts = null;
                    shouldPublish = true;
                }
            }

            loadCts.Dispose();

            if (shouldPublish)
            {
                PublishSnapshot();
            }
        }

        failure?.Throw();
        return Snapshot;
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
    /// Removes an album from the current snapshot, for example after unsubscribing on an album detail page.
    /// </summary>
    public bool RemoveAlbum(ulong albumId)
    {
        bool removed;
        lock (StateLock)
        {
            removed = _albumIds.Remove(albumId);
            if (removed)
            {
                _albums.RemoveAll(a => a.AlbumId == albumId);
                if (_albumOffset > 0) _albumOffset--;
                if (_totalAlbumCount > 0) _totalAlbumCount--;
            }
        }

        if (removed)
        {
            PublishSnapshot();
        }
        return removed;
    }

    /// <summary>
    /// Removes an artist from the current snapshot, for example after unfollowing on an artist detail page.
    /// </summary>
    public bool RemoveArtist(ulong artistId)
    {
        bool removed;
        lock (StateLock)
        {
            removed = _artistIds.Remove(artistId);
            if (removed)
            {
                _artists.RemoveAll(a => a.ArtistId == artistId);
                if (_artistOffset > 0) _artistOffset--;
                if (_totalArtistCount > 0) _totalArtistCount--;
            }
        }

        if (removed)
        {
            PublishSnapshot();
        }
        return removed;
    }

    /// <summary>
    /// Returns the canonical web share URL for the specified album.
    /// </summary>
    public static string GetAlbumShareUrl(ulong albumId) => $"https://music.163.com/album?id={albumId}";

    /// <summary>
    /// Returns the canonical web share URL for the specified artist.
    /// </summary>
    public static string GetArtistShareUrl(ulong artistId) => $"https://music.163.com/artist?id={artistId}";

    private void ClearFullLoadFlagsLocked()
    {
        if (_albumsLoadCts is null)
        {
            _isLoadingAlbums = false;
        }
        if (_artistsLoadCts is null)
        {
            _isLoadingArtists = false;
        }
    }

    private void ResetAlbumsLocked(bool hasMore)
    {
        _albums.Clear();
        _albumIds.Clear();
        _albumOffset = 0;
        _totalAlbumCount = 0;
        _hasMoreAlbums = hasMore;
        _hasLoadedAlbums = false;
    }

    private void ResetArtistsLocked(bool hasMore)
    {
        _artists.Clear();
        _artistIds.Clear();
        _artistOffset = 0;
        _totalArtistCount = 0;
        _hasMoreArtists = hasMore;
        _hasLoadedArtists = false;
    }

    private void AppendAlbumsLocked(
        List<AlbumDetail2>? albums,
        int fullAlbumCount,
        bool hasMore
    )
    {
        if (albums is null || albums.Count == 0)
        {
            _totalAlbumCount = Math.Max(_totalAlbumCount, fullAlbumCount);
            _hasMoreAlbums = false;
            return;
        }

        foreach (var rawAlbum in albums)
        {
            if (_albumIds.Add(rawAlbum.AlbumId))
            {
                _albums.Add(AlbumReference.FromAlbumDetail2(rawAlbum));
            }
        }

        _albumOffset += albums.Count;
        _totalAlbumCount = Math.Max(_albums.Count, fullAlbumCount);
        _hasMoreAlbums = hasMore;
    }

    private void AppendArtistsLocked(
        List<ArtistDetail>? artists,
        int fullArtistCount,
        bool hasMore
    )
    {
        if (artists is null || artists.Count == 0)
        {
            _totalArtistCount = Math.Max(_totalArtistCount, fullArtistCount);
            _hasMoreArtists = false;
            return;
        }

        foreach (var rawArtist in artists)
        {
            if (_artistIds.Add(rawArtist.ArtistId))
            {
                _artists.Add(ArtistReference.FromArtistDetail(rawArtist));
            }
        }

        _artistOffset += artists.Count;
        _totalArtistCount = Math.Max(_artists.Count, fullArtistCount);
        _hasMoreArtists = hasMore;
    }

    protected override LibraryPageSnapshot BuildSnapshotLocked()
    {
        var isSignedIn = AccountController.Current.CurrentUser is not null;

        return new LibraryPageSnapshot(
            IsSignedIn: isSignedIn,
            IsLoading: IsLoading || _isLoadingAlbums || _isLoadingArtists,
            IsLoadingAlbums: _isLoadingAlbums,
            IsLoadingArtists: _isLoadingArtists,
            Albums: _albums.ToArray(),
            TotalAlbumCount: _totalAlbumCount,
            HasMoreAlbums: isSignedIn && _hasMoreAlbums,
            Artists: _artists.ToArray(),
            TotalArtistCount: _totalArtistCount,
            HasMoreArtists: isSignedIn && _hasMoreArtists,
            ErrorMessage: ErrorMessage
        );
    }

    private static void CancelSafely(CancellationTokenSource? cts)
    {
        if (cts is null) return;
        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The associated load already finished and disposed its CTS.
        }
    }
}
