using Cirrus.Application.Models;
using Cirrus.Models.Abstract;
using Cirrus.Models.Business.Playlist;

namespace Cirrus.Extensions;

/// <summary>
/// What the playlist commands need to know about a playlist, whichever model a page lists it as.
/// </summary>
/// <param name="PlaylistId">The playlist's ID.</param>
/// <param name="Title">The playlist's title.</param>
/// <param name="CreatorId">The creator's user ID, or 0 when unknown.</param>
/// <param name="CreatorNickname">The creator's nickname, when known.</param>
/// <param name="Type">The playlist's type.</param>
/// <param name="IsSubscribed">Whether the signed-in user is subscribed to the playlist.</param>
public readonly record struct PlaylistMembership(
    ulong PlaylistId,
    string Title,
    ulong CreatorId,
    string? CreatorNickname,
    PlaylistType Type,
    bool IsSubscribed
)
{
    /// <summary>
    /// Whether the playlist can be added to the library of the user with <paramref name="accountId"/>.
    /// </summary>
    public bool CanSubscribe(ulong accountId) =>
        accountId > 0 && !IsSubscribed && IsSubscribable(accountId);

    /// <summary>
    /// Whether the playlist can be removed from the library of the user with <paramref name="accountId"/>.
    /// </summary>
    public bool CanUnsubscribe(ulong accountId) =>
        accountId > 0 && IsSubscribed && IsSubscribable(accountId);

    /// <summary>
    /// Whether the user with <paramref name="accountId"/> can delete the playlist.
    /// </summary>
    public bool CanDelete(ulong accountId) =>
        accountId > 0 && CreatorId > 0 && accountId == CreatorId && Type is not PlaylistType.Likelist;

    private bool IsSubscribable(ulong accountId) =>
        CreatorId > 0 && accountId != CreatorId || Type is PlaylistType.Chart;
}

/// <summary>
/// Reads a <see cref="PlaylistMembership"/> from the playlist models pages list.
/// </summary>
public static class PlaylistMembershipExtensions
{
    /// <summary>
    /// The playlist's membership details, or <see langword="null"/> for a model that does not carry them.
    /// </summary>
    public static PlaylistMembership? GetMembership(this IPlaylist playlist) => playlist switch
    {
        OnlinePlaylist p => new PlaylistMembership(
            p.PlaylistId, p.Title, p.Creator?.UserId ?? 0, p.Creator?.Nickname, p.Type, p.IsSubscribed),
        PlaylistReference p => new PlaylistMembership(
            p.PlaylistId, p.Title, p.CreatorId, p.CreatorNickname, p.Type, p.IsSubscribed),
        PlaylistMetadata p => new PlaylistMembership(
            p.PlaylistId, p.Title, p.CreatorId, p.CreatorNickname, p.Type, p.IsSubscribed),
        _ => null
    };
}
