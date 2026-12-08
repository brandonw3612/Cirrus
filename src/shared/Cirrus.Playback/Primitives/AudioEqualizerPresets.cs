using System.Collections.ObjectModel;

namespace Cirrus.Playback.Primitives;

/// <summary>
/// Cross-platform 10-band equalizer frequencies and preset gain definitions (in dB).
/// </summary>
public static class AudioEqualizerPresets
{
    /// <summary>
    /// Number of bands supported by the equalizer.
    /// </summary>
    public const int BandCount = 10;

    /// <summary>
    /// Maximum absolute gain in decibels (+/-12 dB).
    /// </summary>
    public const double MaxGainAbsolute = 12d;

    /// <summary>
    /// Standard ISO 10-band octave center frequencies in Hz.
    /// </summary>
    public static readonly double[] FrequencyCenters =
        [32d, 64d, 125d, 250d, 500d, 1000d, 2000d, 4000d, 8000d, 16000d];

    /// <summary>
    /// Equalizer preset gains (in dB) keyed by preset identifier.
    /// </summary>
    public static readonly ReadOnlyDictionary<string, double[]> PresetGains = new(new Dictionary<string, double[]>
    {
        ["Off"] = [+0.00, +0.00, +0.00, +0.00, +0.00, +0.00, +0.00, +0.00, +0.00, +0.00],
        ["Acoustic"] = [+5.00, +4.90, +3.95, +1.05, +2.15, +1.75, +3.50, +4.10, +3.55, +2.15],
        ["BassBooster"] = [+5.50, +4.25, +3.50, +2.50, +1.25, +0.00, +0.00, +0.00, +0.00, +0.00],
        ["BassReducer"] = [-5.50, -4.25, -3.50, -2.50, -1.25, +0.00, +0.00, +0.00, +0.00, +0.00],
        ["Classical"] = [+4.75, +3.75, +3.00, +2.50, -1.50, -1.50, +0.00, +2.25, +3.25, +3.75],
        ["Dance"] = [+3.57, +6.55, +4.99, +0.00, +1.92, +3.65, +5.15, +4.54, +3.59, +0.00],
        ["Deep"] = [+4.95, +3.55, +1.75, +1.00, +2.85, +2.50, +1.45, -2.15, -3.55, -4.60],
        ["Electronic"] = [+4.25, +3.80, +1.20, +0.00, -2.15, +2.25, +0.85, +1.25, +3.95, +4.80],
        ["HipHop"] = [+5.00, +4.25, +1.50, +3.00, -1.00, -1.00, +1.50, -0.50, +2.00, +3.00],
        ["Jazz"] = [+4.00, +3.00, +1.50, +2.25, -1.50, -1.50, +0.00, +1.50, +3.00, +3.75],
        ["Latin"] = [+4.50, +3.00, +0.00, +0.00, -1.50, -1.50, -1.50, +0.00, +3.00, +4.50],
        ["Loudness"] = [+6.00, +4.00, +0.00, +0.00, -2.00, +0.00, -1.00, -5.00, +5.00, +1.00],
        ["Lounge"] = [-3.00, -1.50, -0.50, +1.50, +4.00, +2.50, +0.00, -1.50, +2.00, +1.00],
        ["Piano"] = [+3.00, +2.00, +0.00, +2.50, +3.00, +1.50, +3.50, +4.50, +3.00, +3.50],
        ["Pop"] = [-1.50, -1.00, +0.00, +2.00, +4.00, +4.00, +2.00, +0.00, -1.00, -1.50],
        ["RNB"] = [+2.62, +6.92, +5.65, +1.33, -2.19, -1.50, +2.32, +2.65, +3.00, +3.75],
        ["Rock"] = [+5.00, +4.00, +3.00, +1.50, -0.50, -1.00, +0.50, +2.50, +3.50, +4.50],
        ["SmallSpeakers"] = [+5.50, +4.25, +3.50, +2.50, +1.25, +0.00, -1.25, -2.50, -3.50, -4.25],
        ["SpokenWord"] = [-3.46, -0.47, +0.00, +0.69, +3.46, +4.61, +4.84, +4.28, +2.54, +0.00],
        ["TrebleBooster"] = [+0.00, +0.00, +0.00, +0.00, +0.00, +1.25, +2.50, +3.50, +4.25, +5.50],
        ["TrebleReducer"] = [+0.00, +0.00, +0.00, +0.00, +0.00, -1.25, -2.50, -3.50, -4.25, -5.50],
        ["VocalBooster"] = [-1.50, -3.00, -3.00, +1.50, +3.75, +3.75, +3.00, +1.50, +0.00, -1.50],
    });

    /// <summary>
    /// Resolves the 10-band gain values (in dB, clamped to [-12, +12]) for the given effect key and optional custom gains.
    /// </summary>
    /// <param name="effectKey">Preset name or <c>"Custom"</c>.</param>
    /// <param name="customGains">Optional 10-element custom gains array in dB.</param>
    /// <returns>A 10-element array of gain values in decibels.</returns>
    public static double[] ResolveGains(string effectKey, double[]? customGains)
    {
        double[] source;
        if (PresetGains.TryGetValue(effectKey, out var preset))
        {
            source = preset;
        }
        else if (effectKey is "Custom" && customGains is { Length: BandCount })
        {
            source = customGains;
        }
        else
        {
            source = PresetGains["Off"];
        }

        var result = new double[BandCount];
        for (var i = 0; i < BandCount; i++)
        {
            result[i] = Math.Clamp(source[i], -MaxGainAbsolute, MaxGainAbsolute);
        }

        return result;
    }

    /// <summary>
    /// Returns whether all band gains are effectively flat (0 dB).
    /// </summary>
    public static bool IsFlat(ReadOnlySpan<double> gains)
    {
        foreach (var gain in gains)
        {
            if (Math.Abs(gain) > 1e-4d) return false;
        }

        return true;
    }
}
