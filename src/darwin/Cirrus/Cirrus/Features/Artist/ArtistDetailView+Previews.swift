#if DEBUG
import CirrusCore
import SwiftUI

extension ArtistDetailSnapshot {
    static var previewSample: ArtistDetailSnapshot {
        let artist = ArtistMetadata(
            artistId: 10,
            name: "Noah Kahan",
            nameTranslation: nil,
            alias: ["Vermont Folk"],
            avatarImageUrl: "https://p1.music.126.net/8ntqHPDwLCVZZcn3PXqREw==/109951168666900730.jpg",
            squaredAvatarImageUrl: "https://p1.music.126.net/8ntqHPDwLCVZZcn3PXqREw==/109951168666900730.jpg",
            briefDescription: "Noah Kahan is an American singer-songwriter from Strafford, Vermont whose folk-infused pop blends introspective storytelling with soaring acoustic arrangements.",
            trackCount: 84,
            albumCount: 16,
            isFollowing: false
        )

        let tracks = [
            TrackItem(
                index: 1,
                trackId: 1,
                title: "Stick Season",
                subtitle: "",
                isExplicit: true,
                artists: [ArtistReference(artistId: 10, name: "Noah Kahan")],
                displayArtist: "Noah Kahan",
                albumId: 200,
                albumTitle: "Stick Season (We'll All Be Here Forever)",
                albumArtworkUrl: "https://p1.music.126.net/8ntqHPDwLCVZZcn3PXqREw==/109951168666900730.jpg",
                durationMilliseconds: 182_000
            ),
            TrackItem(
                index: 2,
                trackId: 2,
                title: "Northern Attitude",
                subtitle: "",
                isExplicit: false,
                artists: [ArtistReference(artistId: 10, name: "Noah Kahan")],
                displayArtist: "Noah Kahan",
                albumId: 200,
                albumTitle: "Stick Season (We'll All Be Here Forever)",
                albumArtworkUrl: "https://p1.music.126.net/8ntqHPDwLCVZZcn3PXqREw==/109951168666900730.jpg",
                durationMilliseconds: 267_000
            )
        ]

        let albums = [
            AlbumReference(
                albumId: 200,
                title: "Stick Season (We'll All Be Here Forever)",
                artworkImageUrl: "https://p1.music.126.net/8ntqHPDwLCVZZcn3PXqREw==/109951168666900730.jpg",
                isExplicit: true,
                publishTimestamp: 1686268800000,
                publishYear: 2023,
                albumType: "Album",
                albumSubtype: nil,
                trackCount: 21,
                artists: [ArtistReference(artistId: 10, name: "Noah Kahan")],
                displayArtist: "Noah Kahan"
            ),
            AlbumReference(
                albumId: 201,
                title: "I Was / I Am",
                artworkImageUrl: nil,
                isExplicit: false,
                publishTimestamp: 1631836800000,
                publishYear: 2021,
                albumType: "Album",
                albumSubtype: nil,
                trackCount: 10,
                artists: [ArtistReference(artistId: 10, name: "Noah Kahan")],
                displayArtist: "Noah Kahan"
            )
        ]

        return ArtistDetailSnapshot(
            artistId: 10,
            isLoading: false,
            isLoadingAlbums: false,
            isFollowable: true,
            isFollowing: false,
            artist: artist,
            topTracks: tracks,
            fullLengthAlbums: albums,
            singleAlbums: [],
            liveAlbums: [],
            similarArtists: [
                ArtistReference(artistId: 11, name: "Bon Iver"),
                ArtistReference(artistId: 12, name: "Hozier")
            ],
            errorMessage: nil
        )
    }
}

#Preview("Artist Detail") {
    NavigationStack {
        ArtistDetailView(previewViewModel: ArtistDetailViewModel(previewSnapshot: .previewSample))
    }
    .environment(AccountStore.preview(signedIn: true))
    .environment(PlaybackStore.preview(isPlaying: true))
    .frame(width: 960, height: 700)
}
#endif
