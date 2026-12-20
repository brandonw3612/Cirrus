using System.Runtime.ExceptionServices;
using Cirrus.Application.Controllers;
using Cirrus.Application.Models;
using Cirrus.Application.Primitives;
using Cirrus.Application.Snapshots;
using Cirrus.Models.Business.Playback;
using Cirrus.Models.Business.Track;
using Cirrus.Models.Network.User;
using Cirrus.Network;

namespace Cirrus.Application.Sessions;

/// <summary>
/// Manages loading, lazy period switching (past week vs. all time), and playback operations
/// for a user's personal playback chart page.
/// </summary>
public sealed class UserPlaybackChartSession : PageSession<UserPlaybackChartSnapshot>
{
    private readonly record struct ChartEntry(
        OnlineTrack Track,
        PlaybackChartTrackItem DisplayItem
    );

    private readonly List<ChartEntry> _weeklyEntries = [];
    private bool _hasLoadedWeekly;
    private bool _isLoadingWeekly;
    private int _weeklyGeneration;
    private CancellationTokenSource? _weeklyLoadCts;

    private readonly List<ChartEntry> _allTimeEntries = [];
    private bool _hasLoadedAllTime;
    private bool _isLoadingAllTime;
    private int _allTimeGeneration;
    private CancellationTokenSource? _allTimeLoadCts;

    private int _sessionGeneration;
    private readonly List<CancellationTokenSource> _detachedPeriodCts = [];

    private UserPlaybackChartSession(ulong userId, string nickname)
    {
        UserId = userId;
        Nickname = nickname;
    }

    /// <summary>
    /// Creates a new playback chart session for the specified user.
    /// </summary>
    public static UserPlaybackChartSession Create(ulong userId, string nickname) => new(userId, nickname);

    public ulong UserId { get; }
    public string Nickname { get; }

    protected override void OnLoadStartingLocked()
    {
        _sessionGeneration++;
        if (_weeklyLoadCts is not null)
        {
            _detachedPeriodCts.Add(_weeklyLoadCts);
            _weeklyLoadCts = null;
        }
        if (_allTimeLoadCts is not null)
        {
            _detachedPeriodCts.Add(_allTimeLoadCts);
            _allTimeLoadCts = null;
        }
        _isLoadingWeekly = false;
        _isLoadingAllTime = false;
    }

    protected override void OnLoadFailedLocked(Exception exception) => ClearFullLoadFlagsLocked();

    protected override void OnLoadCompletedLocked() => ClearFullLoadFlagsLocked();

    protected override void OnCancelLoad()
    {
        CancellationTokenSource? weeklyCts;
        CancellationTokenSource? allTimeCts;
        lock (StateLock)
        {
            weeklyCts = _weeklyLoadCts;
            allTimeCts = _allTimeLoadCts;
        }
        CancelSafely(weeklyCts);
        CancelSafely(allTimeCts);
    }

    /// <summary>
    /// Loads or refreshes the past-week chart, and also refreshes the all-time chart if it was already loaded.
    /// </summary>
    protected override async Task LoadCoreAsync(CancellationToken cancellationToken)
    {
        int generation;
        bool reloadAllTime;
        CancellationTokenSource[] staleCts;

        lock (StateLock)
        {
            generation = _sessionGeneration;
            reloadAllTime = _hasLoadedAllTime;
            staleCts = _detachedPeriodCts.Count > 0 ? _detachedPeriodCts.ToArray() : [];
            _detachedPeriodCts.Clear();
            _isLoadingWeekly = true;
            if (reloadAllTime)
            {
                _isLoadingAllTime = true;
            }
        }

        foreach (var cts in staleCts)
        {
            CancelSafely(cts);
        }

        PublishSnapshot();

        cancellationToken.ThrowIfCancellationRequested();
        var weeklyResponse = await Client.User.GetPlaybackRecordAsync(UserId, recentWeek: true).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var weeklyEntries = MapEntries(weeklyResponse.WeeklyTracks);

        lock (StateLock)
        {
            if (_sessionGeneration != generation) return;
            _weeklyEntries.Clear();
            _weeklyEntries.AddRange(weeklyEntries);
            _hasLoadedWeekly = true;
            _weeklyGeneration = generation;
            _isLoadingWeekly = false;

            if (!reloadAllTime && _allTimeGeneration != generation && _allTimeLoadCts is null)
            {
                _allTimeEntries.Clear();
                _hasLoadedAllTime = false;
            }
        }
        PublishSnapshot();

        if (!reloadAllTime)
        {
            return;
        }

        var allTimeResponse = await Client.User.GetPlaybackRecordAsync(UserId, recentWeek: false).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var allTimeEntries = MapEntries(allTimeResponse.AllTimeTracks);

        lock (StateLock)
        {
            if (_sessionGeneration != generation) return;
            _allTimeEntries.Clear();
            _allTimeEntries.AddRange(allTimeEntries);
            _hasLoadedAllTime = true;
            _allTimeGeneration = generation;
            _isLoadingAllTime = false;
        }
        PublishSnapshot();
    }

    /// <summary>
    /// Ensures the past-week chart has been loaded.
    /// </summary>
    public Task<UserPlaybackChartSnapshot> EnsureWeeklyLoadedAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        bool skip;
        lock (StateLock)
        {
            skip = _hasLoadedWeekly || _isLoadingWeekly;
        }
        return skip ? Task.FromResult(Snapshot) : LoadPeriodAsync(recentWeek: true, cancellationToken);
    }

    /// <summary>
    /// Ensures the all-time chart has been loaded.
    /// </summary>
    public Task<UserPlaybackChartSnapshot> EnsureAllTimeLoadedAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        bool skip;
        lock (StateLock)
        {
            skip = _hasLoadedAllTime || _isLoadingAllTime;
        }
        return skip ? Task.FromResult(Snapshot) : LoadPeriodAsync(recentWeek: false, cancellationToken);
    }

    // MARK: - Playback & Share Actions

    public bool PlayAll(bool recentWeek) => PlayFromIndex(recentWeek, -1);

    public bool PlayFromTrack(ulong trackId, bool recentWeek)
    {
        int startIndex;
        lock (StateLock)
        {
            var entries = recentWeek ? _weeklyEntries : _allTimeEntries;
            startIndex = entries.FindIndex(e => e.Track.TrackId == trackId);
        }
        return PlayFromIndex(recentWeek, startIndex);
    }

    public async Task<bool> PlayNextAsync(ulong trackId, bool recentWeek, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var track = FindTrack(trackId, recentWeek);
        if (track is null) return false;
        return await PlaybackController.Current.EnqueueNextAsync(track, cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> PlayLastAsync(ulong trackId, bool recentWeek, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var track = FindTrack(trackId, recentWeek);
        if (track is null) return false;
        return await PlaybackController.Current.EnqueueLastAsync(track, cancellationToken).ConfigureAwait(false);
    }

    public static string GetTrackShareUrl(ulong trackId) => $"https://music.163.com/song?id={trackId}";

    private async Task<UserPlaybackChartSnapshot> LoadPeriodAsync(bool recentWeek, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        int generation;
        CancellationTokenSource? loadCts = null;

        lock (StateLock)
        {
            var alreadyLoading = recentWeek ? _isLoadingWeekly : _isLoadingAllTime;
            if (!alreadyLoading)
            {
                generation = _sessionGeneration;
                loadCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                if (recentWeek)
                {
                    _weeklyLoadCts = loadCts;
                    _isLoadingWeekly = true;
                }
                else
                {
                    _allTimeLoadCts = loadCts;
                    _isLoadingAllTime = true;
                }
                ErrorMessage = null;
            }
            else
            {
                generation = 0;
            }
        }

        if (loadCts is null)
        {
            return Snapshot;
        }
        PublishSnapshot();

        var token = loadCts.Token;
        ExceptionDispatchInfo? failure = null;
        try
        {
            var response = await Client.User.GetPlaybackRecordAsync(UserId, recentWeek).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();

            var rawList = recentWeek ? response.WeeklyTracks : response.AllTimeTracks;
            var entries = MapEntries(rawList);

            lock (StateLock)
            {
                var isCurrent = recentWeek
                    ? ReferenceEquals(_weeklyLoadCts, loadCts)
                    : ReferenceEquals(_allTimeLoadCts, loadCts);

                if (_sessionGeneration == generation && isCurrent)
                {
                    if (recentWeek)
                    {
                        _weeklyEntries.Clear();
                        _weeklyEntries.AddRange(entries);
                        _hasLoadedWeekly = true;
                        _weeklyGeneration = generation;
                    }
                    else
                    {
                        _allTimeEntries.Clear();
                        _allTimeEntries.AddRange(entries);
                        _hasLoadedAllTime = true;
                        _allTimeGeneration = generation;
                    }
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
        }
        catch (Exception ex)
        {
            lock (StateLock)
            {
                var isCurrent = recentWeek
                    ? ReferenceEquals(_weeklyLoadCts, loadCts)
                    : ReferenceEquals(_allTimeLoadCts, loadCts);
                if (_sessionGeneration == generation && isCurrent)
                {
                    ErrorMessage = ex.Message;
                    failure = ExceptionDispatchInfo.Capture(ex);
                }
            }
        }
        finally
        {
            var shouldPublish = false;
            lock (StateLock)
            {
                if (recentWeek && ReferenceEquals(_weeklyLoadCts, loadCts))
                {
                    _isLoadingWeekly = false;
                    _weeklyLoadCts = null;
                    shouldPublish = true;
                }
                else if (!recentWeek && ReferenceEquals(_allTimeLoadCts, loadCts))
                {
                    _isLoadingAllTime = false;
                    _allTimeLoadCts = null;
                    shouldPublish = true;
                }
            }

            loadCts.Dispose();

            if (shouldPublish)
            {
                PublishSnapshot();
            }
        }

        failure?.Throw();
        return Snapshot;
    }

    private bool PlayFromIndex(bool recentWeek, int startIndex)
    {
        IAudioTrack<ulong>[] tracks;
        lock (StateLock)
        {
            var entries = recentWeek ? _weeklyEntries : _allTimeEntries;
            if (entries.Count == 0) return false;
            tracks = entries.Select(static e => (IAudioTrack<ulong>)e.Track).ToArray();
        }
        return PlaybackController.Current.PlayTracks(
            tracks,
            startIndex,
            PlaybackSource.ForUserTopChart(UserId, Nickname)
        );
    }

    private OnlineTrack? FindTrack(ulong trackId, bool recentWeek)
    {
        lock (StateLock)
        {
            var entries = recentWeek ? _weeklyEntries : _allTimeEntries;
            foreach (var entry in entries)
            {
                if (entry.Track.TrackId == trackId)
                {
                    return entry.Track;
                }
            }
            return null;
        }
    }

    private void ClearFullLoadFlagsLocked()
    {
        if (_weeklyLoadCts is null) _isLoadingWeekly = false;
        if (_allTimeLoadCts is null) _isLoadingAllTime = false;
    }

    private static List<ChartEntry> MapEntries(List<PlaybackRecordItem> items)
    {
        List<ChartEntry> entries = new(items.Count);
        var index = 1;
        foreach (var item in items)
        {
            if (item.Track is null) continue;
            var track = item.Track.ToBusinessModel();
            var display = new PlaybackChartTrackItem(
                Track: TrackItem.FromOnlineTrack(track, index++),
                PlayCount: Math.Max(0L, item.Plays),
                RelativeScore: Math.Clamp(item.RelativePlays, 0, 100)
            );
            entries.Add(new ChartEntry(track, display));
        }
        return entries;
    }

    protected override UserPlaybackChartSnapshot BuildSnapshotLocked() => new(
        UserId: UserId,
        Nickname: Nickname,
        IsLoading: IsLoading || _isLoadingWeekly || _isLoadingAllTime,
        IsLoadingWeekly: _isLoadingWeekly,
        IsLoadingAllTime: _isLoadingAllTime,
        WeeklyTracks: _weeklyEntries.Select(static e => e.DisplayItem).ToArray(),
        AllTimeTracks: _allTimeEntries.Select(static e => e.DisplayItem).ToArray(),
        ErrorMessage: ErrorMessage
    );

    private static void CancelSafely(CancellationTokenSource? cts)
    {
        if (cts is null) return;
        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Ignored.
        }
    }
}
