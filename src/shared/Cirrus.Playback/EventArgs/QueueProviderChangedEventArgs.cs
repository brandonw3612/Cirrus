using Cirrus.Playback.Primitives;

namespace Cirrus.Playback.EventArgs;

public class QueueProviderChangedEventArgs<TTrackIdentifier>(
    PlaybackQueueProvider<TTrackIdentifier>? oldProvider,
    PlaybackQueueProvider<TTrackIdentifier>? newProvider) : System.EventArgs
    where TTrackIdentifier : notnull
{
    public PlaybackQueueProvider<TTrackIdentifier>? OldProvider { get; } = oldProvider;
    public PlaybackQueueProvider<TTrackIdentifier>? NewProvider { get; } = newProvider;
}
