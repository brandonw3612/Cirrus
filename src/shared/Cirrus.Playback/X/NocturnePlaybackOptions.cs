using SoundFlow.Backends.MiniAudio.Enums;
using SoundFlow.Interfaces;
using SoundFlow.Structs;

namespace Cirrus.Playback.X;

/// <summary>
/// Optional configuration for <see cref="NocturnePlaybackService"/>.
/// </summary>
public sealed class NocturnePlaybackOptions
{
    /// <summary>
    /// Output audio format used by the SoundFlow playback device and decoders.
    /// Defaults to <see cref="AudioFormat.DvdHq"/> (48 kHz, 32-bit float, stereo).
    /// </summary>
    public AudioFormat AudioFormat { get; init; } = AudioFormat.DvdHq;

    /// <summary>
    /// Optional ordered list of MiniAudio backends to prefer during initialization.
    /// When <see langword="null"/>, MiniAudio probes platform defaults automatically.
    /// </summary>
    public IReadOnlyList<MiniAudioBackend>? BackendPriority { get; init; }

    /// <summary>
    /// Additional SoundFlow codec factories (e.g. FFmpeg) to register on the audio engine.
    /// </summary>
    public IReadOnlyList<ICodecFactory>? CodecFactories { get; init; }

    /// <summary>
    /// Optional externally managed <see cref="HttpClient"/> used to download remote audio streams.
    /// When <see langword="null"/>, <see cref="NocturnePlaybackService"/> creates and owns an internal instance.
    /// </summary>
    public HttpClient? HttpClient { get; init; }

    /// <summary>
    /// Maximum number of detached audio nodes kept warm in the LRU cache.
    /// Minimum effective value is 3. Defaults to 5.
    /// </summary>
    public int NodeCacheCapacity { get; init; } = 5;

    /// <summary>
    /// Maximum audio stream size (in bytes) kept in memory before spilling over to a temporary
    /// auto-deleted file on disk. Defaults to 16 MiB.
    /// </summary>
    public long InMemoryStreamThresholdBytes { get; init; } = 16L * 1024 * 1024;
}
