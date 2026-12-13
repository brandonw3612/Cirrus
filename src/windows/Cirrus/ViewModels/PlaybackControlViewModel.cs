using Cirrus.Application.Models;
using Cirrus.Application.Snapshots;
using Cirrus.Base.Services;
using Cirrus.Base.Services.Abstract;
using Cirrus.Extensions;
using Cirrus.Models.Business.Lyrics;
using Cirrus.Models.Business.Playback;
using Cirrus.Primitives;
using CommunityToolkit.Mvvm.Input;
using System.Diagnostics;
using WinRT;

namespace Cirrus.ViewModels;

[GeneratedBindableCustomProperty([
    nameof(IsLyricsTranslationEnabled),
    nameof(LyricsBaseFontSize)
], [])]
public partial class PlaybackControlViewModel : ViewModel
{
    public override string ViewIdentifier => string.Empty;
    
    private readonly UserPreferenceService _preference = UserPreferenceService.GetService()!;
    private readonly ICacheService? _cacheService = ICacheService.GetService();
    public PlaybackViewModel Playback { get; } = (WinApp.Current as App)!.Playback;

    public TrackLyrics? CurrentTrackLyrics { get; private set; }
    public bool LyricsScrollerOccupied { get; private set; }
    
    public PlaybackControlViewMode ViewMode
    {
        get => _preference.Appearance.PlaybackControlViewMode;
        set => _preference.Appearance.PlaybackControlViewMode = value;
    }

    public int ViewModeIndex
    {
        get => (int)ViewMode;
        set 
        {
            if ((int)ViewMode == value) return;
            ViewMode = (PlaybackControlViewMode)value;
            OnPropertyChanged(nameof(ViewMode));
            OnPropertyChanged();
        }
    }

    public bool IsLyricsTranslationEnabled
    {
        get => _preference.Appearance.IsLyricsTranslationVisible;
        set
        {
            if (_preference.Appearance.IsLyricsTranslationVisible == value) return;
            _preference.Appearance.IsLyricsTranslationVisible = value;
            OnPropertyChanged();
        }
    }

    public double LyricsBaseFontSize => _preference.Appearance.LyricsBaseFontSize;

    [RelayCommand]
    private void DecreaseFontSize()
    {
        if (_preference.Appearance.LyricsBaseFontSize <= 16) return;
        _preference.Appearance.LyricsBaseFontSize -= 4;
        OnPropertyChanged(nameof(LyricsBaseFontSize));
    }

    [RelayCommand]
    private void IncreaseFontSize()
    {
        if (_preference.Appearance.LyricsBaseFontSize >= 40) return;
        _preference.Appearance.LyricsBaseFontSize += 4;
        OnPropertyChanged(nameof(LyricsBaseFontSize));
    }

    public override async Task LoadDataAsync()
    {
        await RefreshLyrics(Playback.CurrentTrack);
        OnPropertyChanged(nameof(Playback));
    }

    protected override void AllocateDisposable()
    {
        Playback.CurrentTrackChanged += OnCurrentTrackChanged;
        Playback.PositionChanged += OnPositionChanged;
    }
    protected override void RecycleDisposable()
    {
        Playback.CurrentTrackChanged -= OnCurrentTrackChanged;
        Playback.PositionChanged -= OnPositionChanged;
        RenderLyrics = null;
        SyncLyrics = null;
        ToggleLyricsPreview = null;
    }

    // Raised on the UI thread.
    private void OnPositionChanged(object? sender, PlaybackTimelineSnapshot timeline)
    {
        SyncLyrics?.Invoke(
            TimeSpan.FromMilliseconds(timeline.PositionMilliseconds),
            TimeSpan.FromMilliseconds(timeline.DurationMilliseconds)
        );
    }

    private async void OnCurrentTrackChanged(object? sender, TrackItem? track)
    {
        await RefreshLyrics(track);
    }

    private async Task RefreshLyrics(TrackItem? track)
    {
        if (track is null)
        {
            DispatcherQueue!.TryEnqueue(() =>
            {
                RenderLyrics?.Invoke(null);
                CurrentTrackLyrics = null;
            });
            return;
        }
        if (_cacheService is not null && await _cacheService.GetLyricsAsync(track.TrackId) is { } cachedLyrics)
        {
            Debug.WriteLine($"Cache Hit! Lyrics: {track.Title} ({track.TrackId})");
            DispatcherQueue!.TryEnqueue(() =>
            {
                RenderLyrics?.Invoke(cachedLyrics);
                CurrentTrackLyrics = cachedLyrics;
            });
            return;
        }
        Debug.WriteLine($"Cache Miss... Lyrics: {track.Title} ({track.TrackId})");
        var resp = await Network.Client.Track.GetLyricsAsync(track.TrackId);
        var lyrics = resp.ToLocal(TimeSpan.FromMilliseconds(track.DurationMilliseconds));
        DispatcherQueue!.TryEnqueue(() =>
        {
            RenderLyrics?.Invoke(lyrics);
            CurrentTrackLyrics = lyrics;
        });
        Debug.WriteLine($"Caching... Lyrics: {track.Title} ({track.TrackId})");
        if (_cacheService is not null)
        {
            await _cacheService.SaveLyricsAsync(track.TrackId, lyrics);
        }
    }
    
    public Action<TrackLyrics?>? RenderLyrics { get; set; }
    
    public Action<TimeSpan, TimeSpan>? SyncLyrics { get; set; }

    public Action<bool>? ToggleLyricsPreview { get; set; }

    [RelayCommand]
    private void OnLyricsScrollerInteractionStarted()
    {
        LyricsScrollerOccupied = true;
        ToggleLyricsPreview?.Invoke(true);
    }

    [RelayCommand]
    private void OnLyricsScrollerInteractionEnded()
    {
        LyricsScrollerOccupied = false;
        ToggleLyricsPreview?.Invoke(false);
    }
}
