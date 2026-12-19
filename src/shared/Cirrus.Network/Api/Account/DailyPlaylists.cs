using Cirrus.Generated.Attributes;
using Cirrus.Models.Network.Response.Account;
using Cirrus.Network.EncryptionHandlers;
using Cirrus.Network.Primitives;

namespace Cirrus.Network.Api;

partial class Account
{
    /// <summary>
    /// Gets daily recommended playlists for current user.
    /// API Route: /api/account/daily-playlists.
    /// </summary>
    [MusicApi("daily-playlists")]
    internal MusicApi<DailyPlaylistsApiResponse> DailyPlaylistsApi => field ??= new(
        $"{RouteBase}/daily-playlists",
        HttpMethod.Post,
        new()
        {
            EncryptionHandler = WeapiHandler.Current
        },
        $"{Constants.RequestBase}/api/v1/discovery/recommend/resource"
    );

    /// <summary>
    /// Gets daily recommended playlists for current user.
    /// </summary>
    /// <returns>Daily recommended playlists.</returns>
    public Task<DailyPlaylistsApiResponse> GetDailyPlaylistsAsync() => DailyPlaylistsApi.RequestAsync();
}