using Cirrus.Models.Business.Playback;
using Cirrus.Playback.EventArgs;

namespace Cirrus.Playback.Primitives;

/// <summary>
/// Cross-platform abstraction for OS-level media transport controls and Now Playing metadata
/// (e.g. Windows SMTC, macOS MPNowPlayingInfoCenter / MPRemoteCommandCenter, Linux MPRIS).
/// </summary>
/// <typeparam name="TTrackIdentifier">Non-nullable type of the identifier of the audio track.</typeparam>
public interface ISystemMediaControlsService<TTrackIdentifier> : IDisposable
    where TTrackIdentifier : notnull
{
    /// <summary>
    /// Raised when the operating system or a hardware media key issues a playback command.
    /// </summary>
    event EventHandler<SystemMediaCommandEventArgs>? CommandReceived;

    /// <summary>
    /// Updates which playback transport actions are currently enabled.
    /// </summary>
    /// <param name="capabilities">Current transport capabilities.</param>
    void UpdateCapabilities(SystemMediaControlCapabilities capabilities);

    /// <summary>
    /// Updates the current playback status displayed by the OS media controls.
    /// </summary>
    /// <param name="status">Current playback status.</param>
    void UpdatePlaybackStatus(SystemMediaPlaybackStatus status);

    /// <summary>
    /// Updates the playback timeline (current position and total duration).
    /// </summary>
    /// <param name="position">Current and total playback duration, or <see langword="null"/> if inactive.</param>
    void UpdateTimeline((TimeSpan Current, TimeSpan Total)? position);

    /// <summary>
    /// Updates the track metadata (title, artist, album, artwork, etc.) shown by the OS.
    /// </summary>
    /// <param name="track">The current track, or <see langword="null"/> to clear metadata.</param>
    void UpdateMetadata(IAudioTrack<TTrackIdentifier>? track);

    /// <summary>
    /// Resets and disables the OS media controls session.
    /// </summary>
    void Reset();
}
