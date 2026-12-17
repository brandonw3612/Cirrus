using Cirrus.Playback.Primitives;
using Cirrus.Playback.X.EventArgs;
using SoundFlow.Abstracts;
using SoundFlow.Abstracts.Devices;
using SoundFlow.Backends.MiniAudio;
using SoundFlow.Components;
using SoundFlow.Enums;
using SoundFlow.Interfaces;
using SoundFlow.Structs;

namespace Cirrus.Playback.X;

/// <summary>
/// Manages the SoundFlow <see cref="MiniAudioEngine"/>, active <see cref="AudioPlaybackDevice"/>,
/// 10-band equalizer modifier, dual-node crossfade pipeline, device switching, and position monitor.
/// </summary>
internal sealed class SoundFlowAudioController : IDisposable
{
    private static readonly TimeSpan ShutdownFadeDuration = TimeSpan.FromMilliseconds(60);
    private static readonly TimeSpan ShutdownSilenceDrainDuration = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan ShutdownFadeTimeout = TimeSpan.FromMilliseconds(400);

    private readonly Lock _deviceLock = new();
    private readonly Lock _monitorLock = new();
    private readonly TenBandEqualizerModifier _equalizer;
    private readonly MasterFadeOutModifier _fadeOutModifier;
    private readonly Timer _monitorTimer;

    private AudioPlaybackDevice _playbackDevice;
    private double _volume = 1d;
    private bool _followingSystemDefault;
    private string? _lastDefaultDeviceName;
    private bool _isCrossfading;
    private TimeSpan? _currentCrossfadeLength;
    private bool _isMonitoring;
    private int _monitoringTickActive;
    private int _disposed;

    public AudioEngine Engine { get; }
    public AudioFormat AudioFormat { get; }
    public TimeSpan? CrossfadeLength { get; set; }

    public bool IsCrossfading
    {
        get => _isCrossfading;
        set
        {
            _isCrossfading = value;
            if (value) _currentCrossfadeLength = CrossfadeLength;
        }
    }

    public SoundFlowDualNodeFlow<ulong> DualNodeFlow { get; }

    public event EventHandler<SoundFlowPositionChangedEventArgs<ulong>>? PlaybackPositionChanged;
    public event EventHandler<SoundFlowTrackEndedEventArgs>? TrackEnded;

    private SoundFlowAudioController(
        AudioEngine engine,
        AudioPlaybackDevice playbackDevice,
        AudioFormat audioFormat,
        TimeSpan? crossfadeLength,
        bool followingSystemDefault,
        string? lastDefaultDeviceName)
    {
        Engine = engine;
        _playbackDevice = playbackDevice;
        AudioFormat = audioFormat;
        CrossfadeLength = crossfadeLength;
        _followingSystemDefault = followingSystemDefault;
        _lastDefaultDeviceName = lastDefaultDeviceName;

        _equalizer = new TenBandEqualizerModifier(audioFormat.SampleRate, audioFormat.Channels);
        _fadeOutModifier = new MasterFadeOutModifier(audioFormat.SampleRate);
        _playbackDevice.MasterMixer.AddModifier(_equalizer);
        _playbackDevice.MasterMixer.AddModifier(_fadeOutModifier);

        DualNodeFlow = new SoundFlowDualNodeFlow<ulong>(AttachNode, DetachNode);

        _monitorTimer = new Timer(OnMonitorTimerTick, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

        _playbackDevice.Start();
    }

    public static SoundFlowAudioController Create(
        TimeSpan? crossfadeLength,
        string? preferredDeviceId,
        NocturnePlaybackOptions options,
        IReadOnlyList<ICodecFactory>? codecFactories = null)
    {
        var engine = new MiniAudioEngine(options.BackendPriority);
        try
        {
            var factories = codecFactories ?? options.CodecFactories;
            if (factories is { Count: > 0 })
            {
                foreach (var factory in factories)
                {
                    engine.RegisterCodecFactory(factory);
                }
            }

            engine.UpdateAudioDevicesInfo();
            var followDefault = preferredDeviceId is null or "Default" or "";
            DeviceInfo? targetDevice = followDefault
                ? null
                : ResolveDeviceInfo(engine.PlaybackDevices, preferredDeviceId, fallbackToDefault: false);
            var effectiveFollowDefault = followDefault || targetDevice is null;
            var playbackDevice = engine.InitializePlaybackDevice(targetDevice, options.AudioFormat);
            var currentDefaultName = GetDefaultDeviceName(engine.PlaybackDevices);
            return new SoundFlowAudioController(
                engine,
                playbackDevice,
                options.AudioFormat,
                crossfadeLength,
                effectiveFollowDefault,
                currentDefaultName);
        }
        catch
        {
            engine.Dispose();
            throw;
        }
    }

    public IReadOnlyList<AudioOutputDeviceInfo> GetAvailableOutputDevices()
    {
        if (Volatile.Read(ref _disposed) != 0) return [];

        lock (_deviceLock)
        {
            Engine.UpdateAudioDevicesInfo();
            return Engine.PlaybackDevices
                .Select(static d => new AudioOutputDeviceInfo(d.Name, d.Name, d.IsDefault))
                .ToArray();
        }
    }

    public bool SwitchOutputDevice(string? deviceId)
    {
        if (Volatile.Read(ref _disposed) != 0) return false;

        lock (_deviceLock)
        {
            Engine.UpdateAudioDevicesInfo();
            var useDefault = deviceId is null or "Default" or "";
            var currentDefaultName = GetDefaultDeviceName(Engine.PlaybackDevices);

            if (useDefault)
            {
                if (_followingSystemDefault &&
                    !_playbackDevice.IsDisposed &&
                    _playbackDevice.IsRunning &&
                    string.Equals(_lastDefaultDeviceName, currentDefaultName, StringComparison.Ordinal))
                {
                    return true;
                }

                if (!ReplacePlaybackDeviceLocked(null)) return false;
                _followingSystemDefault = true;
                _lastDefaultDeviceName = currentDefaultName;
                return true;
            }

            var targetDevice = ResolveDeviceInfo(Engine.PlaybackDevices, deviceId, fallbackToDefault: false);
            if (targetDevice is null) return false;

            if (!_followingSystemDefault &&
                !_playbackDevice.IsDisposed &&
                _playbackDevice.IsRunning &&
                string.Equals(_playbackDevice.Info?.Name, targetDevice.Value.Name, StringComparison.Ordinal))
            {
                return true;
            }

            if (!ReplacePlaybackDeviceLocked(targetDevice.Value)) return false;
            _followingSystemDefault = false;
            _lastDefaultDeviceName = currentDefaultName;
            return true;
        }
    }

    public bool HandleSystemDefaultDeviceChanged()
    {
        if (Volatile.Read(ref _disposed) != 0) return false;

        lock (_deviceLock)
        {
            if (Volatile.Read(ref _disposed) != 0 || !_followingSystemDefault) return false;

            Engine.UpdateAudioDevicesInfo();
            var newDefaultName = GetDefaultDeviceName(Engine.PlaybackDevices);
            if (!ReplacePlaybackDeviceLocked(null)) return false;

            _lastDefaultDeviceName = newDefaultName;
            return true;
        }
    }

    private bool ReplacePlaybackDeviceLocked(DeviceInfo? targetDevice)
    {
        var oldDevice = _playbackDevice;
        SoundComponent[] preservedComponents = [];

        if (!oldDevice.IsDisposed)
        {
            var oldMixer = oldDevice.MasterMixer;
            oldMixer.RemoveModifier(_equalizer);
            oldMixer.RemoveModifier(_fadeOutModifier);
            preservedComponents = oldMixer.Components.ToArray();
            foreach (var component in preservedComponents)
            {
                oldMixer.RemoveComponent(component);
            }

            try { oldDevice.Stop(); } catch { /* Ignored. */ }
            try { oldDevice.Dispose(); } catch { /* Ignored. */ }
        }

        try
        {
            var newDevice = Engine.InitializePlaybackDevice(targetDevice, AudioFormat);
            newDevice.MasterMixer.Volume = (float)_volume;
            if (!newDevice.MasterMixer.Modifiers.Contains(_equalizer))
            {
                newDevice.MasterMixer.AddModifier(_equalizer);
            }

            if (!newDevice.MasterMixer.Modifiers.Contains(_fadeOutModifier))
            {
                newDevice.MasterMixer.AddModifier(_fadeOutModifier);
            }

            foreach (var component in preservedComponents)
            {
                newDevice.MasterMixer.AddComponent(component);
            }

            newDevice.Start();
            _playbackDevice = newDevice;
            return true;
        }
        catch
        {
            if (targetDevice is not null)
            {
                try
                {
                    var fallbackDevice = Engine.InitializePlaybackDevice(null, AudioFormat);
                    fallbackDevice.MasterMixer.Volume = (float)_volume;
                    if (!fallbackDevice.MasterMixer.Modifiers.Contains(_equalizer))
                    {
                        fallbackDevice.MasterMixer.AddModifier(_equalizer);
                    }

                    if (!fallbackDevice.MasterMixer.Modifiers.Contains(_fadeOutModifier))
                    {
                        fallbackDevice.MasterMixer.AddModifier(_fadeOutModifier);
                    }

                    foreach (var component in preservedComponents)
                    {
                        fallbackDevice.MasterMixer.AddComponent(component);
                    }

                    fallbackDevice.Start();
                    _playbackDevice = fallbackDevice;
                    _followingSystemDefault = true;
                }
                catch
                {
                    // Ignored.
                }
            }

            return false;
        }
    }

    private static string? GetDefaultDeviceName(DeviceInfo[] playbackDevices)
    {
        foreach (var device in playbackDevices)
        {
            if (device.IsDefault) return device.Name;
        }

        return playbackDevices.Length > 0 ? playbackDevices[0].Name : null;
    }

    public void ApplyEqualizerEffects(string effectKey, double[]? customEffectInput)
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        _equalizer.ApplyEqualizer(effectKey, customEffectInput);
    }

    public void SetMonitorStatus(bool isMonitoring)
    {
        lock (_monitorLock)
        {
            if (Volatile.Read(ref _disposed) != 0 || _isMonitoring == isMonitoring) return;
            _isMonitoring = isMonitoring;
            var period = isMonitoring ? TimeSpan.FromMilliseconds(100) : Timeout.InfiniteTimeSpan;
            _monitorTimer.Change(period, period);
        }
    }

    public void SetVolume(double volume)
    {
        var clamped = Math.Clamp(volume, 0d, 1d);
        _volume = clamped;
        if (Volatile.Read(ref _disposed) != 0) return;

        lock (_deviceLock)
        {
            if (!_playbackDevice.IsDisposed)
            {
                _playbackDevice.MasterMixer.Volume = (float)clamped;
            }
        }
    }

    private void AttachNode(SoundFlowAudioNode<ulong> node)
    {
        if (node.IsDisposed || Volatile.Read(ref _disposed) != 0) return;

        lock (_deviceLock)
        {
            try
            {
                node.Stop();
                node.SetGain(1d);
                node.Player.PlaybackEnded -= OnPlayerPlaybackEnded;
                node.Player.PlaybackEnded += OnPlayerPlaybackEnded;
                if (!_playbackDevice.IsDisposed)
                {
                    _playbackDevice.MasterMixer.AddComponent(node.Player);
                }
                node.IsAttached = true;
            }
            catch
            {
                // Ignored.
            }
        }
    }

    private void DetachNode(SoundFlowAudioNode<ulong> node)
    {
        lock (_deviceLock)
        {
            try
            {
                node.Player.PlaybackEnded -= OnPlayerPlaybackEnded;
                node.Stop();
                node.SetGain(1d);
                if (!_playbackDevice.IsDisposed)
                {
                    _playbackDevice.MasterMixer.RemoveComponent(node.Player);
                }
            }
            catch
            {
                // Ignored.
            }
            finally
            {
                node.IsAttached = false;
            }
        }
    }

    private void OnPlayerPlaybackEnded(object? sender, System.EventArgs e)
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        if (sender is not SoundPlayer endedPlayer) return;

        // Dispatch off the native MiniAudio render thread before touching locks or mixer state.
        _ = Task.Run(() => HandlePlayerEndedAsync(endedPlayer));
    }

    private async Task HandlePlayerEndedAsync(SoundPlayer endedPlayer)
    {
        if (Volatile.Read(ref _disposed) != 0) return;

        var (current, next) = DualNodeFlow.Nodes;
        if (current is null || !ReferenceEquals(current.Player, endedPlayer))
        {
            return;
        }

        var wasCrossfading = IsCrossfading;
        IsCrossfading = false;
        if (wasCrossfading && next is not null)
        {
            next.SetGain(1d);
        }

        await DualNodeFlow.FlowAsync().ConfigureAwait(false);
        TrackEnded?.Invoke(this, new SoundFlowTrackEndedEventArgs(wasCrossfading));
    }

    private void OnMonitorTimerTick(object? _)
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        if (Interlocked.Exchange(ref _monitoringTickActive, 1) != 0) return;
        try
        {
            OnGraphMonitoring();
        }
        finally
        {
            Volatile.Write(ref _monitoringTickActive, 0);
        }
    }

    private void OnGraphMonitoring()
    {
        if (Volatile.Read(ref _disposed) != 0) return;

        var (current, next) = DualNodeFlow.Nodes;
        if (current is null)
        {
            PlaybackPositionChanged?.Invoke(this, new SoundFlowPositionChangedEventArgs<ulong>
            {
                NewPosition = null,
                Nodes = (current, next)
            });
            return;
        }

        if (IsCrossfading && _currentCrossfadeLength is { TotalSeconds: > 0 } fadeLength && next is not null)
        {
            var nextPos = next.Position;
            var rawProgress = Math.Clamp(nextPos / fadeLength, 0d, 1d);
            var smoothProgress = 0.5d - Math.Cos(rawProgress * Math.PI) / 2d;
            next.SetGain(smoothProgress);
            current.SetGain(1d - smoothProgress);

            PlaybackPositionChanged?.Invoke(this, new SoundFlowPositionChangedEventArgs<ulong>
            {
                NewPosition = (nextPos, next.Duration),
                Nodes = (current, next)
            });
            return;
        }

        current.SetGain(1d);
        PlaybackPositionChanged?.Invoke(this, new SoundFlowPositionChangedEventArgs<ulong>
        {
            NewPosition = (current.Position, current.Duration),
            Nodes = (current, next)
        });
    }

    private static DeviceInfo? ResolveDeviceInfo(
        DeviceInfo[] playbackDevices,
        string? deviceId,
        bool fallbackToDefault)
    {
        if (playbackDevices.Length == 0) return null;

        if (deviceId is not (null or "Default" or ""))
        {
            foreach (var device in playbackDevices)
            {
                if (string.Equals(device.Name, deviceId, StringComparison.Ordinal))
                {
                    return device;
                }
            }

            if (!fallbackToDefault) return null;
        }

        foreach (var device in playbackDevices)
        {
            if (device.IsDefault) return device;
        }

        return playbackDevices[0];
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;

        lock (_monitorLock)
        {
            _isMonitoring = false;
            _monitorTimer.Dispose();
        }

        // Smoothly ramp output to silence and drain hardware buffers before detaching nodes
        // and stopping CoreAudio/WASAPI, preventing an audible DC-step pop on exit.
        FadeOutActivePlaybackBeforeStop();

        // Detach all active nodes before disposing the device's MasterMixer so node cache owns disposal cleanly.
        DualNodeFlow.Dispose();

        lock (_deviceLock)
        {
            try
            {
                _playbackDevice.Stop();
            }
            catch
            {
                // Ignored.
            }

            try
            {
                _playbackDevice.MasterMixer.RemoveModifier(_equalizer);
                _playbackDevice.MasterMixer.RemoveModifier(_fadeOutModifier);
            }
            catch
            {
                // Ignored.
            }

            try
            {
                _playbackDevice.Dispose();
            }
            catch
            {
                // Ignored.
            }

            try
            {
                Engine.Dispose();
            }
            catch
            {
                // Ignored.
            }
        }
    }

    private void FadeOutActivePlaybackBeforeStop()
    {
        try
        {
            var (current, next) = DualNodeFlow.Nodes;
            var isAudiblyPlaying =
                current is { IsDisposed: false, Player.State: PlaybackState.Playing } ||
                next is { IsDisposed: false, Player.State: PlaybackState.Playing };

            if (!isAudiblyPlaying) return;

            bool deviceRunning;
            lock (_deviceLock)
            {
                deviceRunning = !_playbackDevice.IsDisposed && _playbackDevice.IsRunning;
            }

            if (!deviceRunning) return;

            _fadeOutModifier.BeginFadeOut(ShutdownFadeDuration);
            var drained = _fadeOutModifier.WaitForSilenceDrain(ShutdownSilenceDrainDuration, ShutdownFadeTimeout);
            Console.WriteLine($"[Playback] Shutdown fade-out completed (drained={drained}).");
        }
        catch
        {
            // Ignored during disposal.
        }
    }
}
