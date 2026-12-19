using System.Diagnostics;
using System.Text.Json.Serialization;
using Cirrus.Models.Business.Album;
using Cirrus.Models.Network.Track;

namespace Cirrus.Models.Network.Artist;

/// <summary>
/// A release by an artist current user subscribes to, either a single or an album.
/// </summary>
/// <remarks>
/// NetEase publishes a single as an album of its own, so every work belongs to an album:
/// <see cref="AlbumId"/> is always the album of the release.
/// </remarks>
[DebuggerDisplay("Title: {Header.ResourceTitle}, Kind: {Kind}, Album ID: {AlbumId}")]
public class ArtistNewWork
{
    /// <summary>
    /// Kind of the work, "song" for a single or "album" for an album.
    /// </summary>
    [JsonPropertyName("blockType")] public string? Kind { get; init; }

    /// <summary>
    /// Whether the work is a single.
    /// </summary>
    [JsonIgnore] public bool IsSingle => Kind == "song";

    /// <summary>
    /// ID of the album of the work. For a single, the album of the track.
    /// </summary>
    [JsonPropertyName("albumId")] public ulong AlbumId { get; init; }

    /// <summary>
    /// Count of tracks in the album of the work.
    /// </summary>
    /// <remarks>
    /// Prefer this to the count of <see cref="Tracks"/>, which only holds the tracks of the release.
    /// </remarks>
    [JsonPropertyName("albumSongCount")] public int AlbumTrackCount { get; init; }

    /// <summary>
    /// Unix timestamp of the work's publish time, in milliseconds.
    /// </summary>
    /// <remarks>
    /// Pass the value of the last work on a page to get the next page.
    /// </remarks>
    [JsonPropertyName("publishTime")] public long PublishTimestamp { get; init; }

    /// <summary>
    /// Artist and resource information of the work.
    /// </summary>
    [JsonPropertyName("blockTitle")] public ArtistNewWorkHeader? Header { get; init; }

    /// <summary>
    /// Tracks of the work: the track itself for a single, or all tracks of an album.
    /// </summary>
    [JsonPropertyName("songLists")] public List<TrackDetail> Tracks { get; init; } = new();

    public NewRelease ToBusinessModel()
    {
        // A single has no cover of its own, while its track carries the cover of the single's album.
        var trackAlbum = Tracks.Count > 0 ? Tracks[0].Album : null;
        return new()
        {
            AlbumId = AlbumId,
            Title = (IsSingle ? trackAlbum?.Title : null) ?? Header?.ResourceTitle ?? trackAlbum?.Title ?? "Unknown Album",
            ArtworkImageUrl = (IsSingle ? null : Header?.ResourceCoverImageUrl) ?? trackAlbum?.ArtworkImageUrl,
            IsSingle = IsSingle,
            ArtistId = Header?.ArtistId ?? 0,
            ArtistName = Header?.ArtistName ?? string.Empty,
            ArtistAvatarImageUrl = Header?.ArtistAvatarUrl,
            TrackCount = AlbumTrackCount > 0 ? AlbumTrackCount : Tracks.Count,
            PublishTime = DateTimeOffset.FromUnixTimeMilliseconds(PublishTimestamp),
            Tracks = Tracks.Select(static t => t.ToBusinessModel()).ToArray()
        };
    }
}

/// <summary>
/// Artist and resource information of an <see cref="ArtistNewWork"/>.
/// </summary>
[DebuggerDisplay("Title: {ResourceTitle}, Artist: {ArtistName}")]
public class ArtistNewWorkHeader
{
    /// <summary>
    /// ID of the artist.
    /// </summary>
    [JsonPropertyName("artistId")] public ulong ArtistId { get; init; }

    /// <summary>
    /// Name of the artist.
    /// </summary>
    [JsonPropertyName("artistName")] public string? ArtistName { get; init; }

    /// <summary>
    /// Translated name of the artist.
    /// </summary>
    [JsonPropertyName("artisTransName")] public string? ArtistTranslatedName { get; init; }

    /// <summary>
    /// Url of the artist's avatar image.
    /// </summary>
    [JsonPropertyName("imgUrl")] public string? ArtistAvatarUrl { get; init; }

    /// <summary>
    /// ID of the resource: the track ID for a single, or the album ID for an album.
    /// </summary>
    [JsonPropertyName("resourceId")] public ulong ResourceId { get; init; }

    /// <summary>
    /// Title of the resource: the track title for a single, or the album title for an album.
    /// </summary>
    [JsonPropertyName("resourceName")] public string? ResourceTitle { get; init; }

    /// <summary>
    /// Url of the resource's cover image. Only available for an album;
    /// use the album cover of the track for a single.
    /// </summary>
    [JsonPropertyName("resourcePicUrl")] public string? ResourceCoverImageUrl { get; init; }
}