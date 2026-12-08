namespace Cirrus.Playback.Primitives;

/// <summary>
/// Cross-platform abstraction for monitoring OS-level audio output device changes
/// (e.g. Windows <c>MediaDevice.DefaultAudioRenderDeviceChanged</c>,
/// macOS CoreAudio <c>kAudioHardwarePropertyDefaultOutputDevice</c>,
/// or Linux PulseAudio/PipeWire notifications).
/// </summary>
public interface ISystemAudioDeviceMonitor : IDisposable
{
    /// <summary>
    /// Raised when the operating system's default audio playback output device changes.
    /// </summary>
    event EventHandler? DefaultOutputDeviceChanged;
}
