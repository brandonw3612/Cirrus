using Windows.Foundation;
using Cirrus.Application.Models;
using Cirrus.Commanding.Primitives;
using Cirrus.Extensions;
using Cirrus.Generated.Attributes;
using Cirrus.Models.Abstract;
using Cirrus.Models.Business.Playback;
using Cirrus.Models.Business.Track;
using Cirrus.Models.Shared.Album;
using Cirrus.Utilities;
using Cirrus.Views;
using CommunityToolkit.WinUI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Cirrus.Commanding;

public sealed partial class ShowTrackContextFlyoutCommand : CommandWrapper
{
    private static ShowTrackContextFlyoutCommand? _instance;
    public static ShowTrackContextFlyoutCommand Instance => _instance ??= new();

    private readonly PlayFromListCommand _playFromListCommand = new();

    public IList<IAudioTrack<ulong>>? ContextList
    {
        get => _playFromListCommand.Tracks;
        set => _playFromListCommand.Tracks = value;
    }
    
    public ShowTrackContextFlyoutCommand()
    {
        InnerCommand = new RelayCommandEx<FrameworkElement, object>((sender, args) =>
        {
            if (sender is null || args is null) return;
            if (!GetPosition(args, sender, out var position))
            {
                position = new(0, 0);
            }
            (sender.DataContext switch
            {
                OnlineTrack track => BuildTrackMenuFlyout(
                    new(track.Title, track, track.Artists.OfType<IArtist>().ToArray(), track.Album, track)),
                // Playback state and queue items: no playable track, so the play actions are left out.
                TrackItem item => BuildTrackMenuFlyout(
                    new(item.Title, null, item.Artists.OfType<IArtist>().ToArray(), item.ToTrackAlbum(), item)),
                _ => null
            })?.ShowAt(sender, position);
        });
    }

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
    
    private MenuFlyout? BuildTrackMenuFlyout(TrackMenuTarget target)
    {
        if (MainWindow.Current is not { } window) return null;
        var canPlay = ContextList is not null && target.Playable is not null;
        return BuildBaseMenuFlyout().AddItems([
            new MenuFlyoutItem
            {
                Text = target.Title,
                IsEnabled = false
            },
            !canPlay ? null : new MenuFlyoutItem
            {
                Icon = new FontIcon{Glyph = "\uE768"},
                Text = "MenuFlyoutItems/Play/Text".GetLocalized() ?? "{InvalidResource}",
                Command = _playFromListCommand,
                CommandParameter = target.Playable
            },
            !canPlay ? null : new MenuFlyoutItem
            {
                Icon = new ImageIcon
                {
                    Source = LocalImageAssetMaintainer.Instance.GetImageSource(
                        window.CurrentTheme switch
                        {
                            ElementTheme.Dark => "ms-appx:///Assets/MultiColorIcons/PlayNext-dark.svg",
                            _ => "ms-appx:///Assets/MultiColorIcons/PlayNext-light.svg"
                        })
                },
                Text = "MenuFlyoutItems/PlayNext/Text".GetLocalized() ?? "{InvalidResource}",
                Command = PrependTrackCommand.Instance,
                CommandParameter = target.Playable
            },
            !canPlay ? null : new MenuFlyoutItem
            {
                Icon = new ImageIcon
                {
                    Source = LocalImageAssetMaintainer.Instance.GetImageSource(
                        window.CurrentTheme switch
                        {
                            ElementTheme.Dark => "ms-appx:///Assets/MultiColorIcons/PlayLast-dark.svg",
                            _ => "ms-appx:///Assets/MultiColorIcons/PlayLast-light.svg"
                        })
                },
                Text = "MenuFlyoutItems/PlayLast/Text".GetLocalized() ?? "{InvalidResource}",
                Command = AppendTrackCommand.Instance,
                CommandParameter = target.Playable
            },
            new MenuFlyoutSeparator(),
            new MenuFlyoutItem
            {
                Icon = new FontIcon
                {
                    Glyph = "\uE91C",
                    FontFamily = WinApp.Current.Resources["CirrusIconSetFontFamily"] as FontFamily
                },
                Text = "MenuFlyoutItems/AddToPlaylist/Text".GetLocalized() ?? "{InvalidResource}",
            },
            new MenuFlyoutSeparator(),
            target.Artists.Length switch
            {
                0 => null,
                1 => new MenuFlyoutItem
                {
                    Icon = new FontIcon
                    {
                        Glyph = "\uE91B",
                        FontFamily = WinApp.Current.Resources["CirrusIconSetFontFamily"] as FontFamily
                    },
                    Text = target.Artists[0].Name,
                    Command = NavigateCommand.Instance,
                    CommandParameter = target.Artists[0]
                },
                _ => new MenuFlyoutSubItem
                {
                    Icon = new FontIcon
                    {
                        Glyph = "\uE91B",
                        FontFamily = WinApp.Current.Resources["CirrusIconSetFontFamily"] as FontFamily
                    },
                    Text = "MenuFlyoutItems/Artists/Text".GetLocalized() ?? "{InvalidResource}",
                }.AddItems(target.Artists.Select(ar => new MenuFlyoutItem
                {
                    Text = ar.Name,
                    Command = NavigateCommand.Instance,
                    CommandParameter = ar
                }).OfType<MenuFlyoutItemBase?>().ToArray())
            },
            target.Album is { } album
                ? new MenuFlyoutItem
                {
                    Text = album.Title,
                    Icon = new FontIcon { Glyph = "\uE93C" },
                    Command = NavigateCommand.Instance,
                    CommandParameter = album
                }
                : null,
            new MenuFlyoutSeparator(),
            new MenuFlyoutItem
            {
                Text = "MenuFlyoutItems/Share/Text".GetLocalized() ?? "{InvalidResource}",
                Icon = new FontIcon { Glyph = "\uE72D" },
                Command = ShareCommand.Instance,
                CommandParameter = target.Sharable
            },
            new MenuFlyoutItem
            {
                Text = "MenuFlyoutItems/CopyLink/Text".GetLocalized() ?? "{InvalidResource}",
                Icon = new FontIcon { Glyph = "\uE71B" },
                Command = CopyLinkCommand.Instance,
                CommandParameter = target.Sharable
            }
        ]);
    }

    /// <summary>
    /// What a track menu shows and acts on.
    /// </summary>
    /// <param name="Playable">The track to play or enqueue, or <see langword="null"/> to leave the play actions out.</param>
    private sealed record TrackMenuTarget(
        string Title,
        IAudioTrack<ulong>? Playable,
        IArtist[] Artists,
        TrackAlbum? Album,
        ITrack Sharable
    );

    [DuckMethod("GetPosition", Assemblies = [
        "Microsoft.WinUI"
    ])]
    private static partial bool GetPosition(object args, FrameworkElement sender, out Point pos);
}
