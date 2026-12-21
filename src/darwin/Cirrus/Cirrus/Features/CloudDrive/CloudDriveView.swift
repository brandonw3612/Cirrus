import CirrusCore
import Foundation
import SwiftUI

struct CloudDriveView: View {
    private static let horizontalInset: CGFloat = 32

    @Environment(AccountStore.self) private var accountStore
    @Environment(PlaybackStore.self) private var playbackStore

    @State private var viewModel: CloudDriveViewModel
    @State private var searchText = ""
    @State private var showsAlbumColumn = true

    var onSelectArtist: ((UInt64) -> Void)? = nil
    var onSelectAlbum: ((UInt64) -> Void)? = nil

    init(
        onSelectArtist: ((UInt64) -> Void)? = nil,
        onSelectAlbum: ((UInt64) -> Void)? = nil
    ) {
        _viewModel = State(initialValue: CloudDriveViewModel())
        self.onSelectArtist = onSelectArtist
        self.onSelectAlbum = onSelectAlbum
    }

    #if DEBUG
    init(
        previewViewModel: CloudDriveViewModel,
        onSelectArtist: ((UInt64) -> Void)? = nil,
        onSelectAlbum: ((UInt64) -> Void)? = nil
    ) {
        _viewModel = State(initialValue: previewViewModel)
        self.onSelectArtist = onSelectArtist
        self.onSelectAlbum = onSelectAlbum
    }
    #endif

    private var isSignedIn: Bool {
        viewModel.isPreview ? viewModel.snapshot.isSignedIn : accountStore.isLoggedIn
    }

    private var displayedTracks: [TrackItem] {
        viewModel.filteredTracks(matching: searchText)
    }

    var body: some View {
        Group {
            if !isSignedIn {
                signedOutStateView
            } else if !viewModel.snapshot.tracks.isEmpty {
                cloudDriveScrollView
            } else if viewModel.snapshot.isLoading || viewModel.snapshot.isLoadingTracks {
                loadingStateView
            } else if viewModel.snapshot.errorMessage != nil {
                errorStateView
            } else if viewModel.snapshot.hasLoadedTracks {
                emptyStateView
            } else {
                // Not loaded yet, e.g. before the core is ready or the first load has started.
                loadingStateView
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .onGeometryChange(for: Bool.self) { proxy in
            proxy.size.width >= 680
        } action: { _, shouldShowAlbum in
            showsAlbumColumn = shouldShowAlbum
        }
        .navigationTitle("Cloud Drive")
        .navigationSubtitle(isSignedIn ? (viewModel.summaryText ?? "") : "")
        .searchable(text: $searchText, placement: .toolbar, prompt: "Filter tracks")
        .toolbar {
            if (viewModel.snapshot.isLoading || viewModel.snapshot.isLoadingTracks) && !viewModel.snapshot.tracks.isEmpty {
                ToolbarItem(placement: .primaryAction) {
                    ProgressView()
                        .controlSize(.small)
                        .frame(width: 24, height: 24)
                        .help("Loading cloud drive…")
                }
                .sharedBackgroundVisibility(.hidden)
            }

            ToolbarItemGroup(placement: .primaryAction) {
                Button {
                    viewModel.playAll()
                } label: {
                    Label("Play All", systemImage: "play")
                }
                .disabled(!isSignedIn || viewModel.snapshot.tracks.isEmpty)
                .help("Play All")

                Button {
                    Task {
                        await viewModel.refresh()
                    }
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
            searchText = ""
            Task {
                await viewModel.handleAccountChange(isLoggedIn: newUserId != nil)
            }
        }
    }

    // MARK: - Main Scroll View

    private var cloudDriveScrollView: some View {
        ScrollView(.vertical) {
            VStack(alignment: .leading, spacing: 16) {
                trackListBody
                    .padding(.horizontal, Self.horizontalInset)

                footerSection
            }
            .padding(.top, 12)
            .padding(.bottom, 92)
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

                // A complete list being synchronized shows the toolbar's progress indicator instead.
                if viewModel.snapshot.isLoadingTracks && !viewModel.snapshot.hasLoadedTracks {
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
        } else if !searchText.isEmpty {
            ContentUnavailableView.search(text: searchText)
                .padding(.vertical, 36)
        }
    }

    // MARK: - Footer

    @ViewBuilder
    private var footerSection: some View {
        if let summary = viewModel.summaryText, searchText.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            Text(summary)
                .font(.system(size: 12.5))
                .foregroundStyle(.secondary)
                .monospacedDigit()
                .padding(.horizontal, 44)
                .padding(.top, 4)
        }
    }

    // MARK: - Empty, Signed-Out, Loading & Error States

    private var signedOutStateView: some View {
        ContentUnavailableView(
            "Sign In to View Cloud Drive",
            systemImage: "cloud",
            description: Text("Tracks uploaded to your music cloud drive will appear here once you sign in.")
        )
    }

    private var loadingStateView: some View {
        VStack(spacing: 12) {
            ProgressView()
                .controlSize(.regular)
            Text("Loading cloud drive…")
                .font(.subheadline)
                .foregroundStyle(.secondary)
        }
    }

    private var emptyStateView: some View {
        ContentUnavailableView(
            "No Cloud Tracks",
            systemImage: "cloud",
            description: Text("Tracks uploaded to your music cloud drive will appear here.")
        )
    }

    private var errorStateView: some View {
        ContentUnavailableView {
            Label("Unable to Load Cloud Drive", systemImage: "cloud")
        } description: {
            Text(viewModel.snapshot.errorMessage ?? String(localized: "Please check your network connection and try again."))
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
