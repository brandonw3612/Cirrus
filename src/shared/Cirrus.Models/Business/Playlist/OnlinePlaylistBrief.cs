namespace Cirrus.Models.Business.Playlist;

/// <summary>
/// A playlist as recommended to the signed-in user, without its tracks or creator.
/// </summary>
public class OnlinePlaylistBrief
{
    public ulong PlaylistId { get; init; }
    public string Title { get; init; } = "Unknown Playlist";
    public string? CoverImageUrl { get; init; }
    public int TrackCount { get; init; }
    public long Plays { get; init; }

    /// <summary>
    /// Why the playlist is recommended, as written by NetEase.
    /// </summary>
    public string? RecommendReason { get; init; }
}