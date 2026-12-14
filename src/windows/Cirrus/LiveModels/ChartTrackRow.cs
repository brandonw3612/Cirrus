using System.Globalization;
using Cirrus.Application.Models;

namespace Cirrus.LiveModels;

/// <summary>
/// A row of a user's playback chart: the track with its play count and its score relative to the top track.
/// </summary>
public sealed record ChartTrackRow(PlaybackChartTrackItem Item)
{
    public TrackItem Track => Item.Track;

    /// <summary>
    /// The track's rank, as text for <c>TrackListItem.Index</c>.
    /// </summary>
    public string Index => Item.Track.Index.ToString(CultureInfo.CurrentCulture);

    /// <summary>
    /// The play count, as text for <c>TrackListItem.Plays</c>; empty when the chart reports none.
    /// </summary>
    public string Plays => Item.PlayCount > 0 ? Item.PlayCount.ToString("N0", CultureInfo.CurrentCulture) : string.Empty;

    /// <summary>
    /// The score relative to the top track (0-100), for <c>TrackListItem.PlaysPercentage</c>.
    /// </summary>
    public double Percentage => Item.RelativeScore;

    /// <summary>
    /// Matches rows that show the same track at the same rank with the same counts. Rows are rebuilt from every
    /// snapshot, so this keeps the existing row unless what it shows changed, for example after a reload.
    /// </summary>
    public static IEqualityComparer<ChartTrackRow> DisplayComparer { get; } = new RowComparer();

    private sealed class RowComparer : IEqualityComparer<ChartTrackRow>
    {
        public bool Equals(ChartTrackRow? x, ChartTrackRow? y) =>
            ReferenceEquals(x, y) ||
            (x is not null && y is not null &&
             x.Item.Track.TrackId == y.Item.Track.TrackId &&
             x.Item.Track.Index == y.Item.Track.Index &&
             x.Item.PlayCount == y.Item.PlayCount &&
             x.Item.RelativeScore == y.Item.RelativeScore);

        public int GetHashCode(ChartTrackRow obj) =>
            HashCode.Combine(obj.Item.Track.TrackId, obj.Item.Track.Index, obj.Item.PlayCount, obj.Item.RelativeScore);
    }
}
