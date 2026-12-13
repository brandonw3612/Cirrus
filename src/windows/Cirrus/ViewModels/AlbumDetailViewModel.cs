using System.Collections.ObjectModel;
using System.Globalization;
using Windows.ApplicationModel;
using Windows.System;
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
/// Album detail page, backed by <see cref="AlbumDetailSession"/>.
/// </summary>
public sealed partial class AlbumDetailViewModel : SessionViewModel<ulong, AlbumDetailSession, AlbumDetailSnapshot>
{
    private string[] _discTitles = [];

    public override string ViewIdentifier => $"Album{Parameter}";

    public override bool HasContent => Snapshot?.Album is not null;

    /// <summary>
    /// The album's track list, for the page's track list commands.
    /// </summary>
    public ITrackListSession TrackList => Session;

    [ObservableProperty] public partial AlbumMetadata? Album { get; private set; }

    [ObservableProperty] public partial bool IsSubscribable { get; private set; }

    [ObservableProperty] public partial bool IsSubscribed { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SubscribeCommand), nameof(UnsubscribeCommand))]
    public partial bool IsUpdatingSubscription { get; private set; }

    [ObservableProperty] public partial bool IsDescriptionTeachingTipOpen { get; set; }

    /// <summary>
    /// The release year, or empty when unknown.
    /// </summary>
    [ObservableProperty] public partial string PublishYearString { get; private set; } = string.Empty;

    [ObservableProperty] public partial string TrackCountDurationString { get; private set; } = string.Empty;

    [ObservableProperty] public partial string PublishDateString { get; private set; } = string.Empty;

    [ObservableProperty] public partial string CopyrightString { get; private set; } = string.Empty;

    /// <summary>
    /// The track list grouped by disc. A single-disc album is one group with its header hidden.
    /// </summary>
    public ObservableCollection<AlbumDiscRows> Discs { get; } = [];

    public ObservableCollection<ArtistReference> FeaturedArtists { get; } = [];

    protected override AlbumDetailSession CreateSession(ulong parameter) => AlbumDetailSession.Create(parameter);

    protected override void ApplySnapshot(AlbumDetailSnapshot snapshot)
    {
        var album = snapshot.Album;
        if (!IsSameAlbum(Album, album))
        {
            Album = album;
        }
        IsSubscribable = snapshot.IsSubscribable;
        IsSubscribed = snapshot.IsSubscribed;

        ApplyDiscs(snapshot);
        FeaturedArtists.SyncWith(snapshot.FeaturedArtists);

        PublishYearString = album is { PublishYear: > 0 }
            ? album.PublishYear.ToString(CultureInfo.CurrentCulture)
            : string.Empty;
        TrackCountDurationString = FormatTrackCountDuration(snapshot);
        PublishDateString = album is { PublishTimestamp: > 0 }
            ? string.Format(
                "Views/AlbumDetailView/PublishDateFormat".GetLocalized() ?? "{InvalidResource}",
                DateTimeOffset.FromUnixTimeMilliseconds(album.PublishTimestamp).ToLocalTime().ToString("d"))
            : string.Empty;
        CopyrightString = album?.Company?.Trim() is { Length: > 0 } company ? $"℗ {company}" : string.Empty;
    }

    [RelayCommand]
    private void ShowDescriptionTeachingTip() => IsDescriptionTeachingTipOpen = true;

    [RelayCommand(CanExecute = nameof(CanUpdateSubscription))]
    private Task SubscribeAsync() => UpdateSubscriptionAsync(true);

    [RelayCommand(CanExecute = nameof(CanUpdateSubscription))]
    private Task UnsubscribeAsync() => UpdateSubscriptionAsync(false);

    [RelayCommand]
    private async Task OpenInBrowserAsync() => await Launcher.LaunchUriAsync(new(Session.GetAlbumShareUrl()));

    private bool CanUpdateSubscription() => !IsUpdatingSubscription;

    private async Task UpdateSubscriptionAsync(bool subscribe)
    {
        if (IsUpdatingSubscription || MainWindow.Current is not { } window) return;
        if (!subscribe && await window.DialogController.ShowMessageBoxAsync(
                Package.Current.DisplayName,
                "MessageBoxes/UnsubscribeAlbum/Content".GetLocalized() ?? "{InvalidResource}",
                "MessageBoxes/UnsubscribeAlbum/PrimaryButton/Content".GetLocalized() ?? "{InvalidResource}",
                "MessageBoxes/UnsubscribeAlbum/CancelButton/Content".GetLocalized() ?? "{InvalidResource}"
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
            (true, true) => "Notifications/AlbumSubscriptionSucceeded",
            (true, false) => "Notifications/AlbumSubscriptionFailed",
            (false, true) => "Notifications/AlbumUnsubscriptionSucceeded",
            (false, false) => "Notifications/AlbumUnsubscriptionFailed"
        };
        window.ShowNotification(
            notificationKey.GetLocalized() ?? "{InvalidResource}",
            3000,
            succeeded ? InfoBarSeverity.Success : InfoBarSeverity.Error
        );
    }

    /// <summary>
    /// Rebuilds the groups when the discs change, and otherwise updates each group's rows in place,
    /// so progressive snapshots do not reset the list.
    /// </summary>
    private void ApplyDiscs(AlbumDetailSnapshot snapshot)
    {
        var albumArtistIds = snapshot.Album?.Artists.Select(static a => a.ArtistId).ToHashSet() ?? [];
        var discTitles = snapshot.Discs.Select(static d => d.DiscTitle).ToArray();

        if (!discTitles.SequenceEqual(_discTitles))
        {
            Discs.Clear();
            for (var i = 0; i < snapshot.Discs.Length; i++)
            {
                var disc = snapshot.Discs[i];
                Discs.Add(new AlbumDiscRows(
                    disc.DiscTitle,
                    FormatDiscTitle(disc.DiscTitle, i + 1),
                    snapshot.IsMultiDisc,
                    ToRows(disc, albumArtistIds)
                ));
            }
            _discTitles = discTitles;
            return;
        }

        for (var i = 0; i < snapshot.Discs.Length; i++)
        {
            Discs[i].SyncWith(ToRows(snapshot.Discs[i], albumArtistIds), AlbumTrackRow.DisplayComparer);
        }
    }

    private static AlbumTrackRow[] ToRows(AlbumDiscGroup disc, HashSet<ulong> albumArtistIds) =>
        disc.Tracks
            .Select(track => new AlbumTrackRow(
                track,
                !albumArtistIds.SetEquals(track.Artists.Select(static a => a.ArtistId))
            ))
            .ToArray();

    /// <summary>
    /// Whether two album snapshots show the same, so the header is not rebound (and its artwork reloaded)
    /// for every snapshot. Records compare arrays by reference, so the artists are compared separately.
    /// </summary>
    private static bool IsSameAlbum(AlbumMetadata? current, AlbumMetadata? next) =>
        (current, next) switch
        {
            (null, null) => true,
            (null, _) or (_, null) => false,
            _ => current with { Artists = next.Artists } == next && current.Artists.SequenceEqual(next.Artists)
        };

    private static string FormatDiscTitle(string discTitle, int discNumber)
    {
        var trimmed = discTitle.Trim();
        if (trimmed.Length > 0 && !int.TryParse(trimmed, CultureInfo.InvariantCulture, out discNumber))
        {
            return trimmed;
        }
        return string.Format(
            "Views/AlbumDetailView/DiscTitleFormat".GetLocalized() ?? "{InvalidResource}",
            discNumber
        );
    }

    private static string FormatTrackCountDuration(AlbumDetailSnapshot snapshot)
    {
        var loadedCount = snapshot.Discs.Sum(static d => d.Tracks.Length);
        if (loadedCount == 0) return string.Empty;

        var trackCount = snapshot.Album?.TrackCount is > 0 and var count ? count : loadedCount;
        var duration = TimeSpan.FromMilliseconds(snapshot.TotalDurationMilliseconds);
        var durationString = duration.TotalHours < 1
            ? $"{duration.Minutes:0}:{duration.Seconds:00}"
            : $"{Math.Floor(duration.TotalHours):0}:{duration.Minutes:00}:{duration.Seconds:00}";
        return string.Format(
            "Views/AlbumDetailView/TrackCountDurationFormat".GetLocalized() ?? "{InvalidResource}",
            trackCount,
            durationString
        );
    }
}
