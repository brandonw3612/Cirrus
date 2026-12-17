import CirrusCore
import Foundation
import SwiftUI

struct UserDetailView: View {
    @Environment(AccountStore.self) private var accountStore

    @State private var viewModel: UserDetailViewModel
    @State private var isHeaderCompact = false
    @State private var isBioSheetPresented = false
    @State private var isBioHovered = false

    var onSelectCreator: ((UInt64) -> Void)? = nil
    var onSelectPlaylist: ((PlaylistReference) -> Void)? = nil
    var onSelectTopChart: ((UserTopChartReference) -> Void)? = nil

    private let gridColumns = [
        GridItem(.adaptive(minimum: 160, maximum: 240), spacing: 16, alignment: .top)
    ]

    init(
        userId: UInt64,
        onSelectCreator: ((UInt64) -> Void)? = nil,
        onSelectPlaylist: ((PlaylistReference) -> Void)? = nil,
        onSelectTopChart: ((UserTopChartReference) -> Void)? = nil
    ) {
        _viewModel = State(initialValue: UserDetailViewModel(userId: userId))
        self.onSelectCreator = onSelectCreator
        self.onSelectPlaylist = onSelectPlaylist
        self.onSelectTopChart = onSelectTopChart
    }

    #if DEBUG
    init(
        previewViewModel: UserDetailViewModel,
        onSelectCreator: ((UInt64) -> Void)? = nil,
        onSelectPlaylist: ((PlaylistReference) -> Void)? = nil,
        onSelectTopChart: ((UserTopChartReference) -> Void)? = nil
    ) {
        _viewModel = State(initialValue: previewViewModel)
        self.onSelectCreator = onSelectCreator
        self.onSelectPlaylist = onSelectPlaylist
        self.onSelectTopChart = onSelectTopChart
    }
    #endif

    var body: some View {
        Group {
            if let profile = viewModel.profile {
                profileScrollView(profile: profile)
            } else if viewModel.snapshot.isLoading {
                loadingStateView
            } else {
                errorStateView
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .navigationTitle(isHeaderCompact ? (viewModel.profile?.nickname ?? "") : "")
        .toolbar {
            if viewModel.snapshot.isLoading && viewModel.profile != nil {
                ToolbarItem(placement: .primaryAction) {
                    ProgressView()
                        .controlSize(.small)
                        .frame(width: 24, height: 24)
                        .help("Refreshing profile…")
                }
                .sharedBackgroundVisibility(.hidden)
            }

            ToolbarItemGroup(placement: .primaryAction) {
                Button {
                    Task {
                        await viewModel.refresh()
                    }
                } label: {
                    Label("Refresh", systemImage: "arrow.clockwise")
                }
                .disabled(viewModel.snapshot.isLoading)
                .help("Refresh")

                if let profile = viewModel.profile {
                    if let shareURL = viewModel.profileShareURL {
                        ShareLink(item: shareURL, subject: Text(profile.nickname)) {
                            Label("Share", systemImage: "square.and.arrow.up")
                        }
                        .help("Share")
                    }

                    NativeMenuButton(entries: { profileMenuEntries(for: profile) }) {
                        Label("Action", systemImage: "ellipsis.circle")
                    }
                    .help("Action")
                }
            }
        }
        .toastOverlay(message: viewModel.toastMessage)
        .sheet(isPresented: $isBioSheetPresented) {
            if let profile = viewModel.profile {
                DescriptionSheet(
                    title: profile.nickname,
                    content: profile.bio.trimmingCharacters(in: .whitespacesAndNewlines)
                )
            }
        }
        .task(id: accountStore.isCoreReady) {
            guard accountStore.isCoreReady,
                  ProcessInfo.processInfo.environment["XCODE_RUNNING_FOR_PREVIEWS"] != "1" else {
                return
            }
            await viewModel.loadIfNeeded()
        }
    }

    // MARK: - Main Scrollable Content

    private func profileScrollView(profile: UserProfile) -> some View {
        ScrollView(.vertical) {
            VStack(alignment: .leading, spacing: 28) {
                heroHeader(profile: profile)

                Divider()
                    .opacity(0.55)

                if viewModel.hasAnyPlaylistContent {
                    VStack(alignment: .leading, spacing: 32) {
                        if viewModel.hasMusicPreferenceSection {
                            musicPreferenceSection
                        }

                        if viewModel.hasContributedSection {
                            playlistSection(
                                title: "Contributed Playlists",
                                playlists: viewModel.snapshot.contributedPlaylists
                            )
                        }

                        if viewModel.hasSubscribedSection {
                            playlistSection(
                                title: "Subscribed Playlists",
                                playlists: viewModel.snapshot.subscribedPlaylists
                            )
                        }
                    }
                } else if viewModel.snapshot.isLoading {
                    HStack(spacing: 10) {
                        ProgressView()
                            .controlSize(.small)
                        Text("Loading playlists…")
                            .font(.subheadline)
                            .foregroundStyle(.secondary)
                    }
                    .frame(maxWidth: .infinity, alignment: .center)
                    .padding(.vertical, 48)
                } else {
                    ContentUnavailableView(
                        "No Playlists",
                        systemImage: "music.note.list",
                        description: Text("This user doesn't have any public playlists yet.")
                    )
                    .padding(.vertical, 36)
                }
            }
            .padding(32)
            .padding(.bottom, 60)
        }
        .background(alignment: .top) {
            ambientHeaderBackdrop(for: profile)
        }
        .onScrollGeometryChange(for: Bool.self) { geometry in
            let offsetY = geometry.contentOffset.y + geometry.contentInsets.top
            return offsetY > 175
        } action: { _, shouldBeCompact in
            if shouldBeCompact != isHeaderCompact {
                withAnimation(.easeInOut(duration: 0.2)) {
                    isHeaderCompact = shouldBeCompact
                }
            }
        }
    }

    // MARK: - Hero Header

    private func heroHeader(profile: UserProfile) -> some View {
        HStack(alignment: .center, spacing: 24) {
            avatarImage(url: NeteaseImageURL.resized(profile.avatarImageUrl, size: 480), size: 152)
                .shadow(color: .black.opacity(0.16), radius: 14, y: 6)

            VStack(alignment: .leading, spacing: 10) {
                HStack(alignment: .center, spacing: 10) {
                    Text(profile.nickname)
                        .font(.system(size: 30, weight: .bold))
                        .foregroundStyle(.primary)
                        .lineLimit(1)

                    if viewModel.snapshot.level > 0 {
                        Text("Lv.\(viewModel.snapshot.level)")
                            .font(.caption.weight(.semibold))
                            .foregroundStyle(.secondary)
                            .padding(.horizontal, 8)
                            .padding(.vertical, 3)
                            .background(.quaternary.opacity(0.65), in: Capsule())
                            .padding(.top, 4)
                    }
                }

                let trimmedBio = profile.bio.trimmingCharacters(in: .whitespacesAndNewlines)
                if !trimmedBio.isEmpty {
                    Button {
                        isBioSheetPresented = true
                    } label: {
                        Text(trimmedBio.collapsingLineBreaks)
                            .font(.system(size: 14))
                            .foregroundStyle(.secondary)
                            .lineLimit(3)
                            .multilineTextAlignment(.leading)
                            .padding(.horizontal, 6)
                            .padding(.vertical, 4)
                            .background(
                                RoundedRectangle(cornerRadius: 6, style: .continuous)
                                    .fill(.primary.opacity(isBioHovered ? 0.06 : 0))
                            )
                    }
                    .buttonStyle(.plain)
                    .padding(.horizontal, -6)
                    .onHover { isBioHovered = $0 }
                }

                socialStatsRow(profile: profile)

                heroActionButtons(profile: profile)
                    .padding(.top, 2)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
        }
    }

    private func socialStatsRow(profile: UserProfile) -> some View {
        HStack(spacing: 16) {
            statBadge(count: Int64(profile.followingCount), label: "Following")

            Circle()
                .fill(.tertiary)
                .frame(width: 3, height: 3)

            statBadge(count: Int64(profile.followerCount), label: "Followers")

            if profile.trackCount > 0 {
                Circle()
                    .fill(.tertiary)
                    .frame(width: 3, height: 3)

                statBadge(count: Int64(profile.trackCount), label: "Tracks Played")
            }
        }
    }

    private func statBadge(count: Int64, label: String) -> some View {
        HStack(alignment: .firstTextBaseline, spacing: 5) {
            Text(count.formatted(.number))
                .font(.system(size: 15, weight: .semibold).monospacedDigit())
                .foregroundStyle(.primary)

            Text(label)
                .font(.system(size: 13))
                .foregroundStyle(.secondary)
        }
    }

    private func heroActionButtons(profile: UserProfile) -> some View {
        HStack(spacing: 8) {
            if !viewModel.snapshot.isPersonalProfile {
                if profile.isFollowing {
                    Button {
                        Task { await viewModel.toggleFollow() }
                    } label: {
                        HStack(spacing: 8) {
                            if viewModel.isUpdatingFollow {
                                ProgressView()
                                    .controlSize(.small)
                            } else {
                                Image(systemName: "checkmark")
                                    .font(.body)
                            }
                            Text("Following")
                                .font(.body)
                        }
                        .padding(4)
                    }
                    .buttonStyle(.glass)
                    .buttonBorderShape(.capsule)
                    .disabled(viewModel.isUpdatingFollow)
                } else {
                    Button {
                        Task { await viewModel.toggleFollow() }
                    } label: {
                        HStack(spacing: 8) {
                            if viewModel.isUpdatingFollow {
                                ProgressView()
                                    .controlSize(.small)
                            } else {
                                Image(systemName: "plus")
                                    .font(.body)
                            }
                            Text("Follow")
                                .font(.body)
                        }
                        .padding(4)
                    }
                    .buttonStyle(.glassProminent)
                    .buttonBorderShape(.capsule)
                    .disabled(viewModel.isUpdatingFollow)
                }
            }
        }
    }

    private func profileMenuEntries(for profile: UserProfile) -> [NativeMenuEntry] {
        [
            .item(title: "Copy Link", systemImage: "link") {
                viewModel.copyProfileLink()
            },
            .item(title: "Open in Browser", systemImage: "safari") {
                viewModel.openProfileInBrowser()
            }
        ]
    }

    @ViewBuilder
    private func ambientHeaderBackdrop(for profile: UserProfile) -> some View {
        if let backdropURL = NeteaseImageURL.resized(profile.backgroundImageUrl ?? profile.avatarImageUrl, size: 80) {
            RemoteImage(url: backdropURL, maxPixelSize: 80) {
                Color.clear
            }
            .frame(maxWidth: .infinity)
            .frame(height: 280)
            .blur(radius: 48)
            .opacity(0.18)
            .mask(
                LinearGradient(
                    colors: [.black, .black.opacity(0.55), .clear],
                    startPoint: .top,
                    endPoint: .bottom
                )
            )
            .drawingGroup()
            .clipped()
            .ignoresSafeArea(edges: .top)
            .allowsHitTesting(false)
        }
    }

    // MARK: - Playlist Sections

    private var musicPreferenceSection: some View {
        VStack(alignment: .leading, spacing: 14) {
            sectionHeader(title: "Music Preference")

            LazyVGrid(columns: gridColumns, spacing: 22) {
                if let topChart = viewModel.snapshot.topChart {
                    topChartCard(topChart)
                }

                ForEach(viewModel.snapshot.musicPreferencePlaylists, id: \.playlistId) { playlist in
                    playlistCard(playlist)
                }
            }
        }
    }

    private func playlistSection(title: String, playlists: [PlaylistReference]) -> some View {
        VStack(alignment: .leading, spacing: 14) {
            sectionHeader(title: title, count: playlists.count)

            LazyVGrid(columns: gridColumns, spacing: 22) {
                ForEach(playlists, id: \.playlistId) { playlist in
                    playlistCard(playlist)
                }
            }
        }
    }

    private func sectionHeader(title: String, count: Int? = nil) -> some View {
        HStack(alignment: .firstTextBaseline, spacing: 8) {
            Text(title)
                .font(.title2.weight(.semibold))
                .foregroundStyle(.primary)

            if let count, count > 0 {
                Text("\(count)")
                    .font(.subheadline.weight(.medium).monospacedDigit())
                    .foregroundStyle(.secondary)
            }
        }
    }

    // MARK: - Cards

    private func topChartCard(_ topChart: UserTopChartReference) -> some View {
        MediaDisplayCard(
            title: "\(topChart.nickname)'s Top Chart",
            subtitle: "\(topChart.playedTrackCount.formatted(.number)) tracks played",
            isPlayable: topChart.isAccessible,
            isPlayLoading: viewModel.isPlayingTopChart,
            onTap: {
                if let onSelectTopChart {
                    onSelectTopChart(topChart)
                } else if topChart.isAccessible {
                    Task { await viewModel.playTopChart() }
                }
            },
            onPlay: {
                Task { await viewModel.playTopChart() }
            }
        ) {
            TopChartArtworkView(isAccessible: topChart.isAccessible)
        } badgeOverlay: {
            if !topChart.isAccessible {
                Image(systemName: "lock.fill")
                    .font(.system(size: 11, weight: .semibold))
                    .foregroundStyle(.secondary)
                    .padding(.horizontal, 7)
                    .padding(.vertical, 5)
                    .background(.ultraThinMaterial, in: Capsule())
                    .padding(8)
                    .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topTrailing)
            }
        } menuEntries: {
            if topChart.isAccessible {
                [
                    .item(title: "Play Top Chart", systemImage: "play") {
                        Task { await viewModel.playTopChart() }
                    }
                ]
            } else {
                [.info("Playback record is private")]
            }
        }
    }

    private func playlistCard(_ playlist: PlaylistReference) -> some View {
        let isPlayingThis = viewModel.playingPlaylistId == playlist.playlistId
        let shareURL = viewModel.playlistShareURL(for: playlist.playlistId)

        return MediaDisplayCard(
            title: playlist.title,
            subtitle: "\(playlist.trackCount) \(playlist.trackCount == 1 ? "track" : "tracks")",
            isPlayable: playlist.trackCount > 0,
            isPlayLoading: isPlayingThis,
            onTap: {
                if let onSelectPlaylist {
                    onSelectPlaylist(playlist)
                } else {
                    Task { await viewModel.playPlaylist(playlist) }
                }
            },
            onPlay: {
                Task { await viewModel.playPlaylist(playlist) }
            }
        ) {
            playlistArtwork(url: NeteaseImageURL.resized(playlist.coverImageUrl, size: 400))
        } badgeOverlay: {
            HStack(spacing: 4) {
                if playlist.isPrivate {
                    Image(systemName: "lock.fill")
                        .font(.system(size: 10, weight: .semibold))
                        .foregroundStyle(.white)
                        .padding(.horizontal, 6)
                        .padding(.vertical, 4)
                        .background(.black.opacity(0.45), in: Capsule())
                }

                Spacer()

                HStack(spacing: 3) {
                    Image(systemName: "play.fill")
                        .font(.system(size: 9, weight: .bold))
                    Text(CompactNumberFormatter.format(playlist.plays))
                        .font(.system(size: 11, weight: .medium).monospacedDigit())
                }
                .foregroundStyle(.white)
                .padding(.horizontal, 7)
                .padding(.vertical, 3.5)
                .background(.black.opacity(0.45), in: Capsule())
            }
            .padding(8)
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
        } menuEntries: {
            var entries: [NativeMenuEntry] = []

            if playlist.trackCount > 0 {
                entries.append(.item(title: "Play", systemImage: "play") {
                    Task { await viewModel.playPlaylist(playlist) }
                })
                entries.append(.divider)
            }

            let currentProfileUserId = viewModel.profile?.userId ?? viewModel.userId
            if let onSelectCreator,
               playlist.creatorId > 0,
               playlist.creatorId != currentProfileUserId {
                let trimmedCreator = playlist.creatorNickname?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
                let creatorMenuTitle = trimmedCreator.isEmpty ? "Go to User" : "Go to \(trimmedCreator)"
                entries.append(.item(title: creatorMenuTitle, systemImage: "person") {
                    onSelectCreator(playlist.creatorId)
                })
                entries.append(.divider)
            }

            if let shareURL {
                entries.append(.share(url: shareURL, subject: playlist.title))
            }

            entries.append(.item(title: "Copy Link", systemImage: "link") {
                viewModel.copyPlaylistLink(playlist.playlistId)
            })

            entries.append(.item(title: "Open in Browser", systemImage: "safari") {
                viewModel.openPlaylistInBrowser(playlist.playlistId)
            })

            return entries
        }
    }

    // MARK: - Image Helpers

    @ViewBuilder
    private func avatarImage(url: URL?, size: CGFloat) -> some View {
        RemoteImage(url: url) {
            avatarPlaceholder(size: size)
        }
        .frame(width: size, height: size)
        .clipShape(.circle)
        .overlay {
            Circle()
                .strokeBorder(.primary.opacity(0.1), lineWidth: 0.75)
        }
    }

    private func avatarPlaceholder(size: CGFloat) -> some View {
        ZStack {
            Color.secondary.opacity(0.14)
            Image(systemName: "person.fill")
                .font(.system(size: size * 0.44))
                .foregroundStyle(.secondary)
        }
    }

    @ViewBuilder
    private func playlistArtwork(url: URL?) -> some View {
        RemoteImage(url: url) {
            playlistArtworkPlaceholder
        }
    }

    private var playlistArtworkPlaceholder: some View {
        ZStack {
            Color.secondary.opacity(0.12)
            Image(systemName: "music.note")
                .font(.system(size: 32, weight: .medium))
                .foregroundStyle(.secondary.opacity(0.6))
        }
    }

    // MARK: - Loading & Error States

    private var loadingStateView: some View {
        VStack(spacing: 12) {
            ProgressView()
                .controlSize(.regular)
            Text("Loading profile…")
                .font(.subheadline)
                .foregroundStyle(.secondary)
        }
    }

    private var errorStateView: some View {
        ContentUnavailableView {
            Label("Unable to Load Profile", systemImage: "person.crop.circle.badge.exclamationmark")
        } description: {
            Text(viewModel.snapshot.errorMessage ?? "Please check your network connection and try again.")
        } actions: {
            Button {
                Task {
                    await viewModel.refresh()
                }
            } label: {
                Label("Retry", systemImage: "arrow.clockwise")
                    .labelIconToTitleSpacing(8)
                    .font(.body)
                    .padding(4)
            }
            .buttonBorderShape(.capsule)
            .buttonStyle(.glassProminent)
        }
    }
}
