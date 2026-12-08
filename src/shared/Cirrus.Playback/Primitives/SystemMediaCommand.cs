namespace Cirrus.Playback.Primitives;

/// <summary>
/// Platform-agnostic media transport command issued by the operating system
/// or external media controllers.
/// </summary>
public enum SystemMediaCommand
{
    /// <summary>
    /// Start or resume playback.
    /// </summary>
    Play,

    /// <summary>
    /// Pause playback.
    /// </summary>
    Pause,

    /// <summary>
    /// Toggle between playing and paused states.
    /// </summary>
    TogglePlayPause,

    /// <summary>
    /// Stop playback and reset the current session.
    /// </summary>
    Stop,

    /// <summary>
    /// Switch to the previous track (or restart the current track).
    /// </summary>
    Previous,

    /// <summary>
    /// Switch to the next track.
    /// </summary>
    Next,

    /// <summary>
    /// Seek to a specific playback position.
    /// </summary>
    Seek
}
