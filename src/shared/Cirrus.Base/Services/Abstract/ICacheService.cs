using Cirrus.Models.Business.Album;
using Cirrus.Models.Business.Lyrics;
using Cirrus.Models.Business.Playback;
using Cirrus.Models.Business.Playlist;
using Cirrus.Models.Business.Track;
using Cirrus.Models.Shared.User;

namespace Cirrus.Base.Services.Abstract;

public interface ICacheService
{
    static ICacheService? GetService() => ServicesProvider.GetService<ICacheService>();
    
    ValueTask InitializeAsync(CancellationToken cancellationToken = default);
    
    Task<Dictionary<ulong, OnlineTrack>> GetOnlineTracksAsync(
        IReadOnlyList<ulong> trackIds,
        CancellationToken cancellationToken = default
    );
    
    Task SaveOnlineTracksAsync(
        IReadOnlyList<OnlineTrack> tracks,
        CancellationToken cancellationToken = default
    );
    
    Task<TrackLyrics?> GetLyricsAsync(
        ulong trackId,
        CancellationToken cancellationToken = default
    );

    Task SaveLyricsAsync(
        ulong trackId,
        TrackLyrics lyrics,
        CancellationToken cancellationToken = default
    );
    
    Task<Dictionary<ulong, OnlinePlaylist>> GetPlaylistsAsync(
        IReadOnlyList<ulong> playlistIds,
        CancellationToken cancellationToken = default
    );

    Task SavePlaylistsAsync(
        IReadOnlyList<OnlinePlaylist> playlists,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Removes the specified playlists from the cache, so that their next read goes to the network.
    /// </summary>
    Task RemovePlaylistsAsync(
        IReadOnlyList<ulong> playlistIds,
        CancellationToken cancellationToken = default
    );
    
    Task<Dictionary<ulong, OnlineAlbum>> GetAlbumsAsync(
        IReadOnlyList<ulong> albumIds,
        CancellationToken cancellationToken = default
    );
    
    Task SaveAlbumsAsync(
        IReadOnlyList<OnlineAlbum> albums,
        CancellationToken cancellationToken = default
    );
    
    Task<UserProfile?> GetPersonalProfileAsync(
        CancellationToken cancellationToken = default
    );
    
    Task SavePersonalProfileAsync(
        UserProfile profile,
        CancellationToken cancellationToken = default
    );

    Task<MembershipType?> GetPersonalMembershipAsync(
        CancellationToken cancellationToken = default
    );

    Task SavePersonalMembershipAsync(
        MembershipType membershipType,
        CancellationToken cancellationToken = default
    );

    Task ClearPersonalAccountAsync(
        CancellationToken cancellationToken = default
    );
    
    IAsyncEnumerable<OnlinePlaylist> GetPersonalPlaylistsAsync(
        CancellationToken cancellationToken = default
    );
    
    Task SavePersonalPlaylistsAsync(
        IReadOnlyList<OnlinePlaylist> playlists,
        CancellationToken cancellationToken = default
    );
    
    /// <summary>
    /// Returns the complete subscribed album list cached, or <see langword="null"/>
    /// when none is cached, it has expired, or any of its albums is no longer cached.
    /// </summary>
    Task<PersonalAlbumList?> GetPersonalAlbumsAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Replaces the cached subscribed album list with the complete list.
    /// </summary>
    Task SavePersonalAlbumsAsync(
        IReadOnlyList<OnlineAlbumBrief> albums,
        int fullAlbumCount,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Returns the complete cloud drive track list cached, or <see langword="null"/>
    /// when none is cached, it has expired, or any of its tracks is no longer cached.
    /// </summary>
    Task<PersonalCloudTrackList?> GetPersonalCloudTracksAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Replaces the cached cloud drive track list with the complete list.
    /// </summary>
    Task SavePersonalCloudTracksAsync(
        IReadOnlyList<PersonalCloudTrack> tracks,
        int fullTrackCount,
        CancellationToken cancellationToken = default
    );
    
    Task<(IAudioTrack<ulong>[] Queue, int Index, PlaybackSource? Source)?> GetPlaybackQueueAsync(
        CancellationToken cancellationToken = default
    );
    
    Task SavePlaybackQueueAsync(
        IReadOnlyList<IAudioTrack<ulong>> queue,
        PlaybackSource? source = null,
        CancellationToken cancellationToken = default
    );
    
    Task SavePlaybackQueueIndexAsync(
        int index,
        CancellationToken cancellationToken = default
    );
    
    Task ClearPlaybackQueueAsync(
        CancellationToken cancellationToken = default
    );
    
    Task<OnlineTrack[]?> GetDailyMixAsync(
        CancellationToken cancellationToken = default
    );
    
    Task SaveDailyMixAsync(
        IReadOnlyList<OnlineTrack> tracks,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Returns today's recommended playlists cached, or <see langword="null"/>
    /// when none is cached or it was cached before today's recommendations refreshed.
    /// </summary>
    Task<OnlinePlaylistBrief[]?> GetDailyPlaylistsAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Replaces the cached recommended playlists with today's.
    /// </summary>
    Task SaveDailyPlaylistsAsync(
        IReadOnlyList<OnlinePlaylistBrief> playlists,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Returns the latest releases of the subscribed artists cached, or <see langword="null"/>
    /// when none is cached or it has expired.
    /// </summary>
    Task<NewRelease[]?> GetNewReleasesAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Replaces the cached releases of the subscribed artists with the latest ones.
    /// </summary>
    Task SaveNewReleasesAsync(
        IReadOnlyList<NewRelease> releases,
        CancellationToken cancellationToken = default
    );
}

public static class CacheServiceExtensions
{
    public static async Task<OnlineAlbum?> GetAlbumAsync(
        this ICacheService cacheService,
        ulong albumId,
        CancellationToken cancellationToken = default
    )
    {
        var albums = await cacheService.GetAlbumsAsync(new List<ulong> { albumId }, cancellationToken);
        return albums.GetValueOrDefault(albumId);
    }
}