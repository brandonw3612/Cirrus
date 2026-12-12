using Cirrus.Application.Models;

namespace Cirrus.Application.Snapshots;

/// <summary>
/// Immutable snapshot of the active playback queue and the operations it supports.
/// </summary>
/// <param name="IsAvailable">Whether the active queue exposes its upcoming tracks.</param>
/// <param name="CanSkipTo">Whether playback can jump to a track in <paramref name="UpcomingTracks"/>.</param>
/// <param name="CanRemove">Whether tracks can be removed from the queue.</param>
/// <param name="CanEnqueue">
/// Whether tracks can be inserted as "play next" or "play last". Also <see langword="true"/> when nothing is queued,
/// since enqueuing then starts a new queue.
/// </param>
/// <param name="UpcomingTracks">
/// The tracks that will play after the current one, in order. Providers cap this list, so it may be a prefix of the queue.
/// </param>
public sealed record PlaybackQueueSnapshot(
    bool IsAvailable,
    bool CanSkipTo,
    bool CanRemove,
    bool CanEnqueue,
    TrackItem[] UpcomingTracks
);
