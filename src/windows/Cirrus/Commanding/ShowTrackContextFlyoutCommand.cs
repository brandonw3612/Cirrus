using Windows.Foundation;
using System.Windows.Input;
using Cirrus.Application.Models;
using Cirrus.Application.Primitives;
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
using Cirrus.Constants;

namespace Cirrus.Commanding;

public sealed partial class ShowTrackContextFlyoutCommand : CommandWrapper
{
    private static ShowTrackContextFlyoutCommand? _instance;
    public static ShowTrackContextFlyoutCommand Instance => _instance ??= new();

    // LEGACY(session-migration): the OnlineTrack play actions. Delete with ContextList.
#pragma warning disable CIRRUS0001
    private readonly PlayFromListCommand _playFromListCommand = new();
#pragma warning restore CIRRUS0001
    private readonly PlayFromTrackListCommand _playFromTrackListCommand = new();
    private readonly EnqueueFromTrackListCommand _playNextFromTrackListCommand = new();
    private readonly EnqueueFromTrackListCommand _playLastFromTrackListCommand = new() { PlayNext = false };

    /// <summary>
    /// The tracks an <see cref="OnlineTrack"/> menu plays from, or <see langword="null"/> to leave its play actions out.
    /// </summary>
    [Obsolete("Set TrackList to the page's ITrackListSession instead.", DiagnosticId = LegacyApi.DiagnosticId)]
    public IList<IAudioTrack<ulong>>? ContextList
    {
        get => _playFromListCommand.Tracks;
        set => _playFromListCommand.Tracks = value;
    }

    /// <summary>
    /// The session a <see cref="TrackItem"/> menu plays from, or <see langword="null"/> to leave its play actions out.
    /// </summary>
    /// <remarks>
    /// Set it only on a page's own instance: shared instances also serve the playback queue,
    /// whose items must not play from a page.
    /// </remarks>
    public ITrackListSession? TrackList
    {
        get => _playFromTrackListCommand.TrackList;
        set
        {
            _playFromTrackListCommand.TrackList = value;
            _playNextFromTrackListCommand.TrackList = value;
            _playLastFromTrackListCommand.TrackList = value;
        }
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
                // LEGACY(session-migration): delete once no page lists OnlineTrack rows.
                OnlineTrack track => BuildTrackMenuFlyout(
                    new(track.Title, GetPlayActions(track), track.Artists.OfType<IArtist>().ToArray(), track.Album, track)),
                // Session-backed pages set TrackList; playback state and queue items do not, so they get no play actions.
                TrackItem item => BuildTrackMenuFlyout(
                    new(item.Title, GetPlayActions(item), item.Artists.OfType<IArtist>().ToArray(), item.ToTrackAlbum(), item)),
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
    
    // LEGACY(session-migration): delete with ContextList, along with the OnlineTrack arm that calls it.
#pragma warning disable CIRRUS0001
    private TrackPlayActions? GetPlayActions(OnlineTrack track) => ContextList is null
        ? null
        : new(_playFromListCommand, PrependTrackCommand.Instance, AppendTrackCommand.Instance, track);
#pragma warning restore CIRRUS0001

    private TrackPlayActions? GetPlayActions(TrackItem item) => TrackList is null
        ? null
        : new(_playFromTrackListCommand, _playNextFromTrackListCommand, _playLastFromTrackListCommand, item);

    private MenuFlyout? BuildTrackMenuFlyout(TrackMenuTarget target)
    {
        if (MainWindow.Current is not { } window) return null;
        var actions = target.PlayActions;
        return BuildBaseMenuFlyout().AddItems([
            new MenuFlyoutItem
            {
                Text = target.Title,
                IsEnabled = false
            },
            actions is null ? null : new MenuFlyoutItem
            {
                Icon = new FontIcon{Glyph = "\uE768"},
                Text = "MenuFlyoutItems/Play/Text".GetLocalized() ?? "{InvalidResource}",
                Command = actions.Play,
                CommandParameter = actions.Parameter
            },
            actions is null ? null : new MenuFlyoutItem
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
                Command = actions.PlayNext,
                CommandParameter = actions.Parameter
            },
            actions is null ? null : new MenuFlyoutItem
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
                Command = actions.PlayLast,
                CommandParameter = actions.Parameter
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
    /// <param name="PlayActions">How to play or enqueue the track, or <see langword="null"/> to leave the play actions out.</param>
    private sealed record TrackMenuTarget(
        string Title,
        TrackPlayActions? PlayActions,
        IArtist[] Artists,
        TrackAlbum? Album,
        ITrack Sharable
    );

    /// <summary>
    /// The play, play-next and play-last commands of a track menu, and the parameter they all take.
    /// </summary>
    private sealed record TrackPlayActions(ICommand Play, ICommand PlayNext, ICommand PlayLast, object Parameter);

    [DuckMethod("GetPosition", Assemblies = [
        "Microsoft.WinUI"
    ])]
    private static partial bool GetPosition(object args, FrameworkElement sender, out Point pos);
}
