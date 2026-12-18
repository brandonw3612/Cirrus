using Cirrus.Application.Models;
using Cirrus.Application.Primitives;

namespace Cirrus.Application.Snapshots;

/// <summary>
/// Immutable snapshot representing the current state of the signed-in user's library page
/// (subscribed albums and followed artists).
/// </summary>
/// <param name="HasLoadedAlbums">
/// Whether <paramref name="Albums"/> holds a complete album list, from the local cache or the service.
/// Albums are never paginated by the user; <paramref name="IsLoadingAlbums"/> reports a synchronization in progress.
/// </param>
public sealed record LibraryPageSnapshot(
    bool IsSignedIn,
    bool IsLoading,
    bool IsLoadingAlbums,
    bool IsLoadingArtists,
    AlbumReference[] Albums,
    int TotalAlbumCount,
    bool HasLoadedAlbums,
    ArtistReference[] Artists,
    int TotalArtistCount,
    bool HasMoreArtists,
    string? ErrorMessage
) : IPageSnapshot;
