using Cirrus.Application.Controllers;
using Cirrus.Base.Extensions;
using Cirrus.Base.Services.Abstract;
using Cirrus.Models.Business.Playback;
using Cirrus.Models.Business.Track;
using Cirrus.Models.Network.Track;
using Cirrus.Network;
using Cirrus.Network.Exceptions;

namespace Cirrus.Application.Actions;

/// <summary>
/// Stateless application actions that resolve remote or cached media entities by ID
/// and start playback through <see cref="PlaybackController.Current"/>.
/// </summary>
public static class PlaybackActions
{
    /// <summary>
    /// Resolves and starts playing all tracks of the specified album.
    /// </summary>
    public static async Task PlayAlbumAsync(ulong albumId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var albumResponse = await Client.Album.GetDetailsAsync(albumId).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var tracks = albumResponse.Tracks
            .Select(static t => t.ToBusinessModel())
            .OfType<IAudioTrack<ulong>>()
            .ToArray();

        if (tracks.Length == 0)
        {
            return;
        }

        var source = PlaybackSource.ForAlbum(albumId, albumResponse.Album?.Title, albumResponse.Album?.ArtworkImageUrl);
        PlaybackController.Current.PlayTracks(tracks, source: source);
    }

    /// <summary>
    /// Resolves cached or remote tracks of the specified playlist and starts playing them.
    /// </summary>
    public static async Task PlayPlaylistAsync(ulong playlistId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var cacheService = ICacheService.GetService();
        List<ulong> trackIds = [];
        string? playlistTitle = null;
        string? playlistArtworkUrl = null;
        var playlistCacheHit = false;

        if (cacheService is not null)
        {
            var cachedPlaylists = await cacheService
                .GetPlaylistsAsync([playlistId], cancellationToken)
                .ConfigureAwait(false);
            if (cachedPlaylists.TryGetValue(playlistId, out var cachedPlaylist) && cachedPlaylist.TrackIds.Count > 0)
            {
                trackIds = cachedPlaylist.TrackIds;
                playlistTitle = cachedPlaylist.Title;
                playlistArtworkUrl = cachedPlaylist.CoverImageUrl;
                playlistCacheHit = true;
            }
        }

        if (!playlistCacheHit)
        {
            var playlistResponse = await Client.Playlist.GetDetailsAsync(playlistId).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (playlistResponse.Playlist is null)
            {
                return;
            }
            var businessPlaylist = playlistResponse.Playlist.ToBusinessModel();
            playlistTitle = businessPlaylist.Title;
            playlistArtworkUrl = businessPlaylist.CoverImageUrl;
            if (cacheService is not null)
            {
                await cacheService
                    .SavePlaylistsAsync([businessPlaylist], cancellationToken)
                    .ConfigureAwait(false);
            }
            if (playlistResponse.Playlist.TrackIds is { } ids)
            {
                trackIds = ids;
            }
        }

        if (trackIds.Count == 0)
        {
            return;
        }

        Dictionary<ulong, OnlineTrack> trackCache = [];
        var cacheMiss = trackIds;
        if (cacheService is not null)
        {
            trackCache = await cacheService.GetOnlineTracksAsync(trackIds, cancellationToken).ConfigureAwait(false);
            cacheMiss = trackIds.Except(trackCache.Keys).TakeAtMost(100).ToList();
        }

        List<TrackDetail> fetchedTracks = [];
        if (cacheMiss.Count > 0)
        {
            try
            {
                var trackResponse = await Client.Track.GetDetailsAsync(cacheMiss).ConfigureAwait(false);
                if (trackResponse.Tracks is { } ts)
                {
                    fetchedTracks = ts;
                }
            }
            catch (UnsuccessfulResponseException ex) when (ex.StatusCode is 404)
            {
                // Ignored, matching playlist partial-availability behavior.
            }
        }

        cancellationToken.ThrowIfCancellationRequested();

        var fetchedTrackMap = fetchedTracks.ToDictionary(t => t.TrackId);
        var cacheMissSet = cacheMiss.ToHashSet();
        List<IAudioTrack<ulong>> queue = [];
        List<OnlineTrack> tracksToCache = [];

        foreach (var trackId in trackIds)
        {
            if (trackCache.TryGetValue(trackId, out var cachedTrack))
            {
                queue.Add(cachedTrack);
            }
            else if (fetchedTrackMap.TryGetValue(trackId, out var track))
            {
                var local = track.ToBusinessModel();
                queue.Add(local);
                tracksToCache.Add(local);
            }
            else if (!cacheMissSet.Contains(trackId))
            {
                break;
            }
        }

        if (queue.Count > 0)
        {
            PlaybackController.Current.PlayTracks(
                queue,
                source: PlaybackSource.ForPlaylist(playlistId, playlistTitle, playlistArtworkUrl)
            );
        }

        if (tracksToCache.Count > 0 && cacheService is not null)
        {
            await cacheService.SaveOnlineTracksAsync(tracksToCache, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Resolves and starts playing a single track by ID.
    /// </summary>
    public static async Task PlayTrackAsync(
        ulong trackId,
        PlaybackSource? source = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var trackResponse = await Client.Track.GetDetailsAsync([trackId]).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var tracks = trackResponse.Tracks
            .Select(static t => t.ToBusinessModel())
            .OfType<IAudioTrack<ulong>>()
            .ToArray();

        if (tracks.Length == 0)
        {
            return;
        }

        PlaybackController.Current.PlayTracks(tracks, source: source);
    }

    /// <summary>
    /// Resolves and starts playing a user's playback record (top chart), preferring the past week
    /// and optionally falling back to all-time tracks when the weekly list is empty.
    /// </summary>
    public static async Task PlayUserTopChartAsync(
        ulong userId,
        string? nickname = null,
        bool fallbackToAllTime = true,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var weeklyResponse = await Client.User.GetPlaybackRecordAsync(userId, recentWeek: true).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var tracks = weeklyResponse.WeeklyTracks
            .Select(static r => r.Track?.ToBusinessModel())
            .OfType<IAudioTrack<ulong>>()
            .ToArray();

        if (tracks.Length == 0 && fallbackToAllTime)
        {
            var allTimeResponse = await Client.User.GetPlaybackRecordAsync(userId, recentWeek: false).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            tracks = allTimeResponse.AllTimeTracks
                .Select(static r => r.Track?.ToBusinessModel())
                .OfType<IAudioTrack<ulong>>()
                .ToArray();
        }

        if (tracks.Length == 0)
        {
            return;
        }

        PlaybackController.Current.PlayTracks(tracks, source: PlaybackSource.ForUserTopChart(userId, nickname));
    }
}
