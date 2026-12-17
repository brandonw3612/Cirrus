import CirrusCore
import Foundation
import SwiftUI

struct ArtistDetailView: View {
    private static let horizontalInset: CGFloat = 32
    private static let topSongsRowCount = 5
    private static let topTrackItemWidth: CGFloat = 340
    private static let collapsedTopTrackCount = 10
    private static let shelfCollapseThreshold = 5

    @Environment(AccountStore.self) private var accountStore
    @Environment(PlaybackStore.self) private var playbackStore

    @State private var viewModel: ArtistDetailViewModel
    @State private var isHeaderCompact = false
    @State private var isTopSongsExpanded = false
    @State private var isAlbumsExpanded = false
    @State private var isSinglesExpanded = false
    @State private var isLiveExpanded = false
    @State private var isBioSheetPresented = false
    @State private var isBioHovered = false

    var onSelectAlbum: ((UInt64) -> Void)? = nil
    var onSelectArtist: ((UInt64) -> Void)? = nil

    private let expandedTrackGridColumns = [
        GridItem(.adaptive(minimum: 300, maximum: 500), spacing: 8, alignment: .leading)
    ]

    private let albumGridColumns = [
        GridItem(.adaptive(minimum: 160, maximum: 240), spacing: 16, alignment: .top)
    ]

    init(
        artistId: UInt64,
        onSelectAlbum: ((UInt64) -> Void)? = nil,
        onSelectArtist: ((UInt64) -> Void)? = nil
    ) {
        _viewModel = State(initialValue: ArtistDetailViewModel(artistId: artistId))
        self.onSelectAlbum = onSelectAlbum
        self.onSelectArtist = onSelectArtist
    }

    #if DEBUG
    init(
        previewViewModel: ArtistDetailViewModel,
        onSelectAlbum: ((UInt64) -> Void)? = nil,
        onSelectArtist: ((UInt64) -> Void)? = nil
    ) {
        _viewModel = State(initialValue: previewViewModel)
        self.onSelectAlbum = onSelectAlbum
        self.onSelectArtist = onSelectArtist
    }
    #endif

    var body: some View {
        Group {
            if let artist = viewModel.artist {
                artistScrollView(artist: artist)
            } else if viewModel.snapshot.isLoading {
                loadingStateView
            } else {
                errorStateView
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .navigationTitle(isHeaderCompact ? (viewModel.artist?.name ?? "") : "")
        .toolbar {
            ToolbarItem(placement: .primaryAction) {
                DetailToolbarActions(
                    isLoading: (viewModel.snapshot.isLoading || viewModel.snapshot.isLoadingAlbums) && viewModel.artist != nil,
                    loadingHelp: "Loading artist…",
                    showsPlay: isHeaderCompact && !viewModel.snapshot.topTracks.isEmpty,
                    playTitle: "Play Top Songs",
                    onPlay: { viewModel.playTopTracks() },
                    isRefreshDisabled: viewModel.snapshot.isLoading,
                    onRefresh: { Task { await viewModel.refresh() } },
                    shareURL: viewModel.artist != nil ? viewModel.artistShareURL : nil,
                    shareSubject: viewModel.artist?.name,
                    showsMenu: viewModel.artist != nil,
                    menuEntries: {
                        viewModel.artist.map(artistMenuEntries(for:)) ?? []
                    }
                )
            }
            .sharedBackgroundVisibility(.hidden)
        }
        .toastOverlay(message: viewModel.toastMessage)
        .sheet(isPresented: $isBioSheetPresented) {
            if let artist = viewModel.artist {
                DescriptionSheet(
                    title: artist.name,
                    content: viewModel.trimmedBiography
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

    // MARK: - Main Scroll View

    private func artistScrollView(artist: ArtistMetadata) -> some View {
        ScrollView(.vertical) {
            VStack(alignment: .leading, spacing: 28) {
                heroHeader(artist: artist)
                    .padding(.horizontal, Self.horizontalInset)

                Divider()
                    .opacity(0.55)
                    .padding(.horizontal, Self.horizontalInset)

                if !viewModel.snapshot.topTracks.isEmpty {
                    topSongsSection
                }

                if viewModel.hasAnyAlbums {
                    if !viewModel.snapshot.fullLengthAlbums.isEmpty {
                        albumSection(
                            title: "Albums",
                            albums: viewModel.snapshot.fullLengthAlbums,
                            isExpanded: $isAlbumsExpanded
                        )
                    }

                    if !viewModel.snapshot.singleAlbums.isEmpty {
                        albumSection(
                            title: "EPs & Singles",
                            albums: viewModel.snapshot.singleAlbums,
                            isExpanded: $isSinglesExpanded
                        )
                    }

                    if !viewModel.snapshot.liveAlbums.isEmpty {
                        albumSection(
                            title: "Live",
                            albums: viewModel.snapshot.liveAlbums,
                            isExpanded: $isLiveExpanded
                        )
                    }
                } else if viewModel.snapshot.isLoadingAlbums {
                    HStack(spacing: 10) {
                        ProgressView()
                            .controlSize(.small)
                        Text("Loading discography…")
                            .font(.subheadline)
                            .foregroundStyle(.secondary)
                    }
                    .frame(maxWidth: .infinity, alignment: .center)
                    .padding(.vertical, 24)
                    .padding(.horizontal, Self.horizontalInset)
                }

                if !viewModel.snapshot.similarArtists.isEmpty {
                    similarArtistsSection
                }

                if !viewModel.trimmedBiography.isEmpty {
                    biographySection(artist: artist)
                        .padding(.horizontal, Self.horizontalInset)
                }
            }
            .padding(.top, 32)
            .padding(.bottom, 92)
        }
        .background(alignment: .top) {
            ambientHeaderBackdrop(for: artist)
        }
        .onScrollGeometryChange(for: Bool.self) { geometry in
            let offsetY = geometry.contentOffset.y + geometry.contentInsets.top
            return offsetY > 260
        } action: { _, shouldBeCompact in
            if shouldBeCompact != isHeaderCompact {
                withAnimation(.easeInOut(duration: 0.2)) {
                    isHeaderCompact = shouldBeCompact
                }
            }
        }
    }

    // MARK: - Hero Header

    private func heroHeader(artist: ArtistMetadata) -> some View {
        VStack(alignment: .center, spacing: 14) {
            artistPortrait(
                url: NeteaseImageURL.resized(artist.squaredAvatarImageUrl ?? artist.avatarImageUrl, size: 480),
                size: 168
            )
            .shadow(color: .black.opacity(0.16), radius: 14, y: 6)

            VStack(alignment: .center, spacing: 10) {
                VStack(alignment: .center, spacing: 4) {
                    Text(artist.name)
                        .font(.system(size: 30, weight: .bold))
                        .foregroundStyle(.primary)
                        .lineLimit(2)
                        .multilineTextAlignment(.center)
                        .textSelection(.enabled)

                    if let subtitle = viewModel.aliasSubtitle {
                        Text(subtitle)
                            .font(.system(size: 14))
                            .foregroundStyle(.secondary)
                            .lineLimit(1)
                            .truncationMode(.tail)
                            .multilineTextAlignment(.center)
                    }
                }

                if artist.trackCount > 0 || artist.albumCount > 0 {
                    artistStatsRow(artist: artist)
                }

                heroActionButtons(artist: artist)
                    .padding(.top, 4)
            }
        }
        .frame(maxWidth: .infinity, alignment: .center)
    }

    private func artistPortrait(url: URL?, size: CGFloat) -> some View {
        RemoteImage(url: url, maxPixelSize: size * 2) {
            ZStack {
                Color.secondary.opacity(0.16)
                Image(systemName: "music.microphone")
                    .font(.system(size: size * 0.36))
                    .foregroundStyle(.secondary.opacity(0.65))
            }
        }
        .frame(width: size, height: size)
        .clipShape(.circle)
        .overlay {
            Circle()
                .strokeBorder(.primary.opacity(0.1), lineWidth: 0.75)
        }
    }

    private func artistStatsRow(artist: ArtistMetadata) -> some View {
        HStack(spacing: 14) {
            if artist.trackCount > 0 {
                statBadge(count: Int64(artist.trackCount), label: artist.trackCount == 1 ? "Song" : "Songs")
            }

            if artist.trackCount > 0 && artist.albumCount > 0 {
                Circle()
                    .fill(.tertiary)
                    .frame(width: 3, height: 3)
            }

            if artist.albumCount > 0 {
                statBadge(count: Int64(artist.albumCount), label: artist.albumCount == 1 ? "Album" : "Albums")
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

    private func heroActionButtons(artist: ArtistMetadata) -> some View {
        HStack(spacing: 8) {
            Button {
                viewModel.playTopTracks()
            } label: {
                Label("Play", systemImage: "play.fill")
                    .labelIconToTitleSpacing(8)
                    .font(.body)
                    .padding(4)
            }
            .buttonStyle(.glassProminent)
            .buttonBorderShape(.capsule)
            .disabled(viewModel.snapshot.topTracks.isEmpty)

            if viewModel.snapshot.isFollowable {
                Button {
                    Task { await viewModel.toggleFollow() }
                } label: {
                    HStack(spacing: 8) {
                        if viewModel.isUpdatingFollow {
                            ProgressView()
                                .controlSize(.small)
                        } else {
                            Image(systemName: viewModel.snapshot.isFollowing ? "checkmark" : "plus")
                                .font(.body)
                        }
                        Text(viewModel.snapshot.isFollowing ? "Following" : "Follow")
                            .font(.body)
                    }
                    .padding(4)
                }
                .buttonStyle(.glass)
                .buttonBorderShape(.capsule)
                .disabled(viewModel.isUpdatingFollow)
            }
        }
    }

    private func artistMenuEntries(for artist: ArtistMetadata) -> [NativeMenuEntry] {
        [
            .item(title: "Copy Link", systemImage: "link") {
                viewModel.copyArtistLink()
            },
            .item(title: "Open in Browser", systemImage: "safari") {
                viewModel.openArtistInBrowser()
            }
        ]
    }

    @ViewBuilder
    private func ambientHeaderBackdrop(for artist: ArtistMetadata) -> some View {
        if let backdropURL = NeteaseImageURL.resized(artist.avatarImageUrl ?? artist.squaredAvatarImageUrl, size: 80) {
            RemoteImage(url: backdropURL, maxPixelSize: 80) {
                Color.clear
            }
            .frame(maxWidth: .infinity)
            .frame(height: 360)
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
            .ignoresSafeArea(edges: [.top, .horizontal])
            .allowsHitTesting(false)
        }
    }

    // MARK: - Top Songs

    private var topSongsSection: some View {
        let allTracks = viewModel.snapshot.topTracks
        let canExpand = allTracks.count > Self.collapsedTopTrackCount
        let rowCount = min(allTracks.count, Self.topSongsRowCount)
        let rows = Array(
            repeating: GridItem(.fixed(TrackRowStyle.artist.rowHeight), spacing: 1, alignment: .leading),
            count: rowCount
        )

        return VStack(alignment: .leading, spacing: 14) {
            HStack(alignment: .firstTextBaseline) {
                sectionHeader(title: "Top Songs", count: allTracks.count)

                Spacer()

                if canExpand {
                    Button(isTopSongsExpanded ? "Show Less" : "See All") {
                        withAnimation(.snappy(duration: 0.22)) {
                            isTopSongsExpanded.toggle()
                        }
                    }
                    .buttonStyle(.plain)
                    .font(.subheadline.weight(.medium))
                    .foregroundStyle(Color.accentColor)
                }
            }
            .padding(.horizontal, Self.horizontalInset)

            if isTopSongsExpanded {
                LazyVGrid(columns: expandedTrackGridColumns, spacing: 1) {
                    ForEach(allTracks, id: \.trackId) { track in
                        topTrackRow(track)
                    }
                }
                .padding(.horizontal, Self.horizontalInset)
            } else {
                ScrollView(.horizontal, showsIndicators: false) {
                    LazyHGrid(rows: rows, alignment: .top, spacing: 14) {
                        ForEach(allTracks, id: \.trackId) { track in
                            topTrackRow(track)
                                .frame(width: Self.topTrackItemWidth)
                        }
                    }
                    .padding(.horizontal, Self.horizontalInset)
                    .padding(.vertical, 2)
                }
                .scrollClipDisabled()
            }
        }
    }

    private func topTrackRow(_ track: TrackItem) -> some View {
        TrackRowView(
            track: track,
            style: .artist,
            isCurrentTrack: playbackStore.trackId == track.trackId,
            isPlaying: playbackStore.isPlaying,
            shareURL: {
                viewModel.trackShareURL(for: track.trackId)
            },
            onPlay: {
                viewModel.playFromTopTrack(track.trackId)
            },
            onPlayNext: {
                Task { await viewModel.playNext(track.trackId) }
            },
            onPlayLast: {
                Task { await viewModel.playLast(track.trackId) }
            },
            onSelectAlbum: onSelectAlbum,
            onShare: {
                viewModel.shareTrack(track.trackId)
            },
            onCopyLink: {
                viewModel.copyTrackLink(track.trackId)
            },
            onOpenInBrowser: {
                viewModel.openTrackInBrowser(track.trackId)
            }
        )
    }

    // MARK: - Discography Sections

    private func albumSection(
        title: String,
        albums: [AlbumReference],
        isExpanded: Binding<Bool>
    ) -> some View {
        let canExpand = albums.count > Self.shelfCollapseThreshold

        return VStack(alignment: .leading, spacing: 14) {
            HStack(alignment: .firstTextBaseline) {
                sectionHeader(title: title, count: albums.count)

                Spacer()

                if canExpand {
                    Button(isExpanded.wrappedValue ? "Show Less" : "See All") {
                        withAnimation(.snappy(duration: 0.22)) {
                            isExpanded.wrappedValue.toggle()
                        }
                    }
                    .buttonStyle(.plain)
                    .font(.subheadline.weight(.medium))
                    .foregroundStyle(Color.accentColor)
                }
            }
            .padding(.horizontal, Self.horizontalInset)

            if isExpanded.wrappedValue {
                LazyVGrid(columns: albumGridColumns, spacing: 22) {
                    ForEach(albums, id: \.albumId) { album in
                        albumCard(album)
                    }
                }
                .padding(.horizontal, Self.horizontalInset)
            } else {
                ScrollView(.horizontal, showsIndicators: false) {
                    LazyHStack(alignment: .top, spacing: 18) {
                        ForEach(albums, id: \.albumId) { album in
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
    }

    private func albumCard(_ album: AlbumReference) -> some View {
        let isPlayingThis = viewModel.playingAlbumId == album.albumId
        let shareURL = viewModel.albumShareURL(for: album.albumId)
        let subtitle: String? = album.publishYear > 0 ? String(album.publishYear) : nil

        return MediaDisplayCard(
            title: album.title,
            subtitle: subtitle,
            isExplicit: album.isExplicit,
            isPlayable: true,
            isPlayLoading: isPlayingThis,
            onTap: {
                if let onSelectAlbum {
                    onSelectAlbum(album.albumId)
                } else {
                    Task { await viewModel.playAlbum(album) }
                }
            },
            onPlay: {
                Task { await viewModel.playAlbum(album) }
            }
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
            var entries: [NativeMenuEntry] = [
                .item(title: "Play", systemImage: "play") {
                    Task { await viewModel.playAlbum(album) }
                },
                .divider
            ]

            if let shareURL {
                entries.append(.share(url: shareURL, subject: album.title))
            }

            entries.append(.item(title: "Copy Link", systemImage: "link") {
                viewModel.copyAlbumLink(album.albumId)
            })

            entries.append(.item(title: "Open in Browser", systemImage: "safari") {
                viewModel.openAlbumInBrowser(album.albumId)
            })

            return entries
        }
    }

    // MARK: - Similar Artists

    private var similarArtistsSection: some View {
        VStack(alignment: .leading, spacing: 14) {
            sectionHeader(title: "Similar Artists")
                .padding(.horizontal, Self.horizontalInset)

            ScrollView(.horizontal, showsIndicators: false) {
                LazyHStack(spacing: 16) {
                    ForEach(viewModel.snapshot.similarArtists, id: \.artistId) { similar in
                        ArtistAvatarCard(
                            artist: similar,
                            avatarSize: 96,
                            onSelect: onSelectArtist.map { handler in
                                { handler(similar.artistId) }
                            },
                            menuEntries: {
                                similarArtistMenuEntries(for: similar)
                            }
                        )
                    }
                }
                .padding(.horizontal, Self.horizontalInset)
                .padding(.vertical, 2)
            }
            .scrollClipDisabled()
        }
    }

    private func similarArtistMenuEntries(for artist: ArtistReference) -> [NativeMenuEntry] {
        var entries: [NativeMenuEntry] = []
        if let url = viewModel.otherArtistShareURL(for: artist.artistId) {
            entries.append(.share(url: url, subject: artist.name))
        }
        entries.append(.item(title: "Copy Link", systemImage: "link") {
            viewModel.copyOtherArtistLink(artist.artistId)
        })
        entries.append(.item(title: "Open in Browser", systemImage: "safari") {
            viewModel.openOtherArtistInBrowser(artist.artistId)
        })
        return entries
    }

    // MARK: - Biography

    private func biographySection(artist: ArtistMetadata) -> some View {
        VStack(alignment: .leading, spacing: 12) {
            sectionHeader(title: "About \(artist.name)")

            Button {
                isBioSheetPresented = true
            } label: {
                VStack(alignment: .leading, spacing: 8) {
                    Text(viewModel.trimmedBiography)
                        .font(.system(size: 13.5))
                        .foregroundStyle(.secondary)
                        .lineSpacing(3)
                        .lineLimit(4)
                        .multilineTextAlignment(.leading)
                        .frame(maxWidth: .infinity, alignment: .leading)

                    Text("Read More")
                        .font(.caption.weight(.semibold))
                        .foregroundStyle(Color.accentColor)
                }
                .padding(16)
                .background(
                    RoundedRectangle(cornerRadius: 12, style: .continuous)
                        .fill(.primary.opacity(isBioHovered ? 0.065 : 0.04))
                )
                .overlay {
                    RoundedRectangle(cornerRadius: 12, style: .continuous)
                        .strokeBorder(.primary.opacity(isBioHovered ? 0.12 : 0.06), lineWidth: 0.75)
                }
            }
            .buttonStyle(.plain)
            .onHover { isBioHovered = $0 }
        }
    }

    // MARK: - Helpers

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

    // MARK: - Loading & Error States

    private var loadingStateView: some View {
        VStack(spacing: 12) {
            ProgressView()
                .controlSize(.regular)
            Text("Loading artist…")
                .font(.subheadline)
                .foregroundStyle(.secondary)
        }
    }

    private var errorStateView: some View {
        ContentUnavailableView {
            Label("Unable to Load Artist", systemImage: "music.microphone")
        } description: {
            Text(viewModel.snapshot.errorMessage ?? "Please check your network connection and try again.")
        } actions: {
            Button {
                Task { await viewModel.refresh() }
            } label: {
                Label("Try Again", systemImage: "arrow.clockwise")
                    .labelIconToTitleSpacing(8)
                    .font(.body)
                    .padding(4)
            }
            .buttonBorderShape(.capsule)
            .buttonStyle(.glassProminent)
        }
    }
}
