#if DEBUG
import CirrusCore
import SwiftUI

extension SearchResultSnapshot {
    static func previewSample(keyword: String = "Noah Kahan") -> SearchResultSnapshot {
        let artists = [
            ArtistReference(artistId: 10, name: "Noah Kahan"),
            ArtistReference(artistId: 11, name: "Bon Iver")
        ]
        let albums = [
            AlbumReference(
                albumId: 200,
                title: "Stick Season",
                artworkImageUrl: "https://p1.music.126.net/8ntqHPDwLCVZZcn3PXqREw==/109951168666900730.jpg",
                isExplicit: true,
                publishTimestamp: 1686268800000,
                publishYear: 2023,
                albumType: "Album",
                albumSubtype: nil,
                trackCount: 14,
                artists: [ArtistReference(artistId: 10, name: "Noah Kahan")],
                displayArtist: "Noah Kahan"
            )
        ]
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
                albumTitle: "Stick Season",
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
                albumTitle: "Stick Season",
                albumArtworkUrl: nil,
                durationMilliseconds: 267_000
            )
        ]
        let playlists = [
            PlaylistReference(
                playlistId: 100,
                title: "Indie Folk Essentials",
                coverImageUrl: nil,
                description: nil,
                trackCount: 40,
                plays: 420_000,
                subscriberCount: 1200,
                creatorId: 1001,
                creatorNickname: "Alex",
                isPrivate: false,
                isSubscribed: false,
                type: .normal,
                updatedTimestamp: 0
            )
        ]
        let users = [
            UserReference(userId: 1001, nickname: "Alex", avatarImageUrl: nil, bio: "Indie folk & acoustic listener"),
            UserReference(userId: 1002, nickname: "Sam", avatarImageUrl: nil, bio: "Curating late-night playlists")
        ]

        return SearchResultSnapshot(
            keyword: keyword,
            isLoading: false,
            isLoadingTopResults: false,
            isLoadingArtists: false,
            isLoadingAlbums: false,
            isLoadingTracks: false,
            isLoadingPlaylists: false,
            isLoadingUsers: false,
            topSectionOrder: [.artists, .tracks, .albums, .similarQueries],
            topArtists: artists,
            topAlbums: albums,
            topTracks: tracks,
            topPlaylists: playlists,
            topUsers: users,
            similarQueries: ["Stick Season", "Northern Attitude", "Folk Pop"],
            artists: artists,
            totalArtistCount: Int32(artists.count),
            hasMoreArtists: false,
            albums: albums,
            totalAlbumCount: Int32(albums.count),
            hasMoreAlbums: false,
            tracks: tracks,
            totalTrackCount: Int32(tracks.count),
            hasMoreTracks: false,
            playlists: playlists,
            totalPlaylistCount: Int32(playlists.count),
            hasMorePlaylists: false,
            users: users,
            totalUserCount: Int32(users.count),
            hasMoreUsers: false,
            errorMessage: nil
        )
    }
}

#Preview("Search Results - Top Results") {
    NavigationStack {
        SearchResultView(previewViewModel: SearchResultViewModel(previewSnapshot: .previewSample()))
    }
    .environment(AccountStore.preview(signedIn: true))
    .environment(PlaybackStore.preview())
    .frame(width: 960, height: 700)
}
#endif
