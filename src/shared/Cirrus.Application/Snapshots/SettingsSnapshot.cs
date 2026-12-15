using Cirrus.Models.Business.Network;
using Cirrus.Models.Shared.Track;

namespace Cirrus.Application.Snapshots;

/// <summary>
/// Immutable snapshot of cross-platform playback and network application settings.
/// </summary>
public sealed record SettingsSnapshot(
    AudioQuality AudioQuality,
    AudioQuality[] AvailableAudioQualities,
    bool IsDirectSwitchEnabled,
    bool IsAudioCrossfadeEnabled,
    double AudioCrossfadeDuration,
    ProxyMode ProxyMode,
    string CustomProxyHost,
    int? CustomProxyPort,
    bool IsIpFixEnabled,
    bool IsHttpFallbackEnabled
)
{
    public bool Equals(SettingsSnapshot? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is null) return false;
        return AudioQuality == other.AudioQuality
            && AvailableAudioQualities.SequenceEqual(other.AvailableAudioQualities)
            && IsDirectSwitchEnabled == other.IsDirectSwitchEnabled
            && IsAudioCrossfadeEnabled == other.IsAudioCrossfadeEnabled
            && AudioCrossfadeDuration.Equals(other.AudioCrossfadeDuration)
            && ProxyMode == other.ProxyMode
            && CustomProxyHost == other.CustomProxyHost
            && CustomProxyPort == other.CustomProxyPort
            && IsIpFixEnabled == other.IsIpFixEnabled
            && IsHttpFallbackEnabled == other.IsHttpFallbackEnabled;
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(AudioQuality);
        foreach (var quality in AvailableAudioQualities)
        {
            hash.Add(quality);
        }
        hash.Add(IsDirectSwitchEnabled);
        hash.Add(IsAudioCrossfadeEnabled);
        hash.Add(AudioCrossfadeDuration);
        hash.Add(ProxyMode);
        hash.Add(CustomProxyHost);
        hash.Add(CustomProxyPort);
        hash.Add(IsIpFixEnabled);
        hash.Add(IsHttpFallbackEnabled);
        return hash.ToHashCode();
    }
}
