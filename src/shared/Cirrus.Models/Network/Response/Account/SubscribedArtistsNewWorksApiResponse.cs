using System.Text.Json.Serialization;
using Cirrus.Models.Network.Artist;

namespace Cirrus.Models.Network.Response.Account;

/// <summary>
/// Response for API account/subscribed-artists-new-works.
/// </summary>
public class SubscribedArtistsNewWorksApiResponse : MusicApiResponse, IJsonOnDeserialized
{
    /// <summary>
    /// New works from the artists current user subscribes to, latest first.
    /// </summary>
    [JsonIgnore] public List<ArtistNewWork> Works { get; private set; } = new();

    /// <summary>
    /// Count of new tracks from the subscribed artists.
    /// </summary>
    [JsonIgnore] public int NewTrackCount { get; private set; }

    /// <summary>
    /// Whether there are more works after the page.
    /// </summary>
    [JsonIgnore] public bool HasMore { get; private set; }

    [JsonInclude] [JsonPropertyName("data")] internal NewWorksData? WorksData { get; init; }

    void IJsonOnDeserialized.OnDeserialized()
    {
        if (WorksData is null) return;
        Works = WorksData.Works;
        NewTrackCount = WorksData.NewTrackCount;
        HasMore = WorksData.HasMore;
    }

    public class NewWorksData
    {
        [JsonPropertyName("newWorks")] public List<ArtistNewWork> Works { get; init; } = new();

        [JsonPropertyName("newSongCount")] public int NewTrackCount { get; init; }

        [JsonPropertyName("hasMore")] public bool HasMore { get; init; }
    }
}