#if DEBUG
import CirrusCore
import SwiftUI

extension BrowseSnapshot {
    static var previewSample: BrowseSnapshot {
        BrowseSnapshot(
            isLoading: false,
            banners: [
                BrowseBanner(imageUrl: "", typeTitle: "New Release", targetId: 200, targetKind: .album, targetUrl: nil, isExclusive: true),
                BrowseBanner(imageUrl: "", typeTitle: "Featured", targetId: 300, targetKind: .playlist, targetUrl: nil, isExclusive: false)
            ],
            featuredPlaylists: [
                PlaylistReference(playlistId: 1, title: "Late Night Acoustic", coverImageUrl: nil, description: nil, trackCount: 45, plays: 1_240_000, subscriberCount: 5000, creatorId: 1, creatorNickname: "Cirrus", isPrivate: false, isSubscribed: false, type: .normal, updatedTimestamp: 0),
                PlaylistReference(playlistId: 2, title: "Indie Focus", coverImageUrl: nil, description: nil, trackCount: 32, plays: 890_000, subscriberCount: 3100, creatorId: 1, creatorNickname: "Cirrus", isPrivate: false, isSubscribed: false, type: .normal, updatedTimestamp: 0)
            ],
            newTracks: [
                TrackItem(index: 1, trackId: 1, title: "Stick Season", subtitle: "", isExplicit: true, artists: [ArtistReference(artistId: 10, name: "Noah Kahan")], displayArtist: "Noah Kahan", albumId: 200, albumTitle: "Stick Season", albumArtworkUrl: nil, durationMilliseconds: 182_000),
                TrackItem(index: 2, trackId: 2, title: "Holocene", subtitle: "", isExplicit: false, artists: [ArtistReference(artistId: 11, name: "Bon Iver")], displayArtist: "Bon Iver", albumId: 201, albumTitle: "Bon Iver", albumArtworkUrl: nil, durationMilliseconds: 336_000)
            ],
            newAlbums: [
                AlbumReference(albumId: 200, title: "Stick Season", artworkImageUrl: nil, isExplicit: true, publishTimestamp: 0, publishYear: 2023, albumType: "Album", albumSubtype: nil, trackCount: 14, artists: [ArtistReference(artistId: 10, name: "Noah Kahan")], displayArtist: "Noah Kahan")
            ],
            charts: [
                ChartReference(playlistId: 19723756, title: "Soaring Chart", coverImageUrl: nil, updateFrequency: "Updated daily", trackCount: 100, plays: 95_000_000),
                ChartReference(playlistId: 3779629, title: "New Songs Chart", coverImageUrl: nil, updateFrequency: "Updated daily", trackCount: 100, plays: 82_000_000),
                ChartReference(playlistId: 3778678, title: "Hot Songs Chart", coverImageUrl: nil, updateFrequency: "Updated weekly", trackCount: 200, plays: 120_000_000)
            ],
            topArtists: [
                ArtistReference(artistId: 10, name: "Noah Kahan"),
                ArtistReference(artistId: 11, name: "Bon Iver"),
                ArtistReference(artistId: 12, name: "Hozier")
            ],
            errorMessage: nil
        )
    }
}

#Preview("Browse") {
    NavigationStack {
        BrowseView(previewViewModel: BrowseViewModel(previewSnapshot: .previewSample))
    }
    .environment(AccountStore.preview(signedIn: true))
    .environment(PlaybackStore.preview())
    .frame(width: 980, height: 740)
}
#endif
