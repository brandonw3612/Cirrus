import CirrusCore
import Foundation
import SwiftUI

struct AlbumDetailView: View {
    @Environment(AccountStore.self) private var accountStore
    @Environment(PlaybackStore.self) private var playbackStore

    @State private var viewModel: AlbumDetailViewModel
    @State private var searchText = ""
    @State private var isHeaderCompact = false
    @State private var isDescriptionSheetPresented = false
    @State private var isDescriptionHovered = false
    @State private var isArtistsHovered = false
    @State private var isUnsubscribeAlertPresented = false

    var onSelectArtist: ((UInt64) -> Void)? = nil

    init(
        albumId: UInt64,
        onSelectArtist: ((UInt64) -> Void)? = nil
    ) {
        _viewModel = State(initialValue: AlbumDetailViewModel(albumId: albumId))
        self.onSelectArtist = onSelectArtist
    }

    #if DEBUG
    init(
        previewViewModel: AlbumDetailViewModel,
        onSelectArtist: ((UInt64) -> Void)? = nil
    ) {
        _viewModel = State(initialValue: previewViewModel)
        self.onSelectArtist = onSelectArtist
    }
    #endif

    private var displayedDiscs: [AlbumDiscGroup] {
        viewModel.filteredDiscs(matching: searchText)
    }

    var body: some View {
        Group {
            if let album = viewModel.album {
                albumScrollView(album: album)
            } else if viewModel.snapshot.isLoading {
                loadingStateView
            } else {
                errorStateView
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .navigationTitle(isHeaderCompact ? (viewModel.album?.title ?? "") : "")
        .searchable(text: $searchText, placement: .toolbar, prompt: "Filter tracks")
        .toolbar {
            ToolbarItem(placement: .primaryAction) {
                DetailToolbarActions(
                    isLoading: (viewModel.snapshot.isLoading || viewModel.snapshot.isLoadingTracks) && viewModel.album != nil,
                    loadingHelp: "Loading album…",
                    showsPlay: isHeaderCompact && viewModel.hasTracks,
                    playTitle: "Play All",
                    onPlay: { viewModel.playAll() },
                    isRefreshDisabled: viewModel.snapshot.isLoading,
                    onRefresh: { Task { await viewModel.refresh() } },
                    shareURL: viewModel.album != nil ? viewModel.albumShareURL : nil,
                    shareSubject: viewModel.album?.title,
                    showsMenu: viewModel.album != nil,
                    menuEntries: {
                        viewModel.album.map(albumMenuEntries(for:)) ?? []
                    }
                )
            }
            .sharedBackgroundVisibility(.hidden)
        }
        .toastOverlay(message: viewModel.toastMessage)
        .sheet(isPresented: $isDescriptionSheetPresented) {
            if let album = viewModel.album {
                DescriptionSheet(
                    title: album.title,
                    subtitle: album.displayArtist.isEmpty ? nil : album.displayArtist,
                    content: album.description?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
                )
            }
        }
        .alert("Remove from Library", isPresented: $isUnsubscribeAlertPresented) {
            Button("Remove", role: .destructive) {
                Task { await viewModel.setSubscription(false) }
            }
            Button("Cancel", role: .cancel) {}
        } message: {
            Text("Are you sure you want to remove album \"\(viewModel.album?.title ?? "")\" from your library?")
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

    private func albumScrollView(album: AlbumMetadata) -> some View {
        ScrollView(.vertical) {
            VStack(alignment: .leading, spacing: 24) {
                heroHeader(album: album)
                    .padding(.horizontal, 32)
                trackListBody
                    .padding(.horizontal, 32)
                footerSection(album: album)
            }
            .padding(.top, 32)
            .padding(.bottom, 92)
        }
        .background(alignment: .top) {
            ambientHeaderBackdrop(for: album)
        }
        .onScrollGeometryChange(for: Bool.self) { geometry in
            let offsetY = geometry.contentOffset.y + geometry.contentInsets.top
            return offsetY > 210
        } action: { _, shouldBeCompact in
            if shouldBeCompact != isHeaderCompact {
                withAnimation(.easeInOut(duration: 0.2)) {
                    isHeaderCompact = shouldBeCompact
                }
            }
        }
    }

    // MARK: - Hero Header

    private func heroHeader(album: AlbumMetadata) -> some View {
        HStack(alignment: .center, spacing: 24) {
            RemoteImage(url: NeteaseImageURL.resized(album.artworkImageUrl, size: 480)) {
                ZStack {
                    Color.secondary.opacity(0.14)
                    Image(systemName: "square.stack")
                        .font(.system(size: 48, weight: .medium))
                        .foregroundStyle(.secondary.opacity(0.6))
                }
            }
            .frame(width: 240, height: 240)
            .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
            .overlay {
                RoundedRectangle(cornerRadius: 12, style: .continuous)
                    .strokeBorder(.primary.opacity(0.1), lineWidth: 0.75)
            }
            .shadow(color: .black.opacity(0.18), radius: 16, y: 8)

            VStack(alignment: .leading, spacing: 10) {
                HStack(alignment: .firstTextBaseline, spacing: 8) {
                    Text(album.title)
                        .font(.system(size: 26, weight: .bold))
                        .foregroundStyle(.primary)
                        .lineLimit(2)
                        .textSelection(.enabled)

                    if album.isExplicit {
                        Image(systemName: "e.square.fill")
                            .font(.system(size: 14))
                            .foregroundStyle(.secondary)
                            .help("Explicit")
                    }
                }

                artistsHeaderControl(for: album)

                metadataSummaryRow(album: album)

                let trimmedDescription = album.description?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
                if !trimmedDescription.isEmpty {
                    Button {
                        isDescriptionSheetPresented = true
                    } label: {
                        Text(trimmedDescription.collapsingLineBreaks)
                            .font(.system(size: 13))
                            .foregroundStyle(.secondary)
                            .lineLimit(3)
                            .multilineTextAlignment(.leading)
                            .padding(.horizontal, 6)
                            .padding(.vertical, 4)
                            .background(
                                RoundedRectangle(cornerRadius: 6, style: .continuous)
                                    .fill(.primary.opacity(isDescriptionHovered ? 0.06 : 0))
                            )
                    }
                    .buttonStyle(.plain)
                    .padding(.horizontal, -6)
                    .onHover { isDescriptionHovered = $0 }
                }

                heroActionButtons(album: album)
                    .padding(.top, 4)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
        }
    }

    @ViewBuilder
    private func artistsHeaderControl(for album: AlbumMetadata) -> some View {
        let navigableArtists = album.artists.filter { $0.artistId > 0 }
        if let onSelectArtist, navigableArtists.count == 1, let single = navigableArtists.first {
            Button {
                onSelectArtist(single.artistId)
            } label: {
                Text(album.displayArtist)
                    .font(.system(size: 18, weight: .medium))
                    .foregroundStyle(isArtistsHovered ? Color.accentColor : Color.accentColor.opacity(0.9))
                    .underline(isArtistsHovered)
                    .lineLimit(1)
                    .padding(.horizontal, 4)
                    .padding(.vertical, 2)
                    .background(
                        RoundedRectangle(cornerRadius: 6, style: .continuous)
                            .fill(.primary.opacity(isArtistsHovered ? 0.06 : 0))
                    )
            }
            .buttonStyle(.plain)
            .padding(.horizontal, -4)
            .onHover { isArtistsHovered = $0 }
        } else if let onSelectArtist, navigableArtists.count > 1 {
            NativeMenuButton(entries: {
                navigableArtists.map { artist in
                    .item(title: artist.name, systemImage: "music.microphone") {
                        onSelectArtist(artist.artistId)
                    }
                }
            }) {
                HStack(spacing: 4) {
                    Text(album.displayArtist)
                        .font(.system(size: 18, weight: .medium))
                        .foregroundStyle(isArtistsHovered ? Color.accentColor : Color.accentColor.opacity(0.9))
                        .underline(isArtistsHovered)
                        .lineLimit(1)
                    Image(systemName: "chevron.down")
                        .font(.system(size: 10, weight: .semibold))
                        .foregroundStyle(.secondary)
                }
                .padding(.horizontal, 4)
                .padding(.vertical, 2)
                .background(
                    RoundedRectangle(cornerRadius: 6, style: .continuous)
                        .fill(.primary.opacity(isArtistsHovered ? 0.06 : 0))
                )
            }
            .buttonStyle(.plain)
            .padding(.horizontal, -4)
            .onHover { isArtistsHovered = $0 }
        } else {
            Text(album.displayArtist)
                .font(.system(size: 18, weight: .medium))
                .foregroundStyle(.secondary)
                .lineLimit(1)
        }
    }

    private func metadataSummaryRow(album: AlbumMetadata) -> some View {
        HStack(spacing: 8) {
            if album.publishYear > 0 {
                Text(String(album.publishYear))
                    .font(.system(size: 12.5).monospacedDigit())
                    .foregroundStyle(.secondary)
            }
        }
    }

    private func heroActionButtons(album: AlbumMetadata) -> some View {
        HStack(spacing: 8) {
            Button {
                viewModel.playAll()
            } label: {
                Label("Play", systemImage: "play.fill")
                    .labelIconToTitleSpacing(8)
                    .font(.body)
                    .padding(4)
            }
            .buttonStyle(.glassProminent)
            .buttonBorderShape(.capsule)
            .disabled(!viewModel.hasTracks)

            if viewModel.snapshot.isSubscribable {
                Button {
                    Task { await viewModel.setSubscription(true) }
                } label: {
                    HStack(spacing: 8) {
                        if viewModel.isUpdatingSubscription {
                            ProgressView()
                                .controlSize(.small)
                        } else {
                            Image(systemName: "plus")
                                .font(.body)
                        }
                        Text("Add to Library")
                            .font(.body)
                    }
                    .padding(4)
                }
                .buttonStyle(.glass)
                .buttonBorderShape(.capsule)
                .disabled(viewModel.isUpdatingSubscription)
            } else if viewModel.snapshot.isSubscribed {
                Button {
                    isUnsubscribeAlertPresented = true
                } label: {
                    HStack(spacing: 8) {
                        if viewModel.isUpdatingSubscription {
                            ProgressView()
                                .controlSize(.small)
                        } else {
                            Image(systemName: "checkmark")
                                .font(.body)
                        }
                        Text("In Library")
                            .font(.body)
                    }
                    .padding(4)
                }
                .buttonStyle(.glass)
                .buttonBorderShape(.capsule)
                .disabled(viewModel.isUpdatingSubscription)
            }
        }
    }

    private func albumMenuEntries(for album: AlbumMetadata) -> [NativeMenuEntry] {
        [
            .item(title: String(localized: "Copy Link"), systemImage: "link") {
                viewModel.copyAlbumLink()
            },
            .item(title: String(localized: "Open in Browser"), systemImage: "safari") {
                viewModel.openAlbumInBrowser()
            }
        ]
    }

    @ViewBuilder
    private func ambientHeaderBackdrop(for album: AlbumMetadata) -> some View {
        if let backdropURL = NeteaseImageURL.resized(album.artworkImageUrl, size: 80) {
            RemoteImage(url: backdropURL, maxPixelSize: 80) {
                Color.clear
            }
            .frame(maxWidth: .infinity)
            .frame(height: 300)
            .blur(radius: 48)
            .opacity(0.16)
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

    // MARK: - Track List

    @ViewBuilder
    private var trackListBody: some View {
        let discs = displayedDiscs
        if !discs.isEmpty {
            LazyVStack(alignment: .leading, spacing: 1) {
                ForEach(Array(discs.enumerated()), id: \.offset) { discIndex, disc in
                    if viewModel.snapshot.isMultiDisc {
                        HStack(spacing: 8) {
                            Image(systemName: "opticaldisc")
                                .font(.system(size: 16, weight: .medium))
                                .foregroundStyle(.secondary)
                            Text(viewModel.formattedDiscTitle(for: disc, fallbackIndex: discIndex + 1))
                                .font(.title3.weight(.semibold))
                                .foregroundStyle(.primary)
                        }
                        .padding(.horizontal, 12)
                        .padding(.top, discIndex == 0 ? 4 : 18)
                        .padding(.bottom, 8)
                    }

                    ForEach(disc.tracks, id: \.trackId) { track in
                        TrackRowView(
                            albumTrack: track,
                            showsArtists: viewModel.showsArtists(for: track),
                            isCurrentTrack: playbackStore.trackId == track.trackId,
                            isPlaying: playbackStore.isPlaying,
                            shareURL: {
                                viewModel.trackShareURL(for: track.trackId)
                            },
                            onPlay: {
                                viewModel.playFromTrack(track.trackId)
                            },
                            onPlayNext: {
                                Task { await viewModel.playNext(track.trackId) }
                            },
                            onPlayLast: {
                                Task { await viewModel.playLast(track.trackId) }
                            },
                            onSelectArtist: onSelectArtist,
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
                }
            }
        } else if viewModel.snapshot.isLoadingTracks || viewModel.snapshot.isLoading {
            HStack(spacing: 10) {
                ProgressView()
                    .controlSize(.small)
                Text("Loading tracks…")
                    .font(.subheadline)
                    .foregroundStyle(.secondary)
            }
            .frame(maxWidth: .infinity, alignment: .center)
            .padding(.vertical, 48)
        } else if !searchText.isEmpty {
            ContentUnavailableView.search(text: searchText)
                .padding(.vertical, 36)
        } else {
            ContentUnavailableView(
                "No Songs",
                systemImage: "music.note",
                description: Text("This album doesn't contain any playable tracks.")
            )
            .padding(.vertical, 36)
        }
    }

    // MARK: - Footer

    private func footerSection(album: AlbumMetadata) -> some View {
        VStack(alignment: .leading, spacing: 24) {
            if viewModel.hasTracks || viewModel.releaseDateLabel != nil || viewModel.copyrightLabel != nil {
                VStack(alignment: .leading, spacing: 4) {
                    if viewModel.hasTracks {
                        let count = album.trackCount > 0 ? Int(album.trackCount) : viewModel.totalTrackCount
                        let duration = DurationFormatter.playlistSummary(
                            milliseconds: viewModel.snapshot.totalDurationMilliseconds
                        )
                        Text("\(count) songs, \(duration)")
                            .font(.system(size: 12.5))
                            .foregroundStyle(.secondary)
                    }

                    if let releaseDate = viewModel.releaseDateLabel {
                        Text(releaseDate)
                            .font(.system(size: 12.5))
                            .foregroundStyle(.secondary)
                    }

                    if let copyright = viewModel.copyrightLabel {
                        Text(copyright)
                            .font(.system(size: 12))
                            .foregroundStyle(.tertiary)
                    }
                }
                .padding(.horizontal, 44)
                .padding(.top, 4)
            }

            if !viewModel.snapshot.featuredArtists.isEmpty {
                VStack(alignment: .leading, spacing: 14) {
                    Text("Featured Artists")
                        .font(.title3.weight(.semibold))
                        .foregroundStyle(.primary)
                        .padding(.horizontal, 36)

                    ScrollView(.horizontal, showsIndicators: false) {
                        LazyHStack(spacing: 16) {
                            ForEach(viewModel.snapshot.featuredArtists, id: \.artistId) { artist in
                                ArtistAvatarCard(
                                    artist: artist,
                                    avatarSize: 88,
                                    onSelect: onSelectArtist.map { handler in
                                        { handler(artist.artistId) }
                                    },
                                    menuEntries: {
                                        artistMenuEntries(for: artist)
                                    }
                                )
                            }
                        }
                        .padding(.horizontal, 36)
                        .padding(.vertical, 2)
                    }
                    .scrollClipDisabled()
                }
            }
        }
    }

    private func artistMenuEntries(for artist: ArtistReference) -> [NativeMenuEntry] {
        var entries: [NativeMenuEntry] = []
        if let url = viewModel.artistShareURL(for: artist.artistId) {
            entries.append(.share(url: url, subject: artist.name))
        }
        entries.append(.item(title: String(localized: "Copy Link"), systemImage: "link") {
            viewModel.copyArtistLink(artist.artistId)
        })
        entries.append(.item(title: String(localized: "Open in Browser"), systemImage: "safari") {
            viewModel.openArtistInBrowser(artist.artistId)
        })
        return entries
    }

    // MARK: - Loading & Error States

    private var loadingStateView: some View {
        VStack(spacing: 12) {
            ProgressView()
                .controlSize(.regular)
            Text("Loading album…")
                .font(.subheadline)
                .foregroundStyle(.secondary)
        }
    }

    private var errorStateView: some View {
        ContentUnavailableView {
            Label("Unable to Load Album", systemImage: "square.stack")
        } description: {
            Text(viewModel.snapshot.errorMessage ?? String(localized: "Please check your network connection and try again."))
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
