using Cirrus.Playback.Primitives;

namespace Cirrus.Playback.EventArgs;

/// <summary>
/// Event arguments for incoming commands from an <see cref="ISystemMediaControlsService{TTrackIdentifier}"/>.
/// </summary>
public sealed class SystemMediaCommandEventArgs : System.EventArgs
{
    /// <summary>
    /// The media command requested by the system.
    /// </summary>
    public SystemMediaCommand Command { get; }

    /// <summary>
    /// Target playback position when <see cref="Command"/> is <see cref="SystemMediaCommand.Seek"/>.
    /// </summary>
    public TimeSpan? RequestedPosition { get; }

    /// <summary>
    /// Constructs a new <see cref="SystemMediaCommandEventArgs"/> instance.
    /// </summary>
    /// <param name="command">The media command requested by the system.</param>
    /// <param name="requestedPosition">Optional seek position for <see cref="SystemMediaCommand.Seek"/>.</param>
    public SystemMediaCommandEventArgs(SystemMediaCommand command, TimeSpan? requestedPosition = null)
    {
        Command = command;
        RequestedPosition = requestedPosition;
    }
}
