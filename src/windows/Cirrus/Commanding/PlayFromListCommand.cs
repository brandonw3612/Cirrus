using Cirrus.Application.Controllers;
using Cirrus.Commanding.Primitives;
using Cirrus.Models.Business.Playback;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cirrus.Constants;

namespace Cirrus.Commanding;

[Obsolete("Use PlayFromTrackListCommand with the page's ITrackListSession.", DiagnosticId = LegacyApi.DiagnosticId)]
public sealed partial class PlayFromListCommand : CommandWrapper
{
    [ObservableProperty] public partial IList<IAudioTrack<ulong>>? Tracks { get; set; }

    partial void OnTracksChanged(IList<IAudioTrack<ulong>>? value)
    {
        InnerCommand!.NotifyCanExecuteChanged();
    }

    public PlayFromListCommand()
    {
        InnerCommand = new RelayCommand<IAudioTrack<ulong>>(track =>
        {
            if (Tracks is not { } tracks) return;
            var startIndex = -1;
            if (track is not null)
            {
                for (var i = 0; i < tracks.Count; i++)
                {
                    if (tracks[i].TrackId != track.TrackId) continue;
                    startIndex = i;
                    break;
                }
            }
            PlaybackController.Current.PlayTracks(tracks.ToArray(), startIndex);
        }, _ => Tracks is not null);
    }
}
