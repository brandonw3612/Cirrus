using Cirrus.Application.Models;
using Cirrus.Application.Primitives;

namespace Cirrus.Application.Snapshots;

/// <summary>
/// Immutable snapshot representing the current state of the signed-in user's cloud drive page.
/// </summary>
/// <param name="IsLoadingTracks">Whether a synchronization of the track list with the service is in progress.</param>
/// <param name="HasLoadedTracks">
/// Whether <paramref name="Tracks"/> holds a complete track list, from the local cache or the service.
/// While it is <see langword="false"/> and <paramref name="IsLoadingTracks"/> is <see langword="true"/>,
/// the tracks shown are the pages loaded so far.
/// </param>
public sealed record CloudDriveSnapshot(
    bool IsSignedIn,
    bool IsLoading,
    bool IsLoadingTracks,
    TrackItem[] Tracks,
    int TotalTrackCount,
    bool HasLoadedTracks,
    double TotalDurationMilliseconds,
    long TotalFileSizeBytes,
    string? ErrorMessage
) : IPageSnapshot;
