using Cirrus.Application.Models;
using Cirrus.Application.Primitives;

namespace Cirrus.Application.Snapshots;

/// <summary>
/// Immutable snapshot representing the For You page: recommendations made for the signed-in user.
/// </summary>
/// <param name="IsSignedIn">Whether a user is signed in. Every section is empty when not.</param>
/// <param name="DailyMixTracks">Tracks recommended for today.</param>
/// <param name="DailyPlaylists">Playlists recommended for today.</param>
/// <param name="NewReleases">Latest releases of the subscribed artists, singles and albums alike, latest first.</param>
public sealed record ForYouSnapshot(
    bool IsLoading,
    bool IsSignedIn,
    TrackItem[] DailyMixTracks,
    RecommendedPlaylistItem[] DailyPlaylists,
    NewReleaseItem[] NewReleases,
    string? ErrorMessage
) : IPageSnapshot;