namespace Cirrus.Application.Models;

/// <summary>
/// A ranked entry on a user's personal playback chart, pairing the track with its play count and relative score (0-100).
/// </summary>
public sealed record PlaybackChartTrackItem(
    TrackItem Track,
    long PlayCount,
    int RelativeScore
);
