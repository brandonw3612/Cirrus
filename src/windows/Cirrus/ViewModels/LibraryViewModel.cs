using System.Collections.ObjectModel;
using Cirrus.Application.Controllers;
using Cirrus.Application.Models;
using Cirrus.Application.Sessions;
using Cirrus.Application.Snapshots;
using Cirrus.Extensions;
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
/// Library page (subscribed albums and followed artists), backed by <see cref="LibrarySession"/>.
/// </summary>
/// <remarks>
/// The session loads the first page of albums with the page; artists load the first time their category is shown.
/// While the page is shown, a change of signed-in user reloads it.
/// </remarks>
[GeneratedBindableCustomProperty([
    nameof(DisplayCardWidth)
], [])]
public sealed partial class LibraryViewModel : SessionViewModel<LibrarySession, LibraryPageSnapshot>
{
    /// <summary>
    /// Index of the albums category in <see cref="SelectedCategory"/>.
    /// </summary>
    public const int AlbumsCategory = 0;

    /// <summary>
    /// Index of the artists category in <see cref="SelectedCategory"/>.
    /// </summary>
    public const int ArtistsCategory = 1;

    private bool _isTrackingUser;
    private ulong? _userId;

    /// <summary>
    /// The category shown: <see cref="AlbumsCategory"/> or <see cref="ArtistsCategory"/>.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayCardWidth))]
    [NotifyPropertyChangedFor(nameof(CurrentItems))]
    public partial int SelectedCategory { get; set; } = AlbumsCategory;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayCardWidth))]
    public partial double ViewWidth { get; set; }

    public double DisplayCardWidth
    {
        get
        {
            var width = Math.Floor(ViewWidth - 16d);
            return Math.Floor(SelectedCategory switch
            {
                AlbumsCategory => width / Math.Ceiling(width / 240d),
                ArtistsCategory => width / Math.Ceiling(width / 160d),
                _ => 0
            });
        }
    }

    public ObservableCollection<AlbumReference> Albums { get; } = [];

    public ObservableCollection<ArtistReference> Artists { get; } = [];

    /// <summary>
    /// The collection of the category shown, <see cref="Albums"/> or <see cref="Artists"/>.
    /// </summary>
    public object CurrentItems => SelectedCategory == ArtistsCategory ? Artists : Albums;

    [ObservableProperty] public partial bool IsSignedIn { get; private set; }

    /// <summary>
    /// Whether the category shown has another page to load.
    /// </summary>
    [ObservableProperty] public partial bool CanLoadMore { get; private set; }

    /// <summary>
    /// Whether the page shows a message instead of content: signed out, or the category shown is empty.
    /// </summary>
    [ObservableProperty] public partial bool IsStateVisible { get; private set; }

    [ObservableProperty] public partial string StateGlyph { get; private set; } = string.Empty;

    [ObservableProperty] public partial string? StateTitle { get; private set; }

    [ObservableProperty] public partial string? StateDescription { get; private set; }

    public override string ViewIdentifier => "Library";

    public override bool HasContent => Albums.Count > 0 || Artists.Count > 0;

    protected override LibrarySession CreateSession() => LibrarySession.Create();

    protected override void ApplySnapshot(LibraryPageSnapshot snapshot)
    {
        Albums.SyncWith(snapshot.Albums);
        Artists.SyncWith(snapshot.Artists);
        IsSignedIn = snapshot.IsSignedIn;
        UpdateCategoryState();
    }

    protected override void OnAllocated()
    {
        AccountController.Current.SnapshotChanged += OnAccountSnapshotChanged;
        // The user may have changed while the page was in the navigation stack.
        CheckSignedInUser();
    }

    protected override void OnRecycled() => AccountController.Current.SnapshotChanged -= OnAccountSnapshotChanged;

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
            if (SelectedCategory == ArtistsCategory)
            {
                await Session.LoadMoreArtistsAsync();
            }
            else
            {
                await Session.LoadMoreAlbumsAsync();
            }
        }
        catch (Exception)
        {
            ShowLoadFailedNotification();
        }
    }

    /// <summary>
    /// Loads the first page of <paramref name="category"/> unless it is already loaded or loading.
    /// </summary>
    private async Task EnsureCategoryLoadedAsync(int category)
    {
        try
        {
            if (category == ArtistsCategory)
            {
                await Session.EnsureArtistsLoadedAsync();
            }
            else
            {
                await Session.EnsureAlbumsLoadedAsync();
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

        var isArtists = SelectedCategory == ArtistsCategory;
        var hasItems = isArtists ? snapshot.Artists.Length > 0 : snapshot.Albums.Length > 0;
        var hasMore = isArtists ? snapshot.HasMoreArtists : snapshot.HasMoreAlbums;
        var isLoadingCategory = isArtists ? snapshot.IsLoadingArtists : snapshot.IsLoadingAlbums;

        // Before a category's first page arrives it reports more to load: the page's progress bar covers that.
        CanLoadMore = hasItems && hasMore;

        if (!snapshot.IsSignedIn)
        {
            SetState("", "Views/LibraryView/States/SignedOut");
        }
        else if (!hasItems && !hasMore && !isLoadingCategory && !snapshot.IsLoading)
        {
            if (isArtists)
            {
                SetState("", "Views/LibraryView/States/NoArtists");
            }
            else
            {
                SetState("", "Views/LibraryView/States/NoAlbums");
            }
        }
        else
        {
            IsStateVisible = false;
        }
    }

    private void SetState(string glyph, string resourcePrefix)
    {
        StateGlyph = glyph;
        StateTitle = $"{resourcePrefix}/Title".GetLocalized() ?? "{InvalidResource}";
        StateDescription = $"{resourcePrefix}/Description".GetLocalized() ?? "{InvalidResource}";
        IsStateVisible = true;
    }

    // Raised on any thread; the update may run after the page was recycled.
    private void OnAccountSnapshotChanged(object? sender, AccountSnapshot snapshot) =>
        DispatcherQueue?.TryEnqueue(() =>
        {
            if (!Recycled) CheckSignedInUser();
        });

    /// <summary>
    /// Reloads the page if the signed-in user changed since the page last saw it.
    /// </summary>
    private void CheckSignedInUser()
    {
        var userId = AccountController.Current.CurrentUser?.UserId;
        if (!_isTrackingUser)
        {
            // First allocation: the page's own load is about to run for this user.
            _isTrackingUser = true;
            _userId = userId;
            return;
        }

        if (userId == _userId) return;
        _userId = userId;
        _ = ReloadForUserAsync();
    }

    private async Task ReloadForUserAsync()
    {
        try
        {
            await LoadDataAsync();
            if (SelectedCategory == ArtistsCategory)
            {
                await Session.EnsureArtistsLoadedAsync();
            }
        }
        catch (Exception)
        {
            if (!Recycled)
            {
                ShowLoadFailedNotification();
            }
        }
    }

    private static void ShowLoadFailedNotification() =>
        MainWindow.Current?.ShowNotification(
            "Notifications/LibraryLoadFailed".GetLocalized() ?? "{InvalidResource}",
            3000,
            InfoBarSeverity.Error
        );
}
