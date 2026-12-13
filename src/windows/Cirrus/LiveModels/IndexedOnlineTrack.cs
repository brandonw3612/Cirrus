using Cirrus.Models.Business.Track;
using Cirrus.Constants;

namespace Cirrus.LiveModels;

[Obsolete("Session-backed pages list TrackItem instead.", DiagnosticId = LegacyApi.DiagnosticId)]
public record IndexedOnlineTrack
{
    public required OnlineTrack Track { get; init; }
    public string Index { get; init; } = string.Empty;
    public double Percentage { get; init; } = 0d;
    public string Plays { get; init; } = string.Empty;
}

[Obsolete("Used only by the legacy album page.", DiagnosticId = LegacyApi.DiagnosticId)]
public record IndexedOnlineAlbumTrack : IndexedOnlineTrack
{
    public required bool AreArtistsShown { get; init; }
}