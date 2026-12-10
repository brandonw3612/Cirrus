using System.Diagnostics;
using Cirrus.Models.Abstract;

namespace Cirrus.Models.Business.Artist;

/// <summary>
/// Brief information of an artist, used in the context of a track or album.
/// </summary>
[DebuggerDisplay("Name: {Name}, ID: {ArtistId}")]
public class ArtistBrief : IArtist
{
    /// <summary>
    /// ID of the artist, defined by NetEase.
    /// </summary>
    public required ulong ArtistId { get; init; }
    
    /// <summary>
    /// Name of the artist.
    /// </summary>
    public required string Name { get; init; } = "Unknown Artist";
    
    /// <summary>
    /// Translations for the name of the artist.
    /// </summary>
    public required string[] NameTranslations { get; init; } = [];
    
    /// <summary>
    /// Name alias of the artist.
    /// </summary>
    public required string[] Alias { get; init; } = [];
}