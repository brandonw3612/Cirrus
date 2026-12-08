using Cirrus.Models.Business.Playback;
using Cirrus.Models.Shared.Track;
using Cirrus.Network;
using Cirrus.Playback.Primitives;

namespace Cirrus.Playback.X;

/// <summary>
/// Default <see cref="IAudioSourceResolver{TTrackIdentifier}"/> backed by the NetEase Cloud Music API client.
/// </summary>
internal sealed class NeteaseAudioSourceResolver : IAudioSourceResolver<ulong>
{
    public static NeteaseAudioSourceResolver Instance { get; } = new();

    public async Task<Uri?> ResolveAudioUriAsync(
        IAudioTrack<ulong> track,
        AudioQuality audioQuality,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var response = await Client.Track.GetAudioAsync(track.TrackId, audioQuality).ConfigureAwait(false);
        if (response.Audios.SingleOrDefault() is not { AudioUrl: { Length: > 0 } audioUrl })
        {
            return null;
        }

        return Uri.TryCreate(audioUrl, UriKind.Absolute, out var uri) ? uri : null;
    }
}
