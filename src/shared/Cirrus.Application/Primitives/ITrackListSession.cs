namespace Cirrus.Application.Primitives;

/// <summary>
/// A page session that shows a playable list of tracks and plays them by track ID,
/// so UI layers can wire track rows and their menus without holding the tracks themselves.
/// </summary>
public interface ITrackListSession
{
    /// <summary>
    /// Plays the whole list from its first track.
    /// </summary>
    /// <returns><see langword="false"/> if the list is empty.</returns>
    bool PlayAll();

    /// <summary>
    /// Plays the whole list, starting at the specified track.
    /// Starts from the first track if the list does not contain it.
    /// </summary>
    /// <returns><see langword="false"/> if the list is empty.</returns>
    bool PlayFromTrack(ulong trackId);

    /// <summary>
    /// Inserts the specified track of the list to play next.
    /// </summary>
    /// <returns><see langword="false"/> if the list does not contain the track or it could not be enqueued.</returns>
    Task<bool> PlayNextAsync(ulong trackId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Appends the specified track of the list to the end of the playback queue.
    /// </summary>
    /// <returns><see langword="false"/> if the list does not contain the track or it could not be enqueued.</returns>
    Task<bool> PlayLastAsync(ulong trackId, CancellationToken cancellationToken = default);
}
