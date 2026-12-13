using Cirrus.Models.Abstract;
using Cirrus.Models.Business.Album;

namespace Cirrus.Application.Models;

/// <remarks>
/// Implements <see cref="IAlbum"/> so it can be navigated to, played and shared like the network models.
/// </remarks>
public sealed record AlbumMetadata(
    ulong AlbumId,
    string Title,
    string? ArtworkImageUrl,
    string? Description,
    string? Company,
    string? AlbumType,
    string? AlbumSubtype,
    bool IsExplicit,
    int TrackCount,
    long PublishTimestamp,
    int PublishYear,
    ArtistReference[] Artists,
    string DisplayArtist
) : IAlbum
{
    internal static AlbumMetadata FromOnlineAlbum(OnlineAlbum album)
    {
        var artists = album.Artists
            .Select(static a => new ArtistReference(a.ArtistId, a.Name, null))
            .ToArray();

        var displayArtist = artists.Length switch
        {
            0 => "Unknown Artist",
            1 => artists[0].Name,
            _ => string.Join(", ", artists[..^1].Select(static a => a.Name)) + " & " + artists[^1].Name
        };

        var publishMs = album.PublishTime.ToUnixTimeMilliseconds();
        var publishYear = publishMs > 0 ? album.PublishTime.ToLocalTime().Year : 0;

        return new AlbumMetadata(
            AlbumId: album.AlbumId,
            Title: album.Title,
            ArtworkImageUrl: album.ArtworkImageUrl,
            Description: album.Description,
            Company: album.Company,
            AlbumType: album.AlbumType,
            AlbumSubtype: album.AlbumSubtype,
            IsExplicit: album.IsExplicit,
            TrackCount: album.TrackCount,
            PublishTimestamp: publishMs,
            PublishYear: publishYear,
            Artists: artists,
            DisplayArtist: displayArtist
        );
    }
}
