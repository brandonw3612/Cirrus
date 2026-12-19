using Cirrus.Generated.Attributes;
using Cirrus.Models.Network.Response.Account;
using Cirrus.Network.EncryptionHandlers;
using Cirrus.Network.Primitives;

namespace Cirrus.Network.Api;

partial class Account
{
    /// <summary>
    /// Gets the daily mix playlist of current user on a specific date in history.
    /// API Route: /api/account/daily-mix-history.
    /// </summary>
    [MusicApi("daily-mix-history")]
    internal MusicApi<string, DailyMixHistoryApiResponse> DailyMixHistoryApi => field ??= new(
        $"{RouteBase}/daily-mix-history",
        HttpMethod.Post,
        new()
        {
            EncryptionHandler = WeapiHandler.Current
        },
        $"{Constants.RequestBase}/api/discovery/recommend/songs/history/detail",
        static p => new()
        {
            ["date"] = p
        }
    );

    /// <summary>
    /// Gets the daily mix playlist of current user on a specific date in history.
    /// </summary>
    /// <param name="date">
    /// Date of the daily mix, which must be one of the dates returned by <see cref="GetDailyMixHistoryDatesAsync"/>.
    /// </param>
    /// <returns>Daily mix playlist on the specified date.</returns>
    public Task<DailyMixHistoryApiResponse> GetDailyMixHistoryAsync(string date) =>
        DailyMixHistoryApi.RequestAsync(date);
}