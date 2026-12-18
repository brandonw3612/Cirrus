namespace Cirrus.Models.Business.Album;

/// <summary>
/// The complete list of the signed-in user's subscribed albums as of its last full synchronization, read from the local cache.
/// </summary>
/// <param name="Albums">Every subscribed album, in the order the service returned them.</param>
/// <param name="FullAlbumCount">Total album count the service reported during that synchronization.</param>
/// <param name="UpdatedAt">When that synchronization completed.</param>
public sealed record PersonalAlbumList(
    OnlineAlbumBrief[] Albums,
    int FullAlbumCount,
    DateTimeOffset UpdatedAt
);

/// <summary>
/// Cache payload indexing a <see cref="PersonalAlbumList"/>: the album IDs in order.
/// The albums themselves are stored as <see cref="OnlineAlbumBrief"/> entries.
/// </summary>
public sealed class PersonalAlbumListIndex
{
    public ulong[] AlbumIds { get; init; } = [];
    public int FullAlbumCount { get; init; }
}
