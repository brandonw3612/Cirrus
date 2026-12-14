using Windows.Foundation;
using Cirrus.Application.Controllers;
using Cirrus.Application.Models;
using Cirrus.Commanding.Primitives;
using Cirrus.Extensions;
using Cirrus.Generated.Attributes;
using Cirrus.Models.Abstract;
using Cirrus.Models.Abstract.Primitives;
using Cirrus.Models.Business.Album;
using Cirrus.Models.Business.Playlist;
using Cirrus.Models.Network.Album;
using Cirrus.Models.Network.Playlist;
using Cirrus.Views;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Cirrus.Commanding;

public sealed partial class ShowCollectionContextFlyoutCommand : CommandWrapper
{
    private static ShowCollectionContextFlyoutCommand? _instance; 
    public static ShowCollectionContextFlyoutCommand Instance => _instance ??= new();
    
    public ShowCollectionContextFlyoutCommand()
    {
        InnerCommand = new RelayCommandEx<FrameworkElement, object>(static (sender, args) =>
            {
                if (sender is null || args is null) return;
                if (!GetPosition(args, sender, out var position))
                {
                    position = new(0, 0);
                }
                (sender.DataContext switch
                {
                    OnlinePlaylist playlist => BuildPlaylistMenuFlyout(playlist),
                    PlaylistDetail playlist => BuildPlaylistMenuFlyout(playlist.ToBusinessModel()),
                    PlaylistReference playlist => BuildPlaylistMenuFlyout(playlist),
                    ChartReference chart => BuildChartReferenceMenuFlyout(chart),
                    ITopChart playbackRecord => BuildChartMenuFlyout(playbackRecord),
                    OnlineAlbum album => BuildAlbumMenuFlyout(album),
                    AlbumReference album => BuildAlbumMenuFlyout(album),
                    AlbumDetail album => BuildAlbumMenuFlyout(album),
                    ArtistReference artist => BuildArtistMenuFlyout(artist),
                    UserReference user => BuildUserMenuFlyout(user),
                    _ => null
                })?.ShowAt(sender, position);
            }
        );
    }

    /// <summary>
    /// Opens a user's page by ID, for playlists that carry only their creator's ID and nickname.
    /// </summary>
    private static readonly RelayCommand<ulong> NavigateToUserCommand = new(static userId =>
    {
        if (userId == 0 || MainWindow.Current is not { } window) return;
        window.Navigate(typeof(UserDetailView), userId);
    });

    private static MenuFlyout BuildBaseMenuFlyout() => new()
    {
        MenuFlyoutPresenterStyle = new Style(typeof(MenuFlyoutPresenter))
        {
            Setters =
            {
                new Setter(FrameworkElement.MinWidthProperty, 250d)
            }
        }
    };

    private static MenuFlyout BuildChartMenuFlyout(ITopChart topChart)
    {
        return BuildBaseMenuFlyout().AddItems([
            new MenuFlyoutItem
            {
                Text = string.Format("Views/UserDetailView/PlaybackRecord/Title/Format".GetLocalized() ?? "{InvalidResource}", topChart.Nickname),
                IsEnabled = false
            },
            new MenuFlyoutItem
            {
                Text = "MenuFlyoutItems/Play/Text".GetLocalized() ?? "{InvalidResource}",
                Icon = new FontIcon { Glyph = "\uE768" },
                Command = PlayCollectionCommand.Instance,
                CommandParameter = topChart,
                IsEnabled = topChart.IsAccessible
            }
        ]);
    }

    private static MenuFlyout? BuildPlaylistMenuFlyout(IPlaylist playlist)
    {
        if (WinApp.Current is not App || playlist.GetMembership() is not { } membership) return null;
        var accountId = AccountController.Current.CurrentUser?.UserId ?? 0;
        var canSubscribe = membership.CanSubscribe(accountId);
        var canDelete = membership.CanDelete(accountId);
        var canUnsubscribe = membership.CanUnsubscribe(accountId);
        var hasCreator = membership is { CreatorId: > 0, CreatorNickname.Length: > 0 };
        return BuildBaseMenuFlyout().AddItems([
            new MenuFlyoutItem
            {
                Text = membership.Title,
                IsEnabled = false
            },
            new MenuFlyoutItem
            {
                Text = "MenuFlyoutItems/Play/Text".GetLocalized() ?? "{InvalidResource}",
                Icon = new FontIcon { Glyph = "\uE768" },
                Command = PlayCollectionCommand.Instance,
                CommandParameter = playlist
            },
            canSubscribe ? new MenuFlyoutItem
            {
                Text = "MenuFlyoutItems/Subscribe/Text".GetLocalized() ?? "{InvalidResource}",
                Icon = new FontIcon { Glyph = "\uED0E" },
                Command = SubscribePlaylistCommand.SubscribeInstance,
                CommandParameter = playlist
            } : null,
            new MenuFlyoutSeparator(),
            hasCreator
                ? new MenuFlyoutItem
                {
                    Text = membership.CreatorNickname,
                    Icon = new FontIcon { Glyph = "\uE77B" },
                    Command = NavigateToUserCommand,
                    CommandParameter = membership.CreatorId
                } : null,
            hasCreator ? new MenuFlyoutSeparator() : null,
            new MenuFlyoutItem
            {
                Text = "MenuFlyoutItems/Share/Text".GetLocalized() ?? "{InvalidResource}",
                Icon = new FontIcon { Glyph = "\uE72D" },
                Command = ShareCommand.Instance,
                CommandParameter = playlist
            },
            new MenuFlyoutItem
            {
                Text = "MenuFlyoutItems/CopyLink/Text".GetLocalized() ?? "{InvalidResource}",
                Icon = new FontIcon { Glyph = "\uE71B" },
                Command = CopyLinkCommand.Instance,
                CommandParameter = playlist
            },
            canDelete || canUnsubscribe ? new MenuFlyoutSeparator() : null,
            canDelete ? new MenuFlyoutItem
            {
                Text = "MenuFlyoutItems/Delete/Text".GetLocalized() ?? "{InvalidResource}",
                Icon = new FontIcon { Glyph = "\uE74D" },
                Foreground = new SolidColorBrush(Colors.Red),
                Command = DeletePlaylistCommand.Instance,
                CommandParameter = playlist
            } : null,
            canUnsubscribe ? new MenuFlyoutItem
            {
                Text = "MenuFlyoutItems/Unsubscribe/Text".GetLocalized() ?? "{InvalidResource}",
                Icon = new FontIcon { Glyph = "\uE74D" },
                Foreground = new SolidColorBrush(Colors.Red),
                Command = SubscribePlaylistCommand.UnsubscribeInstance,
                CommandParameter = playlist
            } : null
        ]);
    }

    private static MenuFlyout? BuildAlbumMenuFlyout(OnlineAlbum album)
    {
        if (WinApp.Current is not App app) return null;
        var accountId = AccountController.Current.CurrentUser?.UserId ?? 0;
        var canSubscribe = accountId > 0 && album is { IsSubscribed: false };
        var canUnsubscribe = accountId > 0 && album is { IsSubscribed: true };
        return BuildBaseMenuFlyout().AddItems([
            new MenuFlyoutItem
            {
                Text = album.Title,
                IsEnabled = false
            },
            new MenuFlyoutItem
            {
                Text = "MenuFlyoutItems/Play/Text".GetLocalized() ?? "{InvalidResource}",
                Icon = new FontIcon { Glyph = "\uE768" },
                Command = PlayCollectionCommand.Instance,
                CommandParameter = album
            },
            canSubscribe ? new MenuFlyoutItem
            {
                Text = "MenuFlyoutItems/Subscribe/Text".GetLocalized() ?? "{InvalidResource}",
                Icon = new FontIcon { Glyph = "\uED0E" },
            } : null,
            album.Artists.Length > 0 ? new MenuFlyoutSeparator() : null,
            album.Artists.Length switch
            {
                0 => null,
                1 => new MenuFlyoutItem
                {
                    Icon = new FontIcon
                    {
                        Glyph = "\uE91B",
                        FontFamily = WinApp.Current.Resources["CirrusIconSetFontFamily"] as FontFamily
                    },
                    Text = album.Artists[0].Name,
                    Command = NavigateCommand.Instance,
                    CommandParameter = album.Artists[0]
                },
                _ => new MenuFlyoutSubItem
                {
                    Icon = new FontIcon
                    {
                        Glyph = "\uE91B",
                        FontFamily = WinApp.Current.Resources["CirrusIconSetFontFamily"] as FontFamily
                    },
                    Text = "MenuFlyoutItems/Artists/Text".GetLocalized() ?? "{InvalidResource}",
                }.AddItems(album.Artists.Select(static ar => new MenuFlyoutItem
                {
                    Text = ar.Name,
                    Command = NavigateCommand.Instance,
                    CommandParameter = ar
                }).OfType<MenuFlyoutItemBase?>().ToArray())
            },
            new MenuFlyoutSeparator(),
            new MenuFlyoutItem
            {
                Text = "MenuFlyoutItems/Share/Text".GetLocalized() ?? "{InvalidResource}",
                Icon = new FontIcon { Glyph = "\uE72D" },
                Command = ShareCommand.Instance,
                CommandParameter = album
            },
            new MenuFlyoutItem
            {
                Text = "MenuFlyoutItems/CopyLink/Text".GetLocalized() ?? "{InvalidResource}",
                Icon = new FontIcon { Glyph = "\uE71B" },
                Command = CopyLinkCommand.Instance,
                CommandParameter = album
            },
            canUnsubscribe ? new MenuFlyoutSeparator() : null,
            canUnsubscribe ? new MenuFlyoutItem
            {
                Text = "MenuFlyoutItems/Unsubscribe/Text".GetLocalized() ?? "{InvalidResource}",
                Icon = new FontIcon { Glyph = "\uE74D" },
                Foreground = new SolidColorBrush(Colors.Red),
            } : null
        ]);
    }

    /// <summary>
    /// Menu for an album card on a session-backed page (an artist's discography). The reference carries neither the
    /// album's artists nor its subscription state, so the menu offers playback and sharing only.
    /// </summary>
    private static MenuFlyout BuildAlbumMenuFlyout(AlbumReference album)
    {
        var artists = album.Artists.Where(static artist => artist.ArtistId > 0).ToArray();
        return BuildBaseMenuFlyout().AddItems([
            new MenuFlyoutItem
            {
                Text = album.Title,
                IsEnabled = false
            },
            new MenuFlyoutItem
            {
                Text = "MenuFlyoutItems/Play/Text".GetLocalized() ?? "{InvalidResource}",
                Icon = new FontIcon { Glyph = "\uE768" },
                Command = PlayCollectionCommand.Instance,
                CommandParameter = album
            },
            artists.Length > 0 ? new MenuFlyoutSeparator() : null,
            artists.Length switch
            {
                0 => null,
                1 => new MenuFlyoutItem
                {
                    Icon = BuildArtistIcon(),
                    Text = artists[0].Name,
                    Command = NavigateCommand.Instance,
                    CommandParameter = artists[0]
                },
                _ => new MenuFlyoutSubItem
                {
                    Icon = BuildArtistIcon(),
                    Text = "MenuFlyoutItems/Artists/Text".GetLocalized() ?? "{InvalidResource}",
                }.AddItems(artists.Select(static artist => new MenuFlyoutItem
                {
                    Text = artist.Name,
                    Command = NavigateCommand.Instance,
                    CommandParameter = artist
                }).OfType<MenuFlyoutItemBase?>().ToArray())
            },
            new MenuFlyoutSeparator(),
            .. BuildLinkItems(album)
        ]);
    }

    private static MenuFlyout BuildArtistMenuFlyout(ArtistReference artist) =>
        BuildBaseMenuFlyout().AddItems([
            new MenuFlyoutItem
            {
                Text = artist.Name,
                IsEnabled = false
            },
            .. BuildLinkItems(artist)
        ]);

    /// <summary>
    /// Menu of an official chart playlist on the Browse page, which carries no creator or subscription state.
    /// </summary>
    private static MenuFlyout BuildChartReferenceMenuFlyout(ChartReference chart) =>
        BuildBaseMenuFlyout().AddItems([
            new MenuFlyoutItem
            {
                Text = chart.Title,
                IsEnabled = false
            },
            new MenuFlyoutItem
            {
                Text = "MenuFlyoutItems/Play/Text".GetLocalized() ?? "{InvalidResource}",
                Icon = new FontIcon { Glyph = "\uE768" },
                Command = PlayCollectionCommand.Instance,
                CommandParameter = chart
            },
            new MenuFlyoutSeparator(),
            .. BuildLinkItems(chart)
        ]);

    private static MenuFlyout BuildUserMenuFlyout(UserReference user) =>
        BuildBaseMenuFlyout().AddItems([
            new MenuFlyoutItem
            {
                Text = user.Nickname,
                IsEnabled = false
            },
            .. BuildLinkItems(user)
        ]);

    /// <summary>
    /// Share, copy link and open in browser, for the new application-layer models.
    /// </summary>
    private static MenuFlyoutItemBase?[] BuildLinkItems(ISharable sharable) =>
    [
        new MenuFlyoutItem
        {
            Text = "MenuFlyoutItems/Share/Text".GetLocalized() ?? "{InvalidResource}",
            Icon = new FontIcon { Glyph = "\uE72D" },
            Command = ShareCommand.Instance,
            CommandParameter = sharable
        },
        new MenuFlyoutItem
        {
            Text = "MenuFlyoutItems/CopyLink/Text".GetLocalized() ?? "{InvalidResource}",
            Icon = new FontIcon { Glyph = "\uE71B" },
            Command = CopyLinkCommand.Instance,
            CommandParameter = sharable
        },
        new MenuFlyoutItem
        {
            Text = "MenuFlyoutItems/OpenInBrowser/Text".GetLocalized() ?? "{InvalidResource}",
            Icon = new FontIcon { Glyph = "\uE774" },
            Command = OpenInBrowserCommand.Instance,
            CommandParameter = sharable
        }
    ];

    private static FontIcon BuildArtistIcon() => new()
    {
        Glyph = "\uE91B",
        FontFamily = WinApp.Current.Resources["CirrusIconSetFontFamily"] as FontFamily
    };

    private static MenuFlyout? BuildAlbumMenuFlyout(AlbumDetail album)
    {
        if (WinApp.Current is not App app) return null;
        var accountId = AccountController.Current.CurrentUser?.UserId ?? 0;
        var canSubscribe = accountId > 0 && album is { IsSubscribed: false };
        var canUnsubscribe = accountId > 0 && album is { IsSubscribed: true };
        return BuildBaseMenuFlyout().AddItems([
            new MenuFlyoutItem
            {
                Text = album.Title,
                IsEnabled = false
            },
            new MenuFlyoutItem
            {
                Text = "MenuFlyoutItems/Play/Text".GetLocalized() ?? "{InvalidResource}",
                Icon = new FontIcon { Glyph = "\uE768" },
                Command = PlayCollectionCommand.Instance,
                CommandParameter = album
            },
            canSubscribe ? new MenuFlyoutItem
            {
                Text = "MenuFlyoutItems/Subscribe/Text".GetLocalized() ?? "{InvalidResource}",
                Icon = new FontIcon { Glyph = "\uED0E" },
            } : null,
            album.Artists.Count > 0 ? new MenuFlyoutSeparator() : null,
            album.Artists.Count switch
            {
                0 => null,
                1 => new MenuFlyoutItem
                {
                    Icon = new FontIcon
                    {
                        Glyph = "\uE91B",
                        FontFamily = WinApp.Current.Resources["CirrusIconSetFontFamily"] as FontFamily
                    },
                    Text = album.Artists[0].Name,
                    Command = NavigateCommand.Instance,
                    CommandParameter = album.Artists[0]
                },
                _ => new MenuFlyoutSubItem
                {
                    Icon = new FontIcon
                    {
                        Glyph = "\uE91B",
                        FontFamily = WinApp.Current.Resources["CirrusIconSetFontFamily"] as FontFamily
                    },
                    Text = "MenuFlyoutItems/Artists/Text".GetLocalized() ?? "{InvalidResource}",
                }.AddItems(album.Artists.Select(static ar => new MenuFlyoutItem
                {
                    Text = ar.Name,
                    Command = NavigateCommand.Instance,
                    CommandParameter = ar
                }).OfType<MenuFlyoutItemBase?>().ToArray())
            },
            new MenuFlyoutSeparator(),
            new MenuFlyoutItem
            {
                Text = "MenuFlyoutItems/Share/Text".GetLocalized() ?? "{InvalidResource}",
                Icon = new FontIcon { Glyph = "\uE72D" },
                Command = ShareCommand.Instance,
                CommandParameter = album
            },
            new MenuFlyoutItem
            {
                Text = "MenuFlyoutItems/CopyLink/Text".GetLocalized() ?? "{InvalidResource}",
                Icon = new FontIcon { Glyph = "\uE71B" },
                Command = CopyLinkCommand.Instance,
                CommandParameter = album
            },
            canUnsubscribe ? new MenuFlyoutSeparator() : null,
            canUnsubscribe ? new MenuFlyoutItem
            {
                Text = "MenuFlyoutItems/Unsubscribe/Text".GetLocalized() ?? "{InvalidResource}",
                Icon = new FontIcon { Glyph = "\uE74D" },
                Foreground = new SolidColorBrush(Colors.Red),
            } : null
        ]);
    }

    [DuckMethod("GetPosition", Assemblies = [
        "Microsoft.WinUI"
    ])]
    private static partial bool GetPosition(object args, FrameworkElement sender, out Point pos);
}
