using Cirrus.Models.Abstract;
using Cirrus.Models.Business.Playlist;

namespace Cirrus.Application.Models;

/// <remarks>
/// Implements <see cref="IPlaylist"/> so it can be navigated to, played and shared like the network models.
/// </remarks>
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
) : IPlaylist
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
