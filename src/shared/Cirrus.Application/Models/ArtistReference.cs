namespace Cirrus.Application.Models;

public sealed record ArtistReference(
    ulong ArtistId,
    string Name,
    string? AvatarImageUrl
);
