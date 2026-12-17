#if DEBUG
import CirrusCore
import SwiftUI

extension AlbumDetailSnapshot {
    static var previewSample: AlbumDetailSnapshot {
        let metadata = AlbumMetadata(
            albumId: 200,
            title: "Stick Season (We'll All Be Here Forever)",
            artworkImageUrl: "https://p1.music.126.net/8ntqHPDwLCVZZcn3PXqREw==/109951168666900730.jpg",
            description: "The expanded edition of Noah Kahan's acclaimed third studio album, recorded in Vermont with lush acoustic instrumentation and heartfelt lyricism.",
            company: "Mercury Records / Republic Records",
            albumType: "Album",
            albumSubtype: nil,
            isExplicit: true,
            trackCount: 4,
            publishTimestamp: 1686268800000,
            publishYear: 2023,
            artists: [ArtistReference(artistId: 10, name: "Noah Kahan")],
            displayArtist: "Noah Kahan"
        )

        let disc1 = AlbumDiscGroup(
            discTitle: "1",
            tracks: [
                TrackItem(
                    index: 1,
                    trackId: 1,
                    title: "Northern Attitude",
                    subtitle: "",
                    isExplicit: true,
                    artists: [ArtistReference(artistId: 10, name: "Noah Kahan")],
                    displayArtist: "Noah Kahan",
                    albumTitle: "Stick Season (We'll All Be Here Forever)",
                    durationMilliseconds: 267_000
                ),
                TrackItem(
                    index: 2,
                    trackId: 2,
                    title: "Dial Drunk",
                    subtitle: "with Post Malone",
                    isExplicit: true,
                    artists: [
                        ArtistReference(artistId: 10, name: "Noah Kahan"),
                        ArtistReference(artistId: 12, name: "Post Malone")
                    ],
                    displayArtist: "Noah Kahan & Post Malone",
                    albumTitle: "Stick Season (We'll All Be Here Forever)",
                    durationMilliseconds: 213_000
                )
            ]
        )

        let disc2 = AlbumDiscGroup(
            discTitle: "2",
            tracks: [
                TrackItem(
                    index: 1,
                    trackId: 3,
                    title: "Your Needs, My Needs",
                    subtitle: "",
                    isExplicit: false,
                    artists: [ArtistReference(artistId: 10, name: "Noah Kahan")],
                    displayArtist: "Noah Kahan",
                    albumTitle: "Stick Season (We'll All Be Here Forever)",
                    durationMilliseconds: 207_000
                ),
                TrackItem(
                    index: 2,
                    trackId: 4,
                    title: "The View Between Villages",
                    subtitle: "Extended",
                    isExplicit: true,
                    artists: [ArtistReference(artistId: 10, name: "Noah Kahan")],
                    displayArtist: "Noah Kahan",
                    albumTitle: "Stick Season (We'll All Be Here Forever)",
                    durationMilliseconds: 292_000
                )
            ]
        )

        return AlbumDetailSnapshot(
            albumId: 200,
            isLoading: false,
            isLoadingTracks: false,
            isSubscribable: true,
            isSubscribed: false,
            isMultiDisc: true,
            album: metadata,
            discs: [disc1, disc2],
            totalDurationMilliseconds: 979_000,
            featuredArtists: [
                ArtistReference(artistId: 10, name: "Noah Kahan"),
                ArtistReference(artistId: 12, name: "Post Malone")
            ],
            errorMessage: nil
        )
    }
}

#Preview("Album Detail") {
    NavigationStack {
        AlbumDetailView(previewViewModel: AlbumDetailViewModel(previewSnapshot: .previewSample))
    }
    .environment(AccountStore.preview(signedIn: true))
    .environment(PlaybackStore.preview(isPlaying: true))
    .frame(width: 960, height: 700)
}
#endif
