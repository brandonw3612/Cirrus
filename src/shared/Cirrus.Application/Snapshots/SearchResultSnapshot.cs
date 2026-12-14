using Cirrus.Application.Models;
using Cirrus.Application.Primitives;

namespace Cirrus.Application.Snapshots;

/// <summary>
/// Immutable snapshot representing the current state of a search results page across Top Results
/// and per-category paginated lists.
/// </summary>
public sealed record SearchResultSnapshot(
    string Keyword,
    bool IsLoading,
    bool IsLoadingTopResults,
    bool IsLoadingArtists,
    bool IsLoadingAlbums,
    bool IsLoadingTracks,
    bool IsLoadingPlaylists,
    bool IsLoadingUsers,
    SearchTopSectionKind[] TopSectionOrder,
    ArtistReference[] TopArtists,
    AlbumReference[] TopAlbums,
    TrackItem[] TopTracks,
    PlaylistReference[] TopPlaylists,
    UserReference[] TopUsers,
    string[] SimilarQueries,
    ArtistReference[] Artists,
    int TotalArtistCount,
    bool HasMoreArtists,
    AlbumReference[] Albums,
    int TotalAlbumCount,
    bool HasMoreAlbums,
    TrackItem[] Tracks,
    int TotalTrackCount,
    bool HasMoreTracks,
    PlaylistReference[] Playlists,
    int TotalPlaylistCount,
    bool HasMorePlaylists,
    UserReference[] Users,
    int TotalUserCount,
    bool HasMoreUsers,
    string? ErrorMessage
) : IPageSnapshot;
