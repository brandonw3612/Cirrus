using Cirrus.Application.Models;
using Cirrus.Models.Shared.Album;

namespace Cirrus.Extensions;

/// <summary>
/// Adapts application-layer <see cref="TrackItem"/>s to the models and text that existing controls take.
/// </summary>
/// <remarks>
/// <see cref="TrackItem"/> and its <see cref="TrackItem.Artists"/> already work as <c>ITrack</c> and <c>IArtist</c>.
/// </remarks>
public static class TrackItemExtensions
{
    /// <summary>
    /// The track's album, for <see cref="Commanding.NavigateCommand"/>, or <see langword="null"/> when it has none.
    /// </summary>
    public static TrackAlbum? ToTrackAlbum(this TrackItem track) =>
        track.AlbumId is { } albumId
            ? new TrackAlbum
            {
                AlbumId = albumId,
                Title = track.AlbumTitle,
                ArtworkImageUrl = track.AlbumArtworkUrl
            }
            : null;

    /// <summary>
    /// The track's duration as <c>m:ss</c>.
    /// </summary>
    public static string FormatDuration(this TrackItem track)
    {
        var duration = TimeSpan.FromMilliseconds(track.DurationMilliseconds);
        return $"{Math.Floor(duration.TotalMinutes):0}:{duration.Seconds:00}";
    }

    /// <summary>
    /// A track list's total duration as <c>m:ss</c>, or <c>h:mm:ss</c> from an hour on.
    /// </summary>
    public static string FormatTotalDuration(double totalMilliseconds)
    {
        var duration = TimeSpan.FromMilliseconds(Math.Max(0d, totalMilliseconds));
        return duration.TotalHours < 1
            ? $"{duration.Minutes:0}:{duration.Seconds:00}"
            : $"{Math.Floor(duration.TotalHours):0}:{duration.Minutes:00}:{duration.Seconds:00}";
    }

    /// <summary>
    /// The track's artists and album, as <c>"Artist &amp; Artist · Album"</c>.
    /// </summary>
    public static string FormatSource(this TrackItem track)
    {
        var albumTitle = string.IsNullOrEmpty(track.AlbumTitle) ? "Unknown Album" : track.AlbumTitle;
        return $"{track.DisplayArtist} · {albumTitle}";
    }
}
