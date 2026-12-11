namespace Cirrus.Playback.EventArgs;

public class VolumeChangedEventArgs(double volume) : System.EventArgs
{
    public double Volume { get; } = volume;
}
