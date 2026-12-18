#if DEBUG
import CirrusCore
import SwiftUI

extension LibraryPageSnapshot {
    static var previewSample: LibraryPageSnapshot {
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
                title: "For Emma, Forever Ago",
                artworkImageUrl: nil,
                isExplicit: false,
                publishTimestamp: 0,
                publishYear: 0,
                albumType: nil,
                albumSubtype: nil,
                trackCount: 9,
                artists: [
                    ArtistReference(artistId: 11, name: "Bon Iver"),
                    ArtistReference(artistId: 12, name: "Hozier")
                ],
                displayArtist: "Bon Iver & Hozier"
            )
        ]

        return LibraryPageSnapshot(
            isSignedIn: true,
            isLoading: false,
            isLoadingAlbums: false,
            isLoadingArtists: false,
            albums: albums,
            totalAlbumCount: 42,
            hasLoadedAlbums: true,
            artists: [
                ArtistReference(artistId: 10, name: "Noah Kahan"),
                ArtistReference(artistId: 11, name: "Bon Iver"),
                ArtistReference(artistId: 12, name: "Hozier"),
                ArtistReference(artistId: 13, name: "Phoebe Bridgers")
            ],
            totalArtistCount: 18,
            hasMoreArtists: true,
            errorMessage: nil
        )
    }
}

#Preview("Library - Albums") {
    NavigationStack {
        LibraryView(previewViewModel: LibraryViewModel(previewSnapshot: .previewSample, selectedCategory: .albums))
    }
    .environment(AccountStore.preview(signedIn: true))
    .frame(width: 960, height: 680)
}

#Preview("Library - Artists") {
    NavigationStack {
        LibraryView(previewViewModel: LibraryViewModel(previewSnapshot: .previewSample, selectedCategory: .artists))
    }
    .environment(AccountStore.preview(signedIn: true))
    .frame(width: 960, height: 680)
}

#Preview("Library - Signed Out") {
    let snapshot = LibraryPageSnapshot(
        isSignedIn: false,
        isLoading: false,
        isLoadingAlbums: false,
        isLoadingArtists: false,
        albums: [],
        totalAlbumCount: 0,
        hasLoadedAlbums: false,
        artists: [],
        totalArtistCount: 0,
        hasMoreArtists: false,
        errorMessage: nil
    )

    NavigationStack {
        LibraryView(previewViewModel: LibraryViewModel(previewSnapshot: snapshot))
    }
    .environment(AccountStore.preview(signedIn: false))
    .frame(width: 960, height: 680)
}
#endif
