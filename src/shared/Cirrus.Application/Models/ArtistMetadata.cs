using Cirrus.Models.Abstract;
using Cirrus.Models.Network.Artist;

namespace Cirrus.Application.Models;

/// <summary>
/// An artist's details, as shown on the artist page.
/// </summary>
/// <remarks>
/// Implements <see cref="IArtist"/> so it can be navigated to and shared like the network artist models.
/// </remarks>
public sealed record ArtistMetadata(
    ulong ArtistId,
    string Name,
    string? NameTranslation,
    string[] Alias,
    string? AvatarImageUrl,
    string? SquaredAvatarImageUrl,
    string BriefDescription,
    int TrackCount,
    int AlbumCount,
    bool IsFollowing
) : IArtist
{
    internal static ArtistMetadata FromArtistDetail(ArtistDetail artist, bool isFollowing) => new(
        ArtistId: artist.ArtistId,
        Name: artist.Name,
        NameTranslation: string.IsNullOrWhiteSpace(artist.NameTranslation) ? null : artist.NameTranslation.Trim(),
        Alias: artist.Alias
            .Where(static a => !string.IsNullOrWhiteSpace(a))
            .Select(static a => a.Trim())
            .Distinct()
            .ToArray(),
        AvatarImageUrl: artist.AvatarImageUrl,
        SquaredAvatarImageUrl: artist.SquaredAvatarImageUrl,
        BriefDescription: artist.BriefDescription?.Trim() ?? string.Empty,
        TrackCount: artist.TrackCount,
        AlbumCount: artist.AlbumCount,
        IsFollowing: isFollowing
    );
}
