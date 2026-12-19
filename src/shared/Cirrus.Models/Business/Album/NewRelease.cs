using Cirrus.Models.Business.Track;

namespace Cirrus.Models.Business.Album;

/// <summary>
/// A release by an artist the signed-in user subscribes to.
/// A single is published as an album of its own, so every release is shown as an album.
/// </summary>
public class NewRelease
{
    /// <summary>
    /// ID of the album of the release.
    /// </summary>
    public ulong AlbumId { get; init; }

    public string Title { get; init; } = "Unknown Album";
    public string? ArtworkImageUrl { get; init; }

    /// <summary>
    /// Whether the release is a single rather than an album.
    /// </summary>
    public bool IsSingle { get; init; }

    public ulong ArtistId { get; init; }
    public string ArtistName { get; init; } = string.Empty;
    public string? ArtistAvatarImageUrl { get; init; }

    /// <summary>
    /// Count of tracks in the album of the release.
    /// </summary>
    public int TrackCount { get; init; }

    public DateTimeOffset PublishTime { get; init; }

    /// <summary>
    /// Tracks of the release, so it can be played without requesting its album.
    /// </summary>
    public OnlineTrack[] Tracks { get; init; } = [];
}