using Cirrus.Application.Controllers;
using Cirrus.Application.Models;
using Cirrus.Application.Primitives;
using Cirrus.Application.Snapshots;
using Cirrus.Base.Services.Abstract;
using Cirrus.Models.Business.Lyrics;
using Cirrus.Network;

namespace Cirrus.Application.Sessions;

/// <summary>
/// Manages on-demand loading, local caching, and automatic track-change following for lyrics
/// of the currently playing track without modifying <see cref="PlaybackController"/>.
/// </summary>
public sealed class LyricsSession : PageSession<LyricsSnapshot>, IDisposable
{
    private bool _isTracking;
    private bool _hasLoadedOnce;
    private ulong? _trackedTrackId;
    private ulong? _trackId;
    private LyricLineItem[] _lines = [];
    private string? _additionalContent;
    private string? _syncedLyricsContributor;
    private string? _translationContributor;

    private LyricsSession() { }

    /// <summary>
    /// Creates a new lyrics session bound to <see cref="PlaybackController.Current"/>.
    /// </summary>
    public static LyricsSession Create() => new();

    /// <summary>
    /// Begins following <see cref="PlaybackController.Current"/> so lyrics automatically reload
    /// whenever the active track changes. Call <see cref="StopTracking"/> or <see cref="Dispose"/>
    /// when the lyrics UI is hidden to avoid background network requests.
    /// </summary>
    public void StartTracking()
    {
        lock (StateLock)
        {
            if (_isTracking) return;
            _isTracking = true;
        }

        // Subscribe before reading State so a track change between the two is never missed.
        PlaybackController.Current.StateChanged += OnPlaybackStateChanged;

        var currentTrackId = PlaybackController.Current.State.CurrentTrack?.TrackId;
        bool shouldReload;
        lock (StateLock)
        {
            shouldReload = _isTracking && _hasLoadedOnce && currentTrackId != _trackedTrackId;
            if (shouldReload)
            {
                _trackedTrackId = currentTrackId;
            }
        }

        if (shouldReload)
        {
            _ = ReloadOnTrackChangeAsync();
        }
    }

    /// <summary>
    /// Stops following track changes and cancels any in-flight lyrics load.
    /// </summary>
    public void StopTracking()
    {
        bool wasTracking;
        lock (StateLock)
        {
            wasTracking = _isTracking;
            _isTracking = false;
        }

        if (wasTracking)
        {
            PlaybackController.Current.StateChanged -= OnPlaybackStateChanged;
        }

        CancelLoad();
    }

    /// <inheritdoc />
    public void Dispose() => StopTracking();

    protected override async Task LoadCoreAsync(CancellationToken cancellationToken)
    {
        var currentTrack = PlaybackController.Current.State.CurrentTrack;
        if (currentTrack is null)
        {
            UpdateState(() =>
            {
                _hasLoadedOnce = true;
                _trackedTrackId = null;
                ClearLyricsLocked(trackId: null);
            });
            return;
        }

        var trackId = currentTrack.TrackId;
        var durationMilliseconds = currentTrack.DurationMilliseconds;

        var trackChanged = false;
        lock (StateLock)
        {
            _hasLoadedOnce = true;
            _trackedTrackId = trackId;
            if (_trackId != trackId)
            {
                ClearLyricsLocked(trackId);
                trackChanged = true;
            }
        }

        if (trackChanged)
        {
            PublishSnapshot();
        }

        var cacheService = ICacheService.GetService();
        if (cacheService is not null)
        {
            var cachedLyrics = await cacheService.GetLyricsAsync(trackId, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            if (cachedLyrics is not null)
            {
                ApplyResolvedLyrics(trackId, cachedLyrics);
                return;
            }
        }

        var response = await Client.Track.GetLyricsAsync(trackId).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var parsed = LyricsParser.Parse(response, TimeSpan.FromMilliseconds(durationMilliseconds));
        ApplyResolvedLyrics(trackId, parsed);

        if (cacheService is not null)
        {
            try
            {
                await cacheService.SaveLyricsAsync(trackId, parsed, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                // Caching is best-effort; already-resolved lyrics remain displayed.
            }
        }
    }

    protected override LyricsSnapshot BuildSnapshotLocked()
    {
        var hasLyrics = _lines.Length > 0;
        var hasTranslation = false;
        var hasWordByWord = false;
        foreach (var line in _lines)
        {
            if (!hasTranslation && line.Translation.Length > 0) hasTranslation = true;
            if (!hasWordByWord && line.Fragments.Length > 0) hasWordByWord = true;
            if (hasTranslation && hasWordByWord) break;
        }

        return new LyricsSnapshot(
            TrackId: _trackId,
            IsLoading: IsLoading,
            HasLyrics: hasLyrics,
            HasTranslation: hasTranslation,
            HasWordByWordLyrics: hasWordByWord,
            Lines: _lines,
            AdditionalContent: _additionalContent,
            SyncedLyricsContributor: _syncedLyricsContributor,
            TranslationContributor: _translationContributor,
            ErrorMessage: ErrorMessage
        );
    }

    private void OnPlaybackStateChanged(object? sender, PlaybackStateSnapshot state)
    {
        var nextTrackId = state.CurrentTrack?.TrackId;
        lock (StateLock)
        {
            if (!_isTracking) return;
            if (nextTrackId == _trackedTrackId) return;
            _trackedTrackId = nextTrackId;
        }

        _ = ReloadOnTrackChangeAsync();
    }

    private async Task ReloadOnTrackChangeAsync()
    {
        try
        {
            await LoadAsync().ConfigureAwait(false);
        }
        catch
        {
            // PageSession.LoadAsync already published the error into Snapshot.ErrorMessage
            // (or quietly completed if superseded by an even newer track change).
        }
    }

    private void ApplyResolvedLyrics(ulong trackId, TrackLyrics lyrics)
    {
        var lines = LyricsParser.ToLineItems(lyrics);
        var additional = string.IsNullOrWhiteSpace(lyrics.FallbackAdditionalContent)
            ? null
            : lyrics.FallbackAdditionalContent;
        var syncedContributor = string.IsNullOrWhiteSpace(lyrics.SyncedLyricsContributor?.Nickname)
            ? null
            : lyrics.SyncedLyricsContributor.Nickname;
        var translationContributor = string.IsNullOrWhiteSpace(lyrics.TranslationContributor?.Nickname)
            ? null
            : lyrics.TranslationContributor.Nickname;

        UpdateState(() =>
        {
            _trackId = trackId;
            _lines = lines;
            _additionalContent = additional;
            _syncedLyricsContributor = syncedContributor;
            _translationContributor = translationContributor;
        }, publish: false);
    }

    private void ClearLyricsLocked(ulong? trackId)
    {
        _trackId = trackId;
        _lines = [];
        _additionalContent = null;
        _syncedLyricsContributor = null;
        _translationContributor = null;
    }
}
