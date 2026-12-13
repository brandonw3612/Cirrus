using System.Collections.ObjectModel;
using System.Globalization;
using Cirrus.Application.Models;

namespace Cirrus.LiveModels;

/// <summary>
/// A row of an album's track list.
/// </summary>
/// <param name="Track">The track, as the album session publishes it.</param>
/// <param name="AreArtistsShown">Whether the row shows its artists, which it does only when they differ from the album's.</param>
public sealed record AlbumTrackRow(TrackItem Track, bool AreArtistsShown)
{
    /// <summary>
    /// The track's position on its disc, as text for <c>TrackListItem.Index</c>.
    /// </summary>
    public string Index => Track.Index.ToString(CultureInfo.CurrentCulture);

    /// <summary>
    /// Matches rows that show the same track at the same position the same way. Rows are rebuilt from every snapshot,
    /// so this keeps the existing row (and its list item) instead of replacing it with an equal one.
    /// </summary>
    public static IEqualityComparer<AlbumTrackRow> DisplayComparer { get; } = new RowComparer();

    private sealed class RowComparer : IEqualityComparer<AlbumTrackRow>
    {
        public bool Equals(AlbumTrackRow? x, AlbumTrackRow? y) =>
            ReferenceEquals(x, y) ||
            (x is not null && y is not null &&
             x.Track.TrackId == y.Track.TrackId &&
             x.Track.Index == y.Track.Index &&
             x.AreArtistsShown == y.AreArtistsShown);

        public int GetHashCode(AlbumTrackRow obj) =>
            HashCode.Combine(obj.Track.TrackId, obj.Track.Index, obj.AreArtistsShown);
    }
}

/// <summary>
/// The rows of one disc of an album, as a group of the album's grouped track list.
/// </summary>
/// <remarks>
/// A single-disc album is one group with its header hidden, so the list never switches between a flat
/// and a grouped source (which would make its item templates meet items of the other kind).
/// </remarks>
public sealed class AlbumDiscRows(string discTitle, string displayTitle, bool isHeaderVisible, IEnumerable<AlbumTrackRow> rows)
    : ObservableCollection<AlbumTrackRow>(rows)
{
    /// <summary>
    /// The disc title the session groups tracks by.
    /// </summary>
    public string DiscTitle { get; } = discTitle;

    /// <summary>
    /// The title shown in the group header.
    /// </summary>
    public string DisplayTitle { get; } = displayTitle;

    /// <summary>
    /// Whether the group shows its header, which it does only on multi-disc albums.
    /// </summary>
    public bool IsHeaderVisible { get; } = isHeaderVisible;
}
