using Cirrus.Models.Business.Playlist;

namespace Cirrus.Application.Models;

public sealed record PlaylistReference(
    ulong PlaylistId,
    string Title,
    string? CoverImageUrl,
    string? Description,
    int TrackCount,
    long Plays,
    int SubscriberCount,
    ulong CreatorId,
    string? CreatorNickname,
    bool IsPrivate,
    bool IsSubscribed,
    PlaylistType Type,
    long UpdatedTimestamp
)
{
    internal static PlaylistReference FromBusinessModel(OnlinePlaylist playlist) => new(
        PlaylistId: playlist.PlaylistId,
        Title: playlist.Title,
        CoverImageUrl: playlist.CoverImageUrl,
        Description: playlist.Description,
        TrackCount: playlist.TrackCount,
        Plays: playlist.Plays,
        SubscriberCount: playlist.SubscriberCount,
        CreatorId: playlist.CreatorId,
        CreatorNickname: playlist.Creator?.Nickname,
        IsPrivate: playlist.IsPrivate,
        IsSubscribed: playlist.IsSubscribed,
        Type: playlist.Type,
        UpdatedTimestamp: playlist.UpdatedTime.ToUnixTimeMilliseconds()
    );
}
