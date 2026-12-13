using Cirrus.Application.Models;
using Cirrus.Application.Primitives;
using Cirrus.Commanding.Primitives;
using Cirrus.Views;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI;
using Microsoft.UI.Xaml.Controls;

namespace Cirrus.Commanding;

/// <summary>
/// Adds a <see cref="TrackItem"/> of a session-backed page's track list to the playback queue,
/// to play next or, with <see cref="PlayNext"/> set to <see langword="false"/>, last.
/// </summary>
/// <remarks>
/// Session-backed counterpart of <see cref="PrependTrackCommand"/> and <see cref="AppendTrackCommand"/>.
/// </remarks>
public sealed partial class EnqueueFromTrackListCommand : CommandWrapper
{
    /// <summary>
    /// The track list the track belongs to, or <see langword="null"/> to disable the command.
    /// </summary>
    [ObservableProperty] public partial ITrackListSession? TrackList { get; set; }

    /// <summary>
    /// Whether to play the track next (<see langword="true"/>) or append it to the end of the queue.
    /// </summary>
    public bool PlayNext { get; set; } = true;

    partial void OnTrackListChanged(ITrackListSession? value)
    {
        InnerCommand!.NotifyCanExecuteChanged();
    }

    public EnqueueFromTrackListCommand()
    {
        InnerCommand = new AsyncRelayCommand<TrackItem>(async item =>
        {
            if (item is null || TrackList is not { } trackList || MainWindow.Current is not { } window) return;
            var enqueued = PlayNext
                ? await trackList.PlayNextAsync(item.TrackId)
                : await trackList.PlayLastAsync(item.TrackId);
            if (!enqueued) return;
            window.ShowNotification(
                "Notifications/TrackPended".GetLocalized() ?? "{InvalidResource}",
                1000,
                InfoBarSeverity.Success
            );
        }, _ => TrackList is not null);
    }
}
