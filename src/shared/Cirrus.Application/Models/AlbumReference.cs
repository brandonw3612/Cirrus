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
    int TrackCount
) : IAlbum
{
    internal static AlbumReference FromOnlineAlbum(OnlineAlbum album)
    {
        var publishMs = album.PublishTime.ToUnixTimeMilliseconds();
        var publishYear = publishMs > 0 ? album.PublishTime.ToLocalTime().Year : 0;

        return new AlbumReference(
            AlbumId: album.AlbumId,
            Title: album.Title,
            ArtworkImageUrl: album.ArtworkImageUrl,
            IsExplicit: album.IsExplicit,
            PublishTimestamp: publishMs,
            PublishYear: publishYear,
            AlbumType: album.AlbumType,
            AlbumSubtype: album.AlbumSubtype,
            TrackCount: album.TrackCount
        );
    }
}
