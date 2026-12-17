using Cirrus.Playback.Primitives;

namespace Cirrus.Playback.Darwin.SystemMediaControls;

/// <summary>
/// Flat, FFI-friendly snapshot of track metadata forwarded to the native Darwin media controls bridge.
/// </summary>
public sealed record SystemMediaTrackMetadata(
    ulong TrackId,
    string Title,
    string DisplayArtist,
    string DisplayAlbum,
    TimeSpan Duration,
    Uri? AlbumArtworkUri);

/// <summary>
/// Flat, FFI-friendly playback timeline snapshot forwarded to the native Darwin media controls bridge.
/// </summary>
public readonly record struct SystemMediaTimeline(
    TimeSpan Current,
    TimeSpan Total);

/// <summary>
/// Command receiver exposed to Swift so <c>MPRemoteCommandCenter</c> callbacks can forward
/// system media commands back into <see cref="DarwinSystemMediaControlsService"/>.
/// </summary>
public sealed class SystemMediaCommandDispatcher
{
    private readonly Action<SystemMediaCommand, TimeSpan?> _onCommand;

    internal SystemMediaCommandDispatcher(Action<SystemMediaCommand, TimeSpan?> onCommand)
    {
        _onCommand = onCommand;
    }

    /// <summary>
    /// Forwards an incoming media transport command from the operating system.
    /// </summary>
    /// <param name="command">The media command requested by the system.</param>
    /// <param name="requestedPosition">Optional seek target position when <paramref name="command"/> is <see cref="SystemMediaCommand.Seek"/>.</param>
    public void Dispatch(SystemMediaCommand command, TimeSpan? requestedPosition = null)
    {
        _onCommand(command, requestedPosition);
    }
}

/// <summary>
/// Native Darwin bridge contract implemented in Swift using <c>MediaPlayer</c>
/// (<c>MPNowPlayingInfoCenter</c> / <c>MPRemoteCommandCenter</c>).
/// </summary>
public interface ISystemMediaControlsBridge : IDisposable
{
    /// <summary>
    /// Attaches the command dispatcher used to forward remote media commands back to .NET.
    /// </summary>
    /// <param name="dispatcher">The dispatcher owned by <see cref="DarwinSystemMediaControlsService"/>.</param>
    void AttachCommandDispatcher(SystemMediaCommandDispatcher dispatcher);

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
    void UpdateTimeline(SystemMediaTimeline? position);

    /// <summary>
    /// Updates the track metadata shown by the OS.
    /// </summary>
    /// <param name="track">The current track metadata, or <see langword="null"/> to clear metadata.</param>
    void UpdateMetadata(SystemMediaTrackMetadata? track);

    /// <summary>
    /// Resets and disables the OS media controls session.
    /// </summary>
    void Reset();
}
