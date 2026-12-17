using Cirrus.Application.Controllers;
using Cirrus.Application.Models;
using Cirrus.Commanding.Primitives;
using Cirrus.Models.Business.Playback;
using CommunityToolkit.Mvvm.Input;

namespace Cirrus.Commanding;

/// <summary>
/// Jumps playback to a track in the active queue. Takes a <see cref="TrackItem"/> or an <see cref="IAudioTrack{T}"/>.
/// </summary>
public sealed partial class SkipToTrackCommand : CommandWrapper
{
    private static SkipToTrackCommand? _instance;
    public static SkipToTrackCommand Instance => _instance ??= new();

    public SkipToTrackCommand()
    {
        InnerCommand = new AsyncRelayCommand<object>(static async parameter =>
        {
            ulong? trackId = parameter switch
            {
                TrackItem item => item.TrackId,
                IAudioTrack<ulong> track => track.TrackId,
                _ => null
            };
            if (trackId is not { } id) return;
            await PlaybackController.Current.SkipToAsync(id);
        });
    }
}
