using System.Collections.ObjectModel;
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
/// A user's playback chart page (past week and all time), backed by <see cref="UserPlaybackChartSession"/>.
/// </summary>
/// <remarks>
/// The session loads the past week with the page; all time loads the first time its period is shown.
/// The page's track list follows the period shown: the view model is the page's <see cref="ITrackListSession"/>
/// and forwards to the session with that period, so the session's API stays as the macOS app uses it.
/// </remarks>
public sealed partial class ChartViewModel
    : SessionViewModel<(string Nickname, ulong UserId), UserPlaybackChartSession, UserPlaybackChartSnapshot>,
        ITrackListSession
{
    /// <summary>
    /// Index of the past week in <see cref="SelectedCategory"/>.
    /// </summary>
    public const int WeeklyCategory = 0;

    /// <summary>
    /// Index of all time in <see cref="SelectedCategory"/>.
    /// </summary>
    public const int AllTimeCategory = 1;

    public override string ViewIdentifier => $"Chart{Parameter.UserId}";

    public override bool HasContent => WeeklyTracks.Count > 0 || AllTimeTracks.Count > 0;

    /// <summary>
    /// The track list of the period shown, for the page's track list commands.
    /// </summary>
    public ITrackListSession TrackList => this;

    /// <summary>
    /// The period shown: <see cref="WeeklyCategory"/> or <see cref="AllTimeCategory"/>.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentItems))]
    public partial int SelectedCategory { get; set; } = WeeklyCategory;

    [ObservableProperty] public partial string DisplayTitle { get; private set; } = string.Empty;

    public ObservableCollection<ChartTrackRow> WeeklyTracks { get; } = [];

    public ObservableCollection<ChartTrackRow> AllTimeTracks { get; } = [];

    /// <summary>
    /// The rows of the period shown, <see cref="WeeklyTracks"/> or <see cref="AllTimeTracks"/>.
    /// </summary>
    public ObservableCollection<ChartTrackRow> CurrentItems => IsRecentWeek ? WeeklyTracks : AllTimeTracks;

    /// <summary>
    /// Whether the page shows a message instead of content: the period shown has no plays.
    /// </summary>
    [ObservableProperty] public partial bool IsStateVisible { get; private set; }

    [ObservableProperty] public partial string? StateTitle { get; private set; }

    [ObservableProperty] public partial string? StateDescription { get; private set; }

    private bool IsRecentWeek => SelectedCategory != AllTimeCategory;

    protected override UserPlaybackChartSession CreateSession((string Nickname, ulong UserId) parameter) =>
        UserPlaybackChartSession.Create(parameter.UserId, parameter.Nickname);

    protected override void ApplySnapshot(UserPlaybackChartSnapshot snapshot)
    {
        DisplayTitle = string.IsNullOrWhiteSpace(snapshot.Nickname)
            ? "Views/ChartView/FallbackHeader".GetLocalized() ?? "{InvalidResource}"
            : string.Format(
                "Views/ChartView/HeaderFormat".GetLocalized() ?? "{InvalidResource}",
                snapshot.Nickname);
        WeeklyTracks.SyncWith(
            snapshot.WeeklyTracks.Select(static t => new ChartTrackRow(t)).ToArray(),
            ChartTrackRow.DisplayComparer
        );
        AllTimeTracks.SyncWith(
            snapshot.AllTimeTracks.Select(static t => new ChartTrackRow(t)).ToArray(),
            ChartTrackRow.DisplayComparer
        );
        UpdateState();
    }

    partial void OnSelectedCategoryChanged(int value)
    {
        UpdateState();
        _ = EnsureCategoryLoadedAsync(value);
    }

    /// <summary>
    /// Loads <paramref name="category"/> unless it is already loaded or loading.
    /// </summary>
    private async Task EnsureCategoryLoadedAsync(int category)
    {
        try
        {
            if (category == AllTimeCategory)
            {
                await Session.EnsureAllTimeLoadedAsync();
            }
            else
            {
                await Session.EnsureWeeklyLoadedAsync();
            }
        }
        catch (Exception)
        {
            if (Recycled) return;
            MainWindow.Current?.ShowNotification(
                "Notifications/ChartLoadFailed".GetLocalized() ?? "{InvalidResource}",
                3000,
                InfoBarSeverity.Error
            );
        }
    }

    private void UpdateState()
    {
        if (Snapshot is not { } snapshot) return;

        var isRecentWeek = IsRecentWeek;
        var hasTracks = isRecentWeek ? snapshot.WeeklyTracks.Length > 0 : snapshot.AllTimeTracks.Length > 0;
        var isLoadingPeriod = isRecentWeek ? snapshot.IsLoadingWeekly : snapshot.IsLoadingAllTime;

        // A failed load is reported by a dialog or a notification, not as an empty chart.
        if (!hasTracks && !isLoadingPeriod && !snapshot.IsLoading && snapshot.ErrorMessage is null)
        {
            StateTitle = "Views/ChartView/States/Empty/Title".GetLocalized() ?? "{InvalidResource}";
            StateDescription = (isRecentWeek
                ? "Views/ChartView/States/Empty/WeeklyDescription"
                : "Views/ChartView/States/Empty/AllTimeDescription").GetLocalized() ?? "{InvalidResource}";
            IsStateVisible = true;
        }
        else
        {
            IsStateVisible = false;
        }
    }

    bool ITrackListSession.PlayAll() => Session.PlayAll(IsRecentWeek);

    bool ITrackListSession.PlayFromTrack(ulong trackId) => Session.PlayFromTrack(trackId, IsRecentWeek);

    Task<bool> ITrackListSession.PlayNextAsync(ulong trackId, CancellationToken cancellationToken) =>
        Session.PlayNextAsync(trackId, IsRecentWeek, cancellationToken);

    Task<bool> ITrackListSession.PlayLastAsync(ulong trackId, CancellationToken cancellationToken) =>
        Session.PlayLastAsync(trackId, IsRecentWeek, cancellationToken);
}
