using System.Diagnostics;
using SoundFlow.Abstracts;

namespace Cirrus.Playback.X;

/// <summary>
/// Lock-free, zero-allocation (on the audio thread) master output fade-out modifier used to
/// ramp audio smoothly to silence before stopping the playback device on shutdown, preventing
/// audible DC-step pops and hardware tail artifacts.
/// </summary>
internal sealed class MasterFadeOutModifier : SoundModifier
{
    private const int StateUnity = 0;
    private const int StateFadingOut = 1;
    private const int StateMuted = 2;

    private readonly int _sampleRate;
    private int _state = StateUnity;
    private int _fadeTotalFrames;
    private int _fadeElapsedFrames;
    private long _mutedFramesRendered;

    public override string Name { get; set; } = "Cirrus Master Fade-Out";

    public MasterFadeOutModifier(int sampleRate)
    {
        _sampleRate = Math.Max(sampleRate, 1);
        Enabled = false;
    }

    /// <summary>
    /// Arms a smooth half-cosine fade-out from unity gain to silence over <paramref name="fadeDuration"/>.
    /// Safe to call from any thread while the audio callback is running.
    /// </summary>
    public void BeginFadeOut(TimeSpan fadeDuration)
    {
        var fadeFrames = Math.Max(1, (int)Math.Round(_sampleRate * Math.Max(0d, fadeDuration.TotalSeconds)));
        Volatile.Write(ref _fadeTotalFrames, fadeFrames);
        Volatile.Write(ref _fadeElapsedFrames, 0);
        Volatile.Write(ref _mutedFramesRendered, 0);
        Volatile.Write(ref _state, StateFadingOut);
        Enabled = true;
    }

    /// <summary>
    /// Blocks the calling thread up to <paramref name="timeout"/> until the fade-out completes and
    /// at least <paramref name="drainDuration"/> of silence has been rendered into the output device.
    /// </summary>
    public bool WaitForSilenceDrain(TimeSpan drainDuration, TimeSpan timeout)
    {
        var targetMutedFrames = Math.Max(1L, (long)Math.Round(_sampleRate * Math.Max(0d, drainDuration.TotalSeconds)));
        var startTimestamp = Stopwatch.GetTimestamp();

        while (true)
        {
            if (Volatile.Read(ref _state) == StateMuted &&
                Volatile.Read(ref _mutedFramesRendered) >= targetMutedFrames)
            {
                return true;
            }

            if (Stopwatch.GetElapsedTime(startTimestamp) >= timeout)
            {
                return false;
            }

            Thread.Sleep(4);
        }
    }

    public override void Process(Span<float> buffer, int channels)
    {
        if (channels <= 0 || buffer.IsEmpty) return;

        var state = Volatile.Read(ref _state);
        if (state == StateUnity) return;

        var frameCount = buffer.Length / channels;
        if (state == StateMuted)
        {
            buffer.Clear();
            if (frameCount > 0)
            {
                Interlocked.Add(ref _mutedFramesRendered, frameCount);
            }
            return;
        }

        var totalFrames = Math.Max(1, Volatile.Read(ref _fadeTotalFrames));
        var elapsed = Volatile.Read(ref _fadeElapsedFrames);
        var mutedFramesThisCall = 0;

        for (var frame = 0; frame < frameCount; frame++)
        {
            var offset = frame * channels;
            if (elapsed < totalFrames)
            {
                var progress = (float)(elapsed + 1) / totalFrames;
                var gain = 0.5f * (1f + MathF.Cos(MathF.PI * progress));
                for (var ch = 0; ch < channels; ch++)
                {
                    buffer[offset + ch] *= gain;
                }
                elapsed++;
            }
            else
            {
                buffer[offset..].Clear();
                mutedFramesThisCall = frameCount - frame;
                break;
            }
        }

        // Clear any trailing partial-frame samples if the buffer wasn't channel-aligned.
        var alignedSamples = frameCount * channels;
        if (alignedSamples < buffer.Length && elapsed >= totalFrames)
        {
            buffer[alignedSamples..].Clear();
        }

        Volatile.Write(ref _fadeElapsedFrames, elapsed);
        if (elapsed >= totalFrames)
        {
            Volatile.Write(ref _state, StateMuted);
            if (mutedFramesThisCall > 0)
            {
                Interlocked.Add(ref _mutedFramesRendered, mutedFramesThisCall);
            }
        }
    }

    public override float ProcessSample(float sample, int channel)
    {
        var state = Volatile.Read(ref _state);
        if (state == StateUnity) return sample;
        if (state == StateMuted) return 0f;

        var totalFrames = Math.Max(1, Volatile.Read(ref _fadeTotalFrames));
        var elapsed = Volatile.Read(ref _fadeElapsedFrames);
        if (elapsed >= totalFrames)
        {
            Volatile.Write(ref _state, StateMuted);
            return 0f;
        }

        var progress = (float)(elapsed + 1) / totalFrames;
        var gain = 0.5f * (1f + MathF.Cos(MathF.PI * progress));
        if (channel == 0)
        {
            Volatile.Write(ref _fadeElapsedFrames, elapsed + 1);
        }
        return sample * gain;
    }
}
