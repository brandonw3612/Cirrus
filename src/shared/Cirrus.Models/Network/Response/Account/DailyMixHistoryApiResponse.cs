using System.Text.Json.Serialization;
using Cirrus.Models.Network.Track;

namespace Cirrus.Models.Network.Response.Account;

/// <summary>
/// Response for API account/daily-mix-history.
/// </summary>
public class DailyMixHistoryApiResponse : MusicApiResponse, IJsonOnDeserialized
{
    /// <summary>
    /// Tracks in the current user's daily mix playlist on the requested date.
    /// </summary>
    [JsonIgnore] public List<TrackDetail> Tracks { get; private set; } = new();

    [JsonInclude] [JsonPropertyName("data")] internal DailyMixHistoryTracksData? TracksData { get; init; }

    void IJsonOnDeserialized.OnDeserialized()
    {
        if (TracksData is null) return;
        Tracks = TracksData.Tracks;
    }

    public class DailyMixHistoryTracksData
    {
        [JsonPropertyName("songs")] public List<TrackDetail> Tracks { get; init; } = new();
    }
}