using System.Collections.ObjectModel;
using Cirrus.Application.Models;
using Cirrus.Application.Primitives;
using Cirrus.Application.Sessions;
using Cirrus.Application.Snapshots;
using Cirrus.Extensions;
using Cirrus.LiveModels;
using Cirrus.Primitives;
using Cirrus.Views;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinRT;

namespace Cirrus.ViewModels;

/// <summary>
/// Search results page for a keyword, backed by <see cref="SearchResultSession"/>.
/// </summary>
/// <remarks>
/// The session loads the top results with the page; each category loads its first page the first time it is shown,
/// and the next pages on demand. The page has two track lists, the top tracks and the tracks category,
/// each with its own <see cref="ITrackListSession"/>.
/// </remarks>
[GeneratedBindableCustomProperty([
    nameof(DisplayCardWidth),
    nameof(CircleDisplayCardWidth),
    nameof(SquareDisplayCardWidth),
    nameof(TrackItemWidth),
    nameof(SwitchToCategoryCommand)
], [])]
public sealed partial class SearchResultViewModel : SessionViewModel<string, SearchResultSession, SearchResultSnapshot>
{
    public const int TopResultsCategory = 0;
    public const int ArtistsCategory = 1;
    public const int AlbumsCategory = 2;
    public const int TracksCategory = 3;
    public const int PlaylistsCategory = 4;
    public const int UsersCategory = 5;

    private SearchResultSnapshot? _topResultsSource;

    public SearchResultViewModel()
    {
        TopTrackList = new DelegateTrackList(
            () => Snapshot is { TopTracks: [var first, ..] } && Session.PlayTopTrack(first.TrackId),
            trackId => Session.PlayTopTrack(trackId),
            (trackId, cancellationToken) => Session.PlayTopTrackNextAsync(trackId, cancellationToken),
            (trackId, cancellationToken) => Session.PlayTopTrackLastAsync(trackId, cancellationToken)
        );
        TrackList = new DelegateTrackList(
            () => Snapshot is { Tracks: [var first, ..] } && Session.PlayTrack(first.TrackId),
            trackId => Session.PlayTrack(trackId),
            (trackId, cancellationToken) => Session.PlayTrackNextAsync(trackId, cancellationToken),
            (trackId, cancellationToken) => Session.PlayTrackLastAsync(trackId, cancellationToken)
        );
    }

    public override string ViewIdentifier => $"SearchResult{Parameter}";

    public override bool HasContent => TopSections.Count > 0 || Artists.Count > 0 || Albums.Count > 0 ||
                                       Tracks.Count > 0 || Playlists.Count > 0 || Users.Count > 0;

    /// <summary>
    /// The top results' tracks, for the top tracks section's commands.
    /// </summary>
    public ITrackListSession TopTrackList { get; }

    /// <summary>
    /// The tracks category, for its commands.
    /// </summary>
    public ITrackListSession TrackList { get; }

    /// <summary>
    /// The category shown: one of the <c>…Category</c> constants.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayCardWidth))]
    [NotifyPropertyChangedFor(nameof(CurrentItems))]
    public partial int SelectedCategory { get; set; } = TopResultsCategory;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayCardWidth))]
    [NotifyPropertyChangedFor(nameof(CircleDisplayCardWidth))]
    [NotifyPropertyChangedFor(nameof(SquareDisplayCardWidth))]
    [NotifyPropertyChangedFor(nameof(TrackItemWidth))]
    public partial double ViewWidth { get; set; }

    public double DisplayCardWidth
    {
        get
        {
            var width = Math.Floor(ViewWidth - 32d);
            return SelectedCategory switch
            {
                ArtistsCategory or UsersCategory => FitCardWidth(width, 160d),
                AlbumsCategory or PlaylistsCategory => FitCardWidth(width, 240d),
                _ => 0
            };
        }
    }

    public double CircleDisplayCardWidth
    {
        get
        {
            var width = Math.Floor(ViewWidth - 16d);
            return FitCardWidth(width, 160d);
        }
    }

    public double SquareDisplayCardWidth
    {
        get
        {
            var width = Math.Floor(ViewWidth - 16d);
            return FitCardWidth(width, 240d);
        }
    }

    /// <summary>
    /// Width of each card when as many cards as fit side by side, none wider than <paramref name="maxCardWidth"/>,
    /// share <paramref name="width"/>.
    /// </summary>
    /// <remarks>
    /// Before the page is first measured <see cref="ViewWidth"/> is 0, which would make the division infinite
    /// or NaN; fall back to <paramref name="maxCardWidth"/> so items shown that early still get a finite width.
    /// </remarks>
    private static double FitCardWidth(double width, double maxCardWidth) =>
        width > 0 ? width / Math.Ceiling(width / maxCardWidth) : maxCardWidth;

    public double TrackItemWidth
    {
        get
        {
            var width = Math.Floor(ViewWidth - 44d);
            // Items at least 400 wide, as many per row as fit, but always one per row when even one does not fit,
            // so a narrow page never divides by zero into an infinite or NaN width.
            if (width <= 0) return 400d;
            return width / Math.Max(1d, Math.Floor(width / 400d));
        }
    }

    /// <summary>
    /// The top results' sections, in the server's order.
    /// </summary>
    public ObservableCollection<SearchTopSection> TopSections { get; } = [];

    public ObservableCollection<ArtistReference> Artists { get; } = [];

    public ObservableCollection<AlbumReference> Albums { get; } = [];

    public ObservableCollection<TrackRow> Tracks { get; } = [];

    public ObservableCollection<PlaylistReference> Playlists { get; } = [];

    public ObservableCollection<UserReference> Users { get; } = [];

    /// <summary>
    /// The collection of the category shown.
    /// </summary>
    public object CurrentItems => SelectedCategory switch
    {
        ArtistsCategory => Artists,
        AlbumsCategory => Albums,
        TracksCategory => Tracks,
        PlaylistsCategory => Playlists,
        UsersCategory => Users,
        _ => TopSections
    };

    /// <summary>
    /// Whether the category shown has another page to load.
    /// </summary>
    [ObservableProperty] public partial bool CanLoadMore { get; private set; }

    /// <summary>
    /// Whether the category shown has loaded and found nothing.
    /// </summary>
    [ObservableProperty] public partial bool IsStateVisible { get; private set; }

    public RelayCommand<string> SwitchToCategoryCommand => field ??= new(s => SelectedCategory = s switch
    {
        "Artist" => ArtistsCategory,
        "Album" => AlbumsCategory,
        "Track" => TracksCategory,
        "Playlist" => PlaylistsCategory,
        "User" => UsersCategory,
        _ => TopResultsCategory
    });

    protected override SearchResultSession CreateSession(string parameter) =>
        SearchResultSession.Create(parameter ?? string.Empty);

    protected override void ApplySnapshot(SearchResultSnapshot snapshot)
    {
        // Every category page republishes the top results as new arrays: rebuild the sections only when they change.
        if (_topResultsSource is null || !HaveSameTopResults(_topResultsSource, snapshot))
        {
            TopSections.SyncWith(BuildTopSections(snapshot).ToArray());
        }
        _topResultsSource = snapshot;

        Artists.SyncWith(snapshot.Artists);
        Albums.SyncWith(snapshot.Albums);
        Tracks.SyncWith(
            snapshot.Tracks.Select(static t => new TrackRow(t)).ToArray(),
            TrackRow.DisplayComparer
        );
        Playlists.SyncWith(snapshot.Playlists);
        Users.SyncWith(snapshot.Users);
        UpdateCategoryState();
    }

    partial void OnSelectedCategoryChanged(int value)
    {
        UpdateCategoryState();
        _ = EnsureCategoryLoadedAsync(value);
    }

    [RelayCommand]
    private void OnSizeChanged(SizeChangedEventArgs args) => ViewWidth = args.NewSize.Width;

    /// <summary>
    /// Loads the next page of the category shown.
    /// </summary>
    [RelayCommand]
    private async Task LoadMoreAsync()
    {
        try
        {
            switch (SelectedCategory)
            {
                case ArtistsCategory:
                    await Session.LoadMoreArtistsAsync();
                    break;
                case AlbumsCategory:
                    await Session.LoadMoreAlbumsAsync();
                    break;
                case TracksCategory:
                    await Session.LoadMoreTracksAsync();
                    break;
                case PlaylistsCategory:
                    await Session.LoadMorePlaylistsAsync();
                    break;
                case UsersCategory:
                    await Session.LoadMoreUsersAsync();
                    break;
            }
        }
        catch (Exception)
        {
            ShowLoadFailedNotification();
        }
    }

    /// <summary>
    /// Loads the first page of <paramref name="category"/> unless it is already loaded or loading.
    /// The top results load with the page.
    /// </summary>
    private async Task EnsureCategoryLoadedAsync(int category)
    {
        try
        {
            switch (category)
            {
                case ArtistsCategory:
                    await Session.EnsureArtistsLoadedAsync();
                    break;
                case AlbumsCategory:
                    await Session.EnsureAlbumsLoadedAsync();
                    break;
                case TracksCategory:
                    await Session.EnsureTracksLoadedAsync();
                    break;
                case PlaylistsCategory:
                    await Session.EnsurePlaylistsLoadedAsync();
                    break;
                case UsersCategory:
                    await Session.EnsureUsersLoadedAsync();
                    break;
            }
        }
        catch (Exception)
        {
            ShowLoadFailedNotification();
        }
    }

    private void UpdateCategoryState()
    {
        if (Snapshot is not { } snapshot) return;

        var (hasItems, hasMore, isLoading) = SelectedCategory switch
        {
            ArtistsCategory => (snapshot.Artists.Length > 0, snapshot.HasMoreArtists, snapshot.IsLoadingArtists),
            AlbumsCategory => (snapshot.Albums.Length > 0, snapshot.HasMoreAlbums, snapshot.IsLoadingAlbums),
            TracksCategory => (snapshot.Tracks.Length > 0, snapshot.HasMoreTracks, snapshot.IsLoadingTracks),
            PlaylistsCategory => (snapshot.Playlists.Length > 0, snapshot.HasMorePlaylists, snapshot.IsLoadingPlaylists),
            UsersCategory => (snapshot.Users.Length > 0, snapshot.HasMoreUsers, snapshot.IsLoadingUsers),
            _ => (snapshot.TopSectionOrder.Length > 0, false, snapshot.IsLoadingTopResults)
        };

        // Before a category's first page arrives it reports more to load: the page's progress bar covers that.
        CanLoadMore = hasItems && hasMore;
        // A failed load is reported by a dialog or a notification, not as "no results".
        IsStateVisible = !hasItems && !hasMore && !isLoading && !snapshot.IsLoading && snapshot.ErrorMessage is null;
    }

    private static IEnumerable<SearchTopSection> BuildTopSections(SearchResultSnapshot snapshot)
    {
        foreach (var kind in snapshot.TopSectionOrder)
        {
            SearchTopSection? section = kind switch
            {
                SearchTopSectionKind.Artists when snapshot.TopArtists.Length > 0 =>
                    new SearchTopArtistsSection(snapshot.TopArtists),
                SearchTopSectionKind.Albums when snapshot.TopAlbums.Length > 0 =>
                    new SearchTopAlbumsSection(snapshot.TopAlbums),
                SearchTopSectionKind.Tracks when snapshot.TopTracks.Length > 0 =>
                    new SearchTopTracksSection(snapshot.TopTracks),
                SearchTopSectionKind.Playlists when snapshot.TopPlaylists.Length > 0 =>
                    new SearchTopPlaylistsSection(snapshot.TopPlaylists),
                SearchTopSectionKind.Users when snapshot.TopUsers.Length > 0 =>
                    new SearchTopUsersSection(snapshot.TopUsers),
                SearchTopSectionKind.SimilarQueries when snapshot.SimilarQueries.Length > 0 =>
                    new SearchSimilarQueriesSection(snapshot.SimilarQueries),
                _ => null
            };
            if (section is not null) yield return section;
        }
    }

    private static bool HaveSameTopResults(SearchResultSnapshot current, SearchResultSnapshot next) =>
        current.TopSectionOrder.SequenceEqual(next.TopSectionOrder) &&
        current.TopArtists.Select(static a => a.ArtistId).SequenceEqual(next.TopArtists.Select(static a => a.ArtistId)) &&
        current.TopAlbums.Select(static a => a.AlbumId).SequenceEqual(next.TopAlbums.Select(static a => a.AlbumId)) &&
        current.TopTracks.Select(static t => t.TrackId).SequenceEqual(next.TopTracks.Select(static t => t.TrackId)) &&
        current.TopPlaylists.Select(static p => p.PlaylistId).SequenceEqual(next.TopPlaylists.Select(static p => p.PlaylistId)) &&
        current.TopUsers.Select(static u => u.UserId).SequenceEqual(next.TopUsers.Select(static u => u.UserId)) &&
        current.SimilarQueries.SequenceEqual(next.SimilarQueries);

    private void ShowLoadFailedNotification()
    {
        if (Recycled) return;
        MainWindow.Current?.ShowNotification(
            "Notifications/SearchLoadFailed".GetLocalized() ?? "{InvalidResource}",
            3000,
            InfoBarSeverity.Error
        );
    }
}
