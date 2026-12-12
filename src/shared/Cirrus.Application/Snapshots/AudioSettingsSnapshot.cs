using Cirrus.Application.Models;

namespace Cirrus.Application.Snapshots;

/// <summary>
/// Immutable snapshot representing the current equalizer and audio output device settings.
/// </summary>
public sealed record AudioSettingsSnapshot(
    string EqualizerPresetKey,
    string[] AvailableEqualizerPresetKeys,
    double[] EqualizerBandFrequencies,
    double[] EqualizerBandGains,
    double EqualizerMaxGainAbsolute,
    bool CanSelectOutputDevice,
    bool IsSwitchingOutputDevice,
    string? SelectedOutputDeviceId,
    AudioOutputDeviceOption[] AvailableOutputDevices
);
