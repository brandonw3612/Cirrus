import CirrusCore
import Foundation
import SwiftUI

struct SearchResultView: View {
    private static let horizontalInset: CGFloat = 32

    @Environment(AccountStore.self) private var accountStore
    @Environment(PlaybackStore.self) private var playbackStore

    @State private var viewModel: SearchResultViewModel
    @State private var showsAlbumColumn = true

    var onSelectArtist: ((UInt64) -> Void)? = nil
    var onSelectAlbum: ((UInt64) -> Void)? = nil
    var onSelectPlaylist: ((UInt64) -> Void)? = nil
    var onSelectUser: ((UInt64) -> Void)? = nil
    var onSelectQuery: ((String) -> Void)? = nil

    private let squareGridColumns = [
        GridItem(.adaptive(minimum: 160, maximum: 220), spacing: 18, alignment: .top)
    ]

    private let circleGridColumns = [
        GridItem(.adaptive(minimum: 124, maximum: 156), spacing: 16, alignment: .top)
    ]

    private let topTrackGridColumns = [
        GridItem(.adaptive(minimum: 300, maximum: 460), spacing: 8, alignment: .leading)
    ]

    init(
        keyword: String,
        onSelectArtist: ((UInt64) -> Void)? = nil,
        onSelectAlbum: ((UInt64) -> Void)? = nil,
        onSelectPlaylist: ((UInt64) -> Void)? = nil,
        onSelectUser: ((UInt64) -> Void)? = nil,
        onSelectQuery: ((String) -> Void)? = nil
    ) {
        _viewModel = State(initialValue: SearchResultViewModel(keyword: keyword))
        self.onSelectArtist = onSelectArtist
        self.onSelectAlbum = onSelectAlbum
        self.onSelectPlaylist = onSelectPlaylist
        self.onSelectUser = onSelectUser
        self.onSelectQuery = onSelectQuery
    }

    #if DEBUG
    init(
        previewViewModel: SearchResultViewModel,
        onSelectArtist: ((UInt64) -> Void)? = nil,
        onSelectAlbum: ((UInt64) -> Void)? = nil,
        onSelectPlaylist: ((UInt64) -> Void)? = nil,
        onSelectUser: ((UInt64) -> Void)? = nil,
        onSelectQuery: ((String) -> Void)? = nil
    ) {
        _viewModel = State(initialValue: previewViewModel)
        self.onSelectArtist = onSelectArtist
        self.onSelectAlbum = onSelectAlbum
        self.onSelectPlaylist = onSelectPlaylist
        self.onSelectUser = onSelectUser
        self.onSelectQuery = onSelectQuery
    }
    #endif

    private var categoryBinding: Binding<SearchResultCategory> {
        Binding(
            get: { viewModel.selectedCategory },
            set: { newCategory in
                Task { await viewModel.selectCategory(newCategory) }
            }
        )
    }

    var body: some View {
        Group {
            if viewModel.hasCurrentCategoryItems {
                contentScrollView
            } else if viewModel.snapshot.isLoading || viewModel.isCurrentCategoryLoading {
                loadingStateView
            } else if viewModel.snapshot.errorMessage != nil {
                errorStateView
            } else {
                emptyStateView
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .onGeometryChange(for: Bool.self) { proxy in
            proxy.size.width >= 680
        } action: { _, shouldShowAlbum in
            showsAlbumColumn = shouldShowAlbum
        }
        .safeAreaInset(edge: .top, spacing: 0) {
            categoryBar
        }
        .navigationTitle(viewModel.keyword)
        .navigationSubtitle("Search Results")
        .toolbar {
            if (viewModel.snapshot.isLoading || viewModel.isCurrentCategoryLoading) && viewModel.hasCurrentCategoryItems {
                ToolbarItem(placement: .primaryAction) {
                    ProgressView()
                        .controlSize(.small)
                        .frame(width: 24, height: 24)
                        .help("Searching…")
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
        .toastOverlay(message: viewModel.toastMessage, topPadding: 52)
        .task(id: accountStore.isCoreReady) {
            guard accountStore.isCoreReady,
                  ProcessInfo.processInfo.environment["XCODE_RUNNING_FOR_PREVIEWS"] != "1" else {
                return
            }
            await viewModel.loadIfNeeded()
        }
    }

    // MARK: - Category Bar

    private var categoryBar: some View {
        ScrollView(.horizontal, showsIndicators: false) {
            GlassPicker(
                SearchResultCategory.allCases,
                selection: categoryBinding,
                title: \.title,
                systemImage: \.systemImage
            )
            .controlSize(.extraLarge)
            .padding(.horizontal, Self.horizontalInset)
            .padding(.top, 6)
            .padding(.bottom, 10)
            .frame(minWidth: 0, maxWidth: .infinity)
        }
        .defaultScrollAnchor(.center)
        .scrollClipDisabled()
    }

    // MARK: - Scrollable Content

    private var contentScrollView: some View {
        ScrollView(.vertical) {
            VStack(alignment: .leading, spacing: 28) {
                switch viewModel.selectedCategory {
                case .topResults:
                    topResultsBody
                case .artists:
                    artistsGrid
                case .albums:
                    albumsGrid
                case .tracks:
                    tracksList
                case .playlists:
                    playlistsGrid
                case .profiles:
                    usersGrid
                }

                if viewModel.canLoadMoreCurrentCategory {
                    loadMoreFooter
                }
            }
            .padding(.top, 24)
            .padding(.bottom, 92)
        }
    }

    // MARK: - Top Results Modules

    @ViewBuilder
    private var topResultsBody: some View {
        ForEach(Array(viewModel.snapshot.topSectionOrder.enumerated()), id: \.offset) { _, section in
            switch section {
            case .artists:
                topArtistsSection
            case .albums:
                topAlbumsSection
            case .tracks:
                topTracksSection
            case .playlists:
                topPlaylistsSection
            case .users:
                topUsersSection
            case .similarQueries:
                similarQueriesSection
            default:
                EmptyView()
            }
        }
    }

    private func topSectionHeader(title: String, targetCategory: SearchResultCategory?) -> some View {
        HStack(alignment: .firstTextBaseline) {
            Text(title)
                .font(.title2.weight(.semibold))
                .foregroundStyle(.primary)

            Spacer()

            if let targetCategory {
                Button("See All") {
                    Task { await viewModel.selectCategory(targetCategory) }
                }
                .buttonStyle(.plain)
                .font(.subheadline.weight(.medium))
                .foregroundStyle(Color.accentColor)
            }
        }
        .padding(.horizontal, Self.horizontalInset)
    }

    private var topArtistsSection: some View {
        VStack(alignment: .leading, spacing: 14) {
            topSectionHeader(title: "Artists", targetCategory: .artists)
            ScrollView(.horizontal, showsIndicators: false) {
                LazyHStack(spacing: 16) {
                    ForEach(viewModel.snapshot.topArtists, id: \.artistId) { artist in
                        ArtistAvatarCard(
                            artist: artist,
                            avatarSize: 96,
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

    private var topAlbumsSection: some View {
        VStack(alignment: .leading, spacing: 14) {
            topSectionHeader(title: "Albums", targetCategory: .albums)
            ScrollView(.horizontal, showsIndicators: false) {
                LazyHStack(alignment: .top, spacing: 18) {
                    ForEach(viewModel.snapshot.topAlbums, id: \.albumId) { album in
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

    private var topTracksSection: some View {
        VStack(alignment: .leading, spacing: 14) {
            topSectionHeader(title: "Tracks", targetCategory: .tracks)
            LazyVGrid(columns: topTrackGridColumns, spacing: 4) {
                ForEach(viewModel.snapshot.topTracks, id: \.trackId) { track in
                    TrackRowView(
                        track: track,
                        style: .artist,
                        isCurrentTrack: playbackStore.trackId == track.trackId,
                        isPlaying: playbackStore.isPlaying,
                        shareURL: { viewModel.trackShareURL(track.trackId) },
                        onPlay: { viewModel.playTopTrack(track.trackId) },
                        onPlayNext: { Task { await viewModel.playTopTrackNext(track.trackId) } },
                        onPlayLast: { Task { await viewModel.playTopTrackLast(track.trackId) } },
                        onSelectArtist: onSelectArtist,
                        onSelectAlbum: onSelectAlbum,
                        onShare: { viewModel.shareURLWithPicker(viewModel.trackShareURL(track.trackId)) },
                        onCopyLink: { viewModel.copyLink(viewModel.trackShareURL(track.trackId)) },
                        onOpenInBrowser: { viewModel.openInBrowser(viewModel.trackShareURL(track.trackId)) }
                    )
                }
            }
            .padding(.horizontal, Self.horizontalInset)
        }
    }

    private var topPlaylistsSection: some View {
        VStack(alignment: .leading, spacing: 14) {
            topSectionHeader(title: "Playlists", targetCategory: .playlists)
            ScrollView(.horizontal, showsIndicators: false) {
                LazyHStack(alignment: .top, spacing: 18) {
                    ForEach(viewModel.snapshot.topPlaylists, id: \.playlistId) { playlist in
                        playlistCard(playlist)
                            .frame(width: 176)
                    }
                }
                .padding(.horizontal, Self.horizontalInset)
                .padding(.vertical, 2)
            }
            .scrollClipDisabled()
        }
    }

    private var topUsersSection: some View {
        VStack(alignment: .leading, spacing: 14) {
            topSectionHeader(title: "Profiles", targetCategory: .profiles)
            ScrollView(.horizontal, showsIndicators: false) {
                LazyHStack(spacing: 16) {
                    ForEach(viewModel.snapshot.topUsers, id: \.userId) { user in
                        UserAvatarCard(
                            user: user,
                            avatarSize: 96,
                            onSelect: onSelectUser.map { handler in { handler(user.userId) } },
                            menuEntries: { userMenuEntries(for: user) }
                        )
                    }
                }
                .padding(.horizontal, Self.horizontalInset)
                .padding(.vertical, 2)
            }
            .scrollClipDisabled()
        }
    }

    private var similarQueriesSection: some View {
        VStack(alignment: .leading, spacing: 14) {
            topSectionHeader(title: "Related Searches", targetCategory: nil)
            WrappingChipLayout(horizontalSpacing: 8, verticalSpacing: 8) {
                ForEach(viewModel.snapshot.similarQueries, id: \.self) { query in
                    Button {
                        onSelectQuery?(query)
                    } label: {
                        Label(query, systemImage: "magnifyingglass")
                            .font(.system(size: 13, weight: .medium))
                            .padding(.horizontal, 12)
                            .padding(.vertical, 6)
                    }
                    .buttonBorderShape(.capsule)
                    .buttonStyle(.glass)
                }
            }
            .padding(.horizontal, Self.horizontalInset)
        }
    }

    // MARK: - Per-Category Grids & Lists

    private var artistsGrid: some View {
        LazyVGrid(columns: circleGridColumns, spacing: 20) {
            ForEach(viewModel.snapshot.artists, id: \.artistId) { artist in
                ArtistAvatarCard(
                    artist: artist,
                    avatarSize: 112,
                    onSelect: onSelectArtist.map { handler in { handler(artist.artistId) } },
                    menuEntries: { artistMenuEntries(for: artist) }
                )
            }
        }
        .padding(.horizontal, Self.horizontalInset)
    }

    private var albumsGrid: some View {
        LazyVGrid(columns: squareGridColumns, spacing: 22) {
            ForEach(viewModel.snapshot.albums, id: \.albumId) { album in
                albumCard(album)
            }
        }
        .padding(.horizontal, Self.horizontalInset)
    }

    private var tracksList: some View {
        LazyVStack(spacing: 1) {
            ForEach(viewModel.snapshot.tracks, id: \.trackId) { track in
                TrackRowView(
                    track: track,
                    style: .playlist(showsAlbumColumn: showsAlbumColumn),
                    isCurrentTrack: playbackStore.trackId == track.trackId,
                    isPlaying: playbackStore.isPlaying,
                    shareURL: { viewModel.trackShareURL(track.trackId) },
                    onPlay: { viewModel.playTrack(track.trackId) },
                    onPlayNext: { Task { await viewModel.playTrackNext(track.trackId) } },
                    onPlayLast: { Task { await viewModel.playTrackLast(track.trackId) } },
                    onSelectArtist: onSelectArtist,
                    onSelectAlbum: onSelectAlbum,
                    onShare: { viewModel.shareURLWithPicker(viewModel.trackShareURL(track.trackId)) },
                    onCopyLink: { viewModel.copyLink(viewModel.trackShareURL(track.trackId)) },
                    onOpenInBrowser: { viewModel.openInBrowser(viewModel.trackShareURL(track.trackId)) }
                )
            }
        }
        .padding(.horizontal, Self.horizontalInset)
    }

    private var playlistsGrid: some View {
        LazyVGrid(columns: squareGridColumns, spacing: 22) {
            ForEach(viewModel.snapshot.playlists, id: \.playlistId) { playlist in
                playlistCard(playlist)
            }
        }
        .padding(.horizontal, Self.horizontalInset)
    }

    private var usersGrid: some View {
        LazyVGrid(columns: circleGridColumns, spacing: 20) {
            ForEach(viewModel.snapshot.users, id: \.userId) { user in
                UserAvatarCard(
                    user: user,
                    avatarSize: 112,
                    onSelect: onSelectUser.map { handler in { handler(user.userId) } },
                    menuEntries: { userMenuEntries(for: user) }
                )
            }
        }
        .padding(.horizontal, Self.horizontalInset)
    }

    private var loadMoreFooter: some View {
        HStack {
            Spacer()
            if viewModel.isCurrentCategoryLoading {
                HStack(spacing: 8) {
                    ProgressView()
                        .controlSize(.small)
                    Text("Loading more…")
                        .font(.subheadline)
                        .foregroundStyle(.secondary)
                }
                .padding(.vertical, 8)
            } else {
                Button {
                    Task { await viewModel.loadMore() }
                } label: {
                    Text("Load More")
                        .font(.subheadline.weight(.medium))
                        .padding(.horizontal, 12)
                        .padding(.vertical, 4)
                }
                .buttonBorderShape(.capsule)
                .buttonStyle(.glass)
            }
            Spacer()
        }
        .padding(.top, 4)
    }

    // MARK: - Cards & Context Menus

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
            RemoteImage(url: NeteaseImageURL.resized(album.artworkImageUrl, size: 480)) {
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

    private func playlistCard(_ playlist: PlaylistReference) -> some View {
        MediaDisplayCard(
            title: playlist.title,
            subtitle: playlist.creatorNickname,
            isPlayable: true,
            isPlayLoading: viewModel.playingCollectionId == playlist.playlistId,
            onTap: {
                if let onSelectPlaylist { onSelectPlaylist(playlist.playlistId) }
                else { Task { await viewModel.playPlaylist(playlist.playlistId) } }
            },
            onPlay: { Task { await viewModel.playPlaylist(playlist.playlistId) } }
        ) {
            RemoteImage(url: NeteaseImageURL.resized(playlist.coverImageUrl, size: 480)) {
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
            playlistMenuEntries(for: playlist)
        }
    }

    private func artistMenuEntries(for artist: ArtistReference) -> [NativeMenuEntry] {
        var entries: [NativeMenuEntry] = []
        let url = viewModel.artistShareURL(artist.artistId)
        if let url { entries.append(.share(url: url, subject: artist.name)) }
        entries.append(.item(title: "Copy Link", systemImage: "link") { viewModel.copyLink(url) })
        entries.append(.item(title: "Open in Browser", systemImage: "safari") { viewModel.openInBrowser(url) })
        return entries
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

    private func playlistMenuEntries(for playlist: PlaylistReference) -> [NativeMenuEntry] {
        var entries: [NativeMenuEntry] = [
            .item(title: "Play", systemImage: "play") {
                Task { await viewModel.playPlaylist(playlist.playlistId) }
            }
        ]
        if let onSelectUser, playlist.creatorId > 0, let creator = playlist.creatorNickname?.trimmingCharacters(in: .whitespacesAndNewlines), !creator.isEmpty {
            entries.append(.divider)
            entries.append(.item(title: "Go to \(creator)", systemImage: "person") {
                onSelectUser(playlist.creatorId)
            })
        }
        entries.append(.divider)
        let url = viewModel.playlistShareURL(playlist.playlistId)
        if let url { entries.append(.share(url: url, subject: playlist.title)) }
        entries.append(.item(title: "Copy Link", systemImage: "link") { viewModel.copyLink(url) })
        entries.append(.item(title: "Open in Browser", systemImage: "safari") { viewModel.openInBrowser(url) })
        return entries
    }

    private func userMenuEntries(for user: UserReference) -> [NativeMenuEntry] {
        var entries: [NativeMenuEntry] = []
        let url = viewModel.userShareURL(user.userId)
        if let url { entries.append(.share(url: url, subject: user.nickname)) }
        entries.append(.item(title: "Copy Link", systemImage: "link") { viewModel.copyLink(url) })
        entries.append(.item(title: "Open in Browser", systemImage: "safari") { viewModel.openInBrowser(url) })
        return entries
    }

    // MARK: - States

    private var loadingStateView: some View {
        VStack(spacing: 12) {
            ProgressView()
                .controlSize(.regular)
            Text("Searching for \"\(viewModel.keyword)\"…")
                .font(.subheadline)
                .foregroundStyle(.secondary)
        }
    }

    private var emptyStateView: some View {
        ContentUnavailableView.search(text: viewModel.keyword)
    }

    private var errorStateView: some View {
        ContentUnavailableView {
            Label("Search Failed", systemImage: "magnifyingglass")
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
