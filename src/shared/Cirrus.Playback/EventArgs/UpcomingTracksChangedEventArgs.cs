using Cirrus.Models.Business.Playback;

namespace Cirrus.Playback.EventArgs;

/// <summary>
/// Event arguments for <see cref="Primitives.PlaybackQueueProvider{TTrackIdentifier}.UpcomingTracksChanged"/> event.
/// </summary>
/// <typeparam name="TTrackIdentifier">Non-nullable type of the track identifier.</typeparam>
public class UpcomingTracksChangedEventArgs<TTrackIdentifier>(
    IReadOnlyList<IAudioTrack<TTrackIdentifier>> upcomingTracks) : System.EventArgs
    where TTrackIdentifier : notnull
{
    /// <summary>
    /// Updated snapshot of upcoming tracks in the queue.
    /// </summary>
    public IReadOnlyList<IAudioTrack<TTrackIdentifier>> UpcomingTracks { get; } = upcomingTracks;
}
