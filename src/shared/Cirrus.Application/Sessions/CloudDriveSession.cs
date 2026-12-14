using Cirrus.Application.Controllers;
using Cirrus.Application.Models;
using Cirrus.Application.Primitives;
using Cirrus.Application.Snapshots;
using Cirrus.Models.Business.Playback;
using Cirrus.Models.Business.Track;
using Cirrus.Models.Network.Track;
using Cirrus.Network;

namespace Cirrus.Application.Sessions;

/// <summary>
/// Manages progressive loading, track metadata normalization, playback, and share links
/// for the signed-in user's music cloud drive page.
/// </summary>
public sealed class CloudDriveSession : PageSession<CloudDriveSnapshot>, ITrackListSession
{
    /// <summary>
    /// Number of cloud drive tracks requested per page.
    /// </summary>
    public const int DefaultPageSize = 500;

    private readonly record struct CloudTrackEntry(
        OnlineTrack Track,
        TrackItem DisplayItem,
        long FileSizeBytes
    );

    private readonly List<CloudTrackEntry> _entries = [];
    private int _totalTrackCount;
    private long _totalFileSizeBytes;
    private bool _isLoadingTracks;

    private CloudDriveSession() { }

    /// <summary>
    /// Creates a new cloud drive session for the signed-in user.
    /// </summary>
    public static CloudDriveSession Create() => new();

    protected override void OnLoadStartingLocked() => _isLoadingTracks = false;

    protected override void OnLoadFailedLocked(Exception exception) => _isLoadingTracks = false;

    protected override void OnLoadCompletedLocked() => _isLoadingTracks = false;

    /// <summary>
    /// Progressively loads all tracks from the signed-in user's cloud drive.
    /// </summary>
    protected override async Task LoadCoreAsync(CancellationToken cancellationToken)
    {
        if (AccountController.Current.CurrentUser is null)
        {
            lock (StateLock)
            {
                _entries.Clear();
                _totalTrackCount = 0;
                _totalFileSizeBytes = 0;
                _isLoadingTracks = false;
            }
            PublishSnapshot();
            return;
        }

        var offset = 0;
        var nextIndex = 1;
        var isFirstPage = true;
        var seenTrackIds = new HashSet<ulong>();

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var response = await Client.Account
                .GetCloudTracksAsync(offset: offset, limit: DefaultPageSize)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            var rawTracks = response.Tracks;
            List<CloudTrackEntry> pageEntries = [];
            long pageBytes = 0;

            if (rawTracks is not null)
            {
                foreach (var cloudTrack in rawTracks)
                {
                    if (cloudTrack.Track is not { } detail)
                    {
                        continue;
                    }

                    var onlineTrack = detail.ToBusinessModel();
                    if (!seenTrackIds.Add(onlineTrack.TrackId))
                    {
                        continue;
                    }

                    var displayItem = BuildTrackItem(onlineTrack, cloudTrack, nextIndex++);
                    var fileSize = Math.Max(0L, cloudTrack.OriginalFileSize);
                    pageEntries.Add(new CloudTrackEntry(onlineTrack, displayItem, fileSize));
                    pageBytes += fileSize;
                }
            }

            var rawCount = rawTracks?.Count ?? 0;
            var hasMore = response.HasMore && rawCount > 0;

            lock (StateLock)
            {
                if (isFirstPage)
                {
                    _entries.Clear();
                    _totalFileSizeBytes = 0;
                }

                _entries.AddRange(pageEntries);
                _totalFileSizeBytes += pageBytes;
                _totalTrackCount = Math.Max(_entries.Count, response.FullTrackCount);
                _isLoadingTracks = hasMore;
            }

            PublishSnapshot();

            isFirstPage = false;
            offset += rawCount;
            if (!hasMore)
            {
                break;
            }
        }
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

        return PlaybackController.Current.PlayTracks(tracks, startIndex);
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

    private static TrackItem BuildTrackItem(OnlineTrack onlineTrack, CloudDriveTrack cloudTrack, int index)
    {
        var item = TrackItem.FromOnlineTrack(onlineTrack, index);

        // User-uploaded cloud tracks that are not matched to the NetEase catalog may carry
        // richer ID3 metadata on the CloudDriveTrack wrapper than on simpleSong.
        var title = string.IsNullOrWhiteSpace(item.Title) && !string.IsNullOrWhiteSpace(cloudTrack.Title)
            ? cloudTrack.Title
            : item.Title;

        var displayArtist = (string.IsNullOrWhiteSpace(item.DisplayArtist) ||
                             item.DisplayArtist == "Unknown Artist") &&
                            !string.IsNullOrWhiteSpace(cloudTrack.ArtistName)
            ? cloudTrack.ArtistName
            : item.DisplayArtist;

        var albumTitle = (string.IsNullOrWhiteSpace(item.AlbumTitle) ||
                          item.AlbumTitle == "Unknown Album") &&
                         !string.IsNullOrWhiteSpace(cloudTrack.AlbumTitle)
            ? cloudTrack.AlbumTitle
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

        for (var i = 0; i < _entries.Count; i++)
        {
            var displayItem = _entries[i].DisplayItem;
            tracks[i] = displayItem;
            totalDurationMs += Math.Max(0d, displayItem.DurationMilliseconds);
        }

        return new CloudDriveSnapshot(
            IsSignedIn: isSignedIn,
            IsLoading: IsLoading,
            IsLoadingTracks: _isLoadingTracks,
            Tracks: tracks,
            TotalTrackCount: _totalTrackCount,
            TotalDurationMilliseconds: totalDurationMs,
            TotalFileSizeBytes: _totalFileSizeBytes,
            ErrorMessage: ErrorMessage
        );
    }
}
