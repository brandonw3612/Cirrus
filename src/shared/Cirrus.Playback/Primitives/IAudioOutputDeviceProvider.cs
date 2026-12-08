namespace Cirrus.Playback.Primitives;

/// <summary>
/// Cross-platform interface for enumerating and switching audio output devices at runtime.
/// </summary>
public interface IAudioOutputDeviceProvider
{
    /// <summary>
    /// Refreshes and returns the currently available audio playback output devices.
    /// </summary>
    IReadOnlyList<AudioOutputDeviceInfo> GetAvailableOutputDevices();

    /// <summary>
    /// Switches the active audio output device without restarting playback.
    /// Passing <see langword="null"/> or <c>"Default"</c> switches to the system default output device.
    /// </summary>
    /// <param name="deviceId">Target device identifier, or <see langword="null"/> / <c>"Default"</c> for the system default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><see langword="true"/> if the switch succeeded; otherwise <see langword="false"/>.</returns>
    Task<bool> SwitchOutputDeviceAsync(string? deviceId, CancellationToken cancellationToken = default);
}
