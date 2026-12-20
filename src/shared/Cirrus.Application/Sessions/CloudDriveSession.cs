using Cirrus.Application.Controllers;
using Cirrus.Application.Models;
using Cirrus.Application.Primitives;
using Cirrus.Application.Snapshots;
using Cirrus.Base.Services.Abstract;
using Cirrus.Models.Business.Playback;
using Cirrus.Models.Business.Track;
using Cirrus.Models.Network.Track;
using Cirrus.Network;

namespace Cirrus.Application.Sessions;

/// <summary>
/// Manages loading, track metadata normalization, playback, and share links for the signed-in user's
/// music cloud drive page: the complete track list, cached locally and synchronized page by page.
/// </summary>
public sealed class CloudDriveSession : PageSession<CloudDriveSnapshot>, ITrackListSession
{
    /// <summary>
    /// Number of cloud drive tracks requested per page.
    /// </summary>
    public const int DefaultPageSize = 500;

    /// <summary>
    /// How long a complete track list may be trusted when the first page shows no change.
    /// Past this, the whole list is synchronized again even if the first page matches.
    /// </summary>
    private static readonly TimeSpan TrackFullSyncInterval = TimeSpan.FromDays(1);

    /// <param name="DisplayItem">The track as shown; the snapshot sets its index from the entry's position.</param>
    private readonly record struct CloudTrackEntry(
        OnlineTrack Track,
        CloudTrackInfo Info,
        TrackItem DisplayItem
    );

    private readonly List<CloudTrackEntry> _entries = [];
    private int _totalTrackCount;
    private bool _hasLoadedTracks;
    private bool _isLoadingTracks;

    // The user the entries belong to, so that another user's tracks are never shown or merged.
    private ulong? _entriesUserId;

    // The service's total count and the time of the last complete synchronization the track list reflects,
    // or null when the list is not known to be complete (none yet, or a synchronization was interrupted).
    private int _tracksFullCount;
    private DateTimeOffset? _tracksSyncedAt;

    private int _sessionGeneration;

    private CloudDriveSession() { }

    /// <summary>
    /// Creates a new cloud drive session for the signed-in user.
    /// </summary>
    public static CloudDriveSession Create() => new();

    protected override void OnLoadStartingLocked()
    {
        _sessionGeneration++;
        _isLoadingTracks = false;
    }

    protected override void OnLoadFailedLocked(Exception exception) => _isLoadingTracks = false;

    protected override void OnLoadCompletedLocked() => _isLoadingTracks = false;

    /// <summary>
    /// Loads or refreshes the cloud drive page by synchronizing the complete track list,
    /// showing the locally cached list first.
    /// </summary>
    protected override async Task LoadCoreAsync(CancellationToken cancellationToken)
    {
        int generation;
        lock (StateLock)
        {
            generation = _sessionGeneration;
        }

        var userId = AccountController.Current.CurrentUser?.UserId;
        lock (StateLock)
        {
            if (_sessionGeneration != generation)
            {
                return;
            }

            if (_entriesUserId != userId)
            {
                ResetTracksLocked();
                _entriesUserId = userId;
            }
            _isLoadingTracks = userId is not null;
        }
        PublishSnapshot();

        if (userId is null)
        {
            return;
        }

        await SyncTracksAsync(generation, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Synchronizes the complete list of cloud drive tracks.
    /// </summary>
    /// <remarks>
    /// When nothing is shown yet, the locally cached list is shown first. Pages are then fetched until the
    /// service reports no more; after each page the tracks fetched so far lead the list, followed by the
    /// tracks of the previous list not fetched yet, so the list never shrinks and regrows. Tracks still not
    /// fetched at the end were removed from the drive and are dropped. The complete result replaces the
    /// cached list. If the first page matches a list synchronized in full within
    /// <see cref="TrackFullSyncInterval"/> and the total count is unchanged, synchronization stops there.
    /// </remarks>
    private async Task SyncTracksAsync(int generation, CancellationToken cancellationToken)
    {
        var cacheService = ICacheService.GetService();
        if (cacheService is not null)
        {
            await TrySeedTracksFromCacheAsync(cacheService, generation, cancellationToken).ConfigureAwait(false);
        }

        CloudTrackEntry[] previousEntries;
        lock (StateLock)
        {
            if (_sessionGeneration != generation)
            {
                return;
            }
            previousEntries = _entries.ToArray();
        }

        List<CloudTrackEntry> fetched = [];
        HashSet<ulong> fetchedIds = [];
        var offset = 0;
        var fullTrackCount = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var response = await Client.Account
                .GetCloudTracksAsync(offset: offset, limit: DefaultPageSize)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            var rawTracks = response.Tracks;
            List<CloudTrackEntry> page = [];
            if (rawTracks is not null)
            {
                foreach (var cloudTrack in rawTracks)
                {
                    if (cloudTrack.Track is not { } detail)
                    {
                        continue;
                    }

                    var onlineTrack = detail.ToBusinessModel();
                    // Tracks shift between pages when the drive changes during synchronization; keep the first sighting.
                    if (!fetchedIds.Add(onlineTrack.TrackId))
                    {
                        continue;
                    }

                    page.Add(CreateEntry(onlineTrack, ToCloudTrackInfo(onlineTrack.TrackId, cloudTrack)));
                }
            }

            var rawCount = rawTracks?.Count ?? 0;
            var hasMore = response.HasMore && rawCount > 0;
            fullTrackCount = response.FullTrackCount;

            var unchanged = false;
            lock (StateLock)
            {
                if (_sessionGeneration != generation)
                {
                    return;
                }

                if (offset == 0)
                {
                    unchanged = IsTrackListUnchangedLocked(page, fullTrackCount, hasMore);
                    if (!unchanged)
                    {
                        // Until this synchronization completes, the list is a mix of old and new tracks.
                        _tracksSyncedAt = null;
                    }
                }

                fetched.AddRange(page);
                _entries.Clear();
                _entries.AddRange(fetched);
                _entries.AddRange(previousEntries.Where(e => !fetchedIds.Contains(e.Track.TrackId)));
                _totalTrackCount = Math.Max(fetched.Count, fullTrackCount);

                if (unchanged)
                {
                    _totalTrackCount = Math.Max(_entries.Count, fullTrackCount);
                    _hasLoadedTracks = true;
                    _isLoadingTracks = false;
                }
            }
            PublishSnapshot();

            if (unchanged)
            {
                return;
            }

            offset += rawCount;
            if (!hasMore)
            {
                break;
            }
        }

        lock (StateLock)
        {
            if (_sessionGeneration != generation)
            {
                return;
            }

            _entries.Clear();
            _entries.AddRange(fetched);
            _tracksFullCount = fullTrackCount;
            _tracksSyncedAt = DateTimeOffset.UtcNow;
            _totalTrackCount = Math.Max(_entries.Count, fullTrackCount);
            _hasLoadedTracks = true;
            _isLoadingTracks = false;
        }
        PublishSnapshot();

        if (cacheService is null)
        {
            return;
        }
        try
        {
            var tracksToCache = fetched.Select(static e => new PersonalCloudTrack(e.Track, e.Info)).ToArray();
            await cacheService
                .SavePersonalCloudTracksAsync(tracksToCache, fullTrackCount, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // Ignore local cache write errors.
        }
    }

    /// <summary>
    /// Shows the cached track list when no tracks are shown yet.
    /// </summary>
    private async Task TrySeedTracksFromCacheAsync(
        ICacheService cacheService,
        int generation,
        CancellationToken cancellationToken
    )
    {
        lock (StateLock)
        {
            if (_entries.Count > 0 || _tracksSyncedAt is not null)
            {
                return;
            }
        }

        PersonalCloudTrackList? cached;
        try
        {
            cached = await cacheService.GetPersonalCloudTracksAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // A broken cache should not prevent the network synchronization.
            return;
        }
        cancellationToken.ThrowIfCancellationRequested();

        if (cached is null)
        {
            return;
        }

        var entries = cached.Tracks.Select(static t => CreateEntry(t.Track, t.Info)).ToArray();

        lock (StateLock)
        {
            if (_sessionGeneration != generation || _entries.Count > 0 || _tracksSyncedAt is not null)
            {
                return;
            }

            _entries.AddRange(entries);
            _tracksFullCount = cached.FullTrackCount;
            _tracksSyncedAt = cached.UpdatedAt;
            _totalTrackCount = Math.Max(_entries.Count, cached.FullTrackCount);
            _hasLoadedTracks = true;
        }
        PublishSnapshot();
    }

    /// <summary>
    /// Whether the first page shows that the complete list from the last full synchronization is still current.
    /// </summary>
    /// <remarks>
    /// Cloud drive tracks are listed newest upload first, so an upload changes the first page and a removal
    /// lowers the total count.
    /// </remarks>
    private bool IsTrackListUnchangedLocked(List<CloudTrackEntry> firstPage, int fullTrackCount, bool hasMore)
    {
        if (_tracksSyncedAt is not { } syncedAt ||
            DateTimeOffset.UtcNow - syncedAt > TrackFullSyncInterval ||
            fullTrackCount != _tracksFullCount ||
            firstPage.Count > _entries.Count ||
            (!hasMore && firstPage.Count != _entries.Count))
        {
            return false;
        }

        for (var i = 0; i < firstPage.Count; i++)
        {
            if (_entries[i].Track.TrackId != firstPage[i].Track.TrackId)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Starts playback from the beginning of the loaded cloud drive tracks.
    /// </summary>
    public bool PlayAll() => PlayFromIndex(-1);

    /// <summary>
    /// Starts playback of the cloud drive beginning at the specified track ID.
    /// </summary>
    public bool PlayFromTrack(ulong trackId)
    {
        int startIndex;
        lock (StateLock)
        {
            startIndex = _entries.FindIndex(e => e.Track.TrackId == trackId);
        }
        return PlayFromIndex(startIndex);
    }

    /// <summary>
    /// Inserts the specified cloud drive track to play next in the active playback queue.
    /// </summary>
    public async Task<bool> PlayNextAsync(ulong trackId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        OnlineTrack? track;
        lock (StateLock)
        {
            track = FindTrackLocked(trackId);
        }
        if (track is null) return false;

        return await PlaybackController.Current.EnqueueNextAsync(track, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Appends the specified cloud drive track to the end of the active playback queue.
    /// </summary>
    public async Task<bool> PlayLastAsync(ulong trackId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        OnlineTrack? track;
        lock (StateLock)
        {
            track = FindTrackLocked(trackId);
        }
        if (track is null) return false;

        return await PlaybackController.Current.EnqueueLastAsync(track, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Returns the canonical web share URL for the specified track.
    /// </summary>
    public static string GetTrackShareUrl(ulong trackId) => $"https://music.163.com/song?id={trackId}";

    private bool PlayFromIndex(int startIndex)
    {
        IAudioTrack<ulong>[] tracks;
        lock (StateLock)
        {
            if (_entries.Count == 0)
            {
                return false;
            }
            tracks = _entries.Select(static e => (IAudioTrack<ulong>)e.Track).ToArray();
        }

        return PlaybackController.Current.PlayTracks(tracks, startIndex, PlaybackSource.ForCloudDrive());
    }

    private OnlineTrack? FindTrackLocked(ulong trackId)
    {
        foreach (var entry in _entries)
        {
            if (entry.Track.TrackId == trackId)
            {
                return entry.Track;
            }
        }
        return null;
    }

    private void ResetTracksLocked()
    {
        _entries.Clear();
        _totalTrackCount = 0;
        _tracksFullCount = 0;
        _tracksSyncedAt = null;
        _hasLoadedTracks = false;
    }

    private static CloudTrackInfo ToCloudTrackInfo(ulong trackId, CloudDriveTrack cloudTrack) => new()
    {
        TrackId = trackId,
        Title = cloudTrack.Title,
        ArtistName = cloudTrack.ArtistName,
        AlbumTitle = cloudTrack.AlbumTitle,
        FileSize = Math.Max(0L, cloudTrack.OriginalFileSize)
    };

    private static CloudTrackEntry CreateEntry(OnlineTrack onlineTrack, CloudTrackInfo info) =>
        new(onlineTrack, info, BuildTrackItem(onlineTrack, info));

    private static TrackItem BuildTrackItem(OnlineTrack onlineTrack, CloudTrackInfo info)
    {
        var item = TrackItem.FromOnlineTrack(onlineTrack, 0);

        // User-uploaded cloud tracks that are not matched to the NetEase catalog may carry
        // richer ID3 metadata on the CloudDriveTrack wrapper than on simpleSong.
        var title = string.IsNullOrWhiteSpace(item.Title) && !string.IsNullOrWhiteSpace(info.Title)
            ? info.Title
            : item.Title;

        var displayArtist = (string.IsNullOrWhiteSpace(item.DisplayArtist) ||
                             item.DisplayArtist == "Unknown Artist") &&
                            !string.IsNullOrWhiteSpace(info.ArtistName)
            ? info.ArtistName
            : item.DisplayArtist;

        var albumTitle = (string.IsNullOrWhiteSpace(item.AlbumTitle) ||
                          item.AlbumTitle == "Unknown Album") &&
                         !string.IsNullOrWhiteSpace(info.AlbumTitle)
            ? info.AlbumTitle
            : item.AlbumTitle;

        if (title == item.Title && displayArtist == item.DisplayArtist && albumTitle == item.AlbumTitle)
        {
            return item;
        }

        return item with
        {
            Title = title,
            DisplayArtist = displayArtist,
            AlbumTitle = albumTitle
        };
    }

    protected override CloudDriveSnapshot BuildSnapshotLocked()
    {
        var isSignedIn = AccountController.Current.CurrentUser is not null;
        var tracks = new TrackItem[_entries.Count];
        double totalDurationMs = 0d;
        long totalFileSizeBytes = 0L;

        for (var i = 0; i < _entries.Count; i++)
        {
            var entry = _entries[i];
            // Entries move while synchronizing, so the index comes from the position, not the entry.
            tracks[i] = entry.DisplayItem with { Index = i + 1 };
            totalDurationMs += Math.Max(0d, entry.DisplayItem.DurationMilliseconds);
            totalFileSizeBytes += entry.Info.FileSize;
        }

        return new CloudDriveSnapshot(
            IsSignedIn: isSignedIn,
            IsLoading: IsLoading,
            IsLoadingTracks: _isLoadingTracks,
            Tracks: tracks,
            TotalTrackCount: _totalTrackCount,
            HasLoadedTracks: isSignedIn && _hasLoadedTracks,
            TotalDurationMilliseconds: totalDurationMs,
            TotalFileSizeBytes: totalFileSizeBytes,
            ErrorMessage: ErrorMessage
        );
    }
}
