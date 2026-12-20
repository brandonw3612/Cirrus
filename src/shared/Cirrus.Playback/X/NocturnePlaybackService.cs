using Cirrus.Base.Services;
using Cirrus.Base.Services.Abstract;
using Cirrus.Models.Business.Playback;
using Cirrus.Models.Network.Track;
using Cirrus.Models.Shared.Track;
using Cirrus.Playback.EventArgs;
using Cirrus.Playback.Extensions;
using Cirrus.Playback.PlaybackQueueProviders;
using Cirrus.Playback.Primitives;
using Cirrus.Playback.X.EventArgs;
using SoundFlow.Interfaces;

namespace Cirrus.Playback.X;

/// <summary>
/// Cross-platform audio playback service powered by SoundFlow (MiniAudio backend).
/// Platform-specific integrations (such as Windows SMTC, macOS Now Playing, or Linux MPRIS)
/// are decoupled via <see cref="ISystemMediaControlsService{TTrackIdentifier}"/>.
/// </summary>
public class NocturnePlaybackService
    : IPlaybackService<ulong>, IAudioOutputDeviceProvider, IDisposable
{
    #region Persistent properties

    public double Volume
    {
        get => _userPreferenceService.Playback.Volume;
        set
        {
            if (Math.Abs(_userPreferenceService.Playback.Volume - value) < 0.001d) return;
            _userPreferenceService.Playback.Volume = value;
            _audioController?.SetVolume(value);
            VolumeChanged?.Invoke(this, new(value));
        }
    }

    public AudioQuality AudioQuality
    {
        get => _userPreferenceService.Playback.AudioQuality;
        set => _userPreferenceService.Playback.AudioQuality = value;
    }

    public bool IsDirectSwitchEnabled
    {
        get => _userPreferenceService.Playback.IsDirectSwitchEnabled;
        set => _userPreferenceService.Playback.IsDirectSwitchEnabled = value;
    }

    public bool IsAudioCrossfadeEnabled
    {
        get => _userPreferenceService.Playback.IsAudioCrossfadeEnabled;
        set
        {
            _userPreferenceService.Playback.IsAudioCrossfadeEnabled = value;
            if (_audioController is null) return;
            _audioController.CrossfadeLength = value ? TimeSpan.FromSeconds(AudioCrossfadeDuration) : null;
        }
    }

    public double AudioCrossfadeDuration
    {
        get => _userPreferenceService.Playback.AudioCrossfadeDuration;
        set
        {
            if (value < 3d || value > 12d) return;
            _userPreferenceService.Playback.AudioCrossfadeDuration = value;
            if (_audioController is null) return;
            _audioController.CrossfadeLength = IsAudioCrossfadeEnabled
                ? TimeSpan.FromSeconds(value)
                : null;
        }
    }

    public string EqualizerEffectKey
    {
        get => _userPreferenceService.Playback.EqualizerEffectKey;
        set
        {
            if (_userPreferenceService.Playback.EqualizerEffectKey == value) return;
            _userPreferenceService.Playback.EqualizerEffectKey = value;
            _audioController?.ApplyEqualizerEffects(
                value,
                CustomEqualizerEffect ?? new double[AudioEqualizerPresets.BandCount]);
            EqualizerChanged?.Invoke(this, new(value, CustomEqualizerEffect));
        }
    }

    public double[]? CustomEqualizerEffect
    {
        get => _userPreferenceService.Playback.CustomEqualizerEffect;
        set
        {
            switch (_userPreferenceService.Playback.CustomEqualizerEffect is null)
            {
                case true when value is null:
                case false when value is not null &&
                                _userPreferenceService.Playback.CustomEqualizerEffect.SequenceEqual(value):
                    return;
            }

            _userPreferenceService.Playback.CustomEqualizerEffect = value;
            _audioController?.ApplyEqualizerEffects(EqualizerEffectKey, value);
            EqualizerChanged?.Invoke(this, new(EqualizerEffectKey, value));
        }
    }

    public string? AudioOutputDeviceId
    {
        get => _userPreferenceService.Playback.AudioOutputDeviceId;
        set
        {
            if (string.Equals(_userPreferenceService.Playback.AudioOutputDeviceId, value, StringComparison.Ordinal))
            {
                return;
            }

            _userPreferenceService.Playback.AudioOutputDeviceId = value;
            AudioOutputDeviceChanged?.Invoke(this, new(value));
        }
    }

    #endregion

    public PlaybackQueueProvider<ulong>? QueueProvider
    {
        get;
        set
        {
            if (ReferenceEquals(field, value)) return;
            var oldValue = field;
            field = value;
            OnQueueProviderChanged(oldValue, value);
            QueueProviderChanged?.Invoke(this, new(oldValue, value));
        }
    }

    private (TimeSpan Current, TimeSpan Total)? _playbackPosition;
    public (TimeSpan Current, TimeSpan Total)? PlaybackPosition
    {
        get => _playbackPosition;
        private set
        {
            if (Nullable.Equals(_playbackPosition, value)) return;
            _playbackPosition = value;
            OnPlaybackPositionChanged(value);
            PlaybackPositionChanged?.Invoke(this, new() { NewPosition = value });
        }
    }

    private bool? _isPlaying;
    public bool? IsPlaying
    {
        get => _isPlaying;
        private set
        {
            if (_isPlaying == value) return;
            _isPlaying = value;
            OnIsPlayingChanged(value);
            IsPlayingChanged?.Invoke(this, new(value));
        }
    }

    public PlaybackSource? PlaybackSource => QueueProvider?.Source;

    #region Events

    public event EventHandler<QueueProviderChangedEventArgs<ulong>>? QueueProviderChanged;
    public event EventHandler<IsPlayingChangedEventArgs>? IsPlayingChanged;
    public event EventHandler<PlaybackPositionChangedEventArgs>? PlaybackPositionChanged;
    public event EventHandler<VolumeChangedEventArgs>? VolumeChanged;
    public event EventHandler<EqualizerChangedEventArgs>? EqualizerChanged;
    public event EventHandler<AudioOutputDeviceChangedEventArgs>? AudioOutputDeviceChanged;

    #endregion

    private readonly UserPreferenceService _userPreferenceService;
    private readonly IScrobbleService[] _scrobbleServices;
    private readonly ICodecFactory[] _codecFactories;
    private readonly ICacheService? _cacheService;
    private readonly ISystemMediaControlsService<ulong>? _systemMediaControls;
    private readonly ISystemAudioDeviceMonitor? _audioDeviceMonitor;
    private readonly IAudioSourceResolver<ulong> _audioSourceResolver;
    private readonly NocturnePlaybackOptions _options;

    private readonly SemaphoreSlim _initializeSemaphore = new(1, 1);
    private readonly Lock _ctsLock = new();

    private bool _isInitialized;
    private int _disposed;
    private SoundFlowAudioController? _audioController;
    private SoundFlowAudioNodeContainer? _audioNodeContainer;
    private CancellationTokenSource? _trackLoadCts;
    private CancellationTokenSource? _preloadCts;
    private int _preloadingTrack;
    private int _suppressAutoStart;
    private bool _crossfadeSuppressed;
    private bool _queueCacheSuppressed;

    private IAudioTrack<ulong>? _scrobbleTrack;
    private DateTimeOffset _scrobbleTrackStartedAt;
    private TimeSpan _accumulatedPlayedTime;
    private TimeSpan? _lastRecordedPosition;
    private bool _hasRefreshedNowPlaying;
    private bool _hasScrobbled;

    public NocturnePlaybackService(
        UserPreferenceService userPreferenceService,
        IEnumerable<IScrobbleService> scrobbleServices,
        IEnumerable<ICodecFactory>? codecFactories = null,
        ICacheService? cacheService = null,
        ISystemMediaControlsService<ulong>? systemMediaControls = null,
        ISystemAudioDeviceMonitor? audioDeviceMonitor = null,
        IAudioSourceResolver<ulong>? audioSourceResolver = null,
        NocturnePlaybackOptions? options = null)
    {
        _userPreferenceService = userPreferenceService;
        _scrobbleServices = scrobbleServices.ToArray();
        _cacheService = cacheService;
        _systemMediaControls = systemMediaControls;
        _audioDeviceMonitor = audioDeviceMonitor;
        _audioSourceResolver = audioSourceResolver ?? NeteaseAudioSourceResolver.Instance;
        _options = options ?? new NocturnePlaybackOptions();
        _codecFactories = (codecFactories ?? [])
            .Concat(_options.CodecFactories ?? [])
            .DistinctBy(static f => f.FactoryId)
            .ToArray();

        if (_systemMediaControls is not null)
        {
            _systemMediaControls.CommandReceived += OnSystemMediaCommandReceived;
            _systemMediaControls.UpdateCapabilities(SystemMediaControlCapabilities.Disabled);
        }

        if (_audioDeviceMonitor is not null)
        {
            _audioDeviceMonitor.DefaultOutputDeviceChanged += OnSystemDefaultOutputDeviceChanged;
        }
    }

    public async Task InitializeAsync()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (_isInitialized) return;

        await _initializeSemaphore.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_isInitialized || Volatile.Read(ref _disposed) != 0) return;

            TimeSpan? crossfadeLength = IsAudioCrossfadeEnabled
                ? TimeSpan.FromSeconds(AudioCrossfadeDuration)
                : null;

            var preferredDeviceId = AudioOutputDeviceId;
            var controller = await Task.Run(() =>
                SoundFlowAudioController.Create(crossfadeLength, preferredDeviceId, _options, _codecFactories))
                .ConfigureAwait(false);

            if (Volatile.Read(ref _disposed) != 0)
            {
                controller.Dispose();
                return;
            }

            controller.SetVolume(Volume);
            controller.ApplyEqualizerEffects(EqualizerEffectKey, CustomEqualizerEffect);
            controller.PlaybackPositionChanged += OnControllerPositionChanged;
            controller.TrackEnded += OnTrackEnded;

            _audioController = controller;
            _audioNodeContainer = new SoundFlowAudioNodeContainer(
                controller.Engine,
                controller.AudioFormat,
                _audioSourceResolver,
                _options.HttpClient,
                _options.NodeCacheCapacity,
                _options.InMemoryStreamThresholdBytes);

            _isInitialized = true;
        }
        finally
        {
            _initializeSemaphore.Release();
        }

        if (Volatile.Read(ref _disposed) != 0) return;

        if (_cacheService is not null &&
            await _cacheService.GetPlaybackQueueAsync().ConfigureAwait(false) is { } cachedQueue &&
            Volatile.Read(ref _disposed) == 0)
        {
            _queueCacheSuppressed = true;
            QueueProvider = new NormalQueueProvider<ulong>(
                cachedQueue.Queue,
                cachedQueue.Index,
                source: cachedQueue.Source
            );
        }
    }

    public IReadOnlyList<AudioOutputDeviceInfo> GetAvailableOutputDevices() =>
        _audioController?.GetAvailableOutputDevices() ?? [];

    public async Task<bool> SwitchOutputDeviceAsync(string? deviceId, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        cancellationToken.ThrowIfCancellationRequested();

        var normalizedId = string.IsNullOrWhiteSpace(deviceId) || deviceId is "Default" ? null : deviceId;
        if (_audioController is not { } controller)
        {
            AudioOutputDeviceId = normalizedId;
            return true;
        }

        var succeeded = await Task.Run(() => controller.SwitchOutputDevice(normalizedId), cancellationToken)
            .ConfigureAwait(false);
        if (succeeded)
        {
            AudioOutputDeviceId = normalizedId;
        }

        return succeeded;
    }

    private void OnSystemDefaultOutputDeviceChanged(object? sender, System.EventArgs e)
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        if (_audioController is not { } controller) return;

        _ = Task.Run(() =>
        {
            try
            {
                controller.HandleSystemDefaultDeviceChanged();
            }
            catch
            {
                // Ignored on background notification task.
            }
        });
    }

    public async Task PlayAsync()
    {
        if (IsPlaying is not false) return;
        await PlayPauseAsync().ConfigureAwait(false);
    }

    public async Task PauseAsync()
    {
        if (IsPlaying is not true) return;
        await PlayPauseAsync().ConfigureAwait(false);
    }

    public async Task PlayPauseAsync()
    {
        if (IsPlaying is null || _audioController is not { } controller) return;

        var (current, next) = controller.DualNodeFlow.Nodes;
        if (current is null) return;

        if (controller.IsCrossfading)
        {
            current.Stop();
            next?.Pause();
            next?.SetGain(1d);
            controller.SetMonitorStatus(false);
            await controller.DualNodeFlow.FlowAsync().ConfigureAwait(false);
            controller.IsCrossfading = false;
            IsPlaying = false;
            return;
        }

        if (IsPlaying is true)
        {
            current.Pause();
            IsPlaying = false;
        }
        else
        {
            current.Play();
            IsPlaying = true;
            if (_scrobbleTrack is not null && !_hasRefreshedNowPlaying)
            {
                _hasRefreshedNowPlaying = true;
                _scrobbleTrackStartedAt = DateTimeOffset.UtcNow;
                _ = NotifyNowPlayingAsync(CreateTrackBrief(_scrobbleTrack, current.Duration));
            }
        }

        controller.SetMonitorStatus(IsPlaying.Value);
    }

    public async Task SeekAsync(TimeSpan targetPosition)
    {
        if (_audioController is not { } controller) return;
        if (targetPosition < TimeSpan.Zero) targetPosition = TimeSpan.Zero;

        var (current, next) = controller.DualNodeFlow.Nodes;
        // Force status fix if next node disappeared.
        if (next is null)
        {
            controller.IsCrossfading = false;
        }

        if (controller.IsCrossfading && next is not null)
        {
            if (next.Duration > TimeSpan.Zero && targetPosition > next.Duration) return;
            current?.Stop();
            next.SetGain(1d);
            next.Seek(targetPosition);
            _lastRecordedPosition = targetPosition;
            await controller.DualNodeFlow.FlowAsync().ConfigureAwait(false);
            controller.IsCrossfading = false;
            if (IsPlaying is not true)
            {
                PlaybackPosition = (next.Position, next.Duration);
            }
            return;
        }

        if (current is null) return;
        if (current.Duration > TimeSpan.Zero && targetPosition > current.Duration) return;

        current.Seek(targetPosition);
        _lastRecordedPosition = targetPosition;
        _crossfadeSuppressed = current.Duration > TimeSpan.Zero &&
                               (current.Duration - targetPosition).TotalSeconds < 20d;
        if (IsPlaying is not true)
        {
            PlaybackPosition = (current.Position, current.Duration);
        }
    }

    public async Task ResetAsync()
    {
        if (QueueProvider is null) return;
        Interlocked.Exchange(ref _suppressAutoStart, 1);
        IsPlaying = false;
        await QueueProvider.ResetAsync().ConfigureAwait(false);
    }

    private void OnQueueProviderChanged(PlaybackQueueProvider<ulong>? oldValue, PlaybackQueueProvider<ulong>? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.CurrentTrackChanged -= OnCurrentTrackChanged;
            oldValue.Dispose();
            IsPlaying = false;
        }

        UpdateSystemMediaCapabilities(newValue);

        if (newValue is null)
        {
            CancelTrackLoad();
            CancelPreload();
            BeginTrackSession(null, false);
            _systemMediaControls?.Reset();
            return;
        }

        newValue.CurrentTrackChanged -= OnCurrentTrackChanged;
        newValue.CurrentTrackChanged += OnCurrentTrackChanged;

        if (!_queueCacheSuppressed)
        {
            IsPlaying = true;
        }

        newValue.InitiateState();

        if (!_queueCacheSuppressed && _cacheService is not null)
        {
            _ = CacheQueueAsync(_cacheService, newValue);
        }

        _queueCacheSuppressed = false;
    }

    private void OnIsPlayingChanged(bool? value)
    {
        if (_systemMediaControls is null) return;
        var status = value switch
        {
            true => SystemMediaPlaybackStatus.Playing,
            false => SystemMediaPlaybackStatus.Paused,
            _ => SystemMediaPlaybackStatus.Stopped
        };
        _systemMediaControls.UpdatePlaybackStatus(status);
    }

    private void OnPlaybackPositionChanged((TimeSpan Current, TimeSpan Total)? value)
    {
        _systemMediaControls?.UpdateTimeline(value);
    }

    private void UpdateSystemMediaCapabilities(PlaybackQueueProvider<ulong>? queueProvider)
    {
        if (_systemMediaControls is null) return;

        if (queueProvider is null)
        {
            _systemMediaControls.UpdateCapabilities(SystemMediaControlCapabilities.Disabled);
            return;
        }

        _systemMediaControls.UpdateCapabilities(new SystemMediaControlCapabilities(
            IsEnabled: true,
            CanPlay: true,
            CanPause: true,
            CanStop: queueProvider.IsResetSupported,
            CanNext: queueProvider.IsNextSupported,
            CanPrevious: queueProvider.IsPreviousSupported,
            CanSeek: true));
    }

    private async void OnSystemMediaCommandReceived(object? sender, SystemMediaCommandEventArgs e)
    {
        try
        {
            switch (e.Command)
            {
                case SystemMediaCommand.Play:
                    await PlayAsync().ConfigureAwait(false);
                    break;
                case SystemMediaCommand.Pause:
                    await PauseAsync().ConfigureAwait(false);
                    break;
                case SystemMediaCommand.TogglePlayPause:
                    await PlayPauseAsync().ConfigureAwait(false);
                    break;
                case SystemMediaCommand.Stop:
                    await ResetAsync().ConfigureAwait(false);
                    break;
                case SystemMediaCommand.Previous:
                    await this.TryPreviousAsync().ConfigureAwait(false);
                    break;
                case SystemMediaCommand.Next:
                    await this.TryNextAsync().ConfigureAwait(false);
                    break;
                case SystemMediaCommand.Seek when e.RequestedPosition is { } target:
                    await SeekAsync(target).ConfigureAwait(false);
                    break;
            }
        }
        catch
        {
            // Ignored to prevent crashing on platform media callback threads.
        }
    }

    private async void OnCurrentTrackChanged(object? sender, CurrentTrackChangedEventArgs<ulong> e)
    {
        try
        {
            _systemMediaControls?.UpdateMetadata(e.CurrentTrack);
            if (e.Reason is CurrentTrackChangeReason.AutoAdvanced) return;
            await HandleCurrentTrackChangedAsync(e.CurrentTrack).ConfigureAwait(false);
        }
        catch
        {
            // Ignored.
        }
    }

    private async Task HandleCurrentTrackChangedAsync(IAudioTrack<ulong>? track)
    {
        if (_audioController is not { } controller || _audioNodeContainer is null) return;

        var ct = ResetTrackLoadCts();
        CancelPreload();

        var (current, next) = controller.DualNodeFlow.Nodes;
        controller.SetMonitorStatus(false);
        controller.IsCrossfading = false;

        if (track is null)
        {
            current?.Stop();
            await controller.DualNodeFlow.ResetAsync().ConfigureAwait(false);
            IsPlaying = null;
            PlaybackPosition = null;
            BeginTrackSession(null, false);
            if (_cacheService is not null)
            {
                await _cacheService.ClearPlaybackQueueAsync().ConfigureAwait(false);
            }
            return;
        }

        _crossfadeSuppressed = false;
        var suppressAutoStart = Interlocked.Exchange(ref _suppressAutoStart, 0) != 0 || _queueCacheSuppressed;
        var start = !suppressAutoStart && (IsDirectSwitchEnabled || IsPlaying is true);

        // Reuse preloaded next node when track matches.
        if (next is not null && track.TrackId == next.Track.TrackId && next.AudioQuality == AudioQuality)
        {
            await controller.DualNodeFlow.FlowAsync().ConfigureAwait(false);
            if (ct.IsCancellationRequested) return;

            next.SetGain(1d);
            next.Seek(TimeSpan.Zero);
            PlaybackPosition = (TimeSpan.Zero, next.Duration);
            if (start)
            {
                next.Play();
            }

            IsPlaying = start;
            controller.SetMonitorStatus(start);
            BeginTrackSession(track, start, next.Duration);
            await SaveCurrentTrackIndexAsync(track).ConfigureAwait(false);
            return;
        }

        await controller.DualNodeFlow.ResetAsync().ConfigureAwait(false);
        if (ct.IsCancellationRequested) return;

        var node = await _audioNodeContainer.GetAudioNodeAsync(track, AudioQuality, ct).ConfigureAwait(false);
        if (ct.IsCancellationRequested) return;

        if (node is null)
        {
            IsPlaying = false;
            BeginTrackSession(null, false);
            return;
        }

        await controller.DualNodeFlow.EnterAsync(node, ct).ConfigureAwait(false);
        if (ct.IsCancellationRequested || controller.DualNodeFlow.Nodes.Current is not { } activeNode)
        {
            return;
        }

        PlaybackPosition = (TimeSpan.Zero, activeNode.Duration);
        if (start)
        {
            activeNode.Play();
        }

        IsPlaying = start;
        controller.SetMonitorStatus(start);
        BeginTrackSession(track, start, activeNode.Duration);
        await SaveCurrentTrackIndexAsync(track).ConfigureAwait(false);
    }

    private async void OnControllerPositionChanged(object? sender, SoundFlowPositionChangedEventArgs<ulong> args)
    {
        try
        {
            await HandlePositionUpdatedAsync(args).ConfigureAwait(false);
        }
        catch
        {
            // Ignored.
        }
    }

    private async Task HandlePositionUpdatedAsync(SoundFlowPositionChangedEventArgs<ulong> args)
    {
        PlaybackPosition = args.NewPosition;

        var (current, next) = args.Nodes;
        if (current is null || args.NewPosition is not { } position) return;

        UpdateScrobbleProgress(position);

        if (_audioController is not { } controller || QueueProvider is not { } queueProvider) return;
        if (await queueProvider.InternalPeekAsync().ConfigureAwait(false) is not { } nextTrack) return;
        if (controller.IsCrossfading) return;

        var timeLeft = position.Total - position.Current;

        // Preload next track when less than 40 seconds remain.
        if (timeLeft.TotalSeconds < 40d &&
            (next is null || nextTrack.TrackId != next.Track.TrackId || next.AudioQuality != AudioQuality))
        {
            await PreloadNextTrackAsync(nextTrack).ConfigureAwait(false);
            return;
        }

        // Trigger crossfade when entering the crossfade window.
        if (IsAudioCrossfadeEnabled &&
            !_crossfadeSuppressed &&
            current.IsCrossfadable &&
            next is { IsCrossfadable: true } &&
            next.Track.TrackId == nextTrack.TrackId &&
            timeLeft.TotalSeconds < AudioCrossfadeDuration &&
            !controller.IsCrossfading)
        {
            next.SetGain(0d);
            next.Play();
            controller.IsCrossfading = true;
            await queueProvider.StepForwardAsync().ConfigureAwait(false);
            BeginTrackSession(nextTrack, true, next.Duration);
            await SaveCurrentTrackIndexAsync(nextTrack).ConfigureAwait(false);
        }
    }

    private async void OnTrackEnded(object? sender, SoundFlowTrackEndedEventArgs args)
    {
        try
        {
            await HandleTrackEndedAsync(args).ConfigureAwait(false);
        }
        catch
        {
            // Ignored.
        }
    }

    private async Task HandleTrackEndedAsync(SoundFlowTrackEndedEventArgs args)
    {
        if (_audioController is not { } controller ||
            _audioNodeContainer is null ||
            QueueProvider is not { } queueProvider)
        {
            return;
        }

        // If the outgoing track of an active crossfade ended, the incoming track is already playing
        // as the active node and the queue has already stepped forward.
        if (args.WasCrossfadeOutgoing)
        {
            return;
        }

        if (await queueProvider.InternalPeekAsync().ConfigureAwait(false) is not { } nextTrack)
        {
            await ResetAsync().ConfigureAwait(false);
            return;
        }

        if (controller.DualNodeFlow.Nodes is { Current: { } preloadedCurrent } &&
            nextTrack.TrackId == preloadedCurrent.Track.TrackId &&
            preloadedCurrent.AudioQuality == AudioQuality)
        {
            preloadedCurrent.SetGain(1d);
            preloadedCurrent.Seek(TimeSpan.Zero);
            preloadedCurrent.Play();
            await queueProvider.StepForwardAsync().ConfigureAwait(false);
            BeginTrackSession(nextTrack, true, preloadedCurrent.Duration);
            await SaveCurrentTrackIndexAsync(nextTrack).ConfigureAwait(false);
            return;
        }

        var ct = ResetTrackLoadCts();
        await controller.DualNodeFlow.ResetAsync().ConfigureAwait(false);
        var loadedNode = await _audioNodeContainer.GetAudioNodeAsync(nextTrack, AudioQuality, ct).ConfigureAwait(false);
        if (ct.IsCancellationRequested || loadedNode is null) return;

        await controller.DualNodeFlow.EnterAsync(loadedNode, ct).ConfigureAwait(false);
        if (ct.IsCancellationRequested ||
            controller.DualNodeFlow.Nodes is not { Current: { } newNode } ||
            nextTrack.TrackId != newNode.Track.TrackId)
        {
            return;
        }

        newNode.Play();
        await queueProvider.StepForwardAsync().ConfigureAwait(false);
        BeginTrackSession(nextTrack, true, newNode.Duration);
        await SaveCurrentTrackIndexAsync(nextTrack).ConfigureAwait(false);
    }

    private async Task PreloadNextTrackAsync(IAudioTrack<ulong> track)
    {
        if (_audioController is not { } controller || _audioNodeContainer is null) return;
        if (Interlocked.Exchange(ref _preloadingTrack, 1) != 0) return;

        var ct = ResetPreloadCts();
        try
        {
            if (await _audioNodeContainer.GetAudioNodeAsync(track, AudioQuality, ct).ConfigureAwait(false) is { } node &&
                !ct.IsCancellationRequested)
            {
                await controller.DualNodeFlow.EnterAsync(node, ct).ConfigureAwait(false);
            }
        }
        finally
        {
            Interlocked.Exchange(ref _preloadingTrack, 0);
        }
    }

    #region Scrobble & Queue Caching

    private void BeginTrackSession(IAudioTrack<ulong>? track, bool isPlaying, TimeSpan? actualDuration = null)
    {
        _scrobbleTrack = track;
        _scrobbleTrackStartedAt = DateTimeOffset.UtcNow;
        _accumulatedPlayedTime = TimeSpan.Zero;
        _lastRecordedPosition = TimeSpan.Zero;
        _hasRefreshedNowPlaying = false;
        _hasScrobbled = false;

        if (track is null || !isPlaying) return;
        _hasRefreshedNowPlaying = true;
        _ = NotifyNowPlayingAsync(CreateTrackBrief(track, actualDuration));
    }

    private void UpdateScrobbleProgress((TimeSpan Current, TimeSpan Total) position)
    {
        if (_scrobbleTrack is null || _hasScrobbled) return;

        if (_lastRecordedPosition is { } lastPos)
        {
            var delta = position.Current - lastPos;
            if (delta > TimeSpan.Zero && delta <= TimeSpan.FromSeconds(2))
            {
                _accumulatedPlayedTime += delta;
            }
        }

        _lastRecordedPosition = position.Current;

        var totalDuration = position.Total > TimeSpan.Zero ? position.Total : _scrobbleTrack.Duration;
        if (totalDuration.TotalSeconds <= 30d) return;

        var thresholdSeconds = Math.Min(totalDuration.TotalSeconds / 2d, 240d);
        if (_accumulatedPlayedTime.TotalSeconds < thresholdSeconds) return;

        _hasScrobbled = true;
        _ = NotifyScrobbleAsync(CreateTrackBrief(_scrobbleTrack, totalDuration), _scrobbleTrackStartedAt);
    }

    private async Task NotifyNowPlayingAsync(TrackBrief track)
    {
        if (_scrobbleServices.Length == 0) return;
        await Task.WhenAll(_scrobbleServices.Select(async service =>
        {
            try
            {
                await service.RefreshStatusAsync(track).ConfigureAwait(false);
            }
            catch
            {
                // Ignored.
            }
        })).ConfigureAwait(false);
    }

    private async Task NotifyScrobbleAsync(TrackBrief track, DateTimeOffset startedAt)
    {
        if (_scrobbleServices.Length == 0) return;
        await Task.WhenAll(_scrobbleServices.Select(async service =>
        {
            try
            {
                await service.ScrobbleAsync(track, startedAt).ConfigureAwait(false);
            }
            catch
            {
                // Ignored.
            }
        })).ConfigureAwait(false);
    }

    private static TrackBrief CreateTrackBrief(IAudioTrack<ulong> track, TimeSpan? actualDuration = null)
    {
        var duration = track.Duration > TimeSpan.Zero
            ? track.Duration
            : actualDuration ?? TimeSpan.Zero;
        return new TrackBrief(track.Title, track.DisplayArtist, track.DisplayAlbum, duration);
    }

    private async Task SaveCurrentTrackIndexAsync(IAudioTrack<ulong> track)
    {
        if (_cacheService is null || QueueProvider is not NormalQueueProvider<ulong> nqp) return;
        try
        {
            await _cacheService.SavePlaybackQueueIndexAsync(Math.Max(nqp.Queue.IndexOf(track), 0))
                .ConfigureAwait(false);
        }
        catch
        {
            // Ignored.
        }
    }

    private static async Task CacheQueueAsync(ICacheService cacheService, PlaybackQueueProvider<ulong> queueProvider)
    {
        try
        {
            if (queueProvider is NormalQueueProvider<ulong> normalQueue)
            {
                await cacheService.SavePlaybackQueueAsync(normalQueue.Queue, normalQueue.Source).ConfigureAwait(false);
                var index = queueProvider.CurrentTrack is { } t ? normalQueue.Queue.IndexOf(t) : 0;
                await cacheService.SavePlaybackQueueIndexAsync(Math.Max(index, 0)).ConfigureAwait(false);
            }
            else
            {
                await cacheService.ClearPlaybackQueueAsync().ConfigureAwait(false);
            }
        }
        catch
        {
            // Ignored.
        }
    }

    #endregion

    #region Cancellation & Disposal

    private CancellationToken ResetTrackLoadCts()
    {
        lock (_ctsLock)
        {
            var previous = _trackLoadCts;
            _trackLoadCts = new CancellationTokenSource();
            CancelAndDisposeCts(previous);
            return _trackLoadCts.Token;
        }
    }

    private void CancelTrackLoad()
    {
        lock (_ctsLock)
        {
            CancelAndDisposeCts(_trackLoadCts);
            _trackLoadCts = null;
        }
    }

    private CancellationToken ResetPreloadCts()
    {
        lock (_ctsLock)
        {
            var previous = _preloadCts;
            _preloadCts = new CancellationTokenSource();
            CancelAndDisposeCts(previous);
            return _preloadCts.Token;
        }
    }

    private void CancelPreload()
    {
        lock (_ctsLock)
        {
            CancelAndDisposeCts(_preloadCts);
            _preloadCts = null;
        }
    }

    private static void CancelAndDisposeCts(CancellationTokenSource? cts)
    {
        if (cts is null) return;
        try { cts.Cancel(); } catch { /* Ignored. */ }
        try { cts.Dispose(); } catch { /* Ignored. */ }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;

        CancelTrackLoad();
        CancelPreload();

        if (_audioDeviceMonitor is not null)
        {
            _audioDeviceMonitor.DefaultOutputDeviceChanged -= OnSystemDefaultOutputDeviceChanged;
        }

        // Fade out and stop audio first before touching system media controls or tearing down
        // queues so XPC / metadata updates cannot stall the audio thread during shutdown.
        var enteredInitLock = false;
        try
        {
            enteredInitLock = _initializeSemaphore.Wait(TimeSpan.FromSeconds(2));
        }
        catch (ObjectDisposedException)
        {
            // Ignored.
        }

        try
        {
            if (Interlocked.Exchange(ref _audioController, null) is { } controller)
            {
                controller.PlaybackPositionChanged -= OnControllerPositionChanged;
                controller.TrackEnded -= OnTrackEnded;
                controller.Dispose();
            }

            if (Interlocked.Exchange(ref _audioNodeContainer, null) is { } nodeContainer)
            {
                nodeContainer.Dispose();
            }
        }
        finally
        {
            if (enteredInitLock)
            {
                _initializeSemaphore.Release();
                _initializeSemaphore.Dispose();
            }
        }

        if (_systemMediaControls is not null)
        {
            _systemMediaControls.CommandReceived -= OnSystemMediaCommandReceived;
            _systemMediaControls.Reset();
        }

        if (QueueProvider is { } queueProvider)
        {
            queueProvider.CurrentTrackChanged -= OnCurrentTrackChanged;
            try { queueProvider.Dispose(); } catch { /* Ignored. */ }
        }
    }

    #endregion
}
