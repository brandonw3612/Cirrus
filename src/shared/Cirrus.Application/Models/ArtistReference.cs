using Cirrus.Models.Abstract;
using Cirrus.Models.Network.Artist;

namespace Cirrus.Application.Models;

/// <summary>
/// An artist as referenced from a track, album, or subscribed artist list.
/// </summary>
/// <remarks>
/// Implements <see cref="IArtist"/> so it can be navigated to and shared like the network artist models.
/// </remarks>
public sealed record ArtistReference(
    ulong ArtistId,
    string Name,
    string? AvatarImageUrl
) : IArtist
{
    internal static ArtistReference FromArtistDetail(ArtistDetail artist) => new(
        ArtistId: artist.ArtistId,
        Name: artist.Name,
        AvatarImageUrl: artist.AvatarImageUrl ?? artist.SquaredAvatarImageUrl
    );
}
