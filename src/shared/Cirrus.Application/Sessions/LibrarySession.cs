using System.Runtime.ExceptionServices;
using Cirrus.Application.Actions;
using Cirrus.Application.Controllers;
using Cirrus.Application.Models;
using Cirrus.Application.Primitives;
using Cirrus.Application.Snapshots;
using Cirrus.Base.Services.Abstract;
using Cirrus.Models.Business.Album;
using Cirrus.Models.Network.Artist;
using Cirrus.Network;

namespace Cirrus.Application.Sessions;

/// <summary>
/// Manages loading, album playback, and share links for the signed-in user's library page:
/// the complete list of subscribed albums, cached locally, and lazily paginated followed artists.
/// </summary>
public sealed class LibrarySession : PageSession<LibraryPageSnapshot>
{
    /// <summary>
    /// Default number of items requested per page for followed artists.
    /// </summary>
    public const int DefaultPageSize = 25;

    /// <summary>
    /// Number of subscribed albums requested per page while synchronizing the complete album list.
    /// </summary>
    public const int AlbumSyncPageSize = 50;

    /// <summary>
    /// How long a complete album list may be trusted when the first page shows no change.
    /// Past this, the whole list is synchronized again even if the first page matches.
    /// </summary>
    private static readonly TimeSpan AlbumFullSyncInterval = TimeSpan.FromDays(1);

    private readonly List<AlbumReference> _albums = [];
    private int _totalAlbumCount;
    private bool _hasLoadedAlbums;
    private bool _isLoadingAlbums;

    // Number of leading albums the running synchronization has confirmed; the rest are from the previous list.
    private int _albumsReadyCount;

    // The service's total count and the time of the last complete synchronization the album list reflects,
    // or null when the list is not known to be complete (none yet, or a synchronization was interrupted).
    private int _albumsFullCount;
    private DateTimeOffset? _albumsSyncedAt;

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
        CancellationTokenSource? artistsCts;
        lock (StateLock)
        {
            artistsCts = _artistsLoadCts;
        }
        CancelSafely(artistsCts);
    }

    /// <summary>
    /// Loads or refreshes the library page. Synchronizes the complete list of subscribed albums, showing the
    /// locally cached list first, and refreshes the first page of followed artists if that category was already loaded.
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
                ResetAlbumsLocked();
                ResetArtistsLocked(hasMore: false);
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
            else if (_artistsGeneration != generation && _artistsLoadCts is null)
            {
                ResetArtistsLocked(hasMore: true);
            }
        }
        PublishSnapshot();

        var albumsTask = SyncAlbumsAsync(generation, cancellationToken);
        var artistsTask = reloadArtists
            ? ReloadArtistsFirstPageAsync(generation, cancellationToken)
            : Task.CompletedTask;
        await Task.WhenAll(albumsTask, artistsTask).ConfigureAwait(false);
    }

    /// <summary>
    /// Synchronizes the complete list of subscribed albums.
    /// </summary>
    /// <remarks>
    /// When nothing is shown yet, the locally cached list is shown first. Pages are then fetched until the
    /// service reports no more, each one moved into place ahead of the albums not yet confirmed, so the list
    /// never shrinks and regrows; albums left unconfirmed at the end were unsubscribed and are dropped.
    /// The complete result replaces the cached list. If the first page matches a list synchronized in full
    /// within <see cref="AlbumFullSyncInterval"/> and the total count is unchanged, synchronization stops there.
    /// </remarks>
    private async Task SyncAlbumsAsync(int generation, CancellationToken cancellationToken)
    {
        var cacheService = ICacheService.GetService();
        if (cacheService is not null)
        {
            await TrySeedAlbumsFromCacheAsync(cacheService, generation, cancellationToken).ConfigureAwait(false);
        }

        lock (StateLock)
        {
            if (_sessionGeneration != generation)
            {
                return;
            }
            _albumsReadyCount = 0;
        }

        List<OnlineAlbumBrief> fetched = [];
        HashSet<ulong> fetchedIds = [];
        var offset = 0;
        var fullAlbumCount = 0;

        while (true)
        {
            var response = await Client.Account
                .GetSubscribedAlbumsAsync(offset: offset, limit: AlbumSyncPageSize)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            var rawAlbums = response.Albums;
            // Albums shift between pages when the list changes during synchronization; keep the first sighting.
            var page = rawAlbums
                .Select(static a => a.ToBusinessModel())
                .Where(a => fetchedIds.Add(a.AlbumId))
                .ToList();
            fullAlbumCount = response.FullAlbumCount;

            var unchanged = false;
            lock (StateLock)
            {
                if (_sessionGeneration != generation)
                {
                    return;
                }

                if (offset == 0)
                {
                    unchanged = IsAlbumListUnchangedLocked(page, response.FullAlbumCount, response.HasMore);
                    if (!unchanged)
                    {
                        // Until this synchronization completes, the list is a mix of old and new albums.
                        _albumsSyncedAt = null;
                    }
                }

                ApplyAlbumPageLocked(page);
                _totalAlbumCount = Math.Max(_albumsReadyCount, fullAlbumCount);

                if (unchanged)
                {
                    _totalAlbumCount = Math.Max(_albums.Count, fullAlbumCount);
                    _hasLoadedAlbums = true;
                    _isLoadingAlbums = false;
                }
            }
            PublishSnapshot();

            if (unchanged)
            {
                return;
            }

            fetched.AddRange(page);
            offset += rawAlbums.Count;
            if (!response.HasMore || rawAlbums.Count == 0)
            {
                break;
            }
        }

        lock (StateLock)
        {
            if (_sessionGeneration != generation)
            {
                return;
            }

            if (_albumsReadyCount < _albums.Count)
            {
                _albums.RemoveRange(_albumsReadyCount, _albums.Count - _albumsReadyCount);
            }
            _albumsFullCount = fullAlbumCount;
            _albumsSyncedAt = DateTimeOffset.UtcNow;
            _totalAlbumCount = Math.Max(_albums.Count, fullAlbumCount);
            _hasLoadedAlbums = true;
            _isLoadingAlbums = false;
        }
        PublishSnapshot();

        if (cacheService is null)
        {
            return;
        }
        try
        {
            await cacheService.SavePersonalAlbumsAsync(fetched, fullAlbumCount, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // Ignore local cache write errors.
        }
    }

    /// <summary>
    /// Shows the cached album list when no albums are shown yet.
    /// </summary>
    private async Task TrySeedAlbumsFromCacheAsync(
        ICacheService cacheService,
        int generation,
        CancellationToken cancellationToken
    )
    {
        lock (StateLock)
        {
            if (_albums.Count > 0 || _albumsSyncedAt is not null)
            {
                return;
            }
        }

        PersonalAlbumList? cached;
        try
        {
            cached = await cacheService.GetPersonalAlbumsAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // A broken cache should not prevent the network synchronization.
            return;
        }
        cancellationToken.ThrowIfCancellationRequested();

        if (cached is null)
        {
            return;
        }

        lock (StateLock)
        {
            if (_sessionGeneration != generation || _albums.Count > 0 || _albumsSyncedAt is not null)
            {
                return;
            }

            _albums.AddRange(cached.Albums.Select(AlbumReference.FromOnlineAlbumBrief));
            _albumsFullCount = cached.FullAlbumCount;
            _albumsSyncedAt = cached.UpdatedAt;
            _totalAlbumCount = Math.Max(_albums.Count, cached.FullAlbumCount);
            _hasLoadedAlbums = true;
        }
        PublishSnapshot();
    }

    /// <summary>
    /// Whether the first page shows that the complete list from the last full synchronization is still current.
    /// </summary>
    /// <remarks>
    /// Subscribed albums are listed newest first, so a new or re-subscribed album changes the first page and an
    /// unsubscribed one lowers the total count.
    /// </remarks>
    private bool IsAlbumListUnchangedLocked(List<OnlineAlbumBrief> firstPage, int fullAlbumCount, bool hasMore)
    {
        if (_albumsSyncedAt is not { } syncedAt ||
            DateTimeOffset.UtcNow - syncedAt > AlbumFullSyncInterval ||
            fullAlbumCount != _albumsFullCount ||
            firstPage.Count > _albums.Count ||
            (!hasMore && firstPage.Count != _albums.Count))
        {
            return false;
        }

        for (var i = 0; i < firstPage.Count; i++)
        {
            if (_albums[i].AlbumId != firstPage[i].AlbumId)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Moves each album of <paramref name="page"/> to the end of the confirmed part of the list,
    /// taking the place of its previous entry if it had one.
    /// </summary>
    private void ApplyAlbumPageLocked(List<OnlineAlbumBrief> page)
    {
        foreach (var album in page)
        {
            var reference = AlbumReference.FromOnlineAlbumBrief(album);
            var existingIndex = _albums.FindIndex(_albumsReadyCount, a => a.AlbumId == album.AlbumId);
            if (existingIndex == _albumsReadyCount)
            {
                _albums[existingIndex] = reference;
            }
            else
            {
                if (existingIndex > _albumsReadyCount)
                {
                    _albums.RemoveAt(existingIndex);
                }
                _albums.Insert(_albumsReadyCount, reference);
            }
            _albumsReadyCount++;
        }
    }

    private async Task ReloadArtistsFirstPageAsync(int generation, CancellationToken cancellationToken)
    {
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
    public Task PlayAlbumAsync(ulong albumId, CancellationToken cancellationToken = default) =>
        PlaybackActions.PlayAlbumAsync(albumId, cancellationToken);

    /// <summary>
    /// Removes an album from the current snapshot, for example after unsubscribing on an album detail page.
    /// </summary>
    public bool RemoveAlbum(ulong albumId)
    {
        bool removed;
        lock (StateLock)
        {
            var index = _albums.FindIndex(a => a.AlbumId == albumId);
            removed = index >= 0;
            if (removed)
            {
                _albums.RemoveAt(index);
                if (index < _albumsReadyCount) _albumsReadyCount--;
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
        _isLoadingAlbums = false;
        if (_artistsLoadCts is null)
        {
            _isLoadingArtists = false;
        }
    }

    private void ResetAlbumsLocked()
    {
        _albums.Clear();
        _albumsReadyCount = 0;
        _totalAlbumCount = 0;
        _albumsFullCount = 0;
        _albumsSyncedAt = null;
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
            HasLoadedAlbums: isSignedIn && _hasLoadedAlbums,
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
