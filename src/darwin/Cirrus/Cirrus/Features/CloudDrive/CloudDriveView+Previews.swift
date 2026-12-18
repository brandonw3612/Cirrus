#if DEBUG
import CirrusCore
import SwiftUI

extension CloudDriveSnapshot {
    static var previewSample: CloudDriveSnapshot {
        let tracks = [
            TrackItem(
                index: 1,
                trackId: 1001,
                title: "Stick Season (Demo)",
                subtitle: "Acoustic Version",
                isExplicit: false,
                artists: [ArtistReference(artistId: 10, name: "Noah Kahan")],
                displayArtist: "Noah Kahan",
                albumId: 200,
                albumTitle: "Stick Season",
                albumArtworkUrl: "https://p1.music.126.net/8ntqHPDwLCVZZcn3PXqREw==/109951168666900730.jpg",
                durationMilliseconds: 182_000
            ),
            TrackItem(
                index: 2,
                trackId: 1002,
                title: "Unreleased Live Recording",
                subtitle: "",
                isExplicit: false,
                artists: [],
                displayArtist: "Bon Iver",
                albumId: nil,
                albumTitle: "Live at Red Rocks",
                albumArtworkUrl: nil,
                durationMilliseconds: 267_000
            ),
            TrackItem(
                index: 3,
                trackId: 1003,
                title: "Holocene (FLAC)",
                subtitle: "",
                isExplicit: false,
                artists: [ArtistReference(artistId: 11, name: "Bon Iver")],
                displayArtist: "Bon Iver",
                albumId: 201,
                albumTitle: "Bon Iver, Bon Iver",
                albumArtworkUrl: nil,
                durationMilliseconds: 336_000
            )
        ]

        return CloudDriveSnapshot(
            isSignedIn: true,
            isLoading: false,
            isLoadingTracks: false,
            tracks: tracks,
            totalTrackCount: 3,
            hasLoadedTracks: true,
            totalDurationMilliseconds: 785_000,
            totalFileSizeBytes: 148_900_000,
            errorMessage: nil
        )
    }
}

#Preview("Cloud Drive") {
    NavigationStack {
        CloudDriveView(previewViewModel: CloudDriveViewModel(previewSnapshot: .previewSample))
    }
    .environment(AccountStore.preview(signedIn: true))
    .environment(PlaybackStore.preview(isPlaying: true))
    .frame(width: 960, height: 680)
}

#Preview("Cloud Drive - Empty") {
    let snapshot = CloudDriveSnapshot(
        isSignedIn: true,
        isLoading: false,
        isLoadingTracks: false,
        tracks: [],
        totalTrackCount: 0,
        hasLoadedTracks: true,
        totalDurationMilliseconds: 0,
        totalFileSizeBytes: 0,
        errorMessage: nil
    )

    NavigationStack {
        CloudDriveView(previewViewModel: CloudDriveViewModel(previewSnapshot: snapshot))
    }
    .environment(AccountStore.preview(signedIn: true))
    .environment(PlaybackStore.preview())
    .frame(width: 960, height: 680)
}

#Preview("Cloud Drive - Signed Out") {
    let snapshot = CloudDriveSnapshot(
        isSignedIn: false,
        isLoading: false,
        isLoadingTracks: false,
        tracks: [],
        totalTrackCount: 0,
        hasLoadedTracks: false,
        totalDurationMilliseconds: 0,
        totalFileSizeBytes: 0,
        errorMessage: nil
    )

    NavigationStack {
        CloudDriveView(previewViewModel: CloudDriveViewModel(previewSnapshot: snapshot))
    }
    .environment(AccountStore.preview(signedIn: false))
    .environment(PlaybackStore.preview())
    .frame(width: 960, height: 680)
}
#endif
