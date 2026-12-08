using Cirrus.Models.Business.Playback;

namespace Cirrus.Playback.EventArgs;

public class PlaybackModeChangedEventArgs(PlaybackMode old, PlaybackMode @new) : System.EventArgs
{
    /// <summary>
    /// The previous playback mode before the change occurred.
    /// </summary>
    public PlaybackMode Old { get; } = old;
    
    /// <summary>
    /// The new playback mode after the change occurred.
    /// </summary>
    public PlaybackMode New { get; } = @new;
}