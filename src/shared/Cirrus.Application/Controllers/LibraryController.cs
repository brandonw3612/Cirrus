using Cirrus.Application.Models;
using Cirrus.Application.Snapshots;
using Cirrus.Base.Services.Abstract;
using Cirrus.Models.Business.Playlist;
using Cirrus.Network;
using ManipulateTracksResult = Cirrus.Network.Api.Playlist.ManipulateTracksResult;

namespace Cirrus.Application.Controllers;

/// <summary>
/// Maintains the signed-in user's personal library: the liked playlist, quick-access playlists and
/// the set of liked tracks, following the account in <see cref="AccountController"/>.
/// </summary>
/// <remarks>
/// State is published as immutable <see cref="LibrarySnapshot"/> instances through <see cref="SnapshotChanged"/>,
/// which may be raised on any thread. UI layers are expected to marshal to their own UI thread.
/// </remarks>
public sealed class LibraryController
{
    /// <summary>
    /// Maximum number of playlists exposed through <see cref="LibrarySnapshot.QuickAccessPlaylists"/>.
    /// </summary>
    public const int QuickAccessPlaylistLimit = 60;

    public static LibraryController Current => field ??= new();

    private readonly Lock _stateLock;
    private LibrarySnapshot _snapshot;
    private CancellationTokenSource? _loadCts;
    private ulong? _userId;
    private OnlinePlaylist[] _playlists;
    private bool _isLoading;

    /// <summary>
    /// Incremented whenever the signed-in user changes, so that operations started for a previous user are discarded.
    /// </summary>
    private int _userGeneration;

    private HashSet<ulong> _likedTrackIds;
    private CancellationTokenSource? _likedTracksCts;
    private int _likedTracksRevision;

    /// <summary>
    /// Tracks whose like/unlike request is in flight.
    /// </summary>
    private readonly HashSet<ulong> _likeRequestsInFlight;

    /// <summary>
    /// Like states this client has set since the latest liked-tracks request was sent. They are re-applied on top of
    /// that request's response, which may predate them.
    /// </summary>
    private readonly Dictionary<ulong, bool> _localLikeStates;

    /// <summary>
    /// Track count adjustment for the liked playlist from likes made since the playlists were last loaded.
    /// </summary>
    private int _likedPlaylistTrackCountDelta;

    /// <summary>
    /// Track count adjustments for the user's own playlists from tracks added or removed since the playlists were last loaded.
    /// </summary>
    private readonly Dictionary<ulong, int> _playlistTrackCountDeltas;

    private LibraryController()
    {
        _stateLock = new Lock();
        _playlists = [];
        _likedTrackIds = [];
        _likeRequestsInFlight = [];
        _localLikeStates = [];
        _playlistTrackCountDeltas = [];
        _snapshot = BuildSnapshotLocked();

        var accountController = AccountController.Current;
        accountController.SnapshotChanged += OnAccountSnapshotChanged;
        OnUserChanged(accountController.CurrentUser?.UserId);
    }

    /// <summary>
    /// Gets the latest library snapshot.
    /// </summary>
    public LibrarySnapshot Snapshot
    {
        get
        {
            lock (_stateLock)
            {
                return _snapshot;
            }
        }
    }

    /// <summary>
    /// Raised whenever a new library snapshot is published. May be raised on any thread.
    /// </summary>
    public event EventHandler<LibrarySnapshot>? SnapshotChanged;

    /// <summary>
    /// Refreshes the library from the network, superseding any in-flight load.
    /// </summary>
    public Task<LibrarySnapshot> RefreshAsync(CancellationToken cancellationToken = default)
    {
        ulong? userId;
        lock (_stateLock)
        {
            userId = _userId;
        }
        return userId is { } id
            ? LoadAsync(id, includeCache: false, cancellationToken)
            : Task.FromResult(Snapshot);
    }

    /// <summary>
    /// Raised after a playlist has left the signed-in user's library through <see cref="SetPlaylistSubscriptionAsync"/>
    /// or <see cref="DeletePlaylistAsync"/>. The argument is the playlist id. May be raised on any thread.
    /// </summary>
    /// <remarks>
    /// Raised even when the playlist was not among the loaded playlists, so that pages listing the user's
    /// playlists can drop it.
    /// </remarks>
    public event EventHandler<ulong>? PlaylistRemoved;

    /// <summary>
    /// Subscribes to or unsubscribes from a playlist for the signed-in user and updates the library.
    /// </summary>
    /// <remarks>
    /// After an unsubscription the playlist is removed from the library and <see cref="PlaylistRemoved"/> is raised;
    /// after a subscription the library is reloaded, because the server decides where the playlist lands.
    /// Returns <see langword="false"/> when signed out or when the server rejects the change.
    /// Callers are responsible for checking that the playlist can be subscribed (it is not the user's own).
    /// </remarks>
    public async Task<bool> SetPlaylistSubscriptionAsync(ulong playlistId, bool subscribe, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (CaptureUserGeneration() is not { } generation)
        {
            return false;
        }

        var succeeded = subscribe
            ? await Client.Playlist.SubscribeAsync(playlistId).ConfigureAwait(false)
            : await Client.Playlist.UnsubscribeAsync(playlistId).ConfigureAwait(false);
        if (!succeeded)
        {
            return false;
        }

        if (subscribe)
        {
            if (IsCurrentGeneration(generation))
            {
                _ = RefreshAsync(CancellationToken.None);
            }
        }
        else
        {
            OnPlaylistRemoved(playlistId, generation);
        }
        return true;
    }

    /// <summary>
    /// Deletes one of the signed-in user's own playlists, removes it from the library and raises <see cref="PlaylistRemoved"/>.
    /// </summary>
    /// <remarks>
    /// Returns <see langword="false"/> when signed out or when the server rejects the deletion.
    /// Callers are responsible for checking that the playlist can be deleted (it is the user's own and not the liked playlist).
    /// </remarks>
    public async Task<bool> DeletePlaylistAsync(ulong playlistId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (CaptureUserGeneration() is not { } generation)
        {
            return false;
        }

        if (!await Client.Playlist.RemoveAsync(playlistId).ConfigureAwait(false))
        {
            return false;
        }

        OnPlaylistRemoved(playlistId, generation);
        return true;
    }

    /// <summary>
    /// Raised after tracks have been added to a playlist through <see cref="AddTracksToPlaylistAsync"/>.
    /// The argument is the playlist id. May be raised on any thread.
    /// </summary>
    /// <remarks>
    /// The playlist's cached details are dropped before this is raised, so a page showing the playlist can load it
    /// again to pick up the new tracks.
    /// </remarks>
    public event EventHandler<ulong>? PlaylistTracksAdded;

    /// <summary>
    /// Adds tracks to one of the signed-in user's own playlists and updates its track count in the library.
    /// </summary>
    /// <remarks>
    /// Sends one request (two when the server asks for a retry) and never reloads the library. On success the
    /// playlist's cached details are dropped, so that the next page visit or playback fetches its new track list,
    /// and <see cref="PlaylistTracksAdded"/> is raised.
    /// Callers are responsible for offering only <see cref="LibrarySnapshot.EditablePlaylists"/>: the liked playlist
    /// changes through <see cref="SetTrackLikedAsync"/>, which keeps the liked tracks in step.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="trackIds"/> is empty.</exception>
    public async Task<PlaylistTracksAddResult> AddTracksToPlaylistAsync(
        ulong playlistId,
        IReadOnlyList<ulong> trackIds,
        CancellationToken cancellationToken = default)
    {
        var ids = trackIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            throw new ArgumentException("At least one track is required.", nameof(trackIds));
        }
        cancellationToken.ThrowIfCancellationRequested();
        if (CaptureUserGeneration() is not { } generation)
        {
            return PlaylistTracksAddResult.SignedOut;
        }

        switch (await Client.Playlist.AddTracksAsync(playlistId, ids).ConfigureAwait(false))
        {
            case ManipulateTracksResult.AlreadyInPlaylist:
                return PlaylistTracksAddResult.AlreadyInPlaylist;
            case not ManipulateTracksResult.Succeeded:
                return PlaylistTracksAddResult.Rejected;
        }

        // The server decides where the tracks land in the list, so the cached list is dropped rather than patched.
        if (ICacheService.GetService() is { } cacheService)
        {
            try
            {
                await cacheService.RemovePlaylistsAsync([playlistId], CancellationToken.None).ConfigureAwait(false);
            }
            catch
            {
                // The playlist page still refreshes the entry from the network the next time it loads.
            }
        }

        LibrarySnapshot? snapshot = null;
        lock (_stateLock)
        {
            // After a user switch the library belongs to someone else, so neither it nor its pages are affected.
            if (_userGeneration != generation)
            {
                return PlaylistTracksAddResult.Added;
            }
            if (_playlists.Any(p => p.PlaylistId == playlistId))
            {
                _playlistTrackCountDeltas[playlistId] = _playlistTrackCountDeltas.GetValueOrDefault(playlistId) + ids.Count;
                snapshot = _snapshot = BuildSnapshotLocked();
            }
        }
        if (snapshot is not null)
        {
            SnapshotChanged?.Invoke(this, snapshot);
        }
        PlaylistTracksAdded?.Invoke(this, playlistId);
        return PlaylistTracksAddResult.Added;
    }

    /// <summary>
    /// Raised after tracks have been removed from a playlist through <see cref="RemoveTracksFromPlaylistAsync"/>.
    /// The argument is the playlist id. May be raised on any thread.
    /// </summary>
    /// <remarks>
    /// The playlist's cached details are dropped before this is raised, so that subsequent visits or playback
    /// fetch its updated track list.
    /// </remarks>
    public event EventHandler<ulong>? PlaylistTracksRemoved;

    /// <summary>
    /// Removes tracks from one of the signed-in user's own playlists and updates its track count in the library.
    /// </summary>
    /// <remarks>
    /// Sends one request (two when the server asks for a retry) and never reloads the library. On success the
    /// playlist's cached details are dropped, so that the next page visit or playback fetches its updated track list,
    /// and <see cref="PlaylistTracksRemoved"/> is raised.
    /// Callers are responsible for targeting only <see cref="LibrarySnapshot.EditablePlaylists"/>: the liked playlist
    /// changes through <see cref="SetTrackLikedAsync"/>, which keeps the liked tracks in step.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="trackIds"/> is empty.</exception>
    public async Task<bool> RemoveTracksFromPlaylistAsync(
        ulong playlistId,
        IReadOnlyList<ulong> trackIds,
        CancellationToken cancellationToken = default)
    {
        var ids = trackIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            throw new ArgumentException("At least one track is required.", nameof(trackIds));
        }
        cancellationToken.ThrowIfCancellationRequested();
        if (CaptureUserGeneration() is not { } generation)
        {
            return false;
        }

        if (await Client.Playlist.RemoveTracksAsync(playlistId, ids).ConfigureAwait(false) is not ManipulateTracksResult.Succeeded)
        {
            return false;
        }

        if (ICacheService.GetService() is { } cacheService)
        {
            try
            {
                await cacheService.RemovePlaylistsAsync([playlistId], CancellationToken.None).ConfigureAwait(false);
            }
            catch
            {
                // The playlist page still refreshes the entry from the network the next time it loads.
            }
        }

        LibrarySnapshot? snapshot = null;
        lock (_stateLock)
        {
            // After a user switch the library belongs to someone else, so neither it nor its pages are affected.
            if (_userGeneration != generation)
            {
                return true;
            }
            if (_playlists.Any(p => p.PlaylistId == playlistId))
            {
                _playlistTrackCountDeltas[playlistId] = _playlistTrackCountDeltas.GetValueOrDefault(playlistId) - ids.Count;
                snapshot = _snapshot = BuildSnapshotLocked();
            }
        }
        if (snapshot is not null)
        {
            SnapshotChanged?.Invoke(this, snapshot);
        }
        PlaylistTracksRemoved?.Invoke(this, playlistId);
        return true;
    }

    /// <summary>
    /// Creates a playlist for the signed-in user and adds it to the library.
    /// </summary>
    /// <remarks>
    /// Sends one request and does not reload the library: the new playlist is placed first among the user's
    /// playlists, after the liked playlist, until the next reload brings the server's order.
    /// Returns <see langword="null"/> when signed out, or when the server answers without the playlist's details;
    /// the library is then reloaded so that a playlist created anyway still shows up.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="title"/> is empty or white space.</exception>
    public async Task<PlaylistReference?> CreatePlaylistAsync(
        string title,
        bool isPrivate = false,
        CancellationToken cancellationToken = default)
    {
        var trimmedTitle = title.Trim();
        if (trimmedTitle.Length == 0)
        {
            throw new ArgumentException("A playlist title is required.", nameof(title));
        }
        cancellationToken.ThrowIfCancellationRequested();
        if (CaptureUserGeneration() is not { } generation)
        {
            return null;
        }

        var response = await Client.Playlist.CreateAsync(trimmedTitle, isPrivate).ConfigureAwait(false);
        if (response.Playlist is not { } detail)
        {
            if (IsCurrentGeneration(generation))
            {
                _ = RefreshAsync(CancellationToken.None);
            }
            return null;
        }

        var playlist = detail.ToBusinessModel();
        LibrarySnapshot? snapshot = null;
        lock (_stateLock)
        {
            if (_userGeneration == generation && _playlists.All(p => p.PlaylistId != playlist.PlaylistId))
            {
                var userId = _userId;
                var index = Array.FindIndex(_playlists, p => p.CreatorId == userId && p.Type == PlaylistType.Likelist) + 1;
                _playlists = [.. _playlists[..index], playlist, .. _playlists[index..]];
                snapshot = _snapshot = BuildSnapshotLocked();
            }
        }
        if (snapshot is not null)
        {
            SnapshotChanged?.Invoke(this, snapshot);
        }
        return PlaylistReference.FromBusinessModel(playlist);
    }

    /// <summary>
    /// Returns the current user generation, or <see langword="null"/> when signed out.
    /// </summary>
    private int? CaptureUserGeneration()
    {
        lock (_stateLock)
        {
            return _userId is null ? null : _userGeneration;
        }
    }

    private bool IsCurrentGeneration(int generation)
    {
        lock (_stateLock)
        {
            return _userGeneration == generation;
        }
    }

    private void OnPlaylistRemoved(ulong playlistId, int generation)
    {
        // After a user switch the library belongs to someone else, so neither it nor its pages are affected.
        if (!IsCurrentGeneration(generation))
        {
            return;
        }
        RemovePlaylist(playlistId);
        PlaylistRemoved?.Invoke(this, playlistId);
    }

    /// <summary>
    /// Removes a playlist from the loaded library without raising <see cref="PlaylistRemoved"/>.
    /// </summary>
    internal bool RemovePlaylist(ulong playlistId)
    {
        LibrarySnapshot snapshot;
        lock (_stateLock)
        {
            var remaining = _playlists.Where(p => p.PlaylistId != playlistId).ToArray();
            if (remaining.Length == _playlists.Length)
            {
                return false;
            }
            _playlists = remaining;
            snapshot = _snapshot = BuildSnapshotLocked();
        }
        SnapshotChanged?.Invoke(this, snapshot);
        return true;
    }

    /// <summary>
    /// Replaces the library with a complete, freshly loaded list of the user's playlists,
    /// for example one loaded by <see cref="Sessions.UserDetailSession"/> for the signed-in user.
    /// </summary>
    internal void ApplyPersonalPlaylists(ulong userId, IReadOnlyList<OnlinePlaylist> playlists)
    {
        CancellationTokenSource? activeCts;
        LibrarySnapshot snapshot;
        lock (_stateLock)
        {
            if (_userId != userId)
            {
                return;
            }
            // The supplied list is at least as fresh as any in-flight load, so that load is no longer needed.
            activeCts = _loadCts;
            _loadCts = null;
            _isLoading = false;
            _playlists = playlists.ToArray();
            _likedPlaylistTrackCountDelta = 0;
            _playlistTrackCountDeltas.Clear();
            snapshot = _snapshot = BuildSnapshotLocked();
        }
        CancelSafely(activeCts);
        SnapshotChanged?.Invoke(this, snapshot);
    }

    /// <summary>
    /// Returns whether the signed-in user has liked the specified track, as far as this client knows.
    /// </summary>
    public bool IsTrackLiked(ulong trackId)
    {
        lock (_stateLock)
        {
            return _likedTrackIds.Contains(trackId);
        }
    }

    /// <summary>
    /// Likes or unlikes a track for the signed-in user.
    /// </summary>
    /// <remarks>
    /// The change is applied locally right away and reverted if the server rejects it.
    /// Returns <see langword="false"/> when signed out, when a request for the same track is still in flight,
    /// or when the server rejects the change.
    /// </remarks>
    public async Task<bool> SetTrackLikedAsync(ulong trackId, bool liked, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        int generation;
        LibrarySnapshot snapshot;
        lock (_stateLock)
        {
            if (_userId is null || _likeRequestsInFlight.Contains(trackId))
            {
                return false;
            }
            if (_likedTrackIds.Contains(trackId) == liked)
            {
                return true;
            }
            generation = _userGeneration;
            _likeRequestsInFlight.Add(trackId);
            _localLikeStates[trackId] = liked;
            SetTrackLikedLocked(trackId, liked);
            snapshot = _snapshot = BuildSnapshotLocked();
        }
        SnapshotChanged?.Invoke(this, snapshot);

        var succeeded = false;
        try
        {
            succeeded = liked
                ? await Client.Track.LikeAsync(trackId).ConfigureAwait(false)
                : await Client.Track.UnlikeAsync(trackId).ConfigureAwait(false);
        }
        finally
        {
            LibrarySnapshot? settled = null;
            lock (_stateLock)
            {
                // After a user switch the state was reset and this request no longer applies.
                if (_userGeneration == generation)
                {
                    _likeRequestsInFlight.Remove(trackId);
                    if (succeeded)
                    {
                        _likedPlaylistTrackCountDelta += liked ? 1 : -1;
                    }
                    else
                    {
                        _localLikeStates.Remove(trackId);
                        SetTrackLikedLocked(trackId, !liked);
                    }
                    settled = _snapshot = BuildSnapshotLocked();
                }
            }
            if (settled is not null)
            {
                SnapshotChanged?.Invoke(this, settled);
            }
        }
        return succeeded;
    }

    /// <summary>
    /// Reloads the signed-in user's liked tracks from the server, superseding any in-flight reload.
    /// </summary>
    public Task RefreshLikedTracksAsync(CancellationToken cancellationToken = default)
    {
        ulong? userId;
        lock (_stateLock)
        {
            userId = _userId;
        }
        return userId is { } id
            ? LoadLikedTracksAsync(id, cancellationToken)
            : Task.CompletedTask;
    }

    private async Task LoadLikedTracksAsync(ulong userId, CancellationToken cancellationToken)
    {
        CancellationTokenSource? previousCts;
        var loadCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        lock (_stateLock)
        {
            if (_userId != userId)
            {
                loadCts.Dispose();
                return;
            }
            previousCts = _likedTracksCts;
            _likedTracksCts = loadCts;

            // Changes confirmed before this request is sent are reflected in its response;
            // only those still in flight (or made from now on) need to be re-applied.
            foreach (var trackId in _localLikeStates.Keys.Where(id => !_likeRequestsInFlight.Contains(id)).ToArray())
            {
                _localLikeStates.Remove(trackId);
            }
        }
        CancelSafely(previousCts);

        var token = loadCts.Token;
        try
        {
            var response = await Client.User.GetLikeListAsync(userId).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();

            LibrarySnapshot snapshot;
            lock (_stateLock)
            {
                if (!ReferenceEquals(_likedTracksCts, loadCts))
                {
                    return;
                }
                _likedTrackIds = [.. response.TrackIds];
                foreach (var (trackId, liked) in _localLikeStates)
                {
                    SetTrackLikedLocked(trackId, liked);
                }
                _likedTracksRevision++;
                snapshot = _snapshot = BuildSnapshotLocked();
            }
            SnapshotChanged?.Invoke(this, snapshot);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
        }
        catch
        {
            // Keep the previously known liked tracks on transient network errors.
        }
        finally
        {
            lock (_stateLock)
            {
                if (ReferenceEquals(_likedTracksCts, loadCts))
                {
                    _likedTracksCts = null;
                }
            }
            loadCts.Dispose();
        }
    }

    private void SetTrackLikedLocked(ulong trackId, bool liked)
    {
        var changed = liked ? _likedTrackIds.Add(trackId) : _likedTrackIds.Remove(trackId);
        if (changed)
        {
            _likedTracksRevision++;
        }
    }

    private void OnAccountSnapshotChanged(object? sender, AccountSnapshot account) =>
        OnUserChanged(account.User?.UserId);

    private void OnUserChanged(ulong? userId)
    {
        CancellationTokenSource? previousCts;
        CancellationTokenSource? previousLikedTracksCts;
        LibrarySnapshot snapshot;
        lock (_stateLock)
        {
            if (_userId == userId)
            {
                return;
            }
            _userId = userId;
            _userGeneration++;
            _playlists = [];
            _isLoading = false;
            previousCts = _loadCts;
            _loadCts = null;

            _likedTrackIds = [];
            _likeRequestsInFlight.Clear();
            _localLikeStates.Clear();
            _likedPlaylistTrackCountDelta = 0;
            _playlistTrackCountDeltas.Clear();
            _likedTracksRevision++;
            previousLikedTracksCts = _likedTracksCts;
            _likedTracksCts = null;

            snapshot = _snapshot = BuildSnapshotLocked();
        }
        CancelSafely(previousCts);
        CancelSafely(previousLikedTracksCts);
        SnapshotChanged?.Invoke(this, snapshot);

        if (userId is { } id)
        {
            _ = LoadAsync(id, includeCache: true, CancellationToken.None);
            _ = LoadLikedTracksAsync(id, CancellationToken.None);
        }
    }

    private async Task<LibrarySnapshot> LoadAsync(ulong userId, bool includeCache, CancellationToken cancellationToken)
    {
        CancellationTokenSource? previousCts;
        var loadCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        lock (_stateLock)
        {
            if (_userId != userId)
            {
                loadCts.Dispose();
                return _snapshot;
            }
            previousCts = _loadCts;
            _loadCts = loadCts;
            _isLoading = true;
        }
        CancelSafely(previousCts);
        Publish(loadCts);

        var token = loadCts.Token;
        try
        {
            if (includeCache && ICacheService.GetService() is { } cacheService)
            {
                await TryLoadFromCacheAsync(cacheService, userId, loadCts).ConfigureAwait(false);
            }

            var playlists = await FetchQuickAccessPlaylistsAsync(userId, token).ConfigureAwait(false);
            lock (_stateLock)
            {
                if (ReferenceEquals(_loadCts, loadCts))
                {
                    _playlists = playlists;
                    _likedPlaylistTrackCountDelta = 0;
                    _playlistTrackCountDeltas.Clear();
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
        catch
        {
            // Keep whatever was loaded (cache or previous state) on transient network errors.
        }
        finally
        {
            lock (_stateLock)
            {
                if (ReferenceEquals(_loadCts, loadCts))
                {
                    _isLoading = false;
                }
            }
            Publish(loadCts);
            lock (_stateLock)
            {
                if (ReferenceEquals(_loadCts, loadCts))
                {
                    _loadCts = null;
                }
            }
            loadCts.Dispose();
        }

        return Snapshot;
    }

    private async Task TryLoadFromCacheAsync(ICacheService cacheService, ulong userId, CancellationTokenSource loadCts)
    {
        var token = loadCts.Token;
        try
        {
            // The personal cache belongs to whoever signed in last; only trust it for the same user.
            var cachedProfile = await cacheService.GetPersonalProfileAsync(token).ConfigureAwait(false);
            if (cachedProfile?.UserId != userId)
            {
                return;
            }

            List<OnlinePlaylist> cachedPlaylists = [];
            await foreach (var playlist in cacheService.GetPersonalPlaylistsAsync(token).ConfigureAwait(false))
            {
                cachedPlaylists.Add(playlist);
                if (cachedPlaylists.Count > QuickAccessPlaylistLimit)
                {
                    break;
                }
            }

            lock (_stateLock)
            {
                if (!ReferenceEquals(_loadCts, loadCts))
                {
                    return;
                }
                _playlists = cachedPlaylists.ToArray();
                _likedPlaylistTrackCountDelta = 0;
                _playlistTrackCountDeltas.Clear();
            }
            Publish(loadCts);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // A broken cache should not prevent the network refresh.
        }
    }

    /// <summary>
    /// Fetches just enough of the user's playlists to fill the quick-access list and the liked playlist.
    /// </summary>
    /// <remarks>
    /// The result is deliberately not written to the personal playlist cache: it is a prefix of the
    /// library, and the complete list is cached by <see cref="Sessions.UserDetailSession"/>.
    /// </remarks>
    private static async Task<OnlinePlaylist[]> FetchQuickAccessPlaylistsAsync(
        ulong userId,
        CancellationToken cancellationToken
    )
    {
        List<OnlinePlaylist> playlists = [];
        while (playlists.Count <= QuickAccessPlaylistLimit)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var response = await Client.User.GetPlaylistsAsync(userId, playlists.Count).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            if (response.Playlists.Count == 0)
            {
                break;
            }
            playlists.AddRange(response.Playlists.Select(p => p.ToBusinessModel()));
            if (!response.HasMore)
            {
                break;
            }
        }
        return playlists.ToArray();
    }

    /// <summary>
    /// Publishes the current state if <paramref name="loadCts"/> still owns it.
    /// </summary>
    private void Publish(CancellationTokenSource loadCts)
    {
        LibrarySnapshot snapshot;
        lock (_stateLock)
        {
            if (!ReferenceEquals(_loadCts, loadCts))
            {
                return;
            }
            snapshot = _snapshot = BuildSnapshotLocked();
        }
        SnapshotChanged?.Invoke(this, snapshot);
    }

    private LibrarySnapshot BuildSnapshotLocked()
    {
        var userId = _userId;
        OnlinePlaylist? liked = null;
        List<PlaylistReference> quickAccess = [];
        List<PlaylistReference> editable = [];
        foreach (var playlist in _playlists)
        {
            if (liked is null && playlist.CreatorId == userId && playlist.Type == PlaylistType.Likelist)
            {
                liked = playlist;
                continue;
            }
            var reference = PlaylistReference.FromBusinessModel(playlist);
            if (_playlistTrackCountDeltas.TryGetValue(playlist.PlaylistId, out var delta))
            {
                reference = reference with { TrackCount = Math.Max(0, reference.TrackCount + delta) };
            }
            if (quickAccess.Count < QuickAccessPlaylistLimit)
            {
                quickAccess.Add(reference);
            }
            if (playlist.CreatorId == userId && playlist.Type == PlaylistType.Normal)
            {
                editable.Add(reference);
            }
        }
        var likedReference = liked is null ? null : PlaylistReference.FromBusinessModel(liked);
        if (likedReference is not null && _likedPlaylistTrackCountDelta != 0)
        {
            likedReference = likedReference with
            {
                TrackCount = Math.Max(0, likedReference.TrackCount + _likedPlaylistTrackCountDelta)
            };
        }
        return new LibrarySnapshot(
            LikedPlaylist: likedReference,
            QuickAccessPlaylists: quickAccess.ToArray(),
            EditablePlaylists: editable.ToArray(),
            IsLoading: _isLoading,
            LikedTracksRevision: _likedTracksRevision
        );
    }

    private static void CancelSafely(CancellationTokenSource? cts)
    {
        if (cts is null)
        {
            return;
        }
        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The operation already completed and disposed its token source.
        }
    }
}
