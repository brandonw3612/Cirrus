using Cirrus.Application.Models;

namespace Cirrus.Application.Snapshots;

/// <summary>
/// Immutable snapshot representing the signed-in user's personal library shortcuts.
/// </summary>
/// <param name="LikedPlaylist">The user's own "liked tracks" playlist, if known.</param>
/// <param name="QuickAccessPlaylists">
/// The user's created and subscribed playlists in library order, excluding <paramref name="LikedPlaylist"/>,
/// capped at <see cref="Controllers.LibraryController.QuickAccessPlaylistLimit"/> items.
/// </param>
/// <param name="IsLoading">Whether the library is being refreshed.</param>
/// <param name="LikedTracksRevision">
/// Changes whenever the set of liked tracks changes. Query individual tracks with
/// <see cref="Controllers.LibraryController.IsTrackLiked"/>; the set itself is not part of the snapshot
/// because it can hold thousands of entries.
/// </param>
public sealed record LibrarySnapshot(
    PlaylistReference? LikedPlaylist,
    PlaylistReference[] QuickAccessPlaylists,
    bool IsLoading,
    int LikedTracksRevision
);
