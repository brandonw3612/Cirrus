using Cirrus.Application.Controllers;
using Cirrus.Commanding.Primitives;
using Cirrus.Models.Business.Playback;
using Cirrus.Views;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI;
using Microsoft.UI.Xaml.Controls;
using Cirrus.Constants;

namespace Cirrus.Commanding;

[Obsolete("Use EnqueueFromTrackListCommand with the page's ITrackListSession.", DiagnosticId = LegacyApi.DiagnosticId)]
public sealed partial class PrependTrackCommand : CommandWrapper
{
    private static PrependTrackCommand? _instance;
    public static PrependTrackCommand Instance => _instance ??= new();

    public PrependTrackCommand()
    {
        InnerCommand = new AsyncRelayCommand<IAudioTrack<ulong>>(static async track => {
            if (track is null || MainWindow.Current is not { } window) return;
            if (!await PlaybackController.Current.EnqueueNextAsync(track)) return;
            window.ShowNotification(
                "Notifications/TrackPended".GetLocalized() ?? "{InvalidResource}",
                1000,
                InfoBarSeverity.Success
            );
        });
    }
}
