using System.Collections.ObjectModel;
using Cirrus.Application.Controllers;
using Cirrus.Application.Primitives;
using Cirrus.Application.Sessions;
using Cirrus.Application.Snapshots;
using Cirrus.Extensions;
using Cirrus.LiveModels;
using Cirrus.Primitives;
using Cirrus.Views;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.WinUI;
using Microsoft.UI.Xaml.Controls;

namespace Cirrus.ViewModels;

/// <summary>
/// Music cloud drive page of the signed-in user, backed by <see cref="CloudDriveSession"/>.
/// </summary>
/// <remarks>
/// The session synchronizes the complete track list with the page, showing the cached list first;
/// without one, it shows the drive page by page as it loads.
/// While the page is shown, a change of signed-in user reloads it.
/// </remarks>
public sealed partial class CloudDriveViewModel : SessionViewModel<CloudDriveSession, CloudDriveSnapshot>
{
    private bool _isTrackingUser;
    private ulong? _userId;

    public override string ViewIdentifier => "CloudDrive";

    public override bool HasContent => Tracks.Count > 0;

    /// <summary>
    /// The cloud drive's track list, for the page's track list commands.
    /// </summary>
    public ITrackListSession TrackList => Session;

    public ObservableCollection<TrackRow> Tracks { get; } = [];

    /// <summary>
    /// Whether pages of the drive are still to load after the tracks shown.
    /// Not while a complete list is shown and being synchronized: the page's progress bar covers that.
    /// </summary>
    [ObservableProperty] public partial bool IsLoadingMore { get; private set; }

    /// <summary>
    /// Track count, total duration and total file size, once a complete track list is shown.
    /// </summary>
    [ObservableProperty] public partial string SummaryText { get; private set; } = string.Empty;

    /// <summary>
    /// Whether the page shows a message instead of content: signed out, or the drive is empty.
    /// </summary>
    [ObservableProperty] public partial bool IsStateVisible { get; private set; }

    [ObservableProperty] public partial string StateGlyph { get; private set; } = string.Empty;

    [ObservableProperty] public partial string? StateTitle { get; private set; }

    [ObservableProperty] public partial string? StateDescription { get; private set; }

    protected override CloudDriveSession CreateSession() => CloudDriveSession.Create();

    protected override void ApplySnapshot(CloudDriveSnapshot snapshot)
    {
        Tracks.SyncWith(
            snapshot.Tracks.Select(static t => new TrackRow(t)).ToArray(),
            TrackRow.DisplayComparer
        );
        IsLoadingMore = snapshot.IsLoadingTracks && !snapshot.HasLoadedTracks && snapshot.Tracks.Length > 0;
        // The duration covers the loaded tracks only, so the summary waits for a complete list.
        SummaryText = snapshot.Tracks.Length > 0 && snapshot.HasLoadedTracks
            ? FormatSummary(snapshot)
            : string.Empty;

        if (!snapshot.IsSignedIn)
        {
            SetState("\uE77B", "Views/CloudDriveView/States/SignedOut");
        }
        else if (snapshot.Tracks.Length == 0 && snapshot.HasLoadedTracks && !snapshot.IsLoadingTracks)
        {
            SetState("\uE753", "Views/CloudDriveView/States/Empty");
        }
        else
        {
            IsStateVisible = false;
        }
    }

    protected override void OnAllocated()
    {
        AccountController.Current.SnapshotChanged += OnAccountSnapshotChanged;
        // The user may have changed while the page was in the navigation stack.
        CheckSignedInUser();
    }

    protected override void OnRecycled() => AccountController.Current.SnapshotChanged -= OnAccountSnapshotChanged;

    private static string FormatSummary(CloudDriveSnapshot snapshot)
    {
        var trackCount = Math.Max(snapshot.Tracks.Length, snapshot.TotalTrackCount);
        var duration = TrackItemExtensions.FormatTotalDuration(snapshot.TotalDurationMilliseconds);
        return snapshot.TotalFileSizeBytes > 0
            ? string.Format(
                "Views/CloudDriveView/SummaryFormat".GetLocalized() ?? "{InvalidResource}",
                trackCount,
                duration,
                FileSizeExtensions.FormatFileSize(snapshot.TotalFileSizeBytes))
            : string.Format(
                "Views/CloudDriveView/TrackCountDurationFormat".GetLocalized() ?? "{InvalidResource}",
                trackCount,
                duration);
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
                MainWindow.Current?.ShowNotification(
                    "Notifications/CloudDriveLoadFailed".GetLocalized() ?? "{InvalidResource}",
                    3000,
                    InfoBarSeverity.Error
                );
            }
        }
    }
}
