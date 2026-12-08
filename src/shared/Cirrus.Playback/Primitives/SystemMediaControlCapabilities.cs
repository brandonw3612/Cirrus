namespace Cirrus.Playback.Primitives;

/// <summary>
/// Describes which system media control actions are currently available.
/// </summary>
public readonly record struct SystemMediaControlCapabilities(
    bool IsEnabled = false,
    bool CanPlay = false,
    bool CanPause = false,
    bool CanStop = false,
    bool CanNext = false,
    bool CanPrevious = false,
    bool CanSeek = false)
{
    /// <summary>
    /// Capabilities representing a disabled media session.
    /// </summary>
    public static SystemMediaControlCapabilities Disabled { get; } = new();
}
