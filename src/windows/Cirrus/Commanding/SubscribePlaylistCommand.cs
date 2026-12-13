using Windows.ApplicationModel;
using Cirrus.Commanding.Primitives;
using Cirrus.Extensions;
using Cirrus.Models.Abstract;
using Cirrus.Models.Business.Playlist;
using Cirrus.Views;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI;
using Microsoft.UI.Xaml.Controls;
using Cirrus.Application.Controllers;

namespace Cirrus.Commanding;

public sealed partial class SubscribePlaylistCommand : CommandWrapper
{
    public bool Subscribe { get; set; } = true;

    public static SubscribePlaylistCommand SubscribeInstance => field ??= new() { Subscribe = true };
    
    public static SubscribePlaylistCommand UnsubscribeInstance => field ??= new() { Subscribe = false };
    
    
    public SubscribePlaylistCommand()
    {
        InnerCommand = new AsyncRelayCommand<IPlaylist>(async playlist =>
        {
            if (playlist?.GetMembership() is not { } membership || WinApp.Current is not App) return;
            var accountId = AccountController.Current.CurrentUser?.UserId ?? 0;
            if (Subscribe ? !membership.CanSubscribe(accountId) : !membership.CanUnsubscribe(accountId)) return;
            if (MainWindow.Current is not { } window) return;
            var playlistId = membership.PlaylistId;
            if (Subscribe)
            {
                if (await LibraryController.Current.SetPlaylistSubscriptionAsync(playlistId, true))
                {
                    window.ShowNotification(
                        "Notifications/PlaylistSubscriptionSucceeded".GetLocalized() ?? "{InvalidResource}",
                        3000,
                        InfoBarSeverity.Success
                    );
                    if (playlist is OnlinePlaylist onlinePlaylist) onlinePlaylist.IsSubscribed = true;
                    return;
                }
                window.ShowNotification(
                    "Notifications/PlaylistSubscriptionFailed".GetLocalized() ?? "{InvalidResource}",
                    3000,
                    InfoBarSeverity.Error
                );
            }
            else
            {
                if (await window.DialogController.ShowMessageBoxAsync(
                        Package.Current.DisplayName,
                        "MessageBoxes/UnsubscribePlaylist/Content".GetLocalized() ?? "{InvalidResource}",
                        "MessageBoxes/UnsubscribePlaylist/PrimaryButton/Content".GetLocalized() ?? "{InvalidResource}",
                        "MessageBoxes/UnsubscribePlaylist/CancelButton/Content".GetLocalized() ?? "{InvalidResource}"
                    ) is not ContentDialogResult.Primary) return;
                if (await LibraryController.Current.SetPlaylistSubscriptionAsync(playlistId, false))
                {
                    window.ShowNotification(
                        "Notifications/PlaylistUnsubscriptionSucceeded".GetLocalized() ?? "{InvalidResource}",
                        3000,
                        InfoBarSeverity.Success
                    );
                    if (playlist is OnlinePlaylist onlinePlaylist) onlinePlaylist.IsSubscribed = false;
                    return;
                }
                window.ShowNotification(
                    "Notifications/PlaylistUnsubscriptionFailed".GetLocalized() ?? "{InvalidResource}",
                    3000,
                    InfoBarSeverity.Error
                );
            }
        });
    }
}