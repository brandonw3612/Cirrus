using Cirrus.Application.Controllers;
using Cirrus.Dialogs;
using Cirrus.Utilities;
using Cirrus.Views;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Cirrus.Controls;

public sealed partial class AccountButton
{
    public App App { get; }

    public AccountButton()
    {
        App = (WinApp.Current as App)!;
        InitializeComponent();
    }

    [RelayCommand]
    private void NavigateToUserDetailView()
    {
        if (MainWindow.Current is not { } window || AccountController.Current.CurrentUser is not { } user) return;
        window.Navigate(typeof(UserDetailView), user.UserId);
    }
    
    [RelayCommand]
    private static async Task ShowLoginDialogAsync(RoutedEventArgs args)
    {
        if (MainWindow.Current is not { } window) return;
        ContentDialog dialog = new()
        {
            Title = "Dialogs/ProxyLoginDialog/Title".GetLocalized(),
            PrimaryButtonText = "Controls/Buttons/Finish/Content".GetLocalized(),
            CloseButtonText = "Controls/Buttons/Cancel/Content".GetLocalized(),
            DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = false
        };
        dialog.Content = new ProxyLoginDialogContent(dialog);
        await window.DialogController.ShowCustomContentDialogAsync(dialog);
    }

    [RelayCommand]
    private async Task LogOutAsync()
    {
        if (MainWindow.Current is not { } window) return;
        var result = await window.DialogController.ShowMessageBoxAsync(
            AppEnvironment.ApplicationName,
            "MessageBoxes/LogOut/Content".GetLocalized() ?? "{Invalid Resource}",
            "MessageBoxes/LogOut/PrimaryButtonText".GetLocalized() ?? "{Invalid Resource}",
            "Controls/Buttons/Cancel/Content".GetLocalized() ?? "{Invalid Resource}"
        );
        if (result is not ContentDialogResult.Primary) return;
        await AccountController.Current.LogOutAsync();
    }

    [RelayCommand]
    private static void NavigateToSettingsView()
    {
        if (MainWindow.Current is not { } window) return;
        window.Navigate(typeof(SettingsView));
    }
}