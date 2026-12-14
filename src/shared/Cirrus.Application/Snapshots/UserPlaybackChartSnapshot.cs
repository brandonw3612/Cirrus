using Cirrus.Application.Models;
using Cirrus.Application.Primitives;

namespace Cirrus.Application.Snapshots;

/// <summary>
/// Immutable snapshot representing a user's personal playback chart (past week and all-time rankings).
/// </summary>
public sealed record UserPlaybackChartSnapshot(
    ulong UserId,
    string Nickname,
    bool IsLoading,
    bool IsLoadingWeekly,
    bool IsLoadingAllTime,
    PlaybackChartTrackItem[] WeeklyTracks,
    PlaybackChartTrackItem[] AllTimeTracks,
    string? ErrorMessage
) : IPageSnapshot;
