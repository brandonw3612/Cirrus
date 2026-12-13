using Cirrus.Models.Abstract;
using Cirrus.Models.Business.Playlist;

namespace Cirrus.Application.Models;

/// <remarks>
/// Implements <see cref="IPlaylist"/> so it can be navigated to, played and shared like the network models.
/// </remarks>
public sealed record PlaylistMetadata(
    ulong PlaylistId,
    string Title,
    string? CoverImageUrl,
    string? BackgroundCoverImageUrl,
    string? Description,
    ulong CreatorId,
    string? CreatorNickname,
    string? CreatorAvatarUrl,
    int TrackCount,
    long Plays,
    int SubscriberCount,
    bool IsPrivate,
    bool IsSubscribed,
    PlaylistType Type,
    long CreatedTimestamp,
    long UpdatedTimestamp,
    string? UpdateFrequency,
    string[] Tags
) : IPlaylist
{
    internal static PlaylistMetadata FromOnlinePlaylist(OnlinePlaylist playlist) => new(
        PlaylistId: playlist.PlaylistId,
        Title: playlist.Title,
        CoverImageUrl: playlist.CoverImageUrl,
        BackgroundCoverImageUrl: playlist.BackgroundCoverImageUrl,
        Description: playlist.Description,
        CreatorId: playlist.CreatorId,
        CreatorNickname: playlist.Creator?.Nickname,
        CreatorAvatarUrl: playlist.Creator?.AvatarImageUrl,
        TrackCount: playlist.TrackCount,
        Plays: playlist.Plays,
        SubscriberCount: playlist.SubscriberCount,
        IsPrivate: playlist.IsPrivate,
        IsSubscribed: playlist.IsSubscribed,
        Type: playlist.Type,
        CreatedTimestamp: playlist.CreatedTime.ToUnixTimeMilliseconds(),
        UpdatedTimestamp: playlist.UpdatedTime.ToUnixTimeMilliseconds(),
        UpdateFrequency: playlist.UpdateFrequency,
        Tags: playlist.Tags.ToArray()
    );
}
