namespace Cirrus.Playback.EventArgs;

public class AudioOutputDeviceChangedEventArgs(string? deviceId) : System.EventArgs
{
    public string? DeviceId { get; } = deviceId;
}
