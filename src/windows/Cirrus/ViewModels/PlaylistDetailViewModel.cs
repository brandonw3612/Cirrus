using System.Collections.ObjectModel;
using Windows.ApplicationModel;
using Windows.System;
using Cirrus.Application.Controllers;
using Cirrus.Application.Models;
using Cirrus.Application.Primitives;
using Cirrus.Application.Sessions;
using Cirrus.Application.Snapshots;
using Cirrus.Extensions;
using Cirrus.LiveModels;
using Cirrus.Models.Business.Playlist;
using Cirrus.Primitives;
using Cirrus.Views;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;

namespace Cirrus.ViewModels;

/// <summary>
/// Playlist detail page, backed by <see cref="PlaylistDetailSession"/>.
/// </summary>
public sealed partial class PlaylistDetailViewModel
    : SessionViewModel<ulong, PlaylistDetailSession, PlaylistDetailSnapshot>
{
    public override string ViewIdentifier => $"Playlist{Parameter}";

    public override bool HasContent => Snapshot?.Playlist is not null;

    /// <summary>
    /// The playlist's track list, for the page's track list commands.
    /// </summary>
    public ITrackListSession TrackList => Session;

    [ObservableProperty] public partial PlaylistMetadata? Playlist { get; private set; }

    /// <summary>
    /// The title to show, which is "My Favorites" for the signed-in user's own liked songs.
    /// </summary>
    [ObservableProperty] public partial string DisplayTitle { get; private set; } = string.Empty;

    [ObservableProperty] public partial string? UpdatedTimeText { get; private set; }

    [ObservableProperty] public partial bool IsIntelligentListSupported { get; private set; }

    [ObservableProperty] public partial bool IsSubscribable { get; private set; }

    [ObservableProperty] public partial bool IsSubscribed { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SubscribeCommand), nameof(UnsubscribeCommand))]
    public partial bool IsUpdatingSubscription { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartStationCommand))]
    public partial bool HasTracks { get; private set; }

    [ObservableProperty] public partial bool IsDescriptionTeachingTipOpen { get; set; }

    [ObservableProperty] public partial string TrackCountDurationString { get; private set; } = string.Empty;

    [ObservableProperty] public partial string CreatedDateString { get; private set; } = string.Empty;

    public ObservableCollection<TrackRow> Tracks { get; } = [];

    public ObservableCollection<ArtistReference> FeaturedArtists { get; } = [];

    private DispatcherQueue? _dispatcherQueue;

    protected override PlaylistDetailSession CreateSession(ulong parameter) => PlaylistDetailSession.Create(parameter);

    /// <summary>
    /// Reloads the playlist when tracks are added to it from any page, so they show up here.
    /// </summary>
    protected override void OnAllocated()
    {
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        LibraryController.Current.PlaylistTracksAdded += OnPlaylistTracksAdded;
    }

    protected override void OnRecycled() => LibraryController.Current.PlaylistTracksAdded -= OnPlaylistTracksAdded;

    /// <remarks>
    /// May run on any thread, so the reload is moved to the UI thread, where view model members are used.
    /// </remarks>
    private void OnPlaylistTracksAdded(object? sender, ulong playlistId)
    {
        if (playlistId != Parameter) return;
        _dispatcherQueue?.TryEnqueue(async () =>
        {
            try
            {
                await LoadDataAsync();
            }
            catch
            {
                // The page keeps its content; the failure is kept in ErrorMessage.
            }
        });
    }

    protected override void ApplySnapshot(PlaylistDetailSnapshot snapshot)
    {
        var playlist = snapshot.Playlist;
        if (!IsSamePlaylist(Playlist, playlist))
        {
            Playlist = playlist;
        }

        DisplayTitle = playlist is null
            ? string.Empty
            : snapshot.IsPersonalLikelist
                ? "Views/PlaylistDetailView/MyFavoritesTitle".GetLocalized() ?? playlist.Title
                : playlist.Title;
        UpdatedTimeText = playlist is null or { Type: PlaylistType.Annual or PlaylistType.Mix } or { UpdatedTimestamp: <= 0 }
            ? null
            : string.Format(
                "Views/PlaylistDetailView/NormalPlaylistUpdatedTime/Format".GetLocalized() ?? "{InvalidResource}",
                FormatDate(playlist.UpdatedTimestamp));
        IsIntelligentListSupported = snapshot.IsIntelligentListSupported;
        IsSubscribable = snapshot.IsSubscribable;
        IsSubscribed = snapshot.IsSubscribed;

        Tracks.SyncWith(
            snapshot.Tracks.Select(static t => new TrackRow(t)).ToArray(),
            TrackRow.DisplayComparer
        );
        HasTracks = snapshot.Tracks.Length > 0;
        FeaturedArtists.SyncWith(snapshot.FeaturedArtists);

        TrackCountDurationString = playlist is not null && snapshot.Tracks.Length > 0
            ? string.Format(
                "Views/PlaylistDetailView/TrackCountDurationFormat".GetLocalized() ?? "{InvalidResource}",
                playlist.TrackCount > 0 ? playlist.TrackCount : snapshot.Tracks.Length,
                TrackItemExtensions.FormatTotalDuration(snapshot.TotalDurationMilliseconds))
            : string.Empty;
        CreatedDateString = playlist is { CreatedTimestamp: > 0 }
            ? string.Format(
                "Views/PlaylistDetailView/CreatedDateFormat".GetLocalized() ?? "{InvalidResource}",
                FormatDate(playlist.CreatedTimestamp))
            : string.Empty;
    }

    [RelayCommand]
    private void ShowDescriptionTeachingTip() => IsDescriptionTeachingTipOpen = true;

    [RelayCommand]
    private void NavigateToCreator()
    {
        if (Playlist is not { CreatorId: > 0 } playlist || MainWindow.Current is not { } window) return;
        window.Navigate(typeof(UserDetailView), playlist.CreatorId);
    }

    [RelayCommand(CanExecute = nameof(HasTracks))]
    private async Task StartStationAsync()
    {
        bool started;
        try
        {
            started = await Session.StartIntelligentStationAsync();
        }
        catch
        {
            started = false;
        }
        if (started || MainWindow.Current is not { } window) return;
        window.ShowNotification(
            "Notifications/IntelligentStationFailed".GetLocalized() ?? "{InvalidResource}",
            3000,
            InfoBarSeverity.Error
        );
    }

    [RelayCommand(CanExecute = nameof(CanUpdateSubscription))]
    private Task SubscribeAsync() => UpdateSubscriptionAsync(true);

    [RelayCommand(CanExecute = nameof(CanUpdateSubscription))]
    private Task UnsubscribeAsync() => UpdateSubscriptionAsync(false);

    [RelayCommand]
    private async Task OpenInBrowserAsync() => await Launcher.LaunchUriAsync(new(Session.GetPlaylistShareUrl()));

    private bool CanUpdateSubscription() => !IsUpdatingSubscription;

    /// <remarks>
    /// The session updates the library itself, so the sidebar and library pages follow without a message.
    /// </remarks>
    private async Task UpdateSubscriptionAsync(bool subscribe)
    {
        if (IsUpdatingSubscription || MainWindow.Current is not { } window) return;
        if (!subscribe && await window.DialogController.ShowMessageBoxAsync(
                Package.Current.DisplayName,
                "MessageBoxes/UnsubscribePlaylist/Content".GetLocalized() ?? "{InvalidResource}",
                "MessageBoxes/UnsubscribePlaylist/PrimaryButton/Content".GetLocalized() ?? "{InvalidResource}",
                "MessageBoxes/UnsubscribePlaylist/CancelButton/Content".GetLocalized() ?? "{InvalidResource}"
            ) is not ContentDialogResult.Primary) return;

        IsUpdatingSubscription = true;
        bool succeeded;
        try
        {
            succeeded = await Session.SetSubscriptionAsync(subscribe);
        }
        catch
        {
            succeeded = false;
        }
        finally
        {
            IsUpdatingSubscription = false;
        }

        var notificationKey = (subscribe, succeeded) switch
        {
            (true, true) => "Notifications/PlaylistSubscriptionSucceeded",
            (true, false) => "Notifications/PlaylistSubscriptionFailed",
            (false, true) => "Notifications/PlaylistUnsubscriptionSucceeded",
            (false, false) => "Notifications/PlaylistUnsubscriptionFailed"
        };
        window.ShowNotification(
            notificationKey.GetLocalized() ?? "{InvalidResource}",
            3000,
            succeeded ? InfoBarSeverity.Success : InfoBarSeverity.Error
        );
    }

    /// <summary>
    /// Whether two playlist snapshots show the same, so the header is not rebound (and its cover reloaded)
    /// for every snapshot. Records compare arrays by reference, so the tags are compared separately.
    /// </summary>
    private static bool IsSamePlaylist(PlaylistMetadata? current, PlaylistMetadata? next) =>
        (current, next) switch
        {
            (null, null) => true,
            (null, _) or (_, null) => false,
            _ => current with { Tags = next.Tags } == next && current.Tags.SequenceEqual(next.Tags)
        };

    private static string FormatDate(long unixMilliseconds) =>
        DateTimeOffset.FromUnixTimeMilliseconds(unixMilliseconds).ToLocalTime().ToString("d");
}
