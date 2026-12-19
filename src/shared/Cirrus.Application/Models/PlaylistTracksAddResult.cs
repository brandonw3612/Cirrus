namespace Cirrus.Application.Models;

/// <summary>
/// Outcome of <see cref="Controllers.LibraryController.AddTracksToPlaylistAsync"/>.
/// </summary>
public enum PlaylistTracksAddResult
{
    /// <summary>
    /// The tracks were added to the playlist.
    /// </summary>
    Added,
    /// <summary>
    /// The tracks are already in the playlist, so it was left unchanged.
    /// </summary>
    AlreadyInPlaylist,
    /// <summary>
    /// No user is signed in.
    /// </summary>
    SignedOut,
    /// <summary>
    /// The server rejected the change.
    /// </summary>
    Rejected
}
