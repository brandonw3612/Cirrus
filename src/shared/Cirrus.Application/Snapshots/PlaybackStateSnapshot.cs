using Cirrus.Application.Models;
using Cirrus.Models.Business.Playback;

namespace Cirrus.Application.Snapshots;

/// <summary>
/// Immutable snapshot representing the current playback service and control bar state.
/// </summary>
public sealed record PlaybackStateSnapshot(
    bool IsControlAvailable,
    bool IsPlaying,
    bool IsPreviousAvailable,
    bool IsNextAvailable,
    bool IsPlaybackModeSwitchable,
    bool IsQueueAvailable,
    PlaybackMode PlaybackMode,
    double Volume,
    bool IsLiked,
    bool CanLike,
    TrackItem? CurrentTrack,
    PlaybackSource? PlaybackSource,
    double PositionMilliseconds,
    double DurationMilliseconds
);
