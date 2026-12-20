using Cirrus.Application.Models;
using Cirrus.Application.Snapshots;
using Cirrus.Base.Services;
using Cirrus.Models.Business.Playback;
using Cirrus.Network;
using Cirrus.Playback.EventArgs;
using Cirrus.Playback.Extensions;
using Cirrus.Playback.PlaybackQueueProviders;
using Cirrus.Playback.Primitives;

namespace Cirrus.Application.Controllers;

/// <summary>
/// Application-layer controller that observes <see cref="IPlaybackService{TTrackIdentifier}"/>
/// and exposes a clean, FFI-friendly playback state, timeline stream, queue, and transport controls.
/// It is also the single entry point for starting playback and editing the queue.
/// </summary>
/// <remarks>
/// Locking rule: never call into the playback service or a queue provider while holding <c>_stateLock</c>.
/// Queue providers raise their events while holding their own locks, so doing so could deadlock.
/// </remarks>
public sealed class PlaybackController
{
    private static readonly Lock InstanceLock = new();
    private static readonly string[] EqualizerPresetKeys = BuildEqualizerPresetKeys();

    public static PlaybackController Current
    {
        get
        {
            lock (InstanceLock)
            {
                field ??= new PlaybackController();
                field.EnsureAttached();
                return field;
            }
        }
    }

    private readonly Lock _stateLock = new();
    private readonly LibraryController _library = LibraryController.Current;
    private int _likedTracksRevision;

    /// <summary>
    /// Serializes replacing the queue provider, so that concurrent "play next" requests on an empty queue
    /// don't each start their own queue.
    /// </summary>
    private readonly Lock _queueGate = new();

    /// <summary>
    /// Counts queue replacements made through this controller. Guarded by <see cref="_queueGate"/>.
    /// A queue that loads asynchronously is dropped if another one was started while it was loading.
    /// </summary>
    private int _queueGeneration;

    private IPlaybackService<ulong>? _playbackService;
    private PlaybackQueueProvider<ulong>? _queueProvider;
    private PlaybackStateSnapshot _state;
    private PlaybackTimelineSnapshot _timeline;
    private PlaybackQueueSnapshot _queue;
    private AudioSettingsSnapshot _audioSettings;
    private AudioOutputDeviceOption[] _availableOutputDevices = [];
    private bool _isSwitchingOutputDevice;

    // Snapshots are built outside _stateLock, so concurrent publishes may finish out of order.
    // Each publish claims a version first; a build that finishes after a newer one has been stored is dropped.
    private int _stateVersion;
    private int _appliedStateVersion;
    private int _queueVersion;
    private int _appliedQueueVersion;
    private int _audioSettingsVersion;
    private int _appliedAudioSettingsVersion;

    private PlaybackController()
    {
        _timeline = new PlaybackTimelineSnapshot(0d, 0d);
        _state = BuildEmptyState();
        _queue = BuildEmptyQueue();
        _audioSettings = BuildEmptyAudioSettings();

        // Liked state and sign-in both surface as library revisions: a user switch resets the liked tracks.
        _library.SnapshotChanged += OnLibrarySnapshotChanged;
        _likedTracksRevision = _library.Snapshot.LikedTracksRevision;

        EnsureAttached();
    }

    /// <summary>
    /// Gets the latest playback control state snapshot.
    /// </summary>
    public PlaybackStateSnapshot State
    {
        get
        {
            EnsureAttached();
            lock (_stateLock)
            {
                return _state;
            }
        }
    }

    /// <summary>
    /// Gets the latest playback timeline snapshot.
    /// </summary>
    public PlaybackTimelineSnapshot Timeline
    {
        get
        {
            EnsureAttached();
            lock (_stateLock)
            {
                return _timeline;
            }
        }
    }

    /// <summary>
    /// Gets the latest playback queue snapshot.
    /// </summary>
    public PlaybackQueueSnapshot Queue
    {
        get
        {
            EnsureAttached();
            lock (_stateLock)
            {
                return _queue;
            }
        }
    }

    /// <summary>
    /// Gets the latest equalizer and audio output device settings snapshot.
    /// </summary>
    public AudioSettingsSnapshot AudioSettings
    {
        get
        {
            EnsureAttached();
            lock (_stateLock)
            {
                return _audioSettings;
            }
        }
    }

    /// <summary>
    /// Raised when track, play/pause, playback mode, capabilities, volume, or liked status changes.
    /// </summary>
    public event EventHandler<PlaybackStateSnapshot>? StateChanged;

    /// <summary>
    /// Raised when the playback timeline position or total duration changes.
    /// </summary>
    public event EventHandler<PlaybackTimelineSnapshot>? PositionChanged;

    /// <summary>
    /// Raised when the active queue, its upcoming tracks, or its supported operations change.
    /// </summary>
    public event EventHandler<PlaybackQueueSnapshot>? QueueChanged;

    /// <summary>
    /// Raised when equalizer settings or audio output device state changes.
    /// </summary>
    public event EventHandler<AudioSettingsSnapshot>? AudioSettingsChanged;

    /// <summary>
    /// Replaces the queue with <paramref name="tracks"/> and starts playing them.
    /// </summary>
    /// <param name="tracks">The tracks to play, in queue order.</param>
    /// <param name="startIndex">
    /// Index of the first track to play, or -1 to let the queue choose (the first track, or a random one when shuffling).
    /// </param>
    /// <param name="source">Optional origin descriptor for the queue.</param>
    /// <returns><see langword="false"/> when <paramref name="tracks"/> is empty or no playback service is available.</returns>
    public bool PlayTracks(
        IReadOnlyList<IAudioTrack<ulong>> tracks,
        int startIndex = -1,
        PlaybackSource? source = null)
    {
        ArgumentNullException.ThrowIfNull(tracks);
        if (tracks.Count == 0) return false;
        if (startIndex < -1 || startIndex >= tracks.Count) startIndex = -1;
        return PlayQueue(new NormalQueueProvider<ulong>([.. tracks], startIndex, source: source));
    }

    /// <summary>
    /// Replaces the queue with <paramref name="provider"/> and starts playing it.
    /// </summary>
    /// <remarks>
    /// The controller takes ownership of <paramref name="provider"/>: the playback service disposes it once it is
    /// replaced, and it is disposed right away when no playback service is available. Callers must not dispose
    /// the current provider themselves.
    /// </remarks>
    public bool PlayQueue(PlaybackQueueProvider<ulong> provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        var service = GetPlaybackService();
        if (service is null)
        {
            provider.Dispose();
            return false;
        }

        lock (_queueGate)
        {
            _queueGeneration++;
            service.QueueProvider = provider;
        }
        return true;
    }

    /// <summary>
    /// Replaces the queue with the signed-in user's personal radio station and starts playing it.
    /// The station keeps refilling itself as it plays.
    /// </summary>
    /// <returns>
    /// <see langword="false"/> when signed out, when no playback service is available, when the station could not
    /// load its first tracks, or when another queue was started while it was loading.
    /// </returns>
    public async Task<bool> StartPersonalStationAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!AccountController.Current.IsLoggedIn) return false;
        var service = GetPlaybackService();
        if (service is null) return false;

        int generation;
        lock (_queueGate)
        {
            generation = _queueGeneration;
        }

        StationQueueProvider<ulong> provider;
        try
        {
            provider = await StationQueueProvider<ulong>
                .CreateAsync(LoadPersonalStationTracksAsync, PlaybackSource.ForPersonalStation())
                .ConfigureAwait(false);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The first batch of tracks could not be loaded (network failure or an empty station).
            return false;
        }

        var superseded = cancellationToken.IsCancellationRequested;
        lock (_queueGate)
        {
            superseded |= generation != _queueGeneration;
            if (!superseded)
            {
                _queueGeneration++;
                service.QueueProvider = provider;
            }
        }

        if (superseded)
        {
            provider.Dispose();
            cancellationToken.ThrowIfCancellationRequested();
            return false;
        }
        return true;
    }

    /// <summary>
    /// Inserts <paramref name="track"/> to play right after the current track, starting a new queue when none is active.
    /// </summary>
    /// <returns><see langword="false"/> when the active queue does not support inserting tracks.</returns>
    public Task<bool> EnqueueNextAsync(IAudioTrack<ulong> track, CancellationToken cancellationToken = default) =>
        EnqueueAsync(track, playNext: true, cancellationToken);

    /// <summary>
    /// Appends <paramref name="track"/> to the end of the queue, starting a new queue when none is active.
    /// </summary>
    /// <returns><see langword="false"/> when the active queue does not support inserting tracks.</returns>
    public Task<bool> EnqueueLastAsync(IAudioTrack<ulong> track, CancellationToken cancellationToken = default) =>
        EnqueueAsync(track, playNext: false, cancellationToken);

    /// <summary>
    /// Jumps playback to the specified track in the active queue.
    /// </summary>
    /// <returns><see langword="false"/> when the queue does not support it or does not contain the track.</returns>
    public async Task<bool> SkipToAsync(ulong trackId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (GetPlaybackService()?.QueueProvider is not { IsSkipToSupported: true } provider)
        {
            return false;
        }
        return await provider.SkipToAsync(trackId).ConfigureAwait(false);
    }

    /// <summary>
    /// Removes the specified track from the active queue.
    /// </summary>
    /// <returns><see langword="false"/> when the queue does not support it or does not contain the track.</returns>
    public async Task<bool> RemoveFromQueueAsync(ulong trackId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (GetPlaybackService()?.QueueProvider is not { IsRemoveSupported: true } provider)
        {
            return false;
        }
        return await provider.RemoveAsync(trackId).ConfigureAwait(false);
    }

    /// <summary>
    /// Toggles playback between playing and paused.
    /// </summary>
    public async Task PlayPauseAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var service = GetPlaybackService();
        if (service is null) return;
        await service.PlayPauseAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Skips to the previous track (or rewinds to the start according to playback preferences).
    /// </summary>
    public async Task PreviousAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var service = GetPlaybackService();
        if (service is null) return;
        await service.TryPreviousAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Skips to the next track in the queue.
    /// </summary>
    public async Task NextAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var service = GetPlaybackService();
        if (service is null) return;
        await service.TryNextAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Seeks playback to the specified position in milliseconds.
    /// </summary>
    public async Task SeekAsync(double positionMilliseconds, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var service = GetPlaybackService();
        if (service is null) return;

        var clampedMs = Math.Max(0d, positionMilliseconds);
        var target = TimeSpan.FromMilliseconds(clampedMs);
        await service.SeekAsync(target).ConfigureAwait(false);
    }

    /// <summary>
    /// Sets the playback volume in the range [0.0, 1.0].
    /// </summary>
    public void SetVolume(double volume)
    {
        var service = GetPlaybackService();
        if (service is null) return;

        var clamped = Math.Clamp(volume, 0d, 1d);
        if (Math.Abs(service.Volume - clamped) < 0.001d) return;
        service.Volume = clamped;
    }

    /// <summary>
    /// Cycles through the supported playback modes: Sequential -> RepeatAll -> RepeatOne -> Shuffle.
    /// </summary>
    public void SwitchPlaybackMode()
    {
        var service = GetPlaybackService();
        if (service?.QueueProvider is not { IsSwitchPlaybackModeSupported: true } queueProvider)
        {
            return;
        }

        queueProvider.CurrentPlaybackMode = queueProvider.CurrentPlaybackMode switch
        {
            PlaybackMode.Sequential => PlaybackMode.RepeatAll,
            PlaybackMode.RepeatAll => PlaybackMode.RepeatOne,
            PlaybackMode.RepeatOne => PlaybackMode.Shuffle,
            _ => PlaybackMode.Sequential
        };
    }

    /// <summary>
    /// Explicitly sets the queue's playback mode if supported.
    /// </summary>
    public void SetPlaybackMode(PlaybackMode mode)
    {
        var service = GetPlaybackService();
        if (service?.QueueProvider is not { IsSwitchPlaybackModeSupported: true } queueProvider)
        {
            return;
        }

        queueProvider.CurrentPlaybackMode = mode;
    }

    /// <summary>
    /// Likes or unlikes the currently playing track for the signed-in user.
    /// </summary>
    /// <remarks>
    /// Convenience over <see cref="LibraryController.SetTrackLikedAsync"/>, which owns the liked tracks.
    /// </remarks>
    public Task<bool> ToggleLikeAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        ulong trackId;
        lock (_stateLock)
        {
            if (_state.CurrentTrack is not { } currentTrack)
            {
                return Task.FromResult(false);
            }
            trackId = currentTrack.TrackId;
        }

        return _library.SetTrackLikedAsync(trackId, !_library.IsTrackLiked(trackId), cancellationToken);
    }

    /// <summary>
    /// Refreshes the signed-in user's liked track IDs from the server.
    /// </summary>
    /// <remarks>
    /// Convenience over <see cref="LibraryController.RefreshLikedTracksAsync"/>, which owns the liked tracks.
    /// </remarks>
    public Task RefreshLikeListAsync(CancellationToken cancellationToken = default) =>
        _library.RefreshLikedTracksAsync(cancellationToken);

    /// <summary>
    /// Selects an equalizer preset by key (for example <c>"Off"</c>, <c>"Acoustic"</c>, or <c>"Custom"</c>).
    /// </summary>
    public void SelectEqualizerPreset(string presetKey)
    {
        var service = GetPlaybackService();
        if (service is null) return;

        var normalizedKey = NormalizeEqualizerPresetKey(presetKey);
        if (normalizedKey is "Custom" && service.CustomEqualizerEffect is null)
        {
            var currentKey = NormalizeEqualizerPresetKey(service.EqualizerEffectKey);
            service.CustomEqualizerEffect = AudioEqualizerPresets.ResolveGains(
                currentKey,
                service.CustomEqualizerEffect
            );
        }

        service.EqualizerEffectKey = normalizedKey;
        PublishAudioSettings();
    }

    /// <summary>
    /// Updates a single equalizer band gain (in dB, clamped to +/-12 dB) and switches the active preset to <c>"Custom"</c>.
    /// </summary>
    public void SetEqualizerBandGain(int bandIndex, double gainDb)
    {
        if (bandIndex < 0 || bandIndex >= AudioEqualizerPresets.BandCount) return;

        var service = GetPlaybackService();
        if (service is null) return;

        var currentKey = NormalizeEqualizerPresetKey(service.EqualizerEffectKey);
        var gains = AudioEqualizerPresets.ResolveGains(currentKey, service.CustomEqualizerEffect);
        gains[bandIndex] = Math.Clamp(
            gainDb,
            -AudioEqualizerPresets.MaxGainAbsolute,
            AudioEqualizerPresets.MaxGainAbsolute
        );

        service.CustomEqualizerEffect = gains;
        service.EqualizerEffectKey = "Custom";
        PublishAudioSettings();
    }

    /// <summary>
    /// Refreshes and returns the currently available audio playback output devices.
    /// </summary>
    public AudioOutputDeviceOption[] RefreshOutputDevices()
    {
        var service = GetPlaybackService();
        var devices = QueryOutputDevices(service as IAudioOutputDeviceProvider);

        lock (_stateLock)
        {
            _availableOutputDevices = devices;
        }

        PublishAudioSettings();
        return devices;
    }

    /// <summary>
    /// Switches the active audio output device without restarting playback.
    /// Pass <see langword="null"/> or <c>"Default"</c> to follow the system default output device.
    /// </summary>
    public async Task<bool> SwitchOutputDeviceAsync(string? deviceId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var service = GetPlaybackService();
        if (service is not IAudioOutputDeviceProvider provider)
        {
            return false;
        }

        var targetId = NormalizeAudioOutputDeviceId(deviceId);
        var currentId = NormalizeAudioOutputDeviceId(service.AudioOutputDeviceId);
        if (string.Equals(targetId, currentId, StringComparison.Ordinal))
        {
            return true;
        }

        lock (_stateLock)
        {
            if (_isSwitchingOutputDevice) return false;
            _isSwitchingOutputDevice = true;
        }

        PublishAudioSettings();

        var succeeded = false;
        try
        {
            succeeded = await provider.SwitchOutputDeviceAsync(targetId, cancellationToken).ConfigureAwait(false);
            return succeeded;
        }
        finally
        {
            AudioOutputDeviceOption[]? refreshedDevices = null;
            if (!succeeded)
            {
                refreshedDevices = QueryOutputDevices(provider);
            }

            lock (_stateLock)
            {
                if (refreshedDevices is not null)
                {
                    _availableOutputDevices = refreshedDevices;
                }
                _isSwitchingOutputDevice = false;
            }

            PublishAudioSettings();
        }
    }

    /// <summary>
    /// Returns the canonical web share URL for the currently playing track, or null if none is active.
    /// </summary>
    public string? GetCurrentTrackShareUrl()
    {
        var currentTrack = State.CurrentTrack;
        return currentTrack is null ? null : $"https://music.163.com/song?id={currentTrack.TrackId}";
    }

    private async Task<bool> EnqueueAsync(IAudioTrack<ulong> track, bool playNext, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(track);
        cancellationToken.ThrowIfCancellationRequested();
        var service = GetPlaybackService();
        if (service is null) return false;

        PlaybackQueueProvider<ulong>? provider;
        lock (_queueGate)
        {
            provider = service.QueueProvider;
            if (provider is null)
            {
                _queueGeneration++;
                service.QueueProvider = new NormalQueueProvider<ulong>([track]);
                return true;
            }
        }

        if (!provider.IsPendSupported) return false;
        return playNext
            ? await provider.PrependAsync(track).ConfigureAwait(false)
            : await provider.AppendAsync(track).ConfigureAwait(false);
    }

    /// <summary>
    /// Loads the next batch of personal radio tracks. Errors propagate to the station, which treats them as
    /// "no tracks available".
    /// </summary>
    private static async Task<IEnumerable<IAudioTrack<ulong>>> LoadPersonalStationTracksAsync()
    {
        var response = await Client.Account.GetRadioTracks().ConfigureAwait(false);
        return response.Tracks.Select(static t => (IAudioTrack<ulong>)t.ToBusinessModel()).ToArray();
    }

    private IPlaybackService<ulong>? GetPlaybackService()
    {
        EnsureAttached();
        lock (_stateLock)
        {
            return _playbackService;
        }
    }

    private void EnsureAttached()
    {
        IPlaybackService<ulong> service;
        lock (_stateLock)
        {
            if (_playbackService is not null) return;
            if (ServicesProvider.GetService<IPlaybackService<ulong>>() is not { } resolved) return;

            service = resolved;
            _playbackService = service;
            service.QueueProviderChanged += OnQueueProviderChanged;
            service.IsPlayingChanged += OnIsPlayingChanged;
            service.PlaybackPositionChanged += OnPlaybackPositionChanged;
            service.VolumeChanged += OnVolumeChanged;
            service.EqualizerChanged += OnEqualizerChanged;
            service.AudioOutputDeviceChanged += OnAudioOutputDeviceChanged;
        }

        SyncQueueProvider(service);
        var devices = QueryOutputDevices(service as IAudioOutputDeviceProvider);
        lock (_stateLock)
        {
            _availableOutputDevices = devices;
        }
        RefreshTimeline();

        PublishState();
        PublishTimeline();
        PublishQueue();
        PublishAudioSettings();
    }

    /// <summary>
    /// Moves the queue event subscriptions to the service's current queue provider.
    /// </summary>
    /// <remarks>
    /// Re-reads the service after switching, so that a provider replaced concurrently is never left attached.
    /// </remarks>
    private void SyncQueueProvider(IPlaybackService<ulong> service)
    {
        while (true)
        {
            var provider = service.QueueProvider;
            lock (_stateLock)
            {
                if (!ReferenceEquals(_queueProvider, provider))
                {
                    if (_queueProvider is not null)
                    {
                        _queueProvider.PlaybackModeChanged -= OnPlaybackModeChanged;
                        _queueProvider.CurrentTrackChanged -= OnCurrentTrackChanged;
                        _queueProvider.UpcomingTracksChanged -= OnUpcomingTracksChanged;
                    }

                    _queueProvider = provider;

                    if (provider is not null)
                    {
                        provider.PlaybackModeChanged += OnPlaybackModeChanged;
                        provider.CurrentTrackChanged += OnCurrentTrackChanged;
                        provider.UpcomingTracksChanged += OnUpcomingTracksChanged;
                    }
                }
            }

            if (ReferenceEquals(service.QueueProvider, provider)) return;
        }
    }

    private void OnQueueProviderChanged(object? sender, QueueProviderChangedEventArgs<ulong> e)
    {
        IPlaybackService<ulong>? service;
        lock (_stateLock)
        {
            service = _playbackService;
        }
        if (service is null) return;

        SyncQueueProvider(service);
        RefreshTimeline();
        PublishState();
        PublishTimeline();
        // The new provider announces its initial upcoming tracks before we subscribe to it, so read them here.
        PublishQueue();
    }

    private void OnIsPlayingChanged(object? sender, IsPlayingChangedEventArgs e) => PublishState();

    private void OnVolumeChanged(object? sender, VolumeChangedEventArgs e) => PublishState();

    private void OnPlaybackPositionChanged(object? sender, PlaybackPositionChangedEventArgs e)
    {
        RefreshTimeline();
        PublishTimeline();
    }

    private void OnEqualizerChanged(object? sender, EqualizerChangedEventArgs e) => PublishAudioSettings();

    private void OnAudioOutputDeviceChanged(object? sender, AudioOutputDeviceChangedEventArgs e) => PublishAudioSettings();

    private void OnPlaybackModeChanged(object? sender, PlaybackModeChangedEventArgs e) => PublishState();

    private void OnCurrentTrackChanged(object? sender, CurrentTrackChangedEventArgs<ulong> e)
    {
        // Raised while the provider holds its own lock: only touch our own state under _stateLock.
        var durationMs = e.CurrentTrack is { } track
            ? Math.Max(0d, track.Duration.TotalMilliseconds)
            : 0d;
        lock (_stateLock)
        {
            if (!ReferenceEquals(sender, _queueProvider)) return;
            _timeline = new PlaybackTimelineSnapshot(0d, durationMs);
        }
        PublishState();
        PublishTimeline();
    }

    private void OnUpcomingTracksChanged(object? sender, UpcomingTracksChangedEventArgs<ulong> e)
    {
        if (sender is PlaybackQueueProvider<ulong> provider)
        {
            PublishQueue(provider, e.UpcomingTracks);
        }
    }

    private void OnLibrarySnapshotChanged(object? sender, LibrarySnapshot library)
    {
        lock (_stateLock)
        {
            // Library snapshots also change for playlist updates; only liked-track changes affect playback state.
            if (_likedTracksRevision == library.LikedTracksRevision)
            {
                return;
            }
            _likedTracksRevision = library.LikedTracksRevision;
        }
        PublishState();
    }

    private void RefreshTimeline()
    {
        IPlaybackService<ulong>? service;
        PlaybackQueueProvider<ulong>? queue;
        lock (_stateLock)
        {
            service = _playbackService;
            queue = _queueProvider;
        }

        var timeline = ComputeTimeline(service, queue);
        lock (_stateLock)
        {
            _timeline = timeline;
        }
    }

    private static PlaybackTimelineSnapshot ComputeTimeline(
        IPlaybackService<ulong>? service,
        PlaybackQueueProvider<ulong>? queue
    )
    {
        if (service?.PlaybackPosition is { } position)
        {
            var totalMs = position.Total.TotalMilliseconds;
            if (totalMs <= 0d && queue?.CurrentTrack is { } track)
            {
                totalMs = track.Duration.TotalMilliseconds;
            }
            return new PlaybackTimelineSnapshot(
                PositionMilliseconds: Math.Max(0d, position.Current.TotalMilliseconds),
                DurationMilliseconds: Math.Max(0d, totalMs)
            );
        }

        return queue?.CurrentTrack is { } currentTrack
            ? new PlaybackTimelineSnapshot(0d, Math.Max(0d, currentTrack.Duration.TotalMilliseconds))
            : new PlaybackTimelineSnapshot(0d, 0d);
    }

    private void PublishState()
    {
        var version = Interlocked.Increment(ref _stateVersion);
        var snapshot = BuildState();
        lock (_stateLock)
        {
            if (version < _appliedStateVersion) return;
            _appliedStateVersion = version;
            _state = snapshot;
        }
        StateChanged?.Invoke(this, snapshot);
    }

    private void PublishTimeline()
    {
        PlaybackTimelineSnapshot timeline;
        lock (_stateLock)
        {
            timeline = _timeline;
        }
        PositionChanged?.Invoke(this, timeline);
    }

    private void PublishQueue()
    {
        PlaybackQueueProvider<ulong>? provider;
        lock (_stateLock)
        {
            provider = _queueProvider;
        }
        PublishQueue(provider, provider is { IsPeekSupported: true } ? provider.UpcomingTracks : null);
    }

    private void PublishQueue(PlaybackQueueProvider<ulong>? provider, IReadOnlyList<IAudioTrack<ulong>>? upcomingTracks)
    {
        var version = Interlocked.Increment(ref _queueVersion);
        var snapshot = BuildQueue(provider, upcomingTracks);
        lock (_stateLock)
        {
            // Drop updates from a provider that has since been replaced.
            if (!ReferenceEquals(provider, _queueProvider) || version < _appliedQueueVersion) return;
            _appliedQueueVersion = version;
            _queue = snapshot;
        }
        QueueChanged?.Invoke(this, snapshot);
    }

    private void PublishAudioSettings()
    {
        var version = Interlocked.Increment(ref _audioSettingsVersion);
        var settings = BuildAudioSettings();
        lock (_stateLock)
        {
            if (version < _appliedAudioSettingsVersion) return;
            _appliedAudioSettingsVersion = version;
            _audioSettings = settings;
        }
        AudioSettingsChanged?.Invoke(this, settings);
    }

    private static PlaybackQueueSnapshot BuildQueue(
        PlaybackQueueProvider<ulong>? provider,
        IReadOnlyList<IAudioTrack<ulong>>? upcomingTracks
    )
    {
        if (provider is null)
        {
            return BuildEmptyQueue();
        }

        var isAvailable = provider.IsPeekSupported;
        return new PlaybackQueueSnapshot(
            IsAvailable: isAvailable,
            CanSkipTo: provider.IsSkipToSupported,
            CanRemove: provider.IsRemoveSupported,
            CanEnqueue: provider.IsPendSupported,
            UpcomingTracks: isAvailable && upcomingTracks is not null
                ? upcomingTracks.Select(static (t, i) => TrackItem.FromAudioTrack(t, i + 1)).ToArray()
                : []
        );
    }

    private static PlaybackQueueSnapshot BuildEmptyQueue() => new(
        IsAvailable: false,
        CanSkipTo: false,
        CanRemove: false,
        // Enqueuing with no active queue starts a new one.
        CanEnqueue: true,
        UpcomingTracks: []
    );

    private AudioSettingsSnapshot BuildAudioSettings()
    {
        IPlaybackService<ulong>? service;
        bool isSwitchingOutputDevice;
        AudioOutputDeviceOption[] availableOutputDevices;
        lock (_stateLock)
        {
            service = _playbackService;
            isSwitchingOutputDevice = _isSwitchingOutputDevice;
            availableOutputDevices = _availableOutputDevices;
        }

        var presetKey = NormalizeEqualizerPresetKey(service?.EqualizerEffectKey);
        var gains = AudioEqualizerPresets.ResolveGains(presetKey, service?.CustomEqualizerEffect);
        var canSelectDevice = service is IAudioOutputDeviceProvider;
        var selectedDeviceId = NormalizeAudioOutputDeviceId(service?.AudioOutputDeviceId);

        return new AudioSettingsSnapshot(
            EqualizerPresetKey: presetKey,
            AvailableEqualizerPresetKeys: EqualizerPresetKeys,
            EqualizerBandFrequencies: [.. AudioEqualizerPresets.FrequencyCenters],
            EqualizerBandGains: gains,
            EqualizerMaxGainAbsolute: AudioEqualizerPresets.MaxGainAbsolute,
            CanSelectOutputDevice: canSelectDevice && !isSwitchingOutputDevice,
            IsSwitchingOutputDevice: isSwitchingOutputDevice,
            SelectedOutputDeviceId: selectedDeviceId,
            AvailableOutputDevices: [.. availableOutputDevices]
        );
    }

    private static AudioSettingsSnapshot BuildEmptyAudioSettings() => new(
        EqualizerPresetKey: "Off",
        AvailableEqualizerPresetKeys: EqualizerPresetKeys,
        EqualizerBandFrequencies: [.. AudioEqualizerPresets.FrequencyCenters],
        EqualizerBandGains: new double[AudioEqualizerPresets.BandCount],
        EqualizerMaxGainAbsolute: AudioEqualizerPresets.MaxGainAbsolute,
        CanSelectOutputDevice: false,
        IsSwitchingOutputDevice: false,
        SelectedOutputDeviceId: null,
        AvailableOutputDevices: []
    );

    private static string[] BuildEqualizerPresetKeys()
    {
        List<string> keys = ["Off"];
        foreach (var key in AudioEqualizerPresets.PresetGains.Keys)
        {
            if (key is "Off") continue;
            keys.Add(key);
        }
        keys.Add("Custom");
        return [.. keys];
    }

    private static string NormalizeEqualizerPresetKey(string? presetKey)
    {
        if (string.IsNullOrWhiteSpace(presetKey)) return "Off";
        if (presetKey is "Custom" || AudioEqualizerPresets.PresetGains.ContainsKey(presetKey))
        {
            return presetKey;
        }
        return "Off";
    }

    private static string? NormalizeAudioOutputDeviceId(string? deviceId) =>
        string.IsNullOrWhiteSpace(deviceId) || deviceId is "Default" ? null : deviceId;

    private static AudioOutputDeviceOption[] QueryOutputDevices(IAudioOutputDeviceProvider? provider)
    {
        if (provider is null) return [];
        try
        {
            return provider.GetAvailableOutputDevices()
                .Select(static d => new AudioOutputDeviceOption(d.Id, d.Name, d.IsDefault))
                .ToArray();
        }
        catch
        {
            return [];
        }
    }

    private PlaybackStateSnapshot BuildState()
    {
        IPlaybackService<ulong>? service;
        PlaybackQueueProvider<ulong>? queue;
        PlaybackTimelineSnapshot timeline;
        lock (_stateLock)
        {
            service = _playbackService;
            queue = _queueProvider;
            timeline = _timeline;
        }

        var track = queue?.CurrentTrack;
        var currentTrack = track is not null ? TrackItem.FromAudioTrack(track, 0) : null;
        var isLoggedIn = AccountController.Current.IsLoggedIn;
        var isLiked = track is not null && isLoggedIn && _library.IsTrackLiked(track.TrackId);

        var durationMs = timeline.DurationMilliseconds > 0d
            ? timeline.DurationMilliseconds
            : (currentTrack?.DurationMilliseconds ?? 0d);

        return new PlaybackStateSnapshot(
            IsControlAvailable: queue is not null,
            IsPlaying: service?.IsPlaying ?? false,
            IsPreviousAvailable: queue?.IsPreviousSupported ?? false,
            IsNextAvailable: queue?.IsNextSupported ?? false,
            IsPlaybackModeSwitchable: queue?.IsSwitchPlaybackModeSupported ?? false,
            IsQueueAvailable: queue?.IsPeekSupported ?? false,
            PlaybackMode: queue?.CurrentPlaybackMode ?? PlaybackMode.Sequential,
            Volume: service?.Volume ?? 1.0d,
            IsLiked: isLiked,
            CanLike: isLoggedIn && track is not null,
            CurrentTrack: currentTrack,
            PlaybackSource: queue?.Source,
            PositionMilliseconds: timeline.PositionMilliseconds,
            DurationMilliseconds: durationMs
        );
    }

    private static PlaybackStateSnapshot BuildEmptyState() => new(
        IsControlAvailable: false,
        IsPlaying: false,
        IsPreviousAvailable: false,
        IsNextAvailable: false,
        IsPlaybackModeSwitchable: false,
        IsQueueAvailable: false,
        PlaybackMode: PlaybackMode.Sequential,
        Volume: 1.0d,
        IsLiked: false,
        CanLike: false,
        CurrentTrack: null,
        PlaybackSource: null,
        PositionMilliseconds: 0d,
        DurationMilliseconds: 0d
    );
}
