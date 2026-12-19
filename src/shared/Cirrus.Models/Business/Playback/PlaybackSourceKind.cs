namespace Cirrus.Models.Business.Playback;

/// <summary>
/// Kind of surface or collection that originated a playback queue.
/// </summary>
public enum PlaybackSourceKind
{
    Unknown = 0,
    Playlist = 1,
    IntelligentStation = 2,
    Album = 3,
    ArtistTopTracks = 4,
    SearchResult = 5,
    DailyMix = 6,
    BrowseNewTracks = 7,
    BrowseBanner = 8,
    CloudDrive = 9,
    UserTopChart = 10,
    PersonalStation = 11
}
