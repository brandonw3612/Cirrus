import CirrusCore
import Foundation
import SwiftUI

struct PlaylistDetailView: View {
    @Environment(AccountStore.self) private var accountStore
    @Environment(PlaybackStore.self) private var playbackStore

    @State private var viewModel: PlaylistDetailViewModel
    @State private var searchText = ""
    @State private var isHeaderCompact = false
    @State private var isDescriptionSheetPresented = false
    @State private var isDescriptionHovered = false
    @State private var isCreatorHovered = false
    @State private var isUnsubscribeAlertPresented = false
    @State private var showsAlbumColumn = true

    var onSelectCreator: ((UInt64) -> Void)? = nil
    var onSelectArtist: ((UInt64) -> Void)? = nil
    var onSelectAlbum: ((UInt64) -> Void)? = nil

    init(
        playlistId: UInt64,
        onSelectCreator: ((UInt64) -> Void)? = nil,
        onSelectArtist: ((UInt64) -> Void)? = nil,
        onSelectAlbum: ((UInt64) -> Void)? = nil
    ) {
        _viewModel = State(initialValue: PlaylistDetailViewModel(playlistId: playlistId))
        self.onSelectCreator = onSelectCreator
        self.onSelectArtist = onSelectArtist
        self.onSelectAlbum = onSelectAlbum
    }

    #if DEBUG
    init(
        previewViewModel: PlaylistDetailViewModel,
        onSelectCreator: ((UInt64) -> Void)? = nil,
        onSelectArtist: ((UInt64) -> Void)? = nil,
        onSelectAlbum: ((UInt64) -> Void)? = nil
    ) {
        _viewModel = State(initialValue: previewViewModel)
        self.onSelectCreator = onSelectCreator
        self.onSelectArtist = onSelectArtist
        self.onSelectAlbum = onSelectAlbum
    }
    #endif

    private var displayedTracks: [TrackItem] {
        viewModel.filteredTracks(matching: searchText)
    }

    var body: some View {
        Group {
            if let playlist = viewModel.playlist {
                playlistScrollView(playlist: playlist)
            } else if viewModel.snapshot.isLoading {
                loadingStateView
            } else {
                errorStateView
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .onGeometryChange(for: Bool.self) { proxy in
            proxy.size.width >= 680
        } action: { _, shouldShowAlbum in
            showsAlbumColumn = shouldShowAlbum
        }
        .navigationTitle(isHeaderCompact ? viewModel.displayTitle : "")
        .searchable(text: $searchText, placement: .toolbar, prompt: "Filter tracks")
        .toolbar {
            ToolbarItem(placement: .primaryAction) {
                DetailToolbarActions(
                    isLoading: (viewModel.snapshot.isLoading || viewModel.snapshot.isLoadingTracks) && viewModel.playlist != nil,
                    loadingHelp: "Loading tracks…",
                    showsPlay: isHeaderCompact && !viewModel.snapshot.tracks.isEmpty,
                    playTitle: "Play All",
                    onPlay: { viewModel.playAll() },
                    isRefreshDisabled: viewModel.snapshot.isLoading,
                    onRefresh: { Task { await viewModel.refresh() } },
                    shareURL: viewModel.playlist != nil ? viewModel.playlistShareURL : nil,
                    shareSubject: viewModel.playlist?.title,
                    showsMenu: viewModel.playlist != nil,
                    menuEntries: {
                        viewModel.playlist.map(playlistMenuEntries(for:)) ?? []
                    }
                )
            }
            .sharedBackgroundVisibility(.hidden)
        }
        .toastOverlay(message: viewModel.toastMessage)
        .sheet(isPresented: $isDescriptionSheetPresented) {
            if let playlist = viewModel.playlist {
                DescriptionSheet(
                    title: viewModel.displayTitle,
                    subtitle: playlist.creatorNickname?.isEmpty == false ? playlist.creatorNickname : nil,
                    content: playlist.description?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
                )
            }
        }
        .alert("Unsubscribe Playlist", isPresented: $isUnsubscribeAlertPresented) {
            Button("Unsubscribe", role: .destructive) {
                Task { await viewModel.setSubscription(false) }
            }
            Button("Cancel", role: .cancel) {}
        } message: {
            Text("Are you sure you want to remove \"\(viewModel.displayTitle)\" from your subscribed playlists?")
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

    private func playlistScrollView(playlist: PlaylistMetadata) -> some View {
        ScrollView(.vertical) {
            VStack(alignment: .leading, spacing: 24) {
                heroHeader(playlist: playlist)
                    .padding(.horizontal, 32)
                trackListBody
                    .padding(.horizontal, 32)
                footerSection(playlist: playlist)
            }
            .padding(.top, 32)
            .padding(.bottom, 92)
        }
        .background(alignment: .top) {
            ambientHeaderBackdrop(for: playlist)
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

    private func heroHeader(playlist: PlaylistMetadata) -> some View {
        HStack(alignment: .center, spacing: 24) {
            RemoteImage(url: NeteaseImageURL.resized(playlist.coverImageUrl, size: 480)) {
                ZStack {
                    Color.secondary.opacity(0.14)
                    Image(systemName: "music.note.list")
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
                    Text(viewModel.displayTitle)
                        .font(.system(size: 26, weight: .bold))
                        .foregroundStyle(.primary)
                        .lineLimit(2)
                        .textSelection(.enabled)

                    if playlist.isPrivate {
                        Image(systemName: "lock.fill")
                            .font(.system(size: 13, weight: .semibold))
                            .foregroundStyle(.secondary)
                            .help("Private Playlist")
                    }
                }

                if let creatorNickname = playlist.creatorNickname, !creatorNickname.isEmpty {
                    creatorButton(
                        userId: playlist.creatorId,
                        nickname: creatorNickname,
                        avatarUrl: playlist.creatorAvatarUrl
                    )
                }

                metadataSummaryRow(playlist: playlist)

                let trimmedDescription = playlist.description?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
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

                heroActionButtons(playlist: playlist)
                    .padding(.top, 4)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
        }
    }

    private func creatorButton(userId: UInt64, nickname: String, avatarUrl: String?) -> some View {
        Button {
            onSelectCreator?(userId)
        } label: {
            HStack(spacing: 8) {
                RemoteImage(url: NeteaseImageURL.resized(avatarUrl, size: 64)) {
                    Image(systemName: "person.crop.circle.fill")
                        .font(.system(size: 24))
                        .foregroundStyle(.secondary)
                }
                .frame(width: 24, height: 24)
                .clipShape(.circle)

                Text(nickname)
                    .font(.system(size: 16))
                    .foregroundStyle(isCreatorHovered ? Color.accentColor : Color.primary.opacity(0.85))
                    .lineLimit(1)
            }
            .padding(4)
            .background(
                RoundedRectangle(cornerRadius: 6, style: .continuous)
                    .fill(.primary.opacity(isCreatorHovered ? 0.06 : 0))
            )
        }
        .buttonStyle(.plain)
        .padding(.horizontal, -4)
        .disabled(onSelectCreator == nil || userId == 0)
        .onHover { isCreatorHovered = $0 }
    }

    private func metadataSummaryRow(playlist: PlaylistMetadata) -> some View {
        HStack(spacing: 10) {
            if let updated = viewModel.updatedDateLabel {
                Text(updated)
                    .font(.system(size: 12.5))
                    .foregroundStyle(.secondary)
            }
        }
    }

    private func heroActionButtons(playlist: PlaylistMetadata) -> some View {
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
            .disabled(viewModel.snapshot.tracks.isEmpty)

            if viewModel.snapshot.isIntelligentListSupported {
                Button {
                    Task { await viewModel.startIntelligentStation() }
                } label: {
                    HStack(spacing: 8) {
                        if viewModel.isStartingStation {
                            ProgressView()
                                .controlSize(.small)
                        } else {
                            Image(systemName: "waveform.path.ecg")
                                .font(.body)
                        }
                        Text("Heartbeat Mode")
                            .font(.body)
                    }
                    .padding(4)
                }
                .buttonStyle(.glass)
                .buttonBorderShape(.capsule)
                .tint(.pink)
                .disabled(viewModel.snapshot.tracks.isEmpty || viewModel.isStartingStation)
            }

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
                        Text("Subscribe")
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
                        Text("Subscribed")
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

    private func playlistMenuEntries(for playlist: PlaylistMetadata) -> [NativeMenuEntry] {
        [
            .item(title: String(localized: "Copy Link"), systemImage: "link") {
                viewModel.copyPlaylistLink()
            },
            .item(title: String(localized: "Open in Browser"), systemImage: "safari") {
                viewModel.openPlaylistInBrowser()
            }
        ]
    }

    @ViewBuilder
    private func ambientHeaderBackdrop(for playlist: PlaylistMetadata) -> some View {
        if let backdropURL = NeteaseImageURL.resized(playlist.backgroundCoverImageUrl ?? playlist.coverImageUrl, size: 80) {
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
        let tracks = displayedTracks
        if !tracks.isEmpty {
            LazyVStack(spacing: 1) {
                ForEach(tracks, id: \.trackId) { track in
                    TrackRowView(
                        track: track,
                        style: .playlist(showsAlbumColumn: showsAlbumColumn),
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
                        onRemoveFromPlaylist: viewModel.snapshot.canRemoveTracks && track.trackId > 0
                            ? { Task { await viewModel.removeTrack(track.trackId) } }
                            : nil,
                        onSelectArtist: onSelectArtist,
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

                if viewModel.snapshot.isLoadingTracks {
                    HStack(spacing: 8) {
                        ProgressView()
                            .controlSize(.small)
                        Text("Loading more tracks…")
                            .font(.subheadline)
                            .foregroundStyle(.secondary)
                    }
                    .frame(maxWidth: .infinity, alignment: .center)
                    .padding(.vertical, 16)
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
                description: Text("This playlist doesn't contain any playable tracks.")
            )
            .padding(.vertical, 36)
        }
    }

    // MARK: - Footer

    private func footerSection(playlist: PlaylistMetadata) -> some View {
        VStack(alignment: .leading, spacing: 24) {
            if !viewModel.snapshot.tracks.isEmpty || viewModel.createdDateLabel != nil {
                VStack(alignment: .leading, spacing: 4) {
                    if !viewModel.snapshot.tracks.isEmpty {
                        let duration = DurationFormatter.playlistSummary(
                            milliseconds: viewModel.snapshot.totalDurationMilliseconds
                        )
                        Text("\(playlist.trackCount) tracks, \(duration)")
                            .font(.system(size: 12.5))
                            .foregroundStyle(.secondary)
                    }

                    if let created = viewModel.createdDateLabel {
                        Text(created)
                            .font(.system(size: 12.5))
                            .foregroundStyle(.secondary)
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
                                        featuredArtistMenuEntries(for: artist)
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

    private func featuredArtistMenuEntries(for artist: ArtistReference) -> [NativeMenuEntry] {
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
            Text("Loading playlist…")
                .font(.subheadline)
                .foregroundStyle(.secondary)
        }
    }

    private var errorStateView: some View {
        ContentUnavailableView {
            Label("Unable to Load Playlist", systemImage: "music.note.list")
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
