using Cirrus.Generated.Attributes;
using Cirrus.Models.Network.Response.Account;
using Cirrus.Network.EncryptionHandlers;
using Cirrus.Network.Primitives;
using NewWorksPagingParameter = (int? Limit, long? Before);

namespace Cirrus.Network.Api;

partial class Account
{
    /// <summary>
    /// Gets new works (singles and albums) released by artists current user subscribes to.
    /// API Route: /api/account/subscribed-artists-new-works.
    /// </summary>
    [MusicApi("subscribed-artists-new-works")]
    internal MusicApi<NewWorksPagingParameter, SubscribedArtistsNewWorksApiResponse> SubscribedArtistsNewWorksApi =>
        field ??= new(
            $"{RouteBase}/subscribed-artists-new-works",
            HttpMethod.Post,
            new()
            {
                EncryptionHandler = WeapiHandler.Current
            },
            $"{Constants.RequestBase}/api/sub/artist/new/works/song/list",
            static p => new()
            {
                ["limit"] = p.Limit ?? 20,
                ["startTimestamp"] = p.Before ?? DateTimeOffset.Now.ToUnixTimeMilliseconds()
            }
        );

    /// <summary>
    /// Gets new works (singles and albums) released by artists current user subscribes to.
    /// </summary>
    /// <param name="limit">
    /// Limit to the count of works returned for current page, not the count of tracks. Default is 20.
    /// An album work carries all of its tracks, so keep the limit small when only the latest works are needed.
    /// </param>
    /// <param name="before">
    /// Unix timestamp in milliseconds. Only works published before it are returned.
    /// Pass the publish time of the last work on the previous page to get the next page. Default is now.
    /// </param>
    /// <returns>New works from subscribed artists.</returns>
    public Task<SubscribedArtistsNewWorksApiResponse> GetSubscribedArtistsNewWorksAsync(
        int? limit = null, long? before = null) =>
        SubscribedArtistsNewWorksApi.RequestAsync((limit, before));
}