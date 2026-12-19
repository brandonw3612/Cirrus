using System.Text.Json.Serialization;
using Cirrus.Models.Network.Playlist;

namespace Cirrus.Models.Network.Response.Account;

/// <summary>
/// Response for API account/daily-playlists.
/// </summary>
public class DailyPlaylistsApiResponse : MusicApiResponse
{
    /// <summary>
    /// Daily recommended playlists for current user.
    /// </summary>
    [JsonPropertyName("recommend")] public List<PlaylistBrief> Playlists { get; init; } = new();
}