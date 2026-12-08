using Cirrus.Models.Business.Playback;
using Cirrus.Models.Shared.Track;

namespace Cirrus.Playback.Primitives;

/// <summary>
/// Resolves a playable audio stream URI for a given track and requested audio quality.
/// </summary>
/// <typeparam name="TTrackIdentifier">Non-nullable type of the identifier of the audio track.</typeparam>
public interface IAudioSourceResolver<in TTrackIdentifier>
    where TTrackIdentifier : notnull
{
    /// <summary>
    /// Resolves the audio URI (e.g. HTTP(S) stream or local file URI) for the specified track.
    /// </summary>
    /// <param name="track">The track to resolve.</param>
    /// <param name="audioQuality">Preferred audio quality.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The resolved audio URI, or <see langword="null"/> if unavailable.</returns>
    Task<Uri?> ResolveAudioUriAsync(
        IAudioTrack<TTrackIdentifier> track,
        AudioQuality audioQuality,
        CancellationToken cancellationToken = default);
}
