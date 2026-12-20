using System.Runtime.ExceptionServices;
using Cirrus.Application.Actions;
using Cirrus.Application.Controllers;
using Cirrus.Application.Models;
using Cirrus.Application.Primitives;
using Cirrus.Application.Snapshots;
using Cirrus.Models.Business.Playback;
using Cirrus.Models.Business.Track;
using Cirrus.Models.Network.Response.Search;
using Cirrus.Models.Network.Response.Search.GeneralSearchModules;
using Cirrus.Models.Shared.Search;
using Cirrus.Network;

namespace Cirrus.Application.Sessions;

/// <summary>
/// Manages server-ordered Top Results and lazy per-category pagination (artists, albums, tracks,
/// playlists, and user profiles) for a search query.
/// </summary>
public sealed class SearchResultSession : PageSession<SearchResultSnapshot>
{
    public const int DefaultPageSize = 30;

    // Top results state
    private readonly List<SearchTopSectionKind> _topSectionOrder = [];
    private readonly List<ArtistReference> _topArtists = [];
    private readonly List<AlbumReference> _topAlbums = [];
    private readonly List<OnlineTrack> _topTracks = [];
    private readonly List<PlaylistReference> _topPlaylists = [];
    private readonly List<UserReference> _topUsers = [];
    private readonly List<string> _similarQueries = [];
    private bool _isLoadingTopResults;

    // Artists category
    private readonly List<ArtistReference> _artists = [];
    private readonly HashSet<ulong> _artistIds = [];
    private int _artistOffset;
    private int _totalArtistCount;
    private bool _hasMoreArtists = true;
    private bool _hasLoadedArtists;
    private bool _isLoadingArtists;
    private CancellationTokenSource? _artistsLoadCts;

    // Albums category
    private readonly List<AlbumReference> _albums = [];
    private readonly HashSet<ulong> _albumIds = [];
    private int _albumOffset;
    private int _totalAlbumCount;
    private bool _hasMoreAlbums = true;
    private bool _hasLoadedAlbums;
    private bool _isLoadingAlbums;
    private CancellationTokenSource? _albumsLoadCts;

    // Tracks category
    private readonly List<OnlineTrack> _tracks = [];
    private readonly HashSet<ulong> _trackIds = [];
    private int _trackOffset;
    private int _totalTrackCount;
    private bool _hasMoreTracks = true;
    private bool _hasLoadedTracks;
    private bool _isLoadingTracks;
    private CancellationTokenSource? _tracksLoadCts;

    // Playlists category
    private readonly List<PlaylistReference> _playlists = [];
    private readonly HashSet<ulong> _playlistIds = [];
    private int _playlistOffset;
    private int _totalPlaylistCount;
    private bool _hasMorePlaylists = true;
    private bool _hasLoadedPlaylists;
    private bool _isLoadingPlaylists;
    private CancellationTokenSource? _playlistsLoadCts;

    // Users category
    private readonly List<UserReference> _users = [];
    private readonly HashSet<ulong> _userIds = [];
    private int _userOffset;
    private int _totalUserCount;
    private bool _hasMoreUsers = true;
    private bool _hasLoadedUsers;
    private bool _isLoadingUsers;
    private CancellationTokenSource? _usersLoadCts;

    private int _sessionGeneration;
    private readonly List<CancellationTokenSource> _detachedPaginationCts = [];

    private SearchResultSession(string keyword)
    {
        Keyword = keyword.Trim();
    }

    /// <summary>
    /// Creates a new search result session for the specified keyword.
    /// </summary>
    public static SearchResultSession Create(string keyword) => new(keyword);

    /// <summary>
    /// The normalized search keyword.
    /// </summary>
    public string Keyword { get; }

    protected override void OnLoadStartingLocked()
    {
        _sessionGeneration++;
        DetachPaginationCtsLocked(ref _artistsLoadCts);
        DetachPaginationCtsLocked(ref _albumsLoadCts);
        DetachPaginationCtsLocked(ref _tracksLoadCts);
        DetachPaginationCtsLocked(ref _playlistsLoadCts);
        DetachPaginationCtsLocked(ref _usersLoadCts);

        _isLoadingTopResults = false;
        _isLoadingArtists = false;
        _isLoadingAlbums = false;
        _isLoadingTracks = false;
        _isLoadingPlaylists = false;
        _isLoadingUsers = false;
    }

    protected override void OnLoadFailedLocked(Exception exception) => _isLoadingTopResults = false;

    protected override void OnLoadCompletedLocked() => _isLoadingTopResults = false;

    protected override void OnCancelLoad()
    {
        CancellationTokenSource?[] activeCts;
        lock (StateLock)
        {
            activeCts = [_artistsLoadCts, _albumsLoadCts, _tracksLoadCts, _playlistsLoadCts, _usersLoadCts];
        }
        foreach (var cts in activeCts)
        {
            CancelSafely(cts);
        }
    }

    /// <summary>
    /// Loads or refreshes Top Results for <see cref="Keyword"/> and resets lazy category pagination.
    /// </summary>
    protected override async Task LoadCoreAsync(CancellationToken cancellationToken)
    {
        int generation;
        CancellationTokenSource[] staleCts;

        lock (StateLock)
        {
            generation = _sessionGeneration;
            staleCts = _detachedPaginationCts.Count > 0 ? _detachedPaginationCts.ToArray() : [];
            _detachedPaginationCts.Clear();
            _isLoadingTopResults = true;
        }

        foreach (var cts in staleCts)
        {
            CancelSafely(cts);
        }

        if (Keyword.Length == 0)
        {
            lock (StateLock)
            {
                if (_sessionGeneration != generation) return;
                ResetAllLocked(hasMore: false);
                _isLoadingTopResults = false;
            }
            PublishSnapshot();
            return;
        }

        PublishSnapshot();

        cancellationToken.ThrowIfCancellationRequested();
        var response = await Client.Search.SearchAsync(Keyword, SearchTarget.General).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        if (response is not GeneralSearchApiResponse topResults)
        {
            lock (StateLock)
            {
                if (_sessionGeneration != generation) return;
                _isLoadingTopResults = false;
            }
            PublishSnapshot();
            return;
        }

        List<SearchTopSectionKind> order = [];
        List<ArtistReference> topArtists = [];
        List<AlbumReference> topAlbums = [];
        List<OnlineTrack> topTracks = [];
        List<PlaylistReference> topPlaylists = [];
        List<UserReference> topUsers = [];
        List<string> similarQueries = [];

        foreach (var module in topResults.Modules)
        {
            switch (module)
            {
                case ArtistSearchResultModule artistModule when artistModule.Artists.Count > 0:
                    order.Add(SearchTopSectionKind.Artists);
                    topArtists.AddRange(artistModule.Artists.Select(ArtistReference.FromArtistDetail));
                    break;

                case AlbumSearchResultModule albumModule when albumModule.Albums.Count > 0:
                    order.Add(SearchTopSectionKind.Albums);
                    topAlbums.AddRange(albumModule.Albums.Select(static a => AlbumReference.FromOnlineAlbum(a.ToBusinessModel())));
                    break;

                case TrackSearchResultModule trackModule when trackModule.Tracks.Count > 0:
                    order.Add(SearchTopSectionKind.Tracks);
                    topTracks.AddRange(trackModule.Tracks.Select(static t => t.ToBusinessModel()));
                    break;

                case PlaylistSearchResultModule playlistModule when playlistModule.Playlists.Count > 0:
                    order.Add(SearchTopSectionKind.Playlists);
                    topPlaylists.AddRange(playlistModule.Playlists.Select(static p => PlaylistReference.FromBusinessModel(p.ToBusinessModel())));
                    break;

                case UserSearchResultModule userModule when userModule.Users.Count > 0:
                    order.Add(SearchTopSectionKind.Users);
                    topUsers.AddRange(userModule.Users.Select(UserReference.FromUserProfile));
                    break;

                case SimilarQuerySuggestionsModule similarModule when similarModule.Keywords.Count > 0:
                    var keywords = similarModule.Keywords
                        .Where(static k => !string.IsNullOrWhiteSpace(k))
                        .Select(static k => k.Trim())
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();
                    if (keywords.Count > 0)
                    {
                        order.Add(SearchTopSectionKind.SimilarQueries);
                        similarQueries.AddRange(keywords);
                    }
                    break;
            }
        }

        lock (StateLock)
        {
            if (_sessionGeneration != generation)
            {
                return;
            }

            ResetAllLocked(hasMore: true);
            _topSectionOrder.AddRange(order);
            _topArtists.AddRange(topArtists);
            _topAlbums.AddRange(topAlbums);
            _topTracks.AddRange(topTracks);
            _topPlaylists.AddRange(topPlaylists);
            _topUsers.AddRange(topUsers);
            _similarQueries.AddRange(similarQueries);
            _isLoadingTopResults = false;
        }

        PublishSnapshot();
    }

    // MARK: - Category Lazy Loading & Pagination

    public Task<SearchResultSnapshot> EnsureArtistsLoadedAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        bool skip;
        lock (StateLock)
        {
            skip = _hasLoadedArtists || _isLoadingArtists || !_hasMoreArtists;
        }
        return skip ? Task.FromResult(Snapshot) : LoadMoreArtistsAsync(cancellationToken);
    }

    public Task<SearchResultSnapshot> LoadMoreArtistsAsync(CancellationToken cancellationToken = default) =>
        LoadCategoryPageAsync(
            SearchTarget.Artist,
            cancellationToken,
            getOffsetAndGuardLocked: () => (_isLoadingArtists || !_hasMoreArtists) ? null : _artistOffset,
            setStartingLocked: cts => { _artistsLoadCts = cts; _isLoadingArtists = true; },
            isCurrentLocked: cts => ReferenceEquals(_artistsLoadCts, cts),
            applyResponseLocked: response =>
            {
                if (response is not ArtistSearchApiResponse artistResponse) return;
                var items = artistResponse.Artists;
                foreach (var raw in items)
                {
                    if (_artistIds.Add(raw.ArtistId))
                    {
                        _artists.Add(ArtistReference.FromArtistDetail(raw));
                    }
                }
                _artistOffset += items.Count;
                _totalArtistCount = Math.Max(_artists.Count, artistResponse.TotalCount);
                _hasMoreArtists = items.Count > 0 && _artistOffset < artistResponse.TotalCount;
                _hasLoadedArtists = true;
            },
            clearLoadingLocked: () => { _isLoadingArtists = false; _artistsLoadCts = null; }
        );

    public Task<SearchResultSnapshot> EnsureAlbumsLoadedAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        bool skip;
        lock (StateLock)
        {
            skip = _hasLoadedAlbums || _isLoadingAlbums || !_hasMoreAlbums;
        }
        return skip ? Task.FromResult(Snapshot) : LoadMoreAlbumsAsync(cancellationToken);
    }

    public Task<SearchResultSnapshot> LoadMoreAlbumsAsync(CancellationToken cancellationToken = default) =>
        LoadCategoryPageAsync(
            SearchTarget.Album,
            cancellationToken,
            getOffsetAndGuardLocked: () => (_isLoadingAlbums || !_hasMoreAlbums) ? null : _albumOffset,
            setStartingLocked: cts => { _albumsLoadCts = cts; _isLoadingAlbums = true; },
            isCurrentLocked: cts => ReferenceEquals(_albumsLoadCts, cts),
            applyResponseLocked: response =>
            {
                if (response is not AlbumSearchApiResponse albumResponse) return;
                var items = albumResponse.Albums;
                foreach (var raw in items)
                {
                    if (_albumIds.Add(raw.AlbumId))
                    {
                        _albums.Add(AlbumReference.FromOnlineAlbum(raw.ToBusinessModel()));
                    }
                }
                _albumOffset += items.Count;
                _totalAlbumCount = Math.Max(_albums.Count, albumResponse.TotalCount);
                _hasMoreAlbums = items.Count > 0 && _albumOffset < albumResponse.TotalCount;
                _hasLoadedAlbums = true;
            },
            clearLoadingLocked: () => { _isLoadingAlbums = false; _albumsLoadCts = null; }
        );

    public Task<SearchResultSnapshot> EnsureTracksLoadedAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        bool skip;
        lock (StateLock)
        {
            skip = _hasLoadedTracks || _isLoadingTracks || !_hasMoreTracks;
        }
        return skip ? Task.FromResult(Snapshot) : LoadMoreTracksAsync(cancellationToken);
    }

    public Task<SearchResultSnapshot> LoadMoreTracksAsync(CancellationToken cancellationToken = default) =>
        LoadCategoryPageAsync(
            SearchTarget.Track,
            cancellationToken,
            getOffsetAndGuardLocked: () => (_isLoadingTracks || !_hasMoreTracks) ? null : _trackOffset,
            setStartingLocked: cts => { _tracksLoadCts = cts; _isLoadingTracks = true; },
            isCurrentLocked: cts => ReferenceEquals(_tracksLoadCts, cts),
            applyResponseLocked: response =>
            {
                if (response is not TrackSearchApiResponse trackResponse) return;
                var items = trackResponse.Tracks;
                foreach (var raw in items)
                {
                    var local = raw.ToBusinessModel();
                    if (_trackIds.Add(local.TrackId))
                    {
                        _tracks.Add(local);
                    }
                }
                _trackOffset += items.Count;
                _totalTrackCount = Math.Max(_tracks.Count, trackResponse.TotalCount);
                _hasMoreTracks = items.Count > 0 && _trackOffset < trackResponse.TotalCount;
                _hasLoadedTracks = true;
            },
            clearLoadingLocked: () => { _isLoadingTracks = false; _tracksLoadCts = null; }
        );

    public Task<SearchResultSnapshot> EnsurePlaylistsLoadedAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        bool skip;
        lock (StateLock)
        {
            skip = _hasLoadedPlaylists || _isLoadingPlaylists || !_hasMorePlaylists;
        }
        return skip ? Task.FromResult(Snapshot) : LoadMorePlaylistsAsync(cancellationToken);
    }

    public Task<SearchResultSnapshot> LoadMorePlaylistsAsync(CancellationToken cancellationToken = default) =>
        LoadCategoryPageAsync(
            SearchTarget.Playlist,
            cancellationToken,
            getOffsetAndGuardLocked: () => (_isLoadingPlaylists || !_hasMorePlaylists) ? null : _playlistOffset,
            setStartingLocked: cts => { _playlistsLoadCts = cts; _isLoadingPlaylists = true; },
            isCurrentLocked: cts => ReferenceEquals(_playlistsLoadCts, cts),
            applyResponseLocked: response =>
            {
                if (response is not PlaylistSearchApiResponse playlistResponse) return;
                var items = playlistResponse.Playlists;
                foreach (var raw in items)
                {
                    if (_playlistIds.Add(raw.PlaylistId))
                    {
                        _playlists.Add(PlaylistReference.FromBusinessModel(raw.ToBusinessModel()));
                    }
                }
                _playlistOffset += items.Count;
                _totalPlaylistCount = Math.Max(_playlists.Count, playlistResponse.TotalCount);
                _hasMorePlaylists = items.Count > 0 && _playlistOffset < playlistResponse.TotalCount;
                _hasLoadedPlaylists = true;
            },
            clearLoadingLocked: () => { _isLoadingPlaylists = false; _playlistsLoadCts = null; }
        );

    public Task<SearchResultSnapshot> EnsureUsersLoadedAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        bool skip;
        lock (StateLock)
        {
            skip = _hasLoadedUsers || _isLoadingUsers || !_hasMoreUsers;
        }
        return skip ? Task.FromResult(Snapshot) : LoadMoreUsersAsync(cancellationToken);
    }

    public Task<SearchResultSnapshot> LoadMoreUsersAsync(CancellationToken cancellationToken = default) =>
        LoadCategoryPageAsync(
            SearchTarget.User,
            cancellationToken,
            getOffsetAndGuardLocked: () => (_isLoadingUsers || !_hasMoreUsers) ? null : _userOffset,
            setStartingLocked: cts => { _usersLoadCts = cts; _isLoadingUsers = true; },
            isCurrentLocked: cts => ReferenceEquals(_usersLoadCts, cts),
            applyResponseLocked: response =>
            {
                if (response is not UserSearchApiResponse userResponse) return;
                var items = userResponse.Users;
                foreach (var raw in items)
                {
                    if (_userIds.Add(raw.UserId))
                    {
                        _users.Add(UserReference.FromUserProfile(raw));
                    }
                }
                _userOffset += items.Count;
                _totalUserCount = Math.Max(_users.Count, userResponse.TotalCount);
                _hasMoreUsers = items.Count > 0 && _userOffset < userResponse.TotalCount;
                _hasLoadedUsers = true;
            },
            clearLoadingLocked: () => { _isLoadingUsers = false; _usersLoadCts = null; }
        );

    // MARK: - Playback & Share Actions

    public bool PlayTopTrack(ulong trackId) => PlayFromTrackList(_topTracks, trackId);

    public Task<bool> PlayTopTrackNextAsync(ulong trackId, CancellationToken cancellationToken = default) =>
        EnqueueFromTrackListAsync(_topTracks, trackId, playNext: true, cancellationToken);

    public Task<bool> PlayTopTrackLastAsync(ulong trackId, CancellationToken cancellationToken = default) =>
        EnqueueFromTrackListAsync(_topTracks, trackId, playNext: false, cancellationToken);

    public bool PlayTrack(ulong trackId) => PlayFromTrackList(_tracks, trackId);

    public Task<bool> PlayTrackNextAsync(ulong trackId, CancellationToken cancellationToken = default) =>
        EnqueueFromTrackListAsync(_tracks, trackId, playNext: true, cancellationToken);

    public Task<bool> PlayTrackLastAsync(ulong trackId, CancellationToken cancellationToken = default) =>
        EnqueueFromTrackListAsync(_tracks, trackId, playNext: false, cancellationToken);

    public Task PlayAlbumAsync(ulong albumId, CancellationToken cancellationToken = default) =>
        PlaybackActions.PlayAlbumAsync(albumId, cancellationToken);

    public Task PlayPlaylistAsync(ulong playlistId, CancellationToken cancellationToken = default) =>
        PlaybackActions.PlayPlaylistAsync(playlistId, cancellationToken);

    public static string GetArtistShareUrl(ulong artistId) => $"https://music.163.com/artist?id={artistId}";
    public static string GetAlbumShareUrl(ulong albumId) => $"https://music.163.com/album?id={albumId}";
    public static string GetTrackShareUrl(ulong trackId) => $"https://music.163.com/song?id={trackId}";
    public static string GetPlaylistShareUrl(ulong playlistId) => $"https://music.163.com/playlist?id={playlistId}";
    public static string GetUserShareUrl(ulong userId) => $"https://music.163.com/user?id={userId}";

    private async Task<SearchResultSnapshot> LoadCategoryPageAsync(
        SearchTarget target,
        CancellationToken cancellationToken,
        Func<int?> getOffsetAndGuardLocked,
        Action<CancellationTokenSource> setStartingLocked,
        Func<CancellationTokenSource, bool> isCurrentLocked,
        Action<SearchApiResponse> applyResponseLocked,
        Action clearLoadingLocked
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Keyword.Length == 0)
        {
            return Snapshot;
        }

        int generation;
        int offset;
        CancellationTokenSource? loadCts = null;

        lock (StateLock)
        {
            if (getOffsetAndGuardLocked() is { } currentOffset)
            {
                generation = _sessionGeneration;
                offset = currentOffset;
                loadCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                setStartingLocked(loadCts);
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
            var response = await Client.Search
                .SearchAsync(Keyword, target, offset: offset, limit: DefaultPageSize)
                .ConfigureAwait(false);
            token.ThrowIfCancellationRequested();

            lock (StateLock)
            {
                if (_sessionGeneration == generation && isCurrentLocked(loadCts))
                {
                    applyResponseLocked(response);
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
                if (_sessionGeneration == generation && isCurrentLocked(loadCts))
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
                if (isCurrentLocked(loadCts))
                {
                    clearLoadingLocked();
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

    private bool PlayFromTrackList(List<OnlineTrack> source, ulong trackId)
    {
        IAudioTrack<ulong>[] tracks;
        int startIndex;
        lock (StateLock)
        {
            if (source.Count == 0) return false;
            startIndex = source.FindIndex(t => t.TrackId == trackId);
            tracks = source.Cast<IAudioTrack<ulong>>().ToArray();
        }
        return PlaybackController.Current.PlayTracks(tracks, startIndex, PlaybackSource.ForSearchResult(Keyword));
    }

    private async Task<bool> EnqueueFromTrackListAsync(
        List<OnlineTrack> source,
        ulong trackId,
        bool playNext,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        OnlineTrack? track;
        lock (StateLock)
        {
            track = source.FirstOrDefault(t => t.TrackId == trackId);
        }
        if (track is null) return false;

        return playNext
            ? await PlaybackController.Current.EnqueueNextAsync(track, cancellationToken).ConfigureAwait(false)
            : await PlaybackController.Current.EnqueueLastAsync(track, cancellationToken).ConfigureAwait(false);
    }

    private void DetachPaginationCtsLocked(ref CancellationTokenSource? cts)
    {
        if (cts is not null)
        {
            _detachedPaginationCts.Add(cts);
            cts = null;
        }
    }

    private void ResetAllLocked(bool hasMore)
    {
        _topSectionOrder.Clear();
        _topArtists.Clear();
        _topAlbums.Clear();
        _topTracks.Clear();
        _topPlaylists.Clear();
        _topUsers.Clear();
        _similarQueries.Clear();

        _artists.Clear();
        _artistIds.Clear();
        _artistOffset = 0;
        _totalArtistCount = 0;
        _hasMoreArtists = hasMore;
        _hasLoadedArtists = false;

        _albums.Clear();
        _albumIds.Clear();
        _albumOffset = 0;
        _totalAlbumCount = 0;
        _hasMoreAlbums = hasMore;
        _hasLoadedAlbums = false;

        _tracks.Clear();
        _trackIds.Clear();
        _trackOffset = 0;
        _totalTrackCount = 0;
        _hasMoreTracks = hasMore;
        _hasLoadedTracks = false;

        _playlists.Clear();
        _playlistIds.Clear();
        _playlistOffset = 0;
        _totalPlaylistCount = 0;
        _hasMorePlaylists = hasMore;
        _hasLoadedPlaylists = false;

        _users.Clear();
        _userIds.Clear();
        _userOffset = 0;
        _totalUserCount = 0;
        _hasMoreUsers = hasMore;
        _hasLoadedUsers = false;
    }

    protected override SearchResultSnapshot BuildSnapshotLocked()
    {
        var topTrackItems = new TrackItem[_topTracks.Count];
        for (var i = 0; i < _topTracks.Count; i++)
        {
            topTrackItems[i] = TrackItem.FromOnlineTrack(_topTracks[i], i + 1);
        }

        var trackItems = new TrackItem[_tracks.Count];
        for (var i = 0; i < _tracks.Count; i++)
        {
            trackItems[i] = TrackItem.FromOnlineTrack(_tracks[i], i + 1);
        }

        var anyLoading = IsLoading ||
                         _isLoadingTopResults ||
                         _isLoadingArtists ||
                         _isLoadingAlbums ||
                         _isLoadingTracks ||
                         _isLoadingPlaylists ||
                         _isLoadingUsers;

        return new SearchResultSnapshot(
            Keyword: Keyword,
            IsLoading: anyLoading,
            IsLoadingTopResults: _isLoadingTopResults,
            IsLoadingArtists: _isLoadingArtists,
            IsLoadingAlbums: _isLoadingAlbums,
            IsLoadingTracks: _isLoadingTracks,
            IsLoadingPlaylists: _isLoadingPlaylists,
            IsLoadingUsers: _isLoadingUsers,
            TopSectionOrder: _topSectionOrder.ToArray(),
            TopArtists: _topArtists.ToArray(),
            TopAlbums: _topAlbums.ToArray(),
            TopTracks: topTrackItems,
            TopPlaylists: _topPlaylists.ToArray(),
            TopUsers: _topUsers.ToArray(),
            SimilarQueries: _similarQueries.ToArray(),
            Artists: _artists.ToArray(),
            TotalArtistCount: _totalArtistCount,
            HasMoreArtists: _hasMoreArtists,
            Albums: _albums.ToArray(),
            TotalAlbumCount: _totalAlbumCount,
            HasMoreAlbums: _hasMoreAlbums,
            Tracks: trackItems,
            TotalTrackCount: _totalTrackCount,
            HasMoreTracks: _hasMoreTracks,
            Playlists: _playlists.ToArray(),
            TotalPlaylistCount: _totalPlaylistCount,
            HasMorePlaylists: _hasMorePlaylists,
            Users: _users.ToArray(),
            TotalUserCount: _totalUserCount,
            HasMoreUsers: _hasMoreUsers,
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
            // Ignored.
        }
    }
}
