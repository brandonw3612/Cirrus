using Cirrus.Application.Models;
using Cirrus.Application.Sessions;
using Cirrus.Application.Snapshots;
using Cirrus.Base.Services;
using Cirrus.Models.Business.Playback;
using Cirrus.Primitives;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using WinRT;

namespace Cirrus.ViewModels;

/// <summary>
/// Full-screen playback drawer view model combining playback state/queue (<see cref="PlaybackViewModel"/>)
/// with on-demand lyrics (<see cref="LyricsSession"/>).
/// </summary>
[GeneratedBindableCustomProperty([
    nameof(IsLyricsTranslationEnabled),
    nameof(LyricsBaseFontSize)
], [])]
public sealed partial class PlaybackControlViewModel : ViewModel
{
    public override string ViewIdentifier => string.Empty;

    private readonly UserPreferenceService _preference = UserPreferenceService.GetService()!;
    private readonly LyricsSession _lyricsSession = LyricsSession.Create();
    private DispatcherQueue? _dispatcherQueue;
    private LyricLineItem[]? _renderedLines;
    private bool _isAllocated;
    private bool _isLyricsActive;
    private int _isLyricsUpdatePending;

    public PlaybackViewModel Playback { get; } = (WinApp.Current as App)!.Playback;

    public LyricLineItem[] CurrentLyricLines { get; private set; } = [];
    public bool LyricsScrollerOccupied { get; private set; }

    public PlaybackControlViewMode ViewMode
    {
        get => _preference.Appearance.PlaybackControlViewMode;
        set
        {
            if (_preference.Appearance.PlaybackControlViewMode == value) return;
            _preference.Appearance.PlaybackControlViewMode = value;
            UpdateLyricsActivation();
        }
    }

    public int ViewModeIndex
    {
        get => (int)ViewMode;
        set
        {
            // Segmented resets SelectedIndex to -1 and back on its first template application; the TwoWay
            // binding must not turn that transient value into a view mode, which would deactivate lyrics.
            if ((int)ViewMode == value || !Enum.IsDefined((PlaybackControlViewMode)value)) return;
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

    public override Task LoadDataAsync()
    {
        OnPropertyChanged(nameof(Playback));
        return Task.CompletedTask;
    }

    protected override void AllocateDisposable()
    {
        _isAllocated = true;
        Playback.PositionChanged += OnPositionChanged;
        UpdateLyricsActivation();
    }

    protected override void RecycleDisposable()
    {
        _isAllocated = false;
        Playback.PositionChanged -= OnPositionChanged;
        UpdateLyricsActivation();
    }

    private void UpdateLyricsActivation()
    {
        var shouldBeActive = _isAllocated && ViewMode == PlaybackControlViewMode.Lyrics;
        if (shouldBeActive == _isLyricsActive) return;
        _isLyricsActive = shouldBeActive;

        if (shouldBeActive)
        {
            _dispatcherQueue ??= DispatcherQueue ?? DispatcherQueue.GetForCurrentThread();
            // Subscribe before reading so no snapshot change between the two is missed.
            _lyricsSession.SnapshotChanged += OnLyricsSnapshotChanged;
            _lyricsSession.StartTracking();

            var snapshot = _lyricsSession.Snapshot;
            ApplyLyricsSnapshot(snapshot);

            // Deactivation always cancels the running load (StopTracking), so IsLoading seen here can only belong
            // to a cancelled load that will finish without lyrics: reload whenever lyrics are missing.
            var currentTrackId = Playback.CurrentTrack?.TrackId;
            if (currentTrackId is not null && (snapshot.TrackId != currentTrackId || !snapshot.HasLyrics))
            {
                _ = LoadLyricsAsync();
            }
        }
        else
        {
            _lyricsSession.SnapshotChanged -= OnLyricsSnapshotChanged;
            _lyricsSession.StopTracking();
        }
    }

    private void OnLyricsSnapshotChanged(object? sender, LyricsSnapshot _)
    {
        if (Interlocked.Exchange(ref _isLyricsUpdatePending, 1) == 1) return;
        var enqueued = _dispatcherQueue?.TryEnqueue(() =>
        {
            Volatile.Write(ref _isLyricsUpdatePending, 0);
            if (_isLyricsActive)
            {
                ApplyLyricsSnapshot(_lyricsSession.Snapshot);
            }
        }) ?? false;

        if (!enqueued)
        {
            Volatile.Write(ref _isLyricsUpdatePending, 0);
        }
    }

    private void ApplyLyricsSnapshot(LyricsSnapshot snapshot)
    {
        var lines = snapshot.Lines;
        if (_renderedLines is not null
            && (ReferenceEquals(_renderedLines, lines) || (_renderedLines.Length == 0 && lines.Length == 0)))
        {
            return;
        }

        _renderedLines = lines;
        CurrentLyricLines = lines;
        RenderLyrics?.Invoke(lines);
    }

    private async Task LoadLyricsAsync()
    {
        try
        {
            await _lyricsSession.LoadAsync();
        }
        catch
        {
            // Lyrics failure is non-fatal for the playback drawer and is retained on LyricsSession.Snapshot.
        }
    }

    // Raised on the UI thread.
    private void OnPositionChanged(object? sender, PlaybackTimelineSnapshot timeline)
    {
        if (!_isLyricsActive) return;
        SyncLyrics?.Invoke(
            TimeSpan.FromMilliseconds(timeline.PositionMilliseconds),
            TimeSpan.FromMilliseconds(timeline.DurationMilliseconds)
        );
    }

    public Action<LyricLineItem[]>? RenderLyrics { get; set; }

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
