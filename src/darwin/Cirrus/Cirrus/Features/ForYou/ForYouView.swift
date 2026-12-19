import CirrusCore
import Foundation
import SwiftUI

struct ForYouView: View {
    private static let horizontalInset: CGFloat = 32
    private static let dailyMixTracksPerColumn = 5

    @Environment(AccountStore.self) private var accountStore
    @Environment(PlaybackStore.self) private var playbackStore

    @State private var viewModel: ForYouViewModel

    var onSelectPlaylist: ((UInt64) -> Void)? = nil
    var onSelectAlbum: ((UInt64) -> Void)? = nil
    var onSelectArtist: ((UInt64) -> Void)? = nil

    init(
        onSelectPlaylist: ((UInt64) -> Void)? = nil,
        onSelectAlbum: ((UInt64) -> Void)? = nil,
        onSelectArtist: ((UInt64) -> Void)? = nil
    ) {
        _viewModel = State(initialValue: ForYouViewModel())
        self.onSelectPlaylist = onSelectPlaylist
        self.onSelectAlbum = onSelectAlbum
        self.onSelectArtist = onSelectArtist
    }

    #if DEBUG
    init(
        previewViewModel: ForYouViewModel,
        onSelectPlaylist: ((UInt64) -> Void)? = nil,
        onSelectAlbum: ((UInt64) -> Void)? = nil,
        onSelectArtist: ((UInt64) -> Void)? = nil
    ) {
        _viewModel = State(initialValue: previewViewModel)
        self.onSelectPlaylist = onSelectPlaylist
        self.onSelectAlbum = onSelectAlbum
        self.onSelectArtist = onSelectArtist
    }
    #endif

    private var isSignedIn: Bool {
        viewModel.isPreview ? viewModel.snapshot.isSignedIn : accountStore.isLoggedIn
    }

    var body: some View {
        Group {
            if !isSignedIn {
                signedOutStateView
            } else if viewModel.hasAnyContent {
                contentScrollView
            } else if viewModel.snapshot.isLoading {
                loadingStateView
            } else if viewModel.snapshot.errorMessage != nil {
                errorStateView
            } else {
                emptyStateView
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .navigationTitle("For You")
        .toolbar {
            if viewModel.snapshot.isLoading && viewModel.hasAnyContent {
                ToolbarItem(placement: .primaryAction) {
                    ProgressView()
                        .controlSize(.small)
                        .frame(width: 24, height: 24)
                        .help("Refreshing For You…")
                }
                .sharedBackgroundVisibility(.hidden)
            }

            ToolbarItemGroup(placement: .primaryAction) {
                Button {
                    Task { await viewModel.refresh() }
                } label: {
                    Label("Refresh", systemImage: "arrow.clockwise")
                }
                .disabled(!isSignedIn || viewModel.snapshot.isLoading)
                .help("Refresh")
            }
        }
        .toastOverlay(message: viewModel.toastMessage)
        .task(id: accountStore.isCoreReady) {
            guard accountStore.isCoreReady,
                  ProcessInfo.processInfo.environment["XCODE_RUNNING_FOR_PREVIEWS"] != "1" else {
                return
            }
            await viewModel.loadIfNeeded(isLoggedIn: accountStore.isLoggedIn)
        }
        .onChange(of: accountStore.user?.userId) { oldUserId, newUserId in
            guard oldUserId != newUserId,
                  accountStore.isCoreReady,
                  ProcessInfo.processInfo.environment["XCODE_RUNNING_FOR_PREVIEWS"] != "1" else {
                return
            }
            Task {
                await viewModel.handleAccountChange(isLoggedIn: newUserId != nil)
            }
        }
    }

    // MARK: - Main Scroll View

    private var contentScrollView: some View {
        ScrollView(.vertical) {
            VStack(alignment: .leading, spacing: 34) {
                if !viewModel.snapshot.dailyMixTracks.isEmpty {
                    dailyMixSection
                }
                if !viewModel.snapshot.dailyPlaylists.isEmpty {
                    dailyPlaylistsSection
                }
                if !viewModel.snapshot.newReleases.isEmpty {
                    newReleasesSection
                }
            }
            .padding(.top, 20)
            .padding(.bottom, 96)
        }
    }

    // MARK: - Daily Mix

    private var dailyMixSection: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack(alignment: .firstTextBaseline) {
                sectionHeader("Daily Mix", subtitle: "Picked for you every day")
                Spacer()
                Button {
                    viewModel.playAllDailyMix()
                } label: {
                    Label("Play All", systemImage: "play.fill")
                        .font(.subheadline.weight(.medium))
                }
                .buttonStyle(.plain)
                .foregroundStyle(Color.accentColor)
            }
            .padding(.horizontal, Self.horizontalInset)

            let tracks = viewModel.snapshot.dailyMixTracks
            let columns = stride(from: 0, to: tracks.count, by: Self.dailyMixTracksPerColumn).map { start in
                Array(tracks[start..<min(start + Self.dailyMixTracksPerColumn, tracks.count)])
            }

            ScrollView(.horizontal, showsIndicators: false) {
                LazyHStack(alignment: .top, spacing: 14) {
                    ForEach(Array(columns.enumerated()), id: \.offset) { _, columnTracks in
                        VStack(spacing: 2) {
                            ForEach(columnTracks, id: \.trackId) { track in
                                dailyMixRow(track)
                            }
                        }
                        .frame(width: 340)
                    }
                }
                .padding(.horizontal, Self.horizontalInset)
            }
            .scrollClipDisabled()
        }
    }

    private func dailyMixRow(_ track: TrackItem) -> some View {
        TrackRowView(
            track: track,
            style: .artist,
            isCurrentTrack: playbackStore.trackId == track.trackId,
            isPlaying: playbackStore.isPlaying,
            shareURL: { viewModel.trackShareURL(track.trackId) },
            onPlay: { viewModel.playFromDailyMixTrack(track.trackId) },
            onPlayNext: { Task { await viewModel.playDailyMixTrackNext(track.trackId) } },
            onPlayLast: { Task { await viewModel.playDailyMixTrackLast(track.trackId) } },
            onSelectArtist: onSelectArtist,
            onSelectAlbum: onSelectAlbum,
            onShare: { viewModel.shareURLWithPicker(viewModel.trackShareURL(track.trackId)) },
            onCopyLink: { viewModel.copyLink(viewModel.trackShareURL(track.trackId)) },
            onOpenInBrowser: { viewModel.openInBrowser(viewModel.trackShareURL(track.trackId)) }
        )
    }

    // MARK: - Daily Playlists

    private var dailyPlaylistsSection: some View {
        VStack(alignment: .leading, spacing: 14) {
            sectionHeader("Daily Playlists", subtitle: nil)
                .padding(.horizontal, Self.horizontalInset)

            // Two rows: each column holds a pair of playlists, filled top to bottom.
            let playlists = viewModel.snapshot.dailyPlaylists
            let columns = stride(from: 0, to: playlists.count, by: 2).map { index in
                Array(playlists[index..<min(index + 2, playlists.count)])
            }

            ScrollView(.horizontal, showsIndicators: false) {
                LazyHStack(alignment: .top, spacing: 18) {
                    ForEach(Array(columns.enumerated()), id: \.offset) { _, pair in
                        VStack(spacing: 18) {
                            ForEach(pair, id: \.playlist.playlistId) { item in
                                playlistCard(item)
                                    .frame(width: 176)
                            }
                        }
                    }
                }
                .padding(.horizontal, Self.horizontalInset)
                .padding(.vertical, 2)
            }
            .scrollClipDisabled()
        }
    }

    private func playlistCard(_ item: RecommendedPlaylistItem) -> some View {
        let playlist = item.playlist
        // NetEase gives no track count for playlists it generates for each user, such as the radars,
        // so those show the reason they were picked instead.
        let subtitle: String? = playlist.trackCount > 0
            ? (playlist.trackCount == 1 ? "1 track" : "\(playlist.trackCount) tracks")
            : item.recommendReason

        return MediaDisplayCard(
            title: playlist.title,
            subtitle: subtitle,
            isPlayable: true,
            isPlayLoading: viewModel.playingCollectionId == playlist.playlistId,
            reservesSubtitleLine: true,
            onTap: {
                if let onSelectPlaylist { onSelectPlaylist(playlist.playlistId) }
                else { Task { await viewModel.playPlaylist(playlist.playlistId) } }
            },
            onPlay: { Task { await viewModel.playPlaylist(playlist.playlistId) } }
        ) {
            RemoteImage(url: NeteaseImageURL.resized(playlist.coverImageUrl, size: 400)) {
                artworkPlaceholder(systemImage: "music.note.list")
            }
        } badgeOverlay: {
            if playlist.plays > 0 {
                cardBadge(alignment: .topTrailing) {
                    HStack(spacing: 3) {
                        Image(systemName: "play.fill")
                            .font(.system(size: 9))
                        Text(CompactNumberFormatter.format(playlist.plays))
                            .font(.system(size: 10.5, weight: .semibold).monospacedDigit())
                    }
                }
            }
        } menuEntries: {
            playlistMenuEntries(for: playlist)
        }
    }

    // MARK: - New Releases

    private var newReleasesSection: some View {
        VStack(alignment: .leading, spacing: 14) {
            sectionHeader("New Releases", subtitle: "From artists you follow")
                .padding(.horizontal, Self.horizontalInset)

            // Two rows: each column holds a pair of releases, filled top to bottom.
            let releases = viewModel.snapshot.newReleases
            let columns = stride(from: 0, to: releases.count, by: 2).map { index in
                Array(releases[index..<min(index + 2, releases.count)])
            }

            ScrollView(.horizontal, showsIndicators: false) {
                LazyHStack(alignment: .top, spacing: 18) {
                    ForEach(Array(columns.enumerated()), id: \.offset) { _, pair in
                        VStack(spacing: 18) {
                            ForEach(pair, id: \.album.albumId) { release in
                                releaseCard(release)
                                    .frame(width: 176)
                            }
                        }
                    }
                }
                .padding(.horizontal, Self.horizontalInset)
                .padding(.vertical, 2)
            }
            .scrollClipDisabled()
        }
    }

    private func releaseCard(_ release: NewReleaseItem) -> some View {
        let album = release.album
        return MediaDisplayCard(
            title: album.title,
            subtitle: album.displayArtist.isEmpty ? nil : album.displayArtist,
            isExplicit: album.isExplicit,
            isPlayable: true,
            onTap: {
                if let onSelectAlbum { onSelectAlbum(album.albumId) }
                else { viewModel.playNewRelease(album.albumId) }
            },
            onPlay: { viewModel.playNewRelease(album.albumId) }
        ) {
            RemoteImage(url: NeteaseImageURL.resized(album.artworkImageUrl, size: 400)) {
                artworkPlaceholder(systemImage: "square.stack")
            }
        } badgeOverlay: {
            cardBadge(alignment: .topLeading) {
                Text(release.isSingle ? "Single" : "Album")
                    .font(.system(size: 10.5, weight: .semibold))
            }
        } menuEntries: {
            releaseMenuEntries(for: album)
        }
    }

    // MARK: - Cards & Menus

    private func sectionHeader(_ title: String, subtitle: String?) -> some View {
        HStack(alignment: .firstTextBaseline, spacing: 10) {
            Text(title)
                .font(.title2.weight(.semibold))
                .foregroundStyle(.primary)
            if let subtitle {
                Text(subtitle)
                    .font(.subheadline)
                    .foregroundStyle(.secondary)
            }
        }
    }

    private func artworkPlaceholder(systemImage: String) -> some View {
        ZStack {
            Color.secondary.opacity(0.14)
            Image(systemName: systemImage)
                .font(.system(size: 30))
                .foregroundStyle(.secondary.opacity(0.55))
        }
    }

    private func cardBadge<Content: View>(
        alignment: Alignment,
        @ViewBuilder content: () -> Content
    ) -> some View {
        content()
            .foregroundStyle(.white)
            .padding(.horizontal, 7)
            .padding(.vertical, 3)
            .background(.black.opacity(0.48), in: Capsule(style: .continuous))
            .padding(8)
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: alignment)
    }

    private func playlistMenuEntries(for playlist: PlaylistReference) -> [NativeMenuEntry] {
        var entries: [NativeMenuEntry] = [
            .item(title: "Play", systemImage: "play") {
                Task { await viewModel.playPlaylist(playlist.playlistId) }
            },
            .divider
        ]
        let url = viewModel.playlistShareURL(playlist.playlistId)
        if let url { entries.append(.share(url: url, subject: playlist.title)) }
        entries.append(.item(title: "Copy Link", systemImage: "link") { viewModel.copyLink(url) })
        entries.append(.item(title: "Open in Browser", systemImage: "safari") { viewModel.openInBrowser(url) })
        return entries
    }

    private func releaseMenuEntries(for album: AlbumReference) -> [NativeMenuEntry] {
        var entries: [NativeMenuEntry] = [
            .item(title: "Play", systemImage: "play") {
                viewModel.playNewRelease(album.albumId)
            }
        ]
        if let onSelectAlbum {
            entries.append(.item(title: "Go to Album", systemImage: "square.stack") {
                onSelectAlbum(album.albumId)
            })
        }
        if let onSelectArtist, let artist = album.artists.first(where: { $0.artistId > 0 }) {
            entries.append(.divider)
            entries.append(.item(title: "Go to \(artist.name)", systemImage: "music.microphone") {
                onSelectArtist(artist.artistId)
            })
        }
        entries.append(.divider)
        let url = viewModel.albumShareURL(album.albumId)
        if let url { entries.append(.share(url: url, subject: album.title)) }
        entries.append(.item(title: "Copy Link", systemImage: "link") { viewModel.copyLink(url) })
        entries.append(.item(title: "Open in Browser", systemImage: "safari") { viewModel.openInBrowser(url) })
        return entries
    }

    // MARK: - States

    private var signedOutStateView: some View {
        ContentUnavailableView(
            "Sign In for Recommendations",
            systemImage: "star.hexagon",
            description: Text("Your daily mix, daily playlists and new releases from artists you follow will appear here once you sign in.")
        )
    }

    private var loadingStateView: some View {
        VStack(spacing: 12) {
            ProgressView()
                .controlSize(.regular)
            Text("Loading For You…")
                .font(.subheadline)
                .foregroundStyle(.secondary)
        }
    }

    private var emptyStateView: some View {
        ContentUnavailableView(
            "Nothing Here Yet",
            systemImage: "star.hexagon",
            description: Text("Recommendations will appear here as NetEase learns what you like.")
        )
    }

    private var errorStateView: some View {
        ContentUnavailableView {
            Label("Unable to Load For You", systemImage: "star.hexagon")
        } description: {
            Text(viewModel.snapshot.errorMessage ?? "Please check your network connection and try again.")
        } actions: {
            Button {
                Task { await viewModel.refresh() }
            } label: {
                Label("Try Again", systemImage: "arrow.clockwise")
                    .labelIconToTitleSpacing(4)
                    .font(.body)
                    .padding(4)
            }
            .buttonBorderShape(.capsule)
            .buttonStyle(.glassProminent)
        }
    }
}
