using System.Collections.ObjectModel;
using System.ComponentModel;
using Cirrus.Application.Controllers;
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
using Microsoft.UI.Xaml.Controls;

namespace Cirrus.ViewModels;

/// <summary>
/// For You page (daily mix, daily playlists and new releases from followed artists), backed by
/// <see cref="ForYouSession"/>.
/// </summary>
/// <remarks>
/// The session shows its cached sections first and requests only the missing ones, in one batch.
/// Refreshing requests every section again, limited by the session's cooldown.
/// While the page is shown, a change of signed-in user reloads it.
/// </remarks>
public sealed partial class ForYouViewModel : SessionViewModel<ForYouSession, ForYouSnapshot>
{
    private bool _isTrackingUser;
    private ulong? _userId;

    public override string ViewIdentifier => "ForYou";

    public override bool HasContent =>
        DailyMixTracks.Count > 0 ||
        DailyPlaylists.Count > 0 ||
        NewReleases.Count > 0;

    /// <summary>
    /// The daily mix's track list, for the page's track list commands.
    /// </summary>
    public ITrackListSession TrackList => Session;

    public ObservableCollection<TrackRow> DailyMixTracks { get; } = [];

    public ObservableCollection<RecommendedPlaylistItem> DailyPlaylists { get; } = [];

    public ObservableCollection<NewReleaseItem> NewReleases { get; } = [];

    [ObservableProperty] public partial bool IsSignedIn { get; private set; }

    [ObservableProperty] public partial bool HasDailyMixTracks { get; private set; }

    [ObservableProperty] public partial bool HasDailyPlaylists { get; private set; }

    [ObservableProperty] public partial bool HasNewReleases { get; private set; }

    /// <summary>
    /// Whether the page shows a message instead of content: signed out, or nothing to recommend.
    /// </summary>
    [ObservableProperty] public partial bool IsStateVisible { get; private set; }

    [ObservableProperty] public partial string StateGlyph { get; private set; } = string.Empty;

    [ObservableProperty] public partial string? StateTitle { get; private set; }

    [ObservableProperty] public partial string? StateDescription { get; private set; }

    protected override ForYouSession CreateSession() => ForYouSession.Create();

    protected override void ApplySnapshot(ForYouSnapshot snapshot)
    {
        DailyMixTracks.SyncWith(
            snapshot.DailyMixTracks.Select(static t => new TrackRow(t)).ToArray(),
            TrackRow.DisplayComparer
        );
        DailyPlaylists.SyncWith(snapshot.DailyPlaylists);
        NewReleases.SyncWith(snapshot.NewReleases);

        IsSignedIn = snapshot.IsSignedIn;
        HasDailyMixTracks = DailyMixTracks.Count > 0;
        HasDailyPlaylists = DailyPlaylists.Count > 0;
        HasNewReleases = NewReleases.Count > 0;
        UpdateState(snapshot);
    }

    protected override void OnAllocated()
    {
        AccountController.Current.SnapshotChanged += OnAccountSnapshotChanged;
        // The user may have changed while the page was in the navigation stack.
        CheckSignedInUser();
    }

    protected override void OnRecycled() => AccountController.Current.SnapshotChanged -= OnAccountSnapshotChanged;

    /// <summary>
    /// Requests every section again. Within the session's cooldown this only loads what is missing.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private async Task RefreshAsync()
    {
        try
        {
            await Session.RefreshAsync();
        }
        catch (Exception)
        {
            if (!Recycled)
            {
                ShowLoadFailedNotification();
            }
        }
    }

    private bool CanRefresh() => IsSignedIn && !IsLoading;

    partial void OnIsSignedInChanged(bool value) => RefreshCommand.NotifyCanExecuteChanged();

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(IsLoading))
        {
            RefreshCommand.NotifyCanExecuteChanged();
        }
    }

    private void UpdateState(ForYouSnapshot snapshot)
    {
        if (!snapshot.IsSignedIn)
        {
            SetState("\uE77B", "Views/ForYouView/States/SignedOut");
        }
        else if (!HasContent && !snapshot.IsLoading && snapshot.ErrorMessage is null)
        {
            SetState("\uE734", "Views/ForYouView/States/Empty");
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
            "Notifications/ForYouLoadFailed".GetLocalized() ?? "{InvalidResource}",
            3000,
            InfoBarSeverity.Error
        );
}
