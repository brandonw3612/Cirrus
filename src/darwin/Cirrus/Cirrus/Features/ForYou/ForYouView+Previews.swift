#if DEBUG
import CirrusCore
import SwiftUI

extension ForYouSnapshot {
    static var previewSample: ForYouSnapshot {
        let noahKahan = ArtistReference(artistId: 10, name: "Noah Kahan")
        let phoebeBridgers = ArtistReference(artistId: 13, name: "Phoebe Bridgers")
        let passenger = ArtistReference(artistId: 14, name: "Passenger")
        return ForYouSnapshot(
            isLoading: false,
            isSignedIn: true,
            dailyMixTracks: [
                TrackItem(index: 1, trackId: 1, title: "Stick Season", subtitle: "", isExplicit: true, artists: [noahKahan], displayArtist: "Noah Kahan", albumId: 200, albumTitle: "Stick Season", albumArtworkUrl: nil, durationMilliseconds: 182_000),
                TrackItem(index: 2, trackId: 2, title: "Holocene", subtitle: "", isExplicit: false, artists: [ArtistReference(artistId: 11, name: "Bon Iver")], displayArtist: "Bon Iver", albumId: 201, albumTitle: "Bon Iver", albumArtworkUrl: nil, durationMilliseconds: 336_000),
                TrackItem(index: 3, trackId: 3, title: "Motion Sickness", subtitle: "", isExplicit: false, artists: [phoebeBridgers], displayArtist: "Phoebe Bridgers", albumId: 202, albumTitle: "Stranger in the Alps", albumArtworkUrl: nil, durationMilliseconds: 229_000),
                TrackItem(index: 4, trackId: 4, title: "Let Her Go", subtitle: "", isExplicit: false, artists: [passenger], displayArtist: "Passenger", albumId: 203, albumTitle: "All the Little Lights", albumArtworkUrl: nil, durationMilliseconds: 253_000),
                TrackItem(index: 5, trackId: 5, title: "Cherry Wine", subtitle: "", isExplicit: false, artists: [ArtistReference(artistId: 12, name: "Hozier")], displayArtist: "Hozier", albumId: 204, albumTitle: "Hozier", albumArtworkUrl: nil, durationMilliseconds: 240_000)
            ],
            dailyPlaylists: [
                RecommendedPlaylistItem(
                    playlist: PlaylistReference(playlistId: 1, title: "Late Night Acoustic", coverImageUrl: nil, description: nil, trackCount: 45, plays: 1_240_000, subscriberCount: 0, creatorId: 0, creatorNickname: nil, isPrivate: false, isSubscribed: false, type: .normal, updatedTimestamp: 0),
                    recommendReason: "Because you like Holocene"
                ),
                RecommendedPlaylistItem(
                    playlist: PlaylistReference(playlistId: 2, title: "Indie Focus", coverImageUrl: nil, description: nil, trackCount: 32, plays: 890_000, subscriberCount: 0, creatorId: 0, creatorNickname: nil, isPrivate: false, isSubscribed: false, type: .normal, updatedTimestamp: 0),
                    recommendReason: nil
                )
            ],
            newReleases: [
                NewReleaseItem(
                    album: AlbumReference(albumId: 300, title: "Willow", artworkImageUrl: nil, isExplicit: false, publishTimestamp: 0, publishYear: 2026, albumType: nil, albumSubtype: nil, trackCount: 1, artists: [passenger], displayArtist: "Passenger"),
                    isSingle: true
                ),
                NewReleaseItem(
                    album: AlbumReference(albumId: 301, title: "lost demos", artworkImageUrl: nil, isExplicit: false, publishTimestamp: 0, publishYear: 2026, albumType: nil, albumSubtype: nil, trackCount: 47, artists: [phoebeBridgers], displayArtist: "Phoebe Bridgers"),
                    isSingle: false
                ),
                NewReleaseItem(
                    album: AlbumReference(albumId: 302, title: "Live From The Great Divide", artworkImageUrl: nil, isExplicit: false, publishTimestamp: 0, publishYear: 2026, albumType: nil, albumSubtype: nil, trackCount: 16, artists: [noahKahan], displayArtist: "Noah Kahan"),
                    isSingle: false
                )
            ],
            errorMessage: nil
        )
    }
}

#Preview("For You") {
    NavigationStack {
        ForYouView(previewViewModel: ForYouViewModel(previewSnapshot: .previewSample))
    }
    .environment(AccountStore.preview(signedIn: true))
    .environment(PlaybackStore.preview())
    .frame(width: 980, height: 740)
}
#endif
