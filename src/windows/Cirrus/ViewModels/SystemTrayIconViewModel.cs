using Windows.ApplicationModel;
using Cirrus.Views;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using H.NotifyIcon;

namespace Cirrus.ViewModels;

internal partial class SystemTrayIconViewModel : ObservableObject
{
    public string ApplicationName => Package.Current.DisplayName;

    public PlaybackViewModel Playback { get; } = (WinApp.Current as App)!.Playback;

    [RelayCommand]
    private void RestoreMainWindow()
    {
        if (MainWindow.Current is not { } window) return;
        window.Show();
        window.Activate();
    }

    [RelayCommand]
    private void ExitApplication()
    {
        Environment.Exit(0);
    }
}
