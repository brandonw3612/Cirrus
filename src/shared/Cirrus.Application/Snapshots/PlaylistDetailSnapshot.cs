using Cirrus.Application.Models;
using Cirrus.Application.Primitives;

namespace Cirrus.Application.Snapshots;

/// <summary>
/// Immutable snapshot representing the current state of a playlist detail page.
/// </summary>
public sealed record PlaylistDetailSnapshot(
    ulong PlaylistId,
    bool IsLoading,
    bool IsLoadingTracks,
    bool IsPersonalLikelist,
    bool IsIntelligentListSupported,
    bool IsSubscribable,
    bool IsSubscribed,
    bool CanRemoveTracks,
    PlaylistMetadata? Playlist,
    TrackItem[] Tracks,
    double TotalDurationMilliseconds,
    ArtistReference[] FeaturedArtists,
    string? ErrorMessage
) : IPageSnapshot;
