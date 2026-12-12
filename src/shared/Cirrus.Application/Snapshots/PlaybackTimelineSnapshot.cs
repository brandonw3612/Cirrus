namespace Cirrus.Application.Snapshots;

/// <summary>
/// Lightweight high-frequency playback timeline snapshot.
/// </summary>
public readonly record struct PlaybackTimelineSnapshot(
    double PositionMilliseconds,
    double DurationMilliseconds
);
