using Cirrus.Models.Business.Playback;

namespace Cirrus.Playback.EventArgs;

/// <summary>
/// Describes why the current track in a playback queue changed.
/// </summary>
public enum CurrentTrackChangeReason
{
    /// <summary>
    /// The track changed explicitly (initialization, user navigation, queue edit, or reset);
    /// the playback engine should load/switch to the new track.
    /// </summary>
    Explicit,

    /// <summary>
    /// The track advanced automatically as part of seamless playback progression (track end or crossfade);
    /// the playback engine has already transitioned audio playback.
    /// </summary>
    AutoAdvanced
}

/// <summary>
/// Event arguments for <see cref="Primitives.PlaybackQueueProvider{TTrackIdentifier}.CurrentTrackChanged"/> event.
/// </summary>
/// <typeparam name="TTrackIdentifier"></typeparam>
public class CurrentTrackChangedEventArgs<TTrackIdentifier> : System.EventArgs where TTrackIdentifier : notnull
{
    /// <summary>
    /// Updated current track in the queue.
    /// </summary>
    public IAudioTrack<TTrackIdentifier>? CurrentTrack { get; }

    /// <summary>
    /// Reason why the current track changed.
    /// </summary>
    public CurrentTrackChangeReason Reason { get; }

    /// <summary>
    /// Constructs a new <see cref="CurrentTrackChangedEventArgs{TTrackIdentifier}"/> instance.
    /// </summary>
    /// <param name="currentTrack">Updated current track in the queue.</param>
    /// <param name="reason">Reason why the current track changed.</param>
    public CurrentTrackChangedEventArgs(
        IAudioTrack<TTrackIdentifier>? currentTrack,
        CurrentTrackChangeReason reason = CurrentTrackChangeReason.Explicit)
    {
        CurrentTrack = currentTrack;
        Reason = reason;
    }
}