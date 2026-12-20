#if DEBUG
import CirrusCore
import SwiftUI

extension PlaylistDetailSnapshot {
    static var previewSample: PlaylistDetailSnapshot {
        let metadata = PlaylistMetadata(
            playlistId: 100,
            title: "Midnight Coding Session",
            coverImageUrl: "https://p1.music.126.net/8ntqHPDwLCVZZcn3PXqREw==/109951168666900730.jpg",
            backgroundCoverImageUrl: nil,
            description: "Ambient folk, cinematic post-rock, and warm acoustic tracks curated for deep focus late at night.",
            creatorId: 1001,
            creatorNickname: "Alex",
            creatorAvatarUrl: nil,
            trackCount: 3,
            plays: 12840,
            subscriberCount: 42,
            isPrivate: false,
            isSubscribed: false,
            type: .normal,
            createdTimestamp: 1700000000000,
            updatedTimestamp: 1760000000000,
            updateFrequency: nil,
            tags: ["Indie", "Ambient"]
        )

        let tracks = [
            TrackItem(
                index: 1,
                trackId: 1,
                title: "The View Between Villages",
                subtitle: "Extended Version",
                isExplicit: true,
                artists: [ArtistReference(artistId: 10, name: "Noah Kahan")],
                displayArtist: "Noah Kahan",
                albumId: 200,
                albumTitle: "Stick Season (We'll All Be Here Forever)",
                albumArtworkUrl: "https://p1.music.126.net/8ntqHPDwLCVZZcn3PXqREw==/109951168666900730.jpg",
                durationMilliseconds: 215_000
            ),
            TrackItem(
                index: 2,
                trackId: 2,
                title: "Holocene",
                subtitle: "",
                isExplicit: false,
                artists: [ArtistReference(artistId: 11, name: "Bon Iver")],
                displayArtist: "Bon Iver",
                albumId: 201,
                albumTitle: "Bon Iver, Bon Iver",
                albumArtworkUrl: nil,
                durationMilliseconds: 336_000
            ),
            TrackItem(
                index: 3,
                trackId: 3,
                title: "Re: Stacks",
                subtitle: "",
                isExplicit: false,
                artists: [ArtistReference(artistId: 11, name: "Bon Iver")],
                displayArtist: "Bon Iver",
                albumId: 202,
                albumTitle: "For Emma, Forever Ago",
                albumArtworkUrl: nil,
                durationMilliseconds: 401_000
            )
        ]

        return PlaylistDetailSnapshot(
            playlistId: 100,
            isLoading: false,
            isLoadingTracks: false,
            isPersonalLikelist: false,
            isIntelligentListSupported: false,
            isSubscribable: true,
            isSubscribed: false,
            canRemoveTracks: false,
            playlist: metadata,
            tracks: tracks,
            totalDurationMilliseconds: 952_000,
            featuredArtists: [
                ArtistReference(artistId: 10, name: "Noah Kahan"),
                ArtistReference(artistId: 11, name: "Bon Iver")
            ],
            errorMessage: nil
        )
    }
}

#Preview("Playlist Detail") {
    NavigationStack {
        PlaylistDetailView(previewViewModel: PlaylistDetailViewModel(previewSnapshot: .previewSample))
    }
    .environment(AccountStore.preview(signedIn: true))
    .environment(PlaybackStore.preview(isPlaying: true))
    .frame(width: 960, height: 700)
}
#endif
