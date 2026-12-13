using Cirrus.Models.Abstract;
using Cirrus.Models.Business.Playback;
using Cirrus.Models.Business.Track;

namespace Cirrus.Application.Models;

/// <summary>
/// A track as shown in a list: a playlist, an album disc, an artist's top songs, or the playback queue.
/// Also describes the currently playing track.
/// </summary>
/// <param name="Index">
/// One-based position in the list the item belongs to. The same track can appear in the playback queue more than once,
/// so lists that may repeat tracks should key rows on this rather than on <paramref name="TrackId"/>.
/// 0 when the track is not part of a list, as for <see cref="Snapshots.PlaybackStateSnapshot.CurrentTrack"/>.
/// </param>
/// <remarks>
/// Implements <see cref="ITrack"/> so it can be shared like the network track models.
/// It deliberately does not implement <see cref="IAudioTrack{TTrackIdentifier}"/>: it is a display snapshot,
/// not something to queue for playback.
/// </remarks>
public sealed record TrackItem(
    int Index,
    ulong TrackId,
    string Title,
    string Subtitle,
    bool IsExplicit,
    ArtistReference[] Artists,
    string DisplayArtist,
    ulong? AlbumId,
    string AlbumTitle,
    string? AlbumArtworkUrl,
    double DurationMilliseconds
) : ITrack
{
    internal static TrackItem FromAudioTrack(IAudioTrack<ulong> track, int index)
    {
        if (track is OnlineTrack onlineTrack)
        {
            return FromOnlineTrack(onlineTrack, index);
        }

        // OnlineTrack is the only implementation today; other tracks carry no artist list or album ID.
        return new TrackItem(
            Index: index,
            TrackId: track.TrackId,
            Title: track.Title,
            Subtitle: string.Empty,
            IsExplicit: track.IsExplicit,
            Artists: [],
            DisplayArtist: track.DisplayArtist,
            AlbumId: null,
            AlbumTitle: track.DisplayAlbum,
            AlbumArtworkUrl: track.AlbumArtworkUri?.AbsoluteUri,
            DurationMilliseconds: Math.Max(0d, track.Duration.TotalMilliseconds)
        );
    }

    internal static TrackItem FromOnlineTrack(OnlineTrack track, int index)
    {
        var subtitle = string.Join(
            "; ",
            track.TitleTranslations
                .Concat(track.Alias)
                .Where(static s => !string.IsNullOrWhiteSpace(s))
                .Distinct()
        );

        var artists = track.Artists
            .Select(static a => new ArtistReference(a.ArtistId, a.Name, null))
            .ToArray();

        var displayArtist = artists.Length switch
        {
            0 => "Unknown Artist",
            1 => artists[0].Name,
            _ => string.Join(", ", artists[..^1].Select(static a => a.Name)) + " & " + artists[^1].Name
        };

        return new TrackItem(
            Index: index,
            TrackId: track.TrackId,
            Title: track.Title,
            Subtitle: subtitle,
            IsExplicit: track.IsExplicit,
            Artists: artists,
            DisplayArtist: displayArtist,
            AlbumId: track.Album?.AlbumId,
            AlbumTitle: track.DisplayAlbum,
            AlbumArtworkUrl: track.Album?.ArtworkImageUrl,
            DurationMilliseconds: Math.Max(0d, track.Duration.TotalMilliseconds)
        );
    }
}
