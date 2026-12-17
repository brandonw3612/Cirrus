import CirrusCore
import Foundation
import SwiftUI

struct BrowseView: View {
    private static let horizontalInset: CGFloat = 32
    private static let newTracksPerColumn = 4
    private static let chartsPerColumn = 3

    @Environment(AccountStore.self) private var accountStore
    @Environment(PlaybackStore.self) private var playbackStore

    @State private var viewModel: BrowseViewModel

    var onSelectPlaylist: ((UInt64) -> Void)? = nil
    var onSelectAlbum: ((UInt64) -> Void)? = nil
    var onSelectArtist: ((UInt64) -> Void)? = nil

    init(
        onSelectPlaylist: ((UInt64) -> Void)? = nil,
        onSelectAlbum: ((UInt64) -> Void)? = nil,
        onSelectArtist: ((UInt64) -> Void)? = nil
    ) {
        _viewModel = State(initialValue: BrowseViewModel())
        self.onSelectPlaylist = onSelectPlaylist
        self.onSelectAlbum = onSelectAlbum
        self.onSelectArtist = onSelectArtist
    }

    #if DEBUG
    init(
        previewViewModel: BrowseViewModel,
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

    var body: some View {
        Group {
            if viewModel.hasAnyContent {
                browseScrollView
            } else if viewModel.snapshot.isLoading {
                loadingStateView
            } else {
                errorStateView
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .navigationTitle("Browse")
        .toolbar {
            if viewModel.snapshot.isLoading && viewModel.hasAnyContent {
                ToolbarItem(placement: .primaryAction) {
                    ProgressView()
                        .controlSize(.small)
                        .frame(width: 24, height: 24)
                        .help("Refreshing Browse…")
                }
                .sharedBackgroundVisibility(.hidden)
            }

            ToolbarItemGroup(placement: .primaryAction) {
                Button {
                    Task { await viewModel.refresh() }
                } label: {
                    Label("Refresh", systemImage: "arrow.clockwise")
                }
                .disabled(viewModel.snapshot.isLoading)
                .help("Refresh")
            }
        }
        .toastOverlay(message: viewModel.toastMessage)
        .task(id: accountStore.isCoreReady) {
            guard accountStore.isCoreReady,
                  ProcessInfo.processInfo.environment["XCODE_RUNNING_FOR_PREVIEWS"] != "1" else {
                return
            }
            await viewModel.loadIfNeeded()
        }
    }

    // MARK: - Main Scroll View

    private var browseScrollView: some View {
        ScrollView(.vertical) {
            VStack(alignment: .leading, spacing: 34) {
                if !viewModel.snapshot.banners.isEmpty {
                    bannersSection
                }
                if !viewModel.snapshot.featuredPlaylists.isEmpty {
                    featuredPlaylistsSection
                }
                if !viewModel.snapshot.newTracks.isEmpty {
                    newTracksSection
                }
                if !viewModel.snapshot.newAlbums.isEmpty {
                    newAlbumsSection
                }
                if !viewModel.snapshot.charts.isEmpty {
                    chartsSection
                }
                if !viewModel.snapshot.topArtists.isEmpty {
                    topArtistsSection
                }
            }
            .padding(.top, 20)
            .padding(.bottom, 96)
        }
    }

    // MARK: - Banners

    private var bannersSection: some View {
        ScrollView(.horizontal, showsIndicators: false) {
            LazyHStack(spacing: 16) {
                ForEach(Array(viewModel.snapshot.banners.enumerated()), id: \.offset) { _, banner in
                    BrowseBannerCard(banner: banner) {
                        handleBannerTap(banner)
                    }
                }
            }
            .padding(.horizontal, Self.horizontalInset)
            .padding(.vertical, 2)
        }
        .scrollClipDisabled()
    }

    private func handleBannerTap(_ banner: BrowseBanner) {
        switch banner.targetKind {
        case .album:
            onSelectAlbum?(banner.targetId)
        case .artist:
            onSelectArtist?(banner.targetId)
        case .playlist:
            onSelectPlaylist?(banner.targetId)
        case .track:
            Task { await viewModel.playBannerTrack(banner.targetId) }
        case .webLink:
            if let raw = banner.targetUrl, let url = URL(string: raw) {
                PasteboardService.openInBrowser(url)
            }
        default:
            break
        }
    }

    // MARK: - Featured Playlists

    private var featuredPlaylistsSection: some View {
        VStack(alignment: .leading, spacing: 14) {
            sectionHeader("Featured Playlists")
                .padding(.horizontal, Self.horizontalInset)

            let playlists = viewModel.snapshot.featuredPlaylists
            let columns = stride(from: 0, to: playlists.count, by: 2).map { index in
                Array(playlists[index..<min(index + 2, playlists.count)])
            }

            ScrollView(.horizontal, showsIndicators: false) {
                LazyHStack(alignment: .top, spacing: 18) {
                    if playlists.count > 6 {
                        ForEach(Array(columns.enumerated()), id: \.offset) { _, pair in
                            VStack(spacing: 18) {
                                ForEach(pair, id: \.playlistId) { playlist in
                                    playlistCard(playlist)
                                        .frame(width: 176)
                                }
                            }
                        }
                    } else {
                        ForEach(playlists, id: \.playlistId) { playlist in
                            playlistCard(playlist)
                                .frame(width: 176)
                        }
                    }
                }
                .padding(.horizontal, Self.horizontalInset)
                .padding(.vertical, 2)
            }
            .scrollClipDisabled()
        }
    }

    // MARK: - New Tracks

    private var newTracksSection: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack(alignment: .firstTextBaseline) {
                sectionHeader("New Tracks")
                Spacer()
                Button {
                    viewModel.playAllNewTracks()
                } label: {
                    Label("Play All", systemImage: "play.fill")
                        .font(.subheadline.weight(.medium))
                }
                .buttonStyle(.plain)
                .foregroundStyle(Color.accentColor)
            }
            .padding(.horizontal, Self.horizontalInset)

            let tracks = viewModel.snapshot.newTracks
            let columns = stride(from: 0, to: tracks.count, by: Self.newTracksPerColumn).map { start in
                Array(tracks[start..<min(start + Self.newTracksPerColumn, tracks.count)])
            }

            ScrollView(.horizontal, showsIndicators: false) {
                LazyHStack(alignment: .top, spacing: 14) {
                    ForEach(Array(columns.enumerated()), id: \.offset) { _, columnTracks in
                        VStack(spacing: 2) {
                            ForEach(columnTracks, id: \.trackId) { track in
                                TrackRowView(
                                    track: track,
                                    style: .artist,
                                    isCurrentTrack: playbackStore.trackId == track.trackId,
                                    isPlaying: playbackStore.isPlaying,
                                    shareURL: { viewModel.trackShareURL(track.trackId) },
                                    onPlay: { viewModel.playFromNewTrack(track.trackId) },
                                    onPlayNext: { Task { await viewModel.playNewTrackNext(track.trackId) } },
                                    onPlayLast: { Task { await viewModel.playNewTrackLast(track.trackId) } },
                                    onSelectArtist: onSelectArtist,
                                    onSelectAlbum: onSelectAlbum,
                                    onShare: { viewModel.shareURLWithPicker(viewModel.trackShareURL(track.trackId)) },
                                    onCopyLink: { viewModel.copyLink(viewModel.trackShareURL(track.trackId)) },
                                    onOpenInBrowser: { viewModel.openInBrowser(viewModel.trackShareURL(track.trackId)) }
                                )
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

    // MARK: - New Albums

    private var newAlbumsSection: some View {
        VStack(alignment: .leading, spacing: 14) {
            sectionHeader("New Albums")
                .padding(.horizontal, Self.horizontalInset)

            ScrollView(.horizontal, showsIndicators: false) {
                LazyHStack(alignment: .top, spacing: 18) {
                    ForEach(viewModel.snapshot.newAlbums, id: \.albumId) { album in
                        albumCard(album)
                            .frame(width: 176)
                    }
                }
                .padding(.horizontal, Self.horizontalInset)
                .padding(.vertical, 2)
            }
            .scrollClipDisabled()
        }
    }

    // MARK: - Charts

    private var chartsSection: some View {
        VStack(alignment: .leading, spacing: 14) {
            sectionHeader("Charts")
                .padding(.horizontal, Self.horizontalInset)

            let charts = viewModel.snapshot.charts
            let columns = stride(from: 0, to: charts.count, by: Self.chartsPerColumn).map { start in
                Array(charts[start..<min(start + Self.chartsPerColumn, charts.count)])
            }

            ScrollView(.horizontal, showsIndicators: false) {
                LazyHStack(alignment: .top, spacing: 14) {
                    ForEach(Array(columns.enumerated()), id: \.offset) { _, columnCharts in
                        VStack(spacing: 8) {
                            ForEach(columnCharts, id: \.playlistId) { chart in
                                BrowseChartCard(
                                    chart: chart,
                                    isPlayLoading: viewModel.playingCollectionId == chart.playlistId,
                                    onTap: { onSelectPlaylist?(chart.playlistId) },
                                    onPlay: { Task { await viewModel.playPlaylist(chart.playlistId) } },
                                    menuEntries: { chartMenuEntries(for: chart) }
                                )
                                .frame(width: 264)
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

    // MARK: - Top Artists

    private var topArtistsSection: some View {
        VStack(alignment: .leading, spacing: 14) {
            sectionHeader("Top Artists")
                .padding(.horizontal, Self.horizontalInset)

            ScrollView(.horizontal, showsIndicators: false) {
                LazyHStack(spacing: 16) {
                    ForEach(viewModel.snapshot.topArtists, id: \.artistId) { artist in
                        ArtistAvatarCard(
                            artist: artist,
                            avatarSize: 100,
                            onSelect: onSelectArtist.map { handler in { handler(artist.artistId) } },
                            menuEntries: { artistMenuEntries(for: artist) }
                        )
                    }
                }
                .padding(.horizontal, Self.horizontalInset)
                .padding(.vertical, 2)
            }
            .scrollClipDisabled()
        }
    }

    // MARK: - Cards & Menus

    private func sectionHeader(_ title: String) -> some View {
        Text(title)
            .font(.title2.weight(.semibold))
            .foregroundStyle(.primary)
    }

    private func playlistCard(_ playlist: PlaylistReference) -> some View {
        let subtitle = playlist.trackCount > 0
            ? (playlist.trackCount == 1 ? "1 track" : "\(playlist.trackCount) tracks")
            : playlist.creatorNickname

        return MediaDisplayCard(
            title: playlist.title,
            subtitle: subtitle,
            isPlayable: true,
            isPlayLoading: viewModel.playingCollectionId == playlist.playlistId,
            onTap: {
                if let onSelectPlaylist { onSelectPlaylist(playlist.playlistId) }
                else { Task { await viewModel.playPlaylist(playlist.playlistId) } }
            },
            onPlay: { Task { await viewModel.playPlaylist(playlist.playlistId) } }
        ) {
            RemoteImage(url: NeteaseImageURL.resized(playlist.coverImageUrl, size: 400)) {
                ZStack {
                    Color.secondary.opacity(0.14)
                    Image(systemName: "music.note.list")
                        .font(.system(size: 30))
                        .foregroundStyle(.secondary.opacity(0.55))
                }
            }
        } badgeOverlay: {
            if playlist.plays > 0 {
                HStack(spacing: 3) {
                    Image(systemName: "play.fill")
                        .font(.system(size: 9))
                    Text(CompactNumberFormatter.format(playlist.plays))
                        .font(.system(size: 10.5, weight: .semibold).monospacedDigit())
                }
                .foregroundStyle(.white)
                .padding(.horizontal, 7)
                .padding(.vertical, 3)
                .background(.black.opacity(0.48), in: Capsule(style: .continuous))
                .padding(8)
                .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topTrailing)
            }
        } menuEntries: {
            playlistMenuEntries(playlistId: playlist.playlistId, title: playlist.title)
        }
    }

    private func albumCard(_ album: AlbumReference) -> some View {
        let subtitle: String? = album.displayArtist.isEmpty ? nil : album.displayArtist
        return MediaDisplayCard(
            title: album.title,
            subtitle: subtitle,
            isExplicit: album.isExplicit,
            isPlayable: true,
            isPlayLoading: viewModel.playingCollectionId == album.albumId,
            onTap: {
                if let onSelectAlbum { onSelectAlbum(album.albumId) }
                else { Task { await viewModel.playAlbum(album.albumId) } }
            },
            onPlay: { Task { await viewModel.playAlbum(album.albumId) } }
        ) {
            RemoteImage(url: NeteaseImageURL.resized(album.artworkImageUrl, size: 400)) {
                ZStack {
                    Color.secondary.opacity(0.14)
                    Image(systemName: "square.stack")
                        .font(.system(size: 30))
                        .foregroundStyle(.secondary.opacity(0.55))
                }
            }
        } badgeOverlay: {
            EmptyView()
        } menuEntries: {
            albumMenuEntries(for: album)
        }
    }

    private func playlistMenuEntries(playlistId: UInt64, title: String) -> [NativeMenuEntry] {
        var entries: [NativeMenuEntry] = [
            .item(title: "Play", systemImage: "play") {
                Task { await viewModel.playPlaylist(playlistId) }
            },
            .divider
        ]
        let url = viewModel.playlistShareURL(playlistId)
        if let url { entries.append(.share(url: url, subject: title)) }
        entries.append(.item(title: "Copy Link", systemImage: "link") { viewModel.copyLink(url) })
        entries.append(.item(title: "Open in Browser", systemImage: "safari") { viewModel.openInBrowser(url) })
        return entries
    }

    private func chartMenuEntries(for chart: ChartReference) -> [NativeMenuEntry] {
        playlistMenuEntries(playlistId: chart.playlistId, title: chart.title)
    }

    private func albumMenuEntries(for album: AlbumReference) -> [NativeMenuEntry] {
        var entries: [NativeMenuEntry] = [
            .item(title: "Play", systemImage: "play") {
                Task { await viewModel.playAlbum(album.albumId) }
            }
        ]
        if let onSelectArtist {
            let artists = album.artists.filter { $0.artistId > 0 }
            if artists.count == 1, let artist = artists.first {
                entries.append(.divider)
                entries.append(.item(title: "Go to \(artist.name)", systemImage: "music.microphone") {
                    onSelectArtist(artist.artistId)
                })
            } else if artists.count > 1 {
                entries.append(.divider)
                entries.append(.submenu(
                    title: "Go to Artist",
                    systemImage: "music.microphone",
                    entries: artists.map { artist in
                        .item(title: artist.name, systemImage: "music.microphone") {
                            onSelectArtist(artist.artistId)
                        }
                    }
                ))
            }
        }
        entries.append(.divider)
        let url = viewModel.albumShareURL(album.albumId)
        if let url { entries.append(.share(url: url, subject: album.title)) }
        entries.append(.item(title: "Copy Link", systemImage: "link") { viewModel.copyLink(url) })
        entries.append(.item(title: "Open in Browser", systemImage: "safari") { viewModel.openInBrowser(url) })
        return entries
    }

    private func artistMenuEntries(for artist: ArtistReference) -> [NativeMenuEntry] {
        var entries: [NativeMenuEntry] = []
        let url = viewModel.artistShareURL(artist.artistId)
        if let url { entries.append(.share(url: url, subject: artist.name)) }
        entries.append(.item(title: "Copy Link", systemImage: "link") { viewModel.copyLink(url) })
        entries.append(.item(title: "Open in Browser", systemImage: "safari") { viewModel.openInBrowser(url) })
        return entries
    }

    // MARK: - States

    private var loadingStateView: some View {
        VStack(spacing: 12) {
            ProgressView()
                .controlSize(.regular)
            Text("Loading Browse…")
                .font(.subheadline)
                .foregroundStyle(.secondary)
        }
    }

    private var errorStateView: some View {
        ContentUnavailableView {
            Label("Unable to Load Browse", systemImage: "globe")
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
