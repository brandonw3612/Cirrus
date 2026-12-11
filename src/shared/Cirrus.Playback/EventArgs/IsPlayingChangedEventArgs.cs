namespace Cirrus.Playback.EventArgs;

public class IsPlayingChangedEventArgs(bool? isPlaying) : System.EventArgs
{
    public bool? IsPlaying { get; } = isPlaying;
}
