using Windows.ApplicationModel;
using Cirrus.Commanding.Primitives;
using Cirrus.Extensions;
using Cirrus.Models.Abstract;
using Cirrus.Views;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI;
using Microsoft.UI.Xaml.Controls;
using Cirrus.Application.Controllers;

namespace Cirrus.Commanding;

public sealed partial class DeletePlaylistCommand : CommandWrapper
{
    private static DeletePlaylistCommand? _instance;
    public static DeletePlaylistCommand Instance => _instance ??= new();
    
    public DeletePlaylistCommand()
    {
        InnerCommand = new AsyncRelayCommand<IPlaylist>(static async playlist =>
        {
            if (playlist?.GetMembership() is not { } membership || WinApp.Current is not App) return;
            var accountId = AccountController.Current.CurrentUser?.UserId ?? 0;
            if (!membership.CanDelete(accountId)) return;
            if (MainWindow.Current is not { } window) return;
            if (await window.DialogController.ShowMessageBoxAsync(
                    Package.Current.DisplayName,
                    "MessageBoxes/DeletePlaylist/Content".GetLocalized() ?? "{InvalidResource}",
                    "MessageBoxes/DeletePlaylist/PrimaryButton/Content".GetLocalized() ?? "{InvalidResource",
                    "Controls/Buttons/Cancel/Content".GetLocalized() ?? "{InvalidResource}"
                ) is not ContentDialogResult.Primary) return;
            if (await LibraryController.Current.DeletePlaylistAsync(membership.PlaylistId))
            {
                window.ShowNotification(
                    "Notifications/PlaylistRemovalSucceeded".GetLocalized() ?? "{InvalidResource}",
                    3000,
                    InfoBarSeverity.Success
                );
                return;
            }
            window.ShowNotification(
                "Notifications/PlaylistRemovalFailed".GetLocalized() ?? "{InvalidResource}",
                3000,
                InfoBarSeverity.Error
            );
        });
    }
}