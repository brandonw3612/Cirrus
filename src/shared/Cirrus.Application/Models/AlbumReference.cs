using Cirrus.Models.Abstract;
using Cirrus.Models.Business.Album;

namespace Cirrus.Application.Models;

/// <remarks>
/// Implements <see cref="IAlbum"/> so it can be navigated to, played and shared like the network models.
/// </remarks>
public sealed record AlbumReference(
    ulong AlbumId,
    string Title,
    string? ArtworkImageUrl,
    bool IsExplicit,
    long PublishTimestamp,
    int PublishYear,
    string? AlbumType,
    string? AlbumSubtype,
    int TrackCount,
    ArtistReference[] Artists,
    string DisplayArtist
) : IAlbum
{
    public bool Equals(AlbumReference? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is null) return false;
        return AlbumId == other.AlbumId &&
               Title == other.Title &&
               ArtworkImageUrl == other.ArtworkImageUrl &&
               IsExplicit == other.IsExplicit &&
               PublishTimestamp == other.PublishTimestamp &&
               PublishYear == other.PublishYear &&
               AlbumType == other.AlbumType &&
               AlbumSubtype == other.AlbumSubtype &&
               TrackCount == other.TrackCount &&
               DisplayArtist == other.DisplayArtist &&
               (ReferenceEquals(Artists, other.Artists) ||
                Artists.SequenceEqual(other.Artists));
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(AlbumId);
        hash.Add(Title);
        hash.Add(ArtworkImageUrl);
        hash.Add(IsExplicit);
        hash.Add(PublishTimestamp);
        hash.Add(PublishYear);
        hash.Add(AlbumType);
        hash.Add(AlbumSubtype);
        hash.Add(TrackCount);
        hash.Add(DisplayArtist);
        foreach (var artist in Artists)
        {
            hash.Add(artist);
        }
        return hash.ToHashCode();
    }

    internal static AlbumReference FromOnlineAlbum(OnlineAlbum album)
    {
        var publishMs = album.PublishTime.ToUnixTimeMilliseconds();
        var publishYear = publishMs > 0 ? album.PublishTime.ToLocalTime().Year : 0;
        var artists = album.Artists
            .Select(ArtistReference.FromArtistDetail)
            .ToArray();

        return new AlbumReference(
            AlbumId: album.AlbumId,
            Title: album.Title,
            ArtworkImageUrl: album.ArtworkImageUrl,
            IsExplicit: album.IsExplicit,
            PublishTimestamp: publishMs,
            PublishYear: publishYear,
            AlbumType: album.AlbumType,
            AlbumSubtype: album.AlbumSubtype,
            TrackCount: album.TrackCount,
            Artists: artists,
            DisplayArtist: FormatDisplayArtist(artists)
        );
    }

    /// <remarks>
    /// Subscribed albums take this path whether they come from the service or from the local cache,
    /// so both produce equal references for the same album.
    /// </remarks>
    internal static AlbumReference FromOnlineAlbumBrief(OnlineAlbumBrief album)
    {
        var artists = album.Artists
            .Select(ArtistReference.FromArtistDetail)
            .ToArray();

        return new AlbumReference(
            AlbumId: album.AlbumId,
            Title: album.Title,
            ArtworkImageUrl: album.ArtworkImageUrl,
            IsExplicit: false,
            PublishTimestamp: 0,
            PublishYear: 0,
            AlbumType: null,
            AlbumSubtype: null,
            TrackCount: album.TrackCount,
            Artists: artists,
            DisplayArtist: FormatDisplayArtist(artists)
        );
    }

    /// <remarks>
    /// A release names only its main artist, and carries no album type or explicit mark.
    /// </remarks>
    internal static AlbumReference FromNewRelease(NewRelease release)
    {
        ArtistReference[] artists = release.ArtistId > 0
            ? [new ArtistReference(release.ArtistId, release.ArtistName, release.ArtistAvatarImageUrl)]
            : [];
        var publishMs = release.PublishTime.ToUnixTimeMilliseconds();

        return new AlbumReference(
            AlbumId: release.AlbumId,
            Title: release.Title,
            ArtworkImageUrl: release.ArtworkImageUrl,
            IsExplicit: release.Tracks.Any(static t => t.IsExplicit),
            PublishTimestamp: publishMs,
            PublishYear: publishMs > 0 ? release.PublishTime.ToLocalTime().Year : 0,
            AlbumType: null,
            AlbumSubtype: null,
            TrackCount: release.TrackCount,
            Artists: artists,
            DisplayArtist: FormatDisplayArtist(artists)
        );
    }

    private static string FormatDisplayArtist(ArtistReference[] artists) => artists.Length switch
    {
        0 => string.Empty,
        1 => artists[0].Name,
        _ => string.Join(", ", artists[..^1].Select(static a => a.Name)) + " & " + artists[^1].Name
    };
}
