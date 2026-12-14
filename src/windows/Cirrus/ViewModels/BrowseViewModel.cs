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
using Microsoft.UI.Xaml.Controls;
using Windows.System;

namespace Cirrus.ViewModels;

/// <summary>
/// Browse discovery page, backed by <see cref="BrowseSession"/>.
/// </summary>
/// <remarks>
/// The session loads its six sections at once and publishes each as it arrives. A section that fails to load stays
/// hidden; the page fails only when every section does.
/// </remarks>
public sealed partial class BrowseViewModel : SessionViewModel<BrowseSession, BrowseSnapshot>
{
    public override string ViewIdentifier => "Browse";

    public override bool HasContent =>
        Banners.Length > 0 ||
        FeaturedPlaylists.Count > 0 ||
        NewTracks.Count > 0 ||
        NewAlbums.Count > 0 ||
        Charts.Count > 0 ||
        TopArtists.Count > 0;

    /// <summary>
    /// The new tracks section's track list, for the page's track list commands.
    /// </summary>
    public ITrackListSession TrackList => Session;

    /// <summary>
    /// The banners, replaced as a whole: the flip view rebuilds its items from a new source only.
    /// </summary>
    [ObservableProperty] public partial BrowseBanner[] Banners { get; private set; } = [];

    public ObservableCollection<PlaylistReference> FeaturedPlaylists { get; } = [];

    public ObservableCollection<TrackRow> NewTracks { get; } = [];

    public ObservableCollection<AlbumReference> NewAlbums { get; } = [];

    public ObservableCollection<ChartReference> Charts { get; } = [];

    public ObservableCollection<ArtistReference> TopArtists { get; } = [];

    [ObservableProperty] public partial bool HasBanners { get; private set; }

    [ObservableProperty] public partial bool HasFeaturedPlaylists { get; private set; }

    [ObservableProperty] public partial bool HasNewTracks { get; private set; }

    [ObservableProperty] public partial bool HasNewAlbums { get; private set; }

    [ObservableProperty] public partial bool HasCharts { get; private set; }

    [ObservableProperty] public partial bool HasTopArtists { get; private set; }

    protected override BrowseSession CreateSession() => BrowseSession.Create();

    protected override void ApplySnapshot(BrowseSnapshot snapshot)
    {
        if (!Banners.SequenceEqual(snapshot.Banners))
        {
            Banners = snapshot.Banners;
        }
        FeaturedPlaylists.SyncWith(snapshot.FeaturedPlaylists);
        NewTracks.SyncWith(
            snapshot.NewTracks.Select(static t => new TrackRow(t)).ToArray(),
            TrackRow.DisplayComparer
        );
        NewAlbums.SyncWith(snapshot.NewAlbums);
        Charts.SyncWith(snapshot.Charts);
        TopArtists.SyncWith(snapshot.TopArtists);

        HasBanners = Banners.Length > 0;
        HasFeaturedPlaylists = FeaturedPlaylists.Count > 0;
        HasNewTracks = NewTracks.Count > 0;
        HasNewAlbums = NewAlbums.Count > 0;
        HasCharts = Charts.Count > 0;
        HasTopArtists = TopArtists.Count > 0;
    }

    /// <summary>
    /// Opens what a banner links to: a track plays, an album, artist or playlist opens its page,
    /// and a web link opens in the browser.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanOpenBanner))]
    private async Task OpenBannerAsync(BrowseBanner? banner)
    {
        if (banner is null) return;
        switch (banner.TargetKind)
        {
            case BrowseBannerTargetKind.Album:
                MainWindow.Current?.Navigate(typeof(AlbumDetailView), banner.TargetId);
                break;
            case BrowseBannerTargetKind.Artist:
                MainWindow.Current?.Navigate(typeof(ArtistDetailView), banner.TargetId);
                break;
            case BrowseBannerTargetKind.Playlist:
                MainWindow.Current?.Navigate(typeof(PlaylistDetailView), banner.TargetId);
                break;
            case BrowseBannerTargetKind.Track:
                await PlayBannerTrackAsync(banner.TargetId);
                break;
            case BrowseBannerTargetKind.WebLink:
                if (Uri.TryCreate(banner.TargetUrl, UriKind.Absolute, out var uri) &&
                    (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
                {
                    await Launcher.LaunchUriAsync(uri);
                }
                break;
        }
    }

    private static bool CanOpenBanner(BrowseBanner? banner) =>
        banner is not null && banner.TargetKind != BrowseBannerTargetKind.Unknown;

    private async Task PlayBannerTrackAsync(ulong trackId)
    {
        try
        {
            await Session.PlayBannerTrackAsync(trackId);
        }
        catch (Exception)
        {
            MainWindow.Current?.ShowNotification(
                "Notifications/BannerTrackPlayFailed".GetLocalized() ?? "{InvalidResource}",
                3000,
                InfoBarSeverity.Error
            );
        }
    }
}
