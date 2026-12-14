using Cirrus.Models.Abstract;
using Cirrus.Models.Business.Playlist;

namespace Cirrus.Application.Models;

/// <summary>
/// A NetEase official chart playlist shown on the Browse page, including its update frequency caption.
/// </summary>
public sealed record ChartReference(
    ulong PlaylistId,
    string Title,
    string? CoverImageUrl,
    string? UpdateFrequency,
    int TrackCount,
    long Plays
) : IPlaylist
{
    internal static ChartReference FromBusinessModel(OnlinePlaylist playlist) => new(
        PlaylistId: playlist.PlaylistId,
        Title: playlist.Title,
        CoverImageUrl: playlist.CoverImageUrl,
        UpdateFrequency: string.IsNullOrWhiteSpace(playlist.UpdateFrequency) ? null : playlist.UpdateFrequency.Trim(),
        TrackCount: playlist.TrackCount,
        Plays: playlist.Plays
    );
}
