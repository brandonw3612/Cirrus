namespace Cirrus.Playback.EventArgs;

public class EqualizerChangedEventArgs(string effectKey, double[]? customEffect) : System.EventArgs
{
    public string EffectKey { get; } = effectKey;
    public double[]? CustomEffect { get; } = customEffect;
}
