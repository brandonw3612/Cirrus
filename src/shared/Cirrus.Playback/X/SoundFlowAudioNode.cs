using Cirrus.Models.Business.Playback;
using Cirrus.Models.Shared.Track;
using SoundFlow.Components;
using SoundFlow.Interfaces;

namespace Cirrus.Playback.X;

/// <summary>
/// Audio node encapsulating a SoundFlow <see cref="SoundPlayer"/>, its data provider,
/// and the backing stream for a single track.
/// </summary>
/// <typeparam name="TTrackIdentifier">Type of track identifier.</typeparam>
internal sealed class SoundFlowAudioNode<TTrackIdentifier> : IDisposable
    where TTrackIdentifier : notnull
{
    private readonly Stream _backingStream;
    private bool _isAttached;
    private int _disposed;

    /// <summary>
    /// Track associated with the audio node.
    /// </summary>
    public IAudioTrack<TTrackIdentifier> Track { get; }

    /// <summary>
    /// Audio quality of the loaded stream.
    /// </summary>
    public AudioQuality AudioQuality { get; }

    /// <summary>
    /// Underlying SoundFlow player component.
    /// </summary>
    public SoundPlayer Player { get; }

    /// <summary>
    /// Underlying SoundFlow data provider.
    /// </summary>
    public ISoundDataProvider DataProvider { get; }

    /// <summary>
    /// Resolved total duration of the audio track.
    /// </summary>
    public TimeSpan Duration { get; }

    /// <summary>
    /// Current playback position of the player.
    /// </summary>
    public TimeSpan Position
    {
        get
        {
            if (IsDisposed) return TimeSpan.Zero;
            var seconds = Player.Time;
            if (!float.IsFinite(seconds) || seconds < 0f) return TimeSpan.Zero;
            var pos = TimeSpan.FromSeconds(seconds);
            return Duration > TimeSpan.Zero && pos > Duration ? Duration : pos;
        }
    }

    /// <summary>
    /// Whether the node is currently attached to the audio mixer.
    /// </summary>
    public bool IsAttached
    {
        get => _isAttached;
        set
        {
            _isAttached = value;
            if (value) LastAccessTime = DateTimeOffset.UtcNow;
        }
    }

    /// <summary>
    /// Last time this node was attached or accessed.
    /// </summary>
    public DateTimeOffset LastAccessTime { get; private set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// Whether this track is eligible for crossfading (tracks longer than 1 minute).
    /// </summary>
    public bool IsCrossfadable => Duration.TotalMinutes > 1d || Track.Duration.TotalMinutes > 1d;

    /// <summary>
    /// Whether this node has been disposed.
    /// </summary>
    public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    public SoundFlowAudioNode(
        IAudioTrack<TTrackIdentifier> track,
        AudioQuality audioQuality,
        SoundPlayer player,
        ISoundDataProvider dataProvider,
        Stream backingStream)
    {
        Track = track;
        AudioQuality = audioQuality;
        Player = player;
        DataProvider = dataProvider;
        _backingStream = backingStream;
        Duration = ResolveDuration(player, dataProvider, track);
    }

    public void Touch() => LastAccessTime = DateTimeOffset.UtcNow;

    public void Play()
    {
        if (IsDisposed) return;
        Player.Play();
    }

    public void Pause()
    {
        if (IsDisposed) return;
        Player.Pause();
    }

    public void Stop()
    {
        if (IsDisposed) return;
        Player.Stop();
    }

    public bool Seek(TimeSpan position)
    {
        if (IsDisposed) return false;
        if (position < TimeSpan.Zero) position = TimeSpan.Zero;
        if (Duration > TimeSpan.Zero && position > Duration) position = Duration;
        return Player.Seek(position);
    }

    public void SetGain(double gain)
    {
        if (IsDisposed) return;
        Player.Volume = (float)Math.Clamp(gain, 0d, 1d);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;

        try { Player.Stop(); } catch { /* Ignored. */ }
        try { Player.Dispose(); } catch { /* Ignored. */ }
        try { DataProvider.Dispose(); } catch { /* Ignored. */ }
        try { _backingStream.Dispose(); } catch { /* Ignored. */ }
    }

    private static TimeSpan ResolveDuration(
        SoundPlayer player,
        ISoundDataProvider dataProvider,
        IAudioTrack<TTrackIdentifier> track)
    {
        if (float.IsFinite(player.Duration) && player.Duration > 0f)
        {
            return TimeSpan.FromSeconds(player.Duration);
        }

        if (dataProvider.FormatInfo is { Duration: var formatDuration } && formatDuration > TimeSpan.Zero)
        {
            return formatDuration;
        }

        return track.Duration > TimeSpan.Zero ? track.Duration : TimeSpan.Zero;
    }
}
