#if DEBUG
import CirrusCore
import SwiftUI

extension UserDetailSnapshot {
    static var previewSample: UserDetailSnapshot {
        let profile = UserProfile.previewSample(
            avatarImageUrl: "https://p1.music.126.net/8ntqHPDwLCVZZcn3PXqREw==/109951168666900730.jpg",
            backgroundImageUrl: "https://p1.music.126.net/8ntqHPDwLCVZZcn3PXqREw==/109951168666900730.jpg"
        )

        return UserDetailSnapshot(
            userId: 1001,
            isPersonalProfile: true,
            isLoading: false,
            profile: profile,
            level: 9,
            registeredDays: 2410,
            isPlaybackRecordPublic: true,
            topChart: UserTopChartReference(
                userId: 1001,
                nickname: "Alex",
                isAccessible: true,
                playedTrackCount: 18432
            ),
            musicPreferencePlaylists: [
                PlaylistReference(
                    playlistId: 1,
                    title: "Alex's Liked Music",
                    coverImageUrl: "https://p1.music.126.net/8ntqHPDwLCVZZcn3PXqREw==/109951168666900730.jpg",
                    trackCount: 612,
                    plays: 4820,
                    subscriberCount: 3,
                    creatorId: 1001,
                    creatorNickname: "Alex",
                    isPrivate: false,
                    isSubscribed: false,
                    type: .likelist,
                    updatedTimestamp: 0
                ),
                PlaylistReference(
                    playlistId: 2,
                    title: "2025 Annual Playlist",
                    coverImageUrl: nil,
                    trackCount: 50,
                    plays: 310,
                    subscriberCount: 1,
                    creatorId: 1001,
                    creatorNickname: "Alex",
                    isPrivate: false,
                    isSubscribed: false,
                    type: .annual,
                    updatedTimestamp: 0
                )
            ],
            contributedPlaylists: [
                PlaylistReference(
                    playlistId: 3,
                    title: "Midnight Coding Session",
                    coverImageUrl: nil,
                    trackCount: 84,
                    plays: 12450,
                    subscriberCount: 42,
                    creatorId: 1001,
                    creatorNickname: "Alex",
                    isPrivate: false,
                    isSubscribed: false,
                    type: .normal,
                    updatedTimestamp: 0
                ),
                PlaylistReference(
                    playlistId: 4,
                    title: "Private Drafts",
                    coverImageUrl: nil,
                    trackCount: 19,
                    plays: 86,
                    subscriberCount: 0,
                    creatorId: 1001,
                    creatorNickname: "Alex",
                    isPrivate: true,
                    isSubscribed: false,
                    type: .normal,
                    updatedTimestamp: 0
                )
            ],
            subscribedPlaylists: [
                PlaylistReference(
                    playlistId: 5,
                    title: "Nordic Post-Rock Essentials",
                    coverImageUrl: nil,
                    trackCount: 128,
                    plays: 2430000,
                    subscriberCount: 18500,
                    creatorId: 2002,
                    creatorNickname: "Curator",
                    isPrivate: false,
                    isSubscribed: true,
                    type: .normal,
                    updatedTimestamp: 0
                )
            ],
            errorMessage: nil
        )
    }
}

#Preview("Personal Profile") {
    let snapshot = UserDetailSnapshot.previewSample

    NavigationStack {
        UserDetailView(previewViewModel: UserDetailViewModel(previewSnapshot: snapshot))
    }
    .environment(AccountStore(user: snapshot.profile, isCoreReady: true))
    .frame(width: 900, height: 700)
}
#endif
