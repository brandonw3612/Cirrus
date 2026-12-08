namespace Cirrus.Playback.X.EventArgs;

internal sealed class SoundFlowTrackEndedEventArgs(bool wasCrossfadeOutgoing) : System.EventArgs
{
    /// <summary>
    /// <see langword="true"/> when the completed track was the outgoing track of an active crossfade,
    /// meaning the incoming track is already active and the queue has already stepped forward.
    /// </summary>
    public bool WasCrossfadeOutgoing { get; } = wasCrossfadeOutgoing;
}
