﻿using System.Collections.ObjectModel;
using System.Globalization;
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
/// Artist detail page, backed by <see cref="ArtistDetailSession"/>.
/// </summary>
public sealed partial class ArtistDetailViewModel : SessionViewModel<ulong, ArtistDetailSession, ArtistDetailSnapshot>
{
    public override string ViewIdentifier => $"Artist{Parameter}";

    public override bool HasContent => Snapshot?.Artist is not null;

    /// <summary>
    /// The artist's top songs, for the page's track list commands.
    /// </summary>
    public ITrackListSession TrackList => Session;

    [ObservableProperty] public partial ArtistMetadata? Artist { get; private set; }

    /// <summary>
    /// One line under the artist's name: the translated name and aliases that differ from the name, then the song
    /// and album counts, for example "Jay Chou  |  120 songs · 12 albums". Empty when there is nothing to show.
    /// </summary>
    [ObservableProperty] public partial string HeaderSubtitle { get; private set; } = string.Empty;

    [ObservableProperty] public partial string Description { get; private set; } = string.Empty;

    [ObservableProperty] public partial bool IsDescriptionTeachingTipOpen { get; set; }

    [ObservableProperty] public partial bool IsFollowButtonVisible { get; private set; }

    [ObservableProperty] public partial bool IsUnfollowButtonVisible { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FollowCommand), nameof(UnfollowCommand))]
    public partial bool IsUpdatingFollow { get; private set; }

    public ObservableCollection<TrackRow> TopTracks { get; } = [];

    public ObservableCollection<AlbumReference> FullLengthAlbums { get; } = [];

    public ObservableCollection<AlbumReference> SingleAlbums { get; } = [];

    public ObservableCollection<AlbumReference> LiveAlbums { get; } = [];

    public ObservableCollection<ArtistReference> SimilarArtists { get; } = [];

    protected override ArtistDetailSession CreateSession(ulong parameter) => ArtistDetailSession.Create(parameter);

    protected override void ApplySnapshot(ArtistDetailSnapshot snapshot)
    {
        var artist = snapshot.Artist;
        if (!IsSameArtist(Artist, artist))
        {
            Artist = artist;
            HeaderSubtitle = string.Join("  |  ",
                new[] { FormatAliasSubtitle(artist), FormatStats(artist) }.Where(static p => p.Length > 0));
            Description = artist?.BriefDescription.TrimAdvanced() ?? string.Empty;
        }

        IsFollowButtonVisible = artist is not null && snapshot is { IsFollowable: true, IsFollowing: false };
        IsUnfollowButtonVisible = artist is not null && snapshot is { IsFollowable: true, IsFollowing: true };

        TopTracks.SyncWith(snapshot.TopTracks.Select(static t => new TrackRow(t)).ToArray(), TrackRow.DisplayComparer);
        // Album and artist references hold no arrays, so records compare by value here.
        FullLengthAlbums.SyncWith(snapshot.FullLengthAlbums);
        SingleAlbums.SyncWith(snapshot.SingleAlbums);
        LiveAlbums.SyncWith(snapshot.LiveAlbums);
        SimilarArtists.SyncWith(snapshot.SimilarArtists);
    }

    [RelayCommand]
    private void ShowDescriptionTeachingTip() => IsDescriptionTeachingTipOpen = true;

    [RelayCommand(CanExecute = nameof(CanUpdateFollow))]
    private Task FollowAsync() => UpdateFollowAsync(true);

    [RelayCommand(CanExecute = nameof(CanUpdateFollow))]
    private Task UnfollowAsync() => UpdateFollowAsync(false);

    [RelayCommand]
    private async Task OpenInBrowserAsync() => await Launcher.LaunchUriAsync(new(Session.GetArtistShareUrl()));

    private bool CanUpdateFollow() => !IsUpdatingFollow;

    private async Task UpdateFollowAsync(bool follow)
    {
        if (IsUpdatingFollow || MainWindow.Current is not { } window) return;

        IsUpdatingFollow = true;
        bool succeeded;
        try
        {
            succeeded = await Session.SetFollowStatusAsync(follow);
        }
        catch
        {
            succeeded = false;
        }
        finally
        {
            IsUpdatingFollow = false;
        }

        var notificationKey = (follow, succeeded) switch
        {
            (true, true) => "Notifications/ArtistFollowSucceeded",
            (true, false) => "Notifications/ArtistFollowFailed",
            (false, true) => "Notifications/ArtistUnfollowSucceeded",
            (false, false) => "Notifications/ArtistUnfollowFailed"
        };
        window.ShowNotification(
            notificationKey.GetLocalized() ?? "{InvalidResource}",
            3000,
            succeeded ? InfoBarSeverity.Success : InfoBarSeverity.Error
        );
    }

    /// <summary>
    /// Whether two artist snapshots show the same, so the header is not rebound (and its avatar reloaded)
    /// for every snapshot. Records compare arrays by reference, so the aliases are compared separately.
    /// </summary>
    private static bool IsSameArtist(ArtistMetadata? current, ArtistMetadata? next) =>
        (current, next) switch
        {
            (null, null) => true,
            (null, _) or (_, null) => false,
            _ => current with { Alias = next.Alias } == next && current.Alias.SequenceEqual(next.Alias)
        };

    private static string FormatAliasSubtitle(ArtistMetadata? artist)
    {
        if (artist is null) return string.Empty;
        var parts = new List<string>();
        foreach (var candidate in artist.Alias.Prepend(artist.NameTranslation))
        {
            var trimmed = candidate?.Trim();
            if (string.IsNullOrEmpty(trimmed) ||
                string.Equals(trimmed, artist.Name, StringComparison.CurrentCultureIgnoreCase) ||
                parts.Contains(trimmed, StringComparer.CurrentCultureIgnoreCase))
            {
                continue;
            }
            parts.Add(trimmed);
        }
        return string.Join(" · ", parts);
    }

    private static string FormatStats(ArtistMetadata? artist)
    {
        if (artist is null) return string.Empty;
        var parts = new List<string>(2);
        if (artist.TrackCount > 0)
        {
            parts.Add(string.Format(
                CultureInfo.CurrentCulture,
                "Views/ArtistDetailView/TrackCountFormat".GetLocalized() ?? "{InvalidResource}",
                artist.TrackCount));
        }
        if (artist.AlbumCount > 0)
        {
            parts.Add(string.Format(
                CultureInfo.CurrentCulture,
                "Views/ArtistDetailView/AlbumCountFormat".GetLocalized() ?? "{InvalidResource}",
                artist.AlbumCount));
        }
        return string.Join(" · ", parts);
    }
}
