using System.Text.Json.Serialization;
using Cirrus.Models.Business.Artist;

namespace Cirrus.Models.Network.Artist;

/// <summary>
/// Artist brief information as the property of a track.
/// </summary>
public class TrackArtist
{
    /// <summary>
    /// ID of the artist, defined by NetEase.
    /// </summary>
    [JsonPropertyName("id")] public ulong ArtistId { get; init; }
    
    /// <summary>
    /// Name of the artist.
    /// </summary>
    [JsonPropertyName("name")] public string? Name { get; init; }
    
    /// <summary>
    /// Translations for the name of the artist.
    /// </summary>
    [JsonPropertyName("tns")] public List<string>? NameTranslations { get; init; }
    
    /// <summary>
    /// Name alias of the artist.
    /// </summary>
    [JsonPropertyName("alias")] public List<string>? Alias { get; init; }
    
    public ArtistBrief ToBusinessModel() => new()
    {
        ArtistId = ArtistId,
        Name = Name ?? "Unknown Artist",
        NameTranslations = NameTranslations?.ToArray() ?? [],
        Alias = Alias?.ToArray() ?? []
    };
}