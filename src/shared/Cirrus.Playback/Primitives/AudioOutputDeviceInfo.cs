namespace Cirrus.Playback.Primitives;

/// <summary>
/// Platform-agnostic descriptor for an audio playback output device.
/// </summary>
/// <param name="Id">Stable device identifier used for persistence and selection.</param>
/// <param name="Name">Human-readable display name of the audio device.</param>
/// <param name="IsDefault">Whether this device is currently the operating system's default output device.</param>
public sealed record AudioOutputDeviceInfo(string Id, string Name, bool IsDefault);
