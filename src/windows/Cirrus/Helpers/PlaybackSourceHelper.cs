using Cirrus.Models.Business.Playback;
using Cirrus.Views;
using CommunityToolkit.WinUI;

namespace Cirrus.Helpers;

/// <summary>
/// Presentation and navigation helpers for <see cref="PlaybackSource"/> on Windows.
/// </summary>
public static class PlaybackSourceHelper
{
    public static bool IsDisplayable(PlaybackSource? source) =>
        source is not null && source.Kind is not PlaybackSourceKind.Unknown;

    public static bool CanNavigate(PlaybackSource? source) => source switch
    {
        null => false,
        { Kind: PlaybackSourceKind.Playlist or PlaybackSourceKind.IntelligentStation, TargetId: > 0 } => true,
        { Kind: PlaybackSourceKind.Album, TargetId: > 0 } => true,
        { Kind: PlaybackSourceKind.ArtistTopTracks, TargetId: > 0 } => true,
        { Kind: PlaybackSourceKind.DailyMix or PlaybackSourceKind.BrowseNewTracks or PlaybackSourceKind.CloudDrive } => true,
        { Kind: PlaybackSourceKind.UserTopChart, TargetId: > 0 } => true,
        _ => false
    };

    public static string GetIconGlyph(PlaybackSource? source) => source?.Kind switch
    {
        PlaybackSourceKind.Playlist => "\uE8FD",
        PlaybackSourceKind.IntelligentStation => "\uEB52",
        PlaybackSourceKind.Album => "\uE93C",
        PlaybackSourceKind.ArtistTopTracks => "\uE720",
        PlaybackSourceKind.SearchResult => "\uE721",
        PlaybackSourceKind.DailyMix => "\uE734",
        PlaybackSourceKind.BrowseNewTracks or PlaybackSourceKind.BrowseBanner => "\uE774",
        PlaybackSourceKind.CloudDrive => "\uE753",
        PlaybackSourceKind.UserTopChart => "\uE9D2",
        PlaybackSourceKind.PersonalStation => "\uE704",
        _ => "\uEC4F"
    };

    public static string GetEyebrow(PlaybackSource? source) => source?.Kind switch
    {
        PlaybackSourceKind.Playlist => Localize("PlaybackSource/Eyebrows/Playlist", "Playing from playlist"),
        PlaybackSourceKind.IntelligentStation => Localize("PlaybackSource/Eyebrows/IntelligentStation", "Playing from heartbeat mode"),
        PlaybackSourceKind.Album => Localize("PlaybackSource/Eyebrows/Album", "Playing from album"),
        PlaybackSourceKind.ArtistTopTracks => Localize("PlaybackSource/Eyebrows/Artist", "Playing from artist"),
        PlaybackSourceKind.SearchResult => Localize("PlaybackSource/Eyebrows/Search", "Playing from search"),
        PlaybackSourceKind.DailyMix
            or PlaybackSourceKind.BrowseNewTracks
            or PlaybackSourceKind.BrowseBanner
            or PlaybackSourceKind.CloudDrive
            or PlaybackSourceKind.UserTopChart
            or PlaybackSourceKind.PersonalStation => Localize("PlaybackSource/Eyebrows/Default", "Playing from"),
        _ => string.Empty
    };

    public static string GetDisplayTitle(PlaybackSource? source)
    {
        if (source is null) return string.Empty;
        var title = string.IsNullOrWhiteSpace(source.Title) ? null : source.Title.Trim();

        return source.Kind switch
        {
            PlaybackSourceKind.Playlist => title ?? Localize("PlaybackSource/Titles/Playlist", "Playlist"),
            PlaybackSourceKind.IntelligentStation => title ?? Localize("PlaybackSource/Titles/IntelligentStation", "Heartbeat Mode"),
            PlaybackSourceKind.Album => title ?? Localize("PlaybackSource/Titles/Album", "Album"),
            PlaybackSourceKind.ArtistTopTracks => title ?? Localize("PlaybackSource/Titles/Artist", "Artist"),
            PlaybackSourceKind.SearchResult => title ?? Localize("PlaybackSource/Titles/Search", "Search"),
            PlaybackSourceKind.DailyMix => Localize("Views/ForYouView/DailyMix/Header/Text", "Daily Mix"),
            PlaybackSourceKind.BrowseNewTracks => Localize("Views/BrowseView/NewTracks/Header/Text", "Fresh Music"),
            PlaybackSourceKind.BrowseBanner => Localize("PlaybackSource/Titles/BrowseBanner", "Featured"),
            PlaybackSourceKind.CloudDrive => Localize("PlaybackSource/Titles/CloudDrive", "Cloud Drive"),
            PlaybackSourceKind.UserTopChart => title is not null
                ? string.Format(Localize("Views/ChartView/HeaderFormat", "{0}'s Top Chart"), title)
                : Localize("Views/ChartView/FallbackHeader", "Top Chart"),
            PlaybackSourceKind.PersonalStation => Localize("PlaybackSource/Titles/PersonalStation", "Personal Radio"),
            _ => string.Empty
        };
    }

    public static string GetMenuItemIconGlyph() => "\uE704";

    public static Uri? GetArtworkUri(PlaybackSource? source) =>
        Uri.TryCreate(source?.ArtworkUrl, UriKind.Absolute, out var uri) ? uri : null;

    public static bool IsCircularArtwork(PlaybackSource? source) =>
        source?.Kind is PlaybackSourceKind.ArtistTopTracks;

    public static string GetMenuItemText(PlaybackSource source)
    {
        var displayTitle = GetDisplayTitle(source);
        var format = Localize("MenuFlyoutItems/GoToSourceFormat/Text", "Go to source ({0})");
        return string.Format(format, displayTitle);
    }

    public static void Navigate(PlaybackSource? source)
    {
        if (!CanNavigate(source) || source is null || MainWindow.Current is not { } window) return;

        switch (source.Kind)
        {
            case PlaybackSourceKind.Playlist:
            case PlaybackSourceKind.IntelligentStation:
                if (source.TargetId is ulong playlistId and > 0)
                    window.Navigate(typeof(PlaylistDetailView), playlistId);
                break;
            case PlaybackSourceKind.Album:
                if (source.TargetId is ulong albumId and > 0)
                    window.Navigate(typeof(AlbumDetailView), albumId);
                break;
            case PlaybackSourceKind.ArtistTopTracks:
                if (source.TargetId is ulong artistId and > 0)
                    window.Navigate(typeof(ArtistDetailView), artistId);
                break;
            case PlaybackSourceKind.DailyMix:
                window.Navigate(typeof(ForYouView));
                break;
            case PlaybackSourceKind.BrowseNewTracks:
                window.Navigate(typeof(BrowseView));
                break;
            case PlaybackSourceKind.CloudDrive:
                window.Navigate(typeof(CloudDriveView));
                break;
            case PlaybackSourceKind.UserTopChart:
                if (source.TargetId is ulong userId and > 0)
                    window.Navigate(typeof(ChartView), (source.Title?.Trim() ?? string.Empty, userId));
                break;
        }
    }

    private static string Localize(string key, string fallback) =>
        key.GetLocalized() ?? fallback;
}
