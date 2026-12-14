using Cirrus.Application.Models;
using Cirrus.Application.Primitives;

namespace Cirrus.Application.Snapshots;

/// <summary>
/// Immutable snapshot representing the current state of the signed-in user's cloud drive page.
/// </summary>
public sealed record CloudDriveSnapshot(
    bool IsSignedIn,
    bool IsLoading,
    bool IsLoadingTracks,
    TrackItem[] Tracks,
    int TotalTrackCount,
    double TotalDurationMilliseconds,
    long TotalFileSizeBytes,
    string? ErrorMessage
) : IPageSnapshot;
