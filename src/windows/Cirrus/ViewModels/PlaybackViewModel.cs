using System.Collections.ObjectModel;
using Cirrus.Application.Controllers;
using Cirrus.Application.Models;
using Cirrus.Application.Snapshots;
using Cirrus.Extensions;
using Cirrus.Helpers;
using Cirrus.Models.Business.Playback;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Windows.Storage.Streams;

namespace Cirrus.ViewModels;

/// <summary>
/// App-wide, bindable view of <see cref="PlaybackController"/> state, updated on the UI thread.
/// Also the UI's entry point for transport controls.
/// </summary>
public sealed partial class PlaybackViewModel : ObservableObject
{
    private static readonly Uri DefaultAlbumArtworkUri = new("ms-appx:///Assets/Images/DefaultAlbumArtwork.png");
    private const string DefaultTrackTitle = "Cirrus";
    private const string DefaultArtists = "Dedicated to creators";

    private readonly PlaybackController _controller = PlaybackController.Current;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly ObservableCollection<TrackItem> _upcomingTracks = [];
    private int _isStateUpdatePending;
    private int _isTimelineUpdatePending;
    private int _isQueueUpdatePending;
    private double _volume;
    private double _positionMilliseconds;

    /// <summary>
    /// The tracks that will play after the current one, in queue order.
    /// </summary>
    /// <remarks>
    /// Items are kept across updates so the list view only sees real insertions, removals and moves.
    /// As a result, an item's <see cref="TrackItem.Index"/> is the one it had when it was added:
    /// use its position in this collection instead.
    /// </remarks>
    public ReadOnlyObservableCollection<TrackItem> UpcomingTracks { get; }

    [ObservableProperty] public partial bool IsControlAvailable { get; private set; }

    [ObservableProperty] public partial bool IsQueueAvailable { get; private set; }

    [ObservableProperty] public partial bool IsPreviousAvailable { get; private set; }

    [ObservableProperty] public partial bool IsNextAvailable { get; private set; }

    [ObservableProperty] public partial bool IsPlaybackModeSwitchable { get; private set; }

    [ObservableProperty] public partial bool IsPlaying { get; private set; }

    /// <summary>
    /// The playback mode's name, for <c>SwitchPresenter</c> cases.
    /// </summary>
    [ObservableProperty] public partial string CurrentPlaybackMode { get; private set; } = string.Empty;

    [ObservableProperty] public partial bool IsLiked { get; private set; }

    [ObservableProperty] public partial bool CanLike { get; private set; }

    [ObservableProperty] public partial bool CanSkipTo { get; private set; }

    [ObservableProperty] public partial bool CanRemove { get; private set; }

    [ObservableProperty] public partial bool CanEnqueue { get; private set; }

    [ObservableProperty] public partial TrackItem? CurrentTrack { get; private set; }

    [ObservableProperty] public partial PlaybackSource? PlaybackSource { get; private set; }

    [ObservableProperty] public partial bool HasPlaybackSource { get; private set; }

    [ObservableProperty] public partial bool CanNavigateToPlaybackSource { get; private set; }

    [ObservableProperty] public partial string PlaybackSourceEyebrow { get; private set; } = string.Empty;

    [ObservableProperty] public partial string PlaybackSourceTitle { get; private set; } = string.Empty;

    [ObservableProperty] public partial string PlaybackSourceIconGlyph { get; private set; } = "\uEC4F";

    [ObservableProperty] public partial Uri? PlaybackSourceArtworkUri { get; private set; }

    [ObservableProperty] public partial bool HasPlaybackSourceArtwork { get; private set; }

    [ObservableProperty] public partial CornerRadius PlaybackSourceArtworkCornerRadius { get; private set; } = new(6);

    [ObservableProperty] public partial string TrackTitle { get; private set; } = DefaultTrackTitle;

    [ObservableProperty] public partial string Artists { get; private set; } = DefaultArtists;

    [ObservableProperty] public partial bool IsExplicit { get; private set; }

    [ObservableProperty] public partial Uri AlbumArtworkUri { get; private set; } = DefaultAlbumArtworkUri;

    [ObservableProperty]
    public partial IRandomAccessStreamReference AlbumArtworkReference { get; private set; } =
        RandomAccessStreamReference.CreateFromUri(DefaultAlbumArtworkUri);

    [ObservableProperty] public partial double DurationMilliseconds { get; private set; }

    /// <summary>
    /// Playback volume in [0, 1]. Setting it changes the playback volume.
    /// </summary>
    public double Volume
    {
        get => _volume;
        set
        {
            var clamped = Math.Clamp(value, 0d, 1d);
            if (Math.Abs(clamped - _volume) < 1e-3) return;
            _controller.SetVolume(clamped);
        }
    }

    /// <summary>
    /// The volume icon's level: <c>"Mute"</c>, <c>"0"</c>, <c>"1"</c> or <c>"2"</c>, for <c>SwitchPresenter</c> cases.
    /// </summary>
    public string VolumeLevel => _volume switch
    {
        <= 0.001d => "Mute",
        < 1d / 3d => "0",
        < 2d / 3d => "1",
        _ => "2"
    };

    /// <summary>
    /// Playback position in milliseconds. Setting it seeks.
    /// </summary>
    public double CurrentPositionMilliseconds
    {
        get => _positionMilliseconds;
        set
        {
            if (Math.Abs(value - _positionMilliseconds) < 1e-3) return;
            _ = SeekAsync(value);
        }
    }

    /// <summary>
    /// Raised on the UI thread when a different track (or none) becomes current.
    /// </summary>
    public event EventHandler<TrackItem?>? CurrentTrackChanged;

    /// <summary>
    /// Raised on the UI thread after the playback position or duration has been updated.
    /// </summary>
    /// <remarks>
    /// Bursts of position updates are coalesced, so this is raised at most once per UI-thread turn.
    /// </remarks>
    public event EventHandler<PlaybackTimelineSnapshot>? PositionChanged;

    public PlaybackViewModel(DispatcherQueue dispatcherQueue)
    {
        _dispatcherQueue = dispatcherQueue;
        UpcomingTracks = new(_upcomingTracks);

        // Subscribe before reading so no change between the two is missed.
        _controller.StateChanged += OnStateChanged;
        _controller.PositionChanged += OnPositionChanged;
        _controller.QueueChanged += OnQueueChanged;
        ApplyState(_controller.State);
        ApplyTimeline(_controller.Timeline);
        ApplyQueue(_controller.Queue);
    }

    public Task SeekAsync(double positionMilliseconds) => _controller.SeekAsync(positionMilliseconds);

    [RelayCommand]
    private Task Previous() => _controller.PreviousAsync();

    [RelayCommand]
    private Task PlayPause() => _controller.PlayPauseAsync();

    [RelayCommand]
    private Task Next() => _controller.NextAsync();

    [RelayCommand]
    private void SwitchPlaybackMode() => _controller.SwitchPlaybackMode();

    [RelayCommand]
    private void NavigateToPlaybackSource() => PlaybackSourceHelper.Navigate(PlaybackSource);

    [RelayCommand]
    private async Task ToggleLike()
    {
        try
        {
            // The library applies the change right away and reverts it if the request fails,
            // so the button already shows the outcome.
            await _controller.ToggleLikeAsync();
        }
        catch
        {
            // Ignored.
        }
    }

    // The controller raises its events on any thread. Each stream coalesces bursts into a single UI-thread update
    // that reads the latest snapshot, which also avoids applying out-of-order deliveries.

    private void OnStateChanged(object? sender, PlaybackStateSnapshot _)
    {
        if (Interlocked.Exchange(ref _isStateUpdatePending, 1) == 1) return;
        _dispatcherQueue.TryEnqueue(() =>
        {
            Volatile.Write(ref _isStateUpdatePending, 0);
            ApplyState(_controller.State);
        });
    }

    private void OnPositionChanged(object? sender, PlaybackTimelineSnapshot _)
    {
        if (Interlocked.Exchange(ref _isTimelineUpdatePending, 1) == 1) return;
        _dispatcherQueue.TryEnqueue(() =>
        {
            Volatile.Write(ref _isTimelineUpdatePending, 0);
            ApplyTimeline(_controller.Timeline);
        });
    }

    private void OnQueueChanged(object? sender, PlaybackQueueSnapshot _)
    {
        if (Interlocked.Exchange(ref _isQueueUpdatePending, 1) == 1) return;
        _dispatcherQueue.TryEnqueue(() =>
        {
            Volatile.Write(ref _isQueueUpdatePending, 0);
            ApplyQueue(_controller.Queue);
        });
    }

    private void ApplyState(PlaybackStateSnapshot state)
    {
        IsControlAvailable = state.IsControlAvailable;
        IsQueueAvailable = state.IsQueueAvailable;
        IsPreviousAvailable = state.IsPreviousAvailable;
        IsNextAvailable = state.IsNextAvailable;
        IsPlaybackModeSwitchable = state.IsPlaybackModeSwitchable;
        IsPlaying = state.IsPlaying;
        CurrentPlaybackMode = state.PlaybackMode.ToString();
        IsLiked = state.IsLiked;
        CanLike = state.CanLike;

        if (Math.Abs(state.Volume - _volume) >= 1e-3)
        {
            _volume = state.Volume;
            OnPropertyChanged(nameof(Volume));
            OnPropertyChanged(nameof(VolumeLevel));
        }

        // Update source independently of track identity: replaying the same track from a different source changes it.
        if (state.PlaybackSource != PlaybackSource)
        {
            ApplyPlaybackSource(state.PlaybackSource);
        }

        // Snapshots rebuild the track item on every publish; only a different track counts as a change.
        if (state.CurrentTrack?.TrackId != CurrentTrack?.TrackId)
        {
            ApplyCurrentTrack(state.CurrentTrack);
        }
    }

    private void ApplyPlaybackSource(PlaybackSource? source)
    {
        PlaybackSource = source;
        HasPlaybackSource = PlaybackSourceHelper.IsDisplayable(source);
        CanNavigateToPlaybackSource = PlaybackSourceHelper.CanNavigate(source);
        PlaybackSourceEyebrow = PlaybackSourceHelper.GetEyebrow(source);
        PlaybackSourceTitle = PlaybackSourceHelper.GetDisplayTitle(source);
        PlaybackSourceIconGlyph = PlaybackSourceHelper.GetIconGlyph(source);
        var artworkUri = PlaybackSourceHelper.GetArtworkUri(source);
        PlaybackSourceArtworkUri = artworkUri;
        HasPlaybackSourceArtwork = artworkUri is not null;
        PlaybackSourceArtworkCornerRadius = PlaybackSourceHelper.IsCircularArtwork(source)
            ? new CornerRadius(22)
            : new CornerRadius(6);
    }

    private void ApplyCurrentTrack(TrackItem? track)
    {
        CurrentTrack = track;
        TrackTitle = track?.Title ?? DefaultTrackTitle;
        Artists = track?.DisplayArtist ?? DefaultArtists;
        IsExplicit = track?.IsExplicit ?? false;

        var artworkUri = Uri.TryCreate(track?.AlbumArtworkUrl, UriKind.Absolute, out var uri)
            ? uri
            : DefaultAlbumArtworkUri;
        if (artworkUri != AlbumArtworkUri)
        {
            AlbumArtworkUri = artworkUri;
            AlbumArtworkReference = RandomAccessStreamReference.CreateFromUri(artworkUri);
        }

        CurrentTrackChanged?.Invoke(this, track);
    }

    private void ApplyTimeline(PlaybackTimelineSnapshot timeline)
    {
        // A slider clamps its value to its maximum and writes the clamped value back, which would seek.
        // So grow the range before moving the position, and move the position before shrinking the range.
        if (timeline.DurationMilliseconds >= DurationMilliseconds)
        {
            DurationMilliseconds = timeline.DurationMilliseconds;
            ApplyPosition(timeline.PositionMilliseconds);
        }
        else
        {
            ApplyPosition(timeline.PositionMilliseconds);
            DurationMilliseconds = timeline.DurationMilliseconds;
        }

        PositionChanged?.Invoke(this, timeline);
    }

    private void ApplyPosition(double positionMilliseconds)
    {
        if (Math.Abs(positionMilliseconds - _positionMilliseconds) < 1e-3) return;
        // Store before notifying, so the slider's write-back matches and does not seek.
        _positionMilliseconds = positionMilliseconds;
        OnPropertyChanged(nameof(CurrentPositionMilliseconds));
    }

    private void ApplyQueue(PlaybackQueueSnapshot queue)
    {
        CanSkipTo = queue.CanSkipTo;
        CanRemove = queue.CanRemove;
        CanEnqueue = queue.CanEnqueue;
        _upcomingTracks.SyncWith(queue.UpcomingTracks, TrackIdEqualityComparer.Instance);
    }

    /// <summary>
    /// Matches queue items by track ID. <see cref="TrackItem"/>'s own equality compares its arrays by reference,
    /// so it never matches items from different snapshots, and <see cref="TrackItem.Index"/> shifts whenever
    /// the queue advances.
    /// </summary>
    private sealed class TrackIdEqualityComparer : IEqualityComparer<TrackItem>
    {
        public static TrackIdEqualityComparer Instance { get; } = new();

        public bool Equals(TrackItem? x, TrackItem? y) =>
            ReferenceEquals(x, y) || (x is not null && y is not null && x.TrackId == y.TrackId);

        public int GetHashCode(TrackItem obj) => obj.TrackId.GetHashCode();
    }
}
