using Cirrus.Playback.Primitives;
using SoundFlow.Abstracts;
using SoundFlow.Enums;
using SoundFlow.Utils;

namespace Cirrus.Playback.X;

/// <summary>
/// Thread-safe, zero-allocation (on audio thread) 10-band parametric equalizer modifier for SoundFlow.
/// </summary>
internal sealed class TenBandEqualizerModifier : SoundModifier
{
    /// <summary>
    /// Quality factor for 1-octave bandwidth: Q = sqrt(2^B) / (2^B - 1) = sqrt(2) for B = 1.
    /// </summary>
    private static readonly float OctaveQ = MathF.Sqrt(2f);

    private readonly int _sampleRate;
    private readonly float[] _currentGains = new float[AudioEqualizerPresets.BandCount];
    private float[]? _pendingGains;
    private BiquadFilter[][] _channelFilters = [];

    public override string Name { get; set; } = "Cirrus 10-Band Equalizer";

    public TenBandEqualizerModifier(int sampleRate, int initialChannels = 2)
    {
        _sampleRate = sampleRate;
        Enabled = false;
        EnsureChannelFilters(Math.Max(initialChannels, 1));
    }

    /// <summary>
    /// Applies an equalizer preset or custom 10-band gain curve (in dB).
    /// Safe to call from any thread while audio is rendering.
    /// </summary>
    public void ApplyEqualizer(string effectKey, double[]? customGains)
    {
        var resolved = AudioEqualizerPresets.ResolveGains(effectKey, customGains);
        var isFlat = AudioEqualizerPresets.IsFlat(resolved);
        var gainsFloat = new float[AudioEqualizerPresets.BandCount];
        for (var i = 0; i < AudioEqualizerPresets.BandCount; i++)
        {
            gainsFloat[i] = (float)resolved[i];
        }

        Volatile.Write(ref _pendingGains, gainsFloat);
        Enabled = !isFlat;
    }

    public override void Process(Span<float> buffer, int channels)
    {
        if (!Enabled || channels <= 0 || buffer.IsEmpty) return;

        EnsureChannelFilters(channels);
        ApplyPendingGainsIfNeeded();

        var channelFilters = _channelFilters;
        for (var i = 0; i < buffer.Length; i++)
        {
            var channel = i % channels;
            var filters = channelFilters[channel];
            var sample = buffer[i];
            for (var band = 0; band < filters.Length; band++)
            {
                sample = filters[band].Process(sample);
            }

            buffer[i] = sample;
        }
    }

    public override float ProcessSample(float sample, int channel)
    {
        if (!Enabled || channel < 0) return sample;

        EnsureChannelFilters(channel + 1);
        ApplyPendingGainsIfNeeded();

        var filters = _channelFilters[channel];
        for (var band = 0; band < filters.Length; band++)
        {
            sample = filters[band].Process(sample);
        }

        return sample;
    }

    private void ApplyPendingGainsIfNeeded()
    {
        var pending = Interlocked.Exchange(ref _pendingGains, null);
        if (pending is null) return;

        Array.Copy(pending, _currentGains, AudioEqualizerPresets.BandCount);
        UpdateAllChannelCoefficients();
    }

    private void EnsureChannelFilters(int channels)
    {
        if (_channelFilters.Length >= channels) return;

        var resized = new BiquadFilter[channels][];
        Array.Copy(_channelFilters, resized, _channelFilters.Length);
        for (var ch = _channelFilters.Length; ch < channels; ch++)
        {
            var bands = new BiquadFilter[AudioEqualizerPresets.BandCount];
            for (var b = 0; b < bands.Length; b++)
            {
                bands[b] = new BiquadFilter();
                UpdateFilter(bands[b], b, _currentGains[b]);
            }

            resized[ch] = bands;
        }

        _channelFilters = resized;
    }

    private void UpdateAllChannelCoefficients()
    {
        foreach (var bands in _channelFilters)
        {
            for (var b = 0; b < bands.Length; b++)
            {
                UpdateFilter(bands[b], b, _currentGains[b]);
            }
        }
    }

    private void UpdateFilter(BiquadFilter filter, int bandIndex, float gainDb)
    {
        var frequency = (float)AudioEqualizerPresets.FrequencyCenters[bandIndex];
        var maxFrequency = _sampleRate * 0.49f;
        if (frequency >= maxFrequency)
        {
            frequency = maxFrequency;
        }

        filter.Update(FilterType.Peaking, _sampleRate, frequency, OctaveQ, gainDb, 1f);
    }
}
