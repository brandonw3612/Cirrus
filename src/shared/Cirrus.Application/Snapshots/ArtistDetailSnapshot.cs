using Cirrus.Application.Models;
using Cirrus.Application.Primitives;

namespace Cirrus.Application.Snapshots;

/// <summary>
/// Immutable snapshot representing the current state of an artist detail page.
/// </summary>
public sealed record ArtistDetailSnapshot(
    ulong ArtistId,
    bool IsLoading,
    bool IsLoadingAlbums,
    bool IsFollowable,
    bool IsFollowing,
    ArtistMetadata? Artist,
    TrackItem[] TopTracks,
    AlbumReference[] FullLengthAlbums,
    AlbumReference[] SingleAlbums,
    AlbumReference[] LiveAlbums,
    ArtistReference[] SimilarArtists,
    string? ErrorMessage
) : IPageSnapshot;
