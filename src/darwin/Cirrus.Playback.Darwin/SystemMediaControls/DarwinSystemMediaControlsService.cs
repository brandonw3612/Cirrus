using System.Diagnostics;
using Cirrus.Models.Business.Playback;
using Cirrus.Playback.EventArgs;
using Cirrus.Playback.Primitives;

namespace Cirrus.Playback.Darwin.SystemMediaControls;

/// <summary>
/// Darwin implementation of <see cref="ISystemMediaControlsService{TTrackIdentifier}"/> backed by a
/// native Swift <see cref="ISystemMediaControlsBridge"/> (<c>MPNowPlayingInfoCenter</c> / <c>MPRemoteCommandCenter</c>).
/// Performs timeline drift throttling on the .NET side to avoid redundant cross-FFI updates during playback.
/// </summary>
public sealed class DarwinSystemMediaControlsService : ISystemMediaControlsService<ulong>
{
    private const double PlayingDriftThresholdSeconds = 0.5;
    private const double PausedDeltaThresholdSeconds = 0.25;
    private const double DurationDeltaThresholdSeconds = 0.5;
    private const double BackwardSeekToleranceSeconds = 0.05;

    private readonly Lock _syncLock = new();
    private readonly ISystemMediaControlsBridge _bridge;

    private SystemMediaPlaybackStatus _lastStatus = SystemMediaPlaybackStatus.Stopped;
    private IAudioTrack<ulong>? _lastTrack;
    private SystemMediaTimeline? _lastTimeline;

    private bool _hasPublishedTimeline;
    private double? _publishedElapsedSeconds;
    private double? _publishedTotalSeconds;
    private long _publishedTimestamp;
    private SystemMediaPlaybackStatus _publishedStatus = SystemMediaPlaybackStatus.Stopped;
    private int _disposed;

    /// <inheritdoc />
    public event EventHandler<SystemMediaCommandEventArgs>? CommandReceived;

    /// <summary>
    /// Initializes a new instance of <see cref="DarwinSystemMediaControlsService"/> and attaches
    /// a command dispatcher to <paramref name="bridge"/>.
    /// </summary>
    /// <param name="bridge">The native Darwin bridge implementation.</param>
    public DarwinSystemMediaControlsService(ISystemMediaControlsBridge bridge)
    {
        ArgumentNullException.ThrowIfNull(bridge);
        _bridge = bridge;
        _bridge.AttachCommandDispatcher(new SystemMediaCommandDispatcher(OnBridgeCommandReceived));
    }

    /// <inheritdoc />
    public void UpdateCapabilities(SystemMediaControlCapabilities capabilities)
    {
        if (Volatile.Read(ref _disposed) != 0) return;

        lock (_syncLock)
        {
            if (Volatile.Read(ref _disposed) != 0) return;
            _bridge.UpdateCapabilities(capabilities);
        }
    }

    /// <inheritdoc />
    public void UpdatePlaybackStatus(SystemMediaPlaybackStatus status)
    {
        if (Volatile.Read(ref _disposed) != 0) return;

        lock (_syncLock)
        {
            if (Volatile.Read(ref _disposed) != 0) return;

            _lastStatus = status;

            // Flush the latest known timeline before changing playback rate/state so macOS freezes/resumes at the exact position.
            if (_lastTrack is not null && _lastTimeline is { } timeline)
            {
                PublishTimelineLocked(timeline, status);
            }
            else
            {
                _publishedStatus = status;
                _publishedTimestamp = Stopwatch.GetTimestamp();
            }

            _bridge.UpdatePlaybackStatus(status);
        }
    }

    /// <inheritdoc />
    public void UpdateTimeline((TimeSpan Current, TimeSpan Total)? position)
    {
        if (Volatile.Read(ref _disposed) != 0) return;

        lock (_syncLock)
        {
            if (Volatile.Read(ref _disposed) != 0) return;

            var timeline = position is { Current: var current, Total: var total }
                ? new SystemMediaTimeline(current, total)
                : (SystemMediaTimeline?)null;

            _lastTimeline = timeline;

            if (!ShouldPublishTimelineUpdateLocked(timeline))
            {
                return;
            }

            PublishTimelineLocked(timeline, _lastStatus);
        }
    }

    /// <inheritdoc />
    public void UpdateMetadata(IAudioTrack<ulong>? track)
    {
        if (Volatile.Read(ref _disposed) != 0) return;

        lock (_syncLock)
        {
            if (Volatile.Read(ref _disposed) != 0) return;

            var previousTrackId = _lastTrack?.TrackId;
            _lastTrack = track;

            if (track is null || previousTrackId != track.TrackId)
            {
                _lastTimeline = null;
                ResetPublishedTimelineLocked();
            }

            var metadata = track is null
                ? null
                : new SystemMediaTrackMetadata(
                    track.TrackId,
                    track.Title,
                    track.DisplayArtist,
                    track.DisplayAlbum,
                    track.Duration,
                    track.AlbumArtworkUri);

            _bridge.UpdateMetadata(metadata);
        }
    }

    /// <inheritdoc />
    public void Reset()
    {
        if (Volatile.Read(ref _disposed) != 0) return;

        lock (_syncLock)
        {
            if (Volatile.Read(ref _disposed) != 0) return;

            _lastStatus = SystemMediaPlaybackStatus.Stopped;
            _lastTrack = null;
            _lastTimeline = null;
            ResetPublishedTimelineLocked();

            _bridge.Reset();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;

        lock (_syncLock)
        {
            _lastStatus = SystemMediaPlaybackStatus.Stopped;
            _lastTrack = null;
            _lastTimeline = null;
            ResetPublishedTimelineLocked();

            _bridge.Dispose();
        }
    }

    private void OnBridgeCommandReceived(SystemMediaCommand command, TimeSpan? requestedPosition)
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        CommandReceived?.Invoke(this, new SystemMediaCommandEventArgs(command, requestedPosition));
    }

    private void PublishTimelineLocked(SystemMediaTimeline? timeline, SystemMediaPlaybackStatus status)
    {
        if (timeline is { Current: var current, Total: var total })
        {
            _hasPublishedTimeline = true;
            _publishedElapsedSeconds = Math.Max(0.0, current.TotalSeconds);
            _publishedTotalSeconds = total.TotalSeconds > 0 ? total.TotalSeconds : null;
            _publishedStatus = status;
            _publishedTimestamp = Stopwatch.GetTimestamp();
        }
        else
        {
            ResetPublishedTimelineLocked();
        }

        _bridge.UpdateTimeline(timeline);
    }

    private void ResetPublishedTimelineLocked()
    {
        _hasPublishedTimeline = false;
        _publishedElapsedSeconds = null;
        _publishedTotalSeconds = null;
        _publishedStatus = SystemMediaPlaybackStatus.Stopped;
        _publishedTimestamp = 0;
    }

    private bool ShouldPublishTimelineUpdateLocked(SystemMediaTimeline? timeline)
    {
        if (_lastTrack is null)
        {
            return false;
        }

        if (timeline is not { Current: var current, Total: var total })
        {
            return _hasPublishedTimeline;
        }

        if (!_hasPublishedTimeline || !_publishedElapsedSeconds.HasValue)
        {
            return true;
        }

        var currentSeconds = Math.Max(0.0, current.TotalSeconds);
        var totalSeconds = Math.Max(0.0, total.TotalSeconds);

        if (totalSeconds > 0 &&
            (!_publishedTotalSeconds.HasValue || Math.Abs(totalSeconds - _publishedTotalSeconds.Value) >= DurationDeltaThresholdSeconds))
        {
            return true;
        }

        if (_publishedStatus == SystemMediaPlaybackStatus.Playing)
        {
            if (currentSeconds + BackwardSeekToleranceSeconds < _publishedElapsedSeconds.Value)
            {
                return true;
            }

            var elapsedSincePublish = Stopwatch.GetElapsedTime(_publishedTimestamp).TotalSeconds;
            var expectedSeconds = _publishedElapsedSeconds.Value + elapsedSincePublish;
            return Math.Abs(currentSeconds - expectedSeconds) >= PlayingDriftThresholdSeconds;
        }

        return Math.Abs(currentSeconds - _publishedElapsedSeconds.Value) >= PausedDeltaThresholdSeconds;
    }
}
