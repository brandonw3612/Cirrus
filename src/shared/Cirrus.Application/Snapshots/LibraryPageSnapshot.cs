using Cirrus.Application.Models;
using Cirrus.Application.Primitives;

namespace Cirrus.Application.Snapshots;

/// <summary>
/// Immutable snapshot representing the current state of the signed-in user's library page
/// (subscribed albums and followed artists).
/// </summary>
public sealed record LibraryPageSnapshot(
    bool IsSignedIn,
    bool IsLoading,
    bool IsLoadingAlbums,
    bool IsLoadingArtists,
    AlbumReference[] Albums,
    int TotalAlbumCount,
    bool HasMoreAlbums,
    ArtistReference[] Artists,
    int TotalArtistCount,
    bool HasMoreArtists,
    string? ErrorMessage
) : IPageSnapshot;
