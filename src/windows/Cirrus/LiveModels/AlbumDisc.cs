using System.Collections.ObjectModel;
using Cirrus.Constants;

namespace Cirrus.LiveModels;

[Obsolete("Used only by the legacy album page; session-backed pages group TrackItem rows by AlbumDiscGroup.", DiagnosticId = LegacyApi.DiagnosticId)]
public sealed partial class AlbumDisc(IEnumerable<IndexedOnlineAlbumTrack> tracks)
    : ObservableCollection<IndexedOnlineAlbumTrack>(tracks)
{
    public required string DiscTitle { get; init; }
}