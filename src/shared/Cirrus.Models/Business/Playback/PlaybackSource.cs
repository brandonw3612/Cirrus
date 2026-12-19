namespace Cirrus.Models.Business.Playback;

/// <summary>
/// Immutable descriptor of the collection or page that originated a playback queue.
/// </summary>
/// <param name="Kind">Type of playback origin.</param>
/// <param name="Title">
/// Dynamic display title associated with the source (playlist title, album title, artist name,
/// search keyword, or user nickname), or <see langword="null"/> for fixed-page sources.
/// </param>
/// <param name="TargetId">
/// Optional entity ID used to navigate back to the source (playlist ID, album ID, artist ID, or user ID).
/// </param>
/// <param name="ArtworkUrl">
/// Optional cover or avatar image URL for sources that have artwork (playlist, album, artist, heartbeat mode).
/// </param>
public sealed record PlaybackSource(
    PlaybackSourceKind Kind,
    string? Title = null,
    ulong? TargetId = null,
    string? ArtworkUrl = null
)
{
    private static string? NormalizeText(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static PlaybackSource ForPlaylist(ulong playlistId, string? title, string? artworkUrl = null) =>
        new(PlaybackSourceKind.Playlist, NormalizeText(title), playlistId > 0 ? playlistId : null, NormalizeText(artworkUrl));

    public static PlaybackSource ForIntelligentStation(ulong playlistId, string? title, string? artworkUrl = null) =>
        new(PlaybackSourceKind.IntelligentStation, NormalizeText(title), playlistId > 0 ? playlistId : null, NormalizeText(artworkUrl));

    public static PlaybackSource ForAlbum(ulong albumId, string? title, string? artworkUrl = null) =>
        new(PlaybackSourceKind.Album, NormalizeText(title), albumId > 0 ? albumId : null, NormalizeText(artworkUrl));

    public static PlaybackSource ForArtistTopTracks(ulong artistId, string? name, string? artworkUrl = null) =>
        new(PlaybackSourceKind.ArtistTopTracks, NormalizeText(name), artistId > 0 ? artistId : null, NormalizeText(artworkUrl));

    public static PlaybackSource ForSearchResult(string? keyword) =>
        new(PlaybackSourceKind.SearchResult, NormalizeText(keyword));

    public static PlaybackSource ForDailyMix() =>
        new(PlaybackSourceKind.DailyMix);

    public static PlaybackSource ForBrowseNewTracks() =>
        new(PlaybackSourceKind.BrowseNewTracks);

    public static PlaybackSource ForBrowseBanner() =>
        new(PlaybackSourceKind.BrowseBanner);

    public static PlaybackSource ForCloudDrive() =>
        new(PlaybackSourceKind.CloudDrive);

    public static PlaybackSource ForUserTopChart(ulong userId, string? nickname) =>
        new(PlaybackSourceKind.UserTopChart, NormalizeText(nickname), userId > 0 ? userId : null);

    public static PlaybackSource ForPersonalStation() =>
        new(PlaybackSourceKind.PersonalStation);
}
