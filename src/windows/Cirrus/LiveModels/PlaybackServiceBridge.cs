using Cirrus.Base.Services;
using Cirrus.Extensions;
using Cirrus.Models.Business.Playback;
using Cirrus.Playback.EventArgs;
using Cirrus.Playback.Primitives;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Dispatching;
using System.Collections.ObjectModel;
using Windows.Storage.Streams;

namespace Cirrus.LiveModels;

public partial class PlaybackServiceBridge : ObservableObject
{
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly IPlaybackService<ulong> _playbackService;
    private readonly ObservableCollection<IAudioTrack<ulong>> _upcomingTracks = [];
    private PlaybackQueueProvider<ulong>? _playbackQueueProvider;

    public ReadOnlyObservableCollection<IAudioTrack<ulong>> UpcomingTracks { get; }

    [ObservableProperty] public partial bool IsControlAvailable { get; set; }

    [ObservableProperty] public partial bool IsQueueAvailable { get; set; }

    [ObservableProperty] public partial bool IsPreviousAvailable { get; set; }

    [ObservableProperty] public partial bool IsNextAvailable { get; set; }

    [ObservableProperty] public partial bool IsPlaybackModeSwitchable { get; set; }

    [ObservableProperty]
    public partial Uri AlbumArtworkUri { get; set; } = new("ms-appx:///Assets/Images/DefaultAlbumArtwork.png");

    [ObservableProperty]
    public partial IRandomAccessStreamReference? AlbumArtworkReference { get; set; }

    [ObservableProperty] public partial string TrackTitle { get; set; } = "Cirrus";

    [ObservableProperty] public partial bool IsExplicit { get; set; } = false;

    [ObservableProperty] public partial string Artists { get; set; } = "Dedicated to creators";

    [ObservableProperty] public partial bool IsPlaying { get; set; }

    [ObservableProperty] public partial string CurrentPlaybackMode { get; set; } = nameof(PlaybackMode.Sequential);

    [ObservableProperty] public partial IAudioTrack<ulong>? CurrentTrack { get; set; }
    public static PlaybackServiceBridge Current { get; } = new();

    public double Volume
    {
        get => _playbackService.Volume;
        set
        {
            if (Math.Abs(value - _playbackService.Volume) < 1e-3) return;
            _playbackService.Volume = value;
        }
    }

    public string VolumeLevel => _playbackService.Volume switch
    {
        <= 0.001d => "Mute",
        < 1d / 3d => "0",
        < 2d / 3d => "1",
        _ => "2"
    };


    private TimeSpan _playbackPosition = TimeSpan.Zero;

    public double CurrentPositionMilliseconds
    {
        get => _playbackPosition.TotalMilliseconds;
        set
        {
            if (Math.Abs(value - _playbackPosition.TotalMilliseconds) < 1e-3) return;
            Seek(value);
        }
    }

    [ObservableProperty] public partial double DurationMilliseconds { get; set; }

    public event EventHandler<CurrentTrackChangedEventArgs<ulong>>? CurrentTrackChanged;
    public event EventHandler<PlaybackPositionChangedEventArgs>? PlaybackPositionChanged;

    private PlaybackServiceBridge()
    {
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        _playbackService = ServicesProvider.GetService<IPlaybackService<ulong>>()!;
        UpcomingTracks = new(_upcomingTracks);
        Volume = _playbackService.Volume;
        IsPlaying = _playbackService.IsPlaying ?? false;
        _playbackService.QueueProviderChanged += OnQueueProviderChanged;
        _playbackService.IsPlayingChanged += OnIsPlayingChanged;
        _playbackService.PlaybackPositionChanged += OnPlaybackPositionChanged;
        _playbackService.VolumeChanged += OnVolumeChanged;
        AttachQueueProvider(_playbackService.QueueProvider);
    }

    private async void Seek(double timestamp)
    {
        await _playbackService.SeekAsync(TimeSpan.FromMilliseconds(timestamp));
    }

    private void AttachQueueProvider(PlaybackQueueProvider<ulong>? queueProvider)
    {
        if (_playbackQueueProvider is not null)
        {
            _playbackQueueProvider.CurrentTrackChanged -= OnCurrentTrackChanged;
            _playbackQueueProvider.PlaybackModeChanged -= OnPlaybackModeChanged;
            _playbackQueueProvider.UpcomingTracksChanged -= OnUpcomingTracksChanged;
        }

        _playbackQueueProvider = queueProvider;
        IsQueueAvailable = _playbackQueueProvider is { IsPeekSupported: true };
        IsControlAvailable = _playbackQueueProvider is not null;

        if (_playbackQueueProvider is not null)
        {
            _playbackQueueProvider.CurrentTrackChanged += OnCurrentTrackChanged;
            _playbackQueueProvider.PlaybackModeChanged += OnPlaybackModeChanged;
            _playbackQueueProvider.UpcomingTracksChanged += OnUpcomingTracksChanged;
            IsPreviousAvailable = _playbackQueueProvider.IsPreviousSupported;
            IsNextAvailable = _playbackQueueProvider.IsNextSupported;
            IsPlaybackModeSwitchable = _playbackQueueProvider.IsSwitchPlaybackModeSupported;
            CurrentPlaybackMode = (_playbackQueueProvider.CurrentPlaybackMode ?? PlaybackMode.Sequential).ToString();
            LoadCurrentTrack();
            SyncUpcomingTracks(_playbackQueueProvider.IsPeekSupported ? _playbackQueueProvider.UpcomingTracks : null);
        }
        else
        {
            SyncUpcomingTracks(null);
        }
    }

    private void OnQueueProviderChanged(object? sender, QueueProviderChangedEventArgs<ulong> e)
    {
        _dispatcherQueue.TryEnqueue(() => AttachQueueProvider(_playbackService.QueueProvider));
    }

    private void OnIsPlayingChanged(object? sender, IsPlayingChangedEventArgs e)
    {
        _dispatcherQueue.TryEnqueue(() => IsPlaying = e.IsPlaying ?? false);
    }

    private void OnPlaybackPositionChanged(object? sender, PlaybackPositionChangedEventArgs e)
    {
        _dispatcherQueue.TryEnqueue(() =>
        {
            _playbackPosition = e.NewPosition?.Current ?? TimeSpan.Zero;
            OnPropertyChanged(nameof(CurrentPositionMilliseconds));
            DurationMilliseconds = e.NewPosition?.Total.TotalMilliseconds ?? 0;
            PlaybackPositionChanged?.Invoke(this, e);
        });
    }

    private void OnVolumeChanged(object? sender, VolumeChangedEventArgs e)
    {
        _dispatcherQueue.TryEnqueue(() =>
        {
            OnPropertyChanged(nameof(Volume));
            OnPropertyChanged(nameof(VolumeLevel));
        });
    }

    private void OnCurrentTrackChanged(object? sender, CurrentTrackChangedEventArgs<ulong> e)
    {
        _dispatcherQueue.TryEnqueue(() =>
        {
            if (!ReferenceEquals(sender, _playbackQueueProvider)) return;
            LoadCurrentTrack();
        });
    }

    private void OnPlaybackModeChanged(object? sender, PlaybackModeChangedEventArgs e)
    {
        _dispatcherQueue.TryEnqueue(() =>
        {
            if (!ReferenceEquals(sender, _playbackQueueProvider)) return;
            CurrentPlaybackMode = e.New.ToString();
        });
    }

    private void OnUpcomingTracksChanged(object? sender, UpcomingTracksChangedEventArgs<ulong> e)
    {
        _dispatcherQueue.TryEnqueue(() =>
        {
            if (!ReferenceEquals(sender, _playbackQueueProvider)) return;
            SyncUpcomingTracks(e.UpcomingTracks);
        });
    }

    private void SyncUpcomingTracks(IReadOnlyList<IAudioTrack<ulong>>? upcomingTracks)
    {
        if (upcomingTracks is null || upcomingTracks.Count == 0)
        {
            _upcomingTracks.Clear();
            return;
        }

        _upcomingTracks.SyncWith(upcomingTracks, DefaultAudioTrackEqualityComparer<ulong>.Instance);
    }

    private void LoadCurrentTrack()
    {
        CurrentTrack = _playbackQueueProvider?.CurrentTrack;
        AlbumArtworkUri = _playbackQueueProvider?.CurrentTrack?.AlbumArtworkUri ??
                          new("ms-appx:///Assets/Images/DefaultAlbumArtwork.svg");
        AlbumArtworkReference = RandomAccessStreamReference.CreateFromUri(AlbumArtworkUri);
        TrackTitle = _playbackQueueProvider?.CurrentTrack?.Title ?? "Unknown Track";
        IsExplicit = _playbackQueueProvider?.CurrentTrack?.IsExplicit ?? false;
        Artists = _playbackQueueProvider?.CurrentTrack?.DisplayArtist ?? "Unknown Artists";
        CurrentTrackChanged?.Invoke(this, new(_playbackQueueProvider?.CurrentTrack));
    }
}