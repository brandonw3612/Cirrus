namespace Cirrus.Playback.Primitives;

/// <summary>
/// Platform-agnostic playback status reported to system media controls
/// (e.g. Windows SMTC, macOS MPNowPlayingInfoCenter, Linux MPRIS).
/// </summary>
public enum SystemMediaPlaybackStatus
{
    /// <summary>
    /// Playback is stopped or no active media session exists.
    /// </summary>
    Stopped,

    /// <summary>
    /// Media is actively playing.
    /// </summary>
    Playing,

    /// <summary>
    /// Media is paused.
    /// </summary>
    Paused,

    /// <summary>
    /// Media is buffering or loading.
    /// </summary>
    Buffering
}
