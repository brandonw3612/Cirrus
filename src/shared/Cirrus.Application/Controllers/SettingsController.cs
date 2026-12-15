using System.Net;
using Cirrus.Application.Snapshots;
using Cirrus.Base.Services;
using Cirrus.Models.Business.Network;
using Cirrus.Models.Shared.Track;
using Cirrus.Network;
using Cirrus.Playback.Primitives;

namespace Cirrus.Application.Controllers;

/// <summary>
/// Application-layer controller for cross-platform playback and network settings.
/// Keeps persisted preferences, runtime <see cref="Client"/> / <see cref="IPlaybackService{TTrackIdentifier}"/>
/// configuration, and account-dependent audio quality capabilities in sync.
/// </summary>
public sealed class SettingsController
{
    private static readonly Lock InstanceLock = new();

    public const double MinAudioCrossfadeDuration = 3d;
    public const double MaxAudioCrossfadeDuration = 12d;

    private const string DefaultIpFixAddress = "36.36.12.12";

    public static SettingsController Current
    {
        get
        {
            lock (InstanceLock)
            {
                field ??= new SettingsController();
                return field;
            }
        }
    }

    private readonly Lock _stateLock = new();
    private readonly AccountController _account = AccountController.Current;

    private SettingsSnapshot _state;

    private SettingsController()
    {
        _account.SnapshotChanged += OnAccountSnapshotChanged;
        _state = BuildState(_account.Snapshot);
    }

    /// <summary>
    /// Gets the latest immutable snapshot of cross-platform playback and network settings.
    /// </summary>
    public SettingsSnapshot State
    {
        get
        {
            var refreshed = BuildState(_account.Snapshot);
            lock (_stateLock)
            {
                _state = refreshed;
                return _state;
            }
        }
    }

    /// <summary>
    /// Raised whenever any playback setting, network setting, or available audio quality list changes.
    /// </summary>
    public event EventHandler<SettingsSnapshot>? StateChanged;

    /// <summary>
    /// Updates the preferred playback audio quality.
    /// </summary>
    public void SetAudioQuality(AudioQuality quality)
    {
        if (ServicesProvider.GetService<IPlaybackService<ulong>>() is { } playbackService)
        {
            playbackService.AudioQuality = quality;
        }
        else if (UserPreferenceService.GetService() is { } preferences)
        {
            preferences.Playback.AudioQuality = quality;
        }

        PublishState();
    }

    /// <summary>
    /// Enables or disables direct track switching (skipping immediately without rewinding/pausing).
    /// </summary>
    public void SetDirectSwitchEnabled(bool enabled)
    {
        if (ServicesProvider.GetService<IPlaybackService<ulong>>() is { } playbackService)
        {
            playbackService.IsDirectSwitchEnabled = enabled;
        }
        else if (UserPreferenceService.GetService() is { } preferences)
        {
            preferences.Playback.IsDirectSwitchEnabled = enabled;
        }

        PublishState();
    }

    /// <summary>
    /// Enables or disables audio crossfade between consecutive tracks.
    /// </summary>
    public void SetAudioCrossfadeEnabled(bool enabled)
    {
        if (ServicesProvider.GetService<IPlaybackService<ulong>>() is { } playbackService)
        {
            playbackService.IsAudioCrossfadeEnabled = enabled;
        }
        else if (UserPreferenceService.GetService() is { } preferences)
        {
            preferences.Playback.IsAudioCrossfadeEnabled = enabled;
        }

        PublishState();
    }

    /// <summary>
    /// Sets the audio crossfade duration in seconds, clamped to [<see cref="MinAudioCrossfadeDuration"/>, <see cref="MaxAudioCrossfadeDuration"/>].
    /// </summary>
    public void SetAudioCrossfadeDuration(double durationSeconds)
    {
        var clamped = Math.Clamp(durationSeconds, MinAudioCrossfadeDuration, MaxAudioCrossfadeDuration);

        if (ServicesProvider.GetService<IPlaybackService<ulong>>() is { } playbackService)
        {
            playbackService.AudioCrossfadeDuration = clamped;
        }
        else if (UserPreferenceService.GetService() is { } preferences)
        {
            preferences.Playback.AudioCrossfadeDuration = clamped;
        }

        PublishState();
    }

    /// <summary>
    /// Enables or disables the built-in NetEase IP fix header for restricted network environments.
    /// </summary>
    public void SetIpFixEnabled(bool enabled)
    {
        var value = enabled ? DefaultIpFixAddress : null;
        try
        {
            Client.IpFix = value;
        }
        catch (InvalidOperationException)
        {
            // Client not yet initialized; persist so Client.Initialize() picks it up.
            if (UserPreferenceService.GetService() is { } preferences)
            {
                preferences.Network.IpFix = value;
            }
        }

        PublishState();
    }

    /// <summary>
    /// Enables or disables HTTP fallback for API requests and applies it immediately.
    /// </summary>
    public void SetHttpFallbackEnabled(bool enabled)
    {
        if (UserPreferenceService.GetService() is { } preferences)
        {
            preferences.Network.IsHttpFallbackEnabled = enabled;
        }

        Network.Api.Constants.Protocol = enabled ? "http" : "https";
        PublishState();
    }

    /// <summary>
    /// Validates whether <paramref name="host"/> is a syntactically valid hostname, IPv4, or IPv6 address.
    /// </summary>
    public static bool IsValidProxyHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host)) return false;
        var trimmed = host.Trim();
        if (trimmed.Contains('/') || trimmed.Contains('\\') || trimmed.Any(char.IsWhiteSpace))
        {
            return false;
        }

        var hostType = Uri.CheckHostName(trimmed);
        return hostType is UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6;
    }

    /// <summary>
    /// Validates whether <paramref name="port"/> is within the valid TCP port range (1–65535).
    /// </summary>
    public static bool IsValidProxyPort(int port) => port is >= 1 and <= 65535;

    /// <summary>
    /// Validates, persists, and immediately applies network proxy settings to <see cref="Client.Proxy"/>.
    /// </summary>
    /// <returns><see langword="false"/> if <paramref name="mode"/> is <see cref="ProxyMode.CustomProxy"/> and the host or port is invalid.</returns>
    public bool TryApplyNetworkProxy(ProxyMode mode, string? customHost, int? customPort)
    {
        string? normalizedHost = null;
        int normalizedPort = 0;

        if (mode == ProxyMode.CustomProxy)
        {
            if (!IsValidProxyHost(customHost) || customPort is not { } port || !IsValidProxyPort(port))
            {
                return false;
            }

            normalizedHost = customHost!.Trim();
            normalizedPort = port;
        }

        if (UserPreferenceService.GetService() is { } preferences)
        {
            if (mode == ProxyMode.CustomProxy)
            {
                preferences.Network.CustomProxyHost = normalizedHost;
                preferences.Network.CustomProxyPort = normalizedPort;
            }

            preferences.Network.ProxyMode = mode;
        }

        try
        {
            Client.Proxy = mode switch
            {
                ProxyMode.SystemProxy => HttpClient.DefaultProxy,
                ProxyMode.CustomProxy => new WebProxy(normalizedHost!, normalizedPort),
                _ => null
            };
        }
        catch (InvalidOperationException)
        {
            // Client not yet initialized; persisted preferences will be applied on Client.Initialize().
        }

        PublishState();
        return true;
    }

    private void OnAccountSnapshotChanged(object? sender, AccountSnapshot account) => PublishState(account);

    private void PublishState(AccountSnapshot? accountOverride = null)
    {
        var snapshot = BuildState(accountOverride ?? _account.Snapshot);
        bool changed;
        lock (_stateLock)
        {
            changed = !EqualityComparer<SettingsSnapshot>.Default.Equals(_state, snapshot);
            _state = snapshot;
        }

        if (changed)
        {
            StateChanged?.Invoke(this, snapshot);
        }
    }

    private static SettingsSnapshot BuildState(AccountSnapshot account)
    {
        var preferences = UserPreferenceService.GetService();
        var playbackService = ServicesProvider.GetService<IPlaybackService<ulong>>();

        var audioQuality = playbackService?.AudioQuality
            ?? preferences?.Playback.AudioQuality
            ?? AudioQuality.Higher;
        var isDirectSwitchEnabled = playbackService?.IsDirectSwitchEnabled
            ?? preferences?.Playback.IsDirectSwitchEnabled
            ?? false;
        var isAudioCrossfadeEnabled = playbackService?.IsAudioCrossfadeEnabled
            ?? preferences?.Playback.IsAudioCrossfadeEnabled
            ?? true;
        var audioCrossfadeDuration = Math.Clamp(
            playbackService?.AudioCrossfadeDuration
                ?? preferences?.Playback.AudioCrossfadeDuration
                ?? 6d,
            MinAudioCrossfadeDuration,
            MaxAudioCrossfadeDuration
        );

        var proxyMode = preferences?.Network.ProxyMode ?? ProxyMode.NoProxy;
        var customProxyHost = preferences?.Network.CustomProxyHost ?? string.Empty;
        var customProxyPort = preferences?.Network.CustomProxyPort;
        var isHttpFallbackEnabled = preferences?.Network.IsHttpFallbackEnabled ?? false;

        bool isIpFixEnabled;
        try
        {
            isIpFixEnabled = !string.IsNullOrWhiteSpace(Client.IpFix);
        }
        catch (InvalidOperationException)
        {
            isIpFixEnabled = !string.IsNullOrWhiteSpace(preferences?.Network.IpFix);
        }

        return new SettingsSnapshot(
            AudioQuality: audioQuality,
            AvailableAudioQualities: BuildAvailableAudioQualities(account),
            IsDirectSwitchEnabled: isDirectSwitchEnabled,
            IsAudioCrossfadeEnabled: isAudioCrossfadeEnabled,
            AudioCrossfadeDuration: audioCrossfadeDuration,
            ProxyMode: proxyMode,
            CustomProxyHost: customProxyHost,
            CustomProxyPort: customProxyPort,
            IsIpFixEnabled: isIpFixEnabled,
            IsHttpFallbackEnabled: isHttpFallbackEnabled
        );
    }

    private static AudioQuality[] BuildAvailableAudioQualities(AccountSnapshot account)
    {
        List<AudioQuality> qualities = [AudioQuality.Standard, AudioQuality.Higher];
        if (account.User is not null)
        {
            if (account.CanUseLosslessAudio)
            {
                qualities.Add(AudioQuality.Lossless);
                qualities.Add(AudioQuality.HiRes);
                qualities.Add(AudioQuality.Spatial);
            }

            if (account.CanUseMasterAudio)
            {
                qualities.Add(AudioQuality.Surround);
                qualities.Add(AudioQuality.Master);
            }
        }

        return qualities.ToArray();
    }
}
