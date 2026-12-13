using Cirrus.Models.Abstract;

namespace Cirrus.Application.Models;

/// <summary>
/// An artist as referenced from a track or album.
/// </summary>
/// <remarks>
/// Implements <see cref="IArtist"/> so it can be navigated to and shared like the network artist models.
/// </remarks>
public sealed record ArtistReference(
    ulong ArtistId,
    string Name,
    string? AvatarImageUrl
) : IArtist;
