using Cirrus.Application.Primitives;

namespace Cirrus.Primitives;

/// <summary>
/// An <see cref="ITrackListSession"/> made of delegates, for a page with more than one track list,
/// or a session whose track list methods carry more than the track.
/// </summary>
public sealed class DelegateTrackList(
    Func<bool> playAll,
    Func<ulong, bool> playFromTrack,
    Func<ulong, CancellationToken, Task<bool>> playNextAsync,
    Func<ulong, CancellationToken, Task<bool>> playLastAsync
) : ITrackListSession
{
    public bool PlayAll() => playAll();

    public bool PlayFromTrack(ulong trackId) => playFromTrack(trackId);

    public Task<bool> PlayNextAsync(ulong trackId, CancellationToken cancellationToken = default) =>
        playNextAsync(trackId, cancellationToken);

    public Task<bool> PlayLastAsync(ulong trackId, CancellationToken cancellationToken = default) =>
        playLastAsync(trackId, cancellationToken);
}
