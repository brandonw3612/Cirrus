namespace Cirrus.Playback.X.EventArgs;

internal sealed class SoundFlowPositionChangedEventArgs<TTrackIdentifier> : System.EventArgs
    where TTrackIdentifier : notnull
{
    public required (TimeSpan Current, TimeSpan Total)? NewPosition { get; init; }

    public required (SoundFlowAudioNode<TTrackIdentifier>? Current, SoundFlowAudioNode<TTrackIdentifier>? Next) Nodes
    {
        get;
        init;
    }
}
