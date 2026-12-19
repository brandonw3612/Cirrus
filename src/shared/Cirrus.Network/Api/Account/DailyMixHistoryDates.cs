using Cirrus.Generated.Attributes;
using Cirrus.Models.Network.Response.Account;
using Cirrus.Network.EncryptionHandlers;
using Cirrus.Network.Primitives;

namespace Cirrus.Network.Api;

partial class Account
{
    /// <summary>
    /// Gets dates on which the daily mix history of current user is available.
    /// API Route: /api/account/daily-mix-history-dates.
    /// </summary>
    [MusicApi("daily-mix-history-dates")]
    internal MusicApi<DailyMixHistoryDatesApiResponse> DailyMixHistoryDatesApi => field ??= new(
        $"{RouteBase}/daily-mix-history-dates",
        HttpMethod.Post,
        new()
        {
            EncryptionHandler = WeapiHandler.Current
        },
        $"{Constants.RequestBase}/api/discovery/recommend/songs/history/recent"
    );

    /// <summary>
    /// Gets dates on which the daily mix history of current user is available.
    /// </summary>
    /// <returns>Available dates of daily mix history.</returns>
    public Task<DailyMixHistoryDatesApiResponse> GetDailyMixHistoryDatesAsync() =>
        DailyMixHistoryDatesApi.RequestAsync();
}