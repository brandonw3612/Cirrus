using Windows.Foundation;
using System.Windows.Input;
using Cirrus.Application.Controllers;
using Cirrus.Application.Models;
using Cirrus.Application.Primitives;
using Cirrus.Application.Sessions;
using Cirrus.Commanding.Primitives;
using Cirrus.Extensions;
using Cirrus.Generated.Attributes;
using Cirrus.Helpers;
using Cirrus.Models.Abstract;
using Cirrus.Models.Shared.Album;
using Cirrus.Utilities;
using Cirrus.Views;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Cirrus.Commanding;

public sealed partial class ShowTrackContextFlyoutCommand : CommandWrapper
{
    private static ShowTrackContextFlyoutCommand? _instance;
    public static ShowTrackContextFlyoutCommand Instance => _instance ??= new();

    private readonly PlayFromTrackListCommand _playFromTrackListCommand = new();
    private readonly EnqueueFromTrackListCommand _playNextFromTrackListCommand = new();
    private readonly EnqueueFromTrackListCommand _playLastFromTrackListCommand = new() { PlayNext = false };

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

    /// <summary>
    /// Whether to include a "Go to source" navigation entry for the active playback queue's source.
    /// Enabled only for the currently playing track menus in the control bar and playback control view.
    /// </summary>
    public bool IncludePlaybackSource { get; set; }
    
    public ShowTrackContextFlyoutCommand()
    {
        InnerCommand = new RelayCommandEx<FrameworkElement, object>((sender, args) =>
        {
            if (sender is null || args is null) return;
            if (!GetPosition(args, sender, out var position))
            {
                position = new(0, 0);
            }
            // Session-backed pages set TrackList; playback state and queue items do not, so they get no play actions.
            if (sender.DataContext is TrackItem item)
            {
                BuildTrackMenuFlyout(
                    new(item.TrackId, item.Title, GetPlayActions(item), item.Artists.OfType<IArtist>().ToArray(), item.ToTrackAlbum(), item)
                )?.ShowAt(sender, position);
            }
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
    
    private TrackPlayActions? GetPlayActions(TrackItem item) => TrackList is null
        ? null
        : new(_playFromTrackListCommand, _playNextFromTrackListCommand, _playLastFromTrackListCommand, item);

    private MenuFlyout? BuildTrackMenuFlyout(TrackMenuTarget target)
    {
        if (MainWindow.Current is not { } window) return null;
        var actions = target.PlayActions;
        var addToPlaylist = BuildAddToPlaylistItem(target.TrackId);
        var removeFromPlaylist = BuildRemoveFromPlaylistItem(target.TrackId);
        var playbackSourceItem = IncludePlaybackSource ? BuildPlaybackSourceItem() : null;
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
            addToPlaylist,
            addToPlaylist is null ? null : new MenuFlyoutSeparator(),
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
            playbackSourceItem,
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
            },
            removeFromPlaylist is null ? null : new MenuFlyoutSeparator(),
            removeFromPlaylist
        ]);
    }

    private static MenuFlyoutItem? BuildPlaybackSourceItem()
    {
        var source = PlaybackController.Current.State.PlaybackSource;
        if (source is null || !PlaybackSourceHelper.CanNavigate(source)) return null;

        return new MenuFlyoutItem
        {
            Text = PlaybackSourceHelper.GetMenuItemText(source),
            Icon = new FontIcon { Glyph = PlaybackSourceHelper.GetMenuItemIconGlyph() },
            Command = new RelayCommand(() => PlaybackSourceHelper.Navigate(source))
        };
    }

    /// <summary>
    /// Builds the "Add to playlist" submenu: a new playlist, then the signed-in user's own playlists.
    /// </summary>
    /// <returns><see langword="null"/> for a track without an online ID, or while there is no library to add to.</returns>
    private static MenuFlyoutSubItem? BuildAddToPlaylistItem(ulong trackId)
    {
        var library = LibraryController.Current.Snapshot;
        // The liked playlist is present whenever a signed-in user's library has loaded.
        if (trackId == 0 || library.LikedPlaylist is null && library.EditablePlaylists.Length == 0) return null;

        IReadOnlyList<ulong> trackIds = [trackId];
        return new MenuFlyoutSubItem
        {
            Icon = new FontIcon
            {
                Glyph = "\uE91C",
                FontFamily = WinApp.Current.Resources["CirrusIconSetFontFamily"] as FontFamily
            },
            Text = "MenuFlyoutItems/AddToPlaylist/Text".GetLocalized() ?? "{InvalidResource}"
        }.AddItems([
            new MenuFlyoutItem
            {
                Icon = new FontIcon { Glyph = "\uE710" },
                Text = "MenuFlyoutItems/NewPlaylist/Text".GetLocalized() ?? "{InvalidResource}",
                Command = CreatePlaylistCommand.Instance,
                CommandParameter = trackIds
            },
            library.EditablePlaylists.Length > 0 ? new MenuFlyoutSeparator() : null,
            ..library.EditablePlaylists.Select(playlist => new MenuFlyoutItem
            {
                Text = playlist.Title,
                Command = AddToPlaylistCommand.Instance,
                CommandParameter = new AddToPlaylistRequest(playlist, trackIds)
            })
        ]);
    }

    /// <summary>
    /// Builds the "Remove from playlist" item when the menu belongs to one of the signed-in user's own normal playlists.
    /// </summary>
    private MenuFlyoutItem? BuildRemoveFromPlaylistItem(ulong trackId)
    {
        if (trackId == 0 || TrackList is not PlaylistDetailSession session) return null;
        var snapshot = session.Snapshot;
        if (!snapshot.CanRemoveTracks || snapshot.Playlist is not { } playlist) return null;

        return new MenuFlyoutItem
        {
            Icon = new FontIcon { Glyph = "\uE74D" },
            Text = "MenuFlyoutItems/RemoveFromPlaylist/Text".GetLocalized() ?? "{InvalidResource}",
            Foreground = new SolidColorBrush(Colors.Red),
            Command = RemoveFromPlaylistCommand.Instance,
            CommandParameter = new RemoveFromPlaylistRequest(session, (ulong[])[trackId], playlist.Title)
        };
    }

    /// <summary>
    /// What a track menu shows and acts on.
    /// </summary>
    /// <param name="TrackId">The track's online ID, or 0 when it has none.</param>
    /// <param name="PlayActions">How to play or enqueue the track, or <see langword="null"/> to leave the play actions out.</param>
    private sealed record TrackMenuTarget(
        ulong TrackId,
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
