using Cirrus.Application.Controllers;
using Cirrus.Commanding.Primitives;
using Cirrus.Models.Business.Playback;
using Cirrus.Views;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI;
using Microsoft.UI.Xaml.Controls;

namespace Cirrus.Commanding;

public sealed partial class AppendTrackCommand : CommandWrapper
{
    private static AppendTrackCommand? _instance;
    public static AppendTrackCommand Instance => _instance ??= new();

    public AppendTrackCommand()
    {
        InnerCommand = new AsyncRelayCommand<IAudioTrack<ulong>>(static async track => {
            if (track is null || MainWindow.Current is not { } window) return;
            if (!await PlaybackController.Current.EnqueueLastAsync(track)) return;
            window.ShowNotification(
                "Notifications/TrackPended".GetLocalized() ?? "{InvalidResource}",
                1000,
                InfoBarSeverity.Success
            );
        });
    }
}
