using Cirrus.Application.Models;
using Cirrus.Application.Primitives;
using Cirrus.Commanding.Primitives;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Cirrus.Commanding;

/// <summary>
/// Plays a session-backed page's track list. The parameter is the <see cref="TrackItem"/> to start at,
/// or <see langword="null"/> to play the whole list from its first track.
/// </summary>
/// <remarks>
/// Session-backed counterpart of <see cref="PlayFromListCommand"/>: declare one in the page's resources
/// and set <see cref="TrackList"/> to the page's session.
/// </remarks>
public sealed partial class PlayFromTrackListCommand : CommandWrapper
{
    /// <summary>
    /// The track list to play, or <see langword="null"/> to disable the command.
    /// </summary>
    [ObservableProperty] public partial ITrackListSession? TrackList { get; set; }

    partial void OnTrackListChanged(ITrackListSession? value)
    {
        InnerCommand!.NotifyCanExecuteChanged();
    }

    public PlayFromTrackListCommand()
    {
        InnerCommand = new RelayCommand<TrackItem>(item =>
        {
            if (TrackList is not { } trackList) return;
            if (item is null)
            {
                trackList.PlayAll();
            }
            else
            {
                trackList.PlayFromTrack(item.TrackId);
            }
        }, _ => TrackList is not null);
    }
}
