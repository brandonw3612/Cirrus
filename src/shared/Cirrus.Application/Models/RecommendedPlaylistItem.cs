using Cirrus.Models.Business.Playlist;

namespace Cirrus.Application.Models;

/// <summary>
/// A playlist recommended to the signed-in user, with the reason NetEase gives for it.
/// </summary>
public sealed record RecommendedPlaylistItem(
    PlaylistReference Playlist,
    string? RecommendReason
)
{
    internal static RecommendedPlaylistItem FromBusinessModel(OnlinePlaylistBrief playlist) => new(
        Playlist: new PlaylistReference(
            PlaylistId: playlist.PlaylistId,
            Title: playlist.Title,
            CoverImageUrl: playlist.CoverImageUrl,
            Description: null,
            TrackCount: playlist.TrackCount,
            Plays: playlist.Plays,
            SubscriberCount: 0,
            CreatorId: 0,
            CreatorNickname: null,
            IsPrivate: false,
            IsSubscribed: false,
            Type: PlaylistType.Normal,
            UpdatedTimestamp: 0
        ),
        RecommendReason: string.IsNullOrWhiteSpace(playlist.RecommendReason) ? null : playlist.RecommendReason
    );
}