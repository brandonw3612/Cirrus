using Cirrus.Application.Models;
using Cirrus.Application.Primitives;

namespace Cirrus.Application.Snapshots;

/// <summary>
/// Immutable snapshot representing the Browse discovery page.
/// </summary>
public sealed record BrowseSnapshot(
    bool IsLoading,
    BrowseBanner[] Banners,
    PlaylistReference[] FeaturedPlaylists,
    TrackItem[] NewTracks,
    AlbumReference[] NewAlbums,
    ChartReference[] Charts,
    ArtistReference[] TopArtists,
    string? ErrorMessage
) : IPageSnapshot;
