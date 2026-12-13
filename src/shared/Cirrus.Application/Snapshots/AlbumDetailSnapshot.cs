using Cirrus.Application.Models;
using Cirrus.Application.Primitives;

namespace Cirrus.Application.Snapshots;

/// <summary>
/// Immutable snapshot representing the current state of an album detail page.
/// </summary>
public sealed record AlbumDetailSnapshot(
    ulong AlbumId,
    bool IsLoading,
    bool IsLoadingTracks,
    bool IsSubscribable,
    bool IsSubscribed,
    bool IsMultiDisc,
    AlbumMetadata? Album,
    AlbumDiscGroup[] Discs,
    double TotalDurationMilliseconds,
    ArtistReference[] FeaturedArtists,
    string? ErrorMessage
) : IPageSnapshot;
