using System.Text.Json.Serialization;

namespace Cirrus.Models.Network.Response.Account;

/// <summary>
/// Response for API account/daily-mix-history-dates.
/// </summary>
public class DailyMixHistoryDatesApiResponse : MusicApiResponse, IJsonOnDeserialized
{
    /// <summary>
    /// Dates on which the daily mix history is available, formatted as "yyyy-MM-dd".
    /// </summary>
    [JsonIgnore] public List<string> Dates { get; private set; } = new();

    [JsonInclude] [JsonPropertyName("data")] internal DailyMixHistoryDatesData? DatesData { get; init; }

    void IJsonOnDeserialized.OnDeserialized()
    {
        if (DatesData is null) return;
        Dates = DatesData.Dates;
    }

    public class DailyMixHistoryDatesData
    {
        [JsonPropertyName("dates")] public List<string> Dates { get; init; } = new();
    }
}