import CirrusCore
import Foundation
import SwiftUI

struct ChartView: View {
    private static let horizontalInset: CGFloat = 32

    @Environment(AccountStore.self) private var accountStore
    @Environment(PlaybackStore.self) private var playbackStore

    @State private var viewModel: ChartViewModel
    @State private var showsAlbumColumn = true

    var onSelectArtist: ((UInt64) -> Void)? = nil
    var onSelectAlbum: ((UInt64) -> Void)? = nil

    init(
        userId: UInt64,
        nickname: String,
        onSelectArtist: ((UInt64) -> Void)? = nil,
        onSelectAlbum: ((UInt64) -> Void)? = nil
    ) {
        _viewModel = State(initialValue: ChartViewModel(userId: userId, nickname: nickname))
        self.onSelectArtist = onSelectArtist
        self.onSelectAlbum = onSelectAlbum
    }

    #if DEBUG
    init(
        previewViewModel: ChartViewModel,
        onSelectArtist: ((UInt64) -> Void)? = nil,
        onSelectAlbum: ((UInt64) -> Void)? = nil
    ) {
        _viewModel = State(initialValue: previewViewModel)
        self.onSelectArtist = onSelectArtist
        self.onSelectAlbum = onSelectAlbum
    }
    #endif

    private var periodBinding: Binding<PlaybackChartPeriod> {
        Binding(
            get: { viewModel.selectedPeriod },
            set: { newPeriod in
                Task { await viewModel.selectPeriod(newPeriod) }
            }
        )
    }

    var body: some View {
        Group {
            if !viewModel.currentTracks.isEmpty {
                chartScrollView
            } else if viewModel.snapshot.isLoading || viewModel.isCurrentPeriodLoading {
                loadingStateView
            } else if viewModel.snapshot.errorMessage != nil {
                errorStateView
            } else {
                emptyStateView
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .onGeometryChange(for: Bool.self) { proxy in
            proxy.size.width >= 760
        } action: { _, shouldShowAlbum in
            showsAlbumColumn = shouldShowAlbum
        }
        .navigationTitle(viewModel.displayTitle)
        .toolbar {
            ToolbarItem(placement: .principal) {
                Picker("Period", selection: periodBinding) {
                    ForEach(PlaybackChartPeriod.allCases) { period in
                        Text(period.title).tag(period)
                    }
                }
                .pickerStyle(.segmented)
            }

            if (viewModel.snapshot.isLoading || viewModel.isCurrentPeriodLoading) && !viewModel.currentTracks.isEmpty {
                ToolbarItem(placement: .primaryAction) {
                    ProgressView()
                        .controlSize(.small)
                        .frame(width: 24, height: 24)
                        .help("Refreshing chart…")
                }
                .sharedBackgroundVisibility(.hidden)
            }

            ToolbarItemGroup(placement: .primaryAction) {
                Button {
                    viewModel.playAll()
                } label: {
                    Label("Play All", systemImage: "play")
                }
                .disabled(viewModel.currentTracks.isEmpty)
                .help("Play All")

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

    // MARK: - Track List

    private var chartScrollView: some View {
        ScrollView(.vertical) {
            LazyVStack(spacing: 1) {
                ForEach(viewModel.currentTracks, id: \.track.trackId) { entry in
                    ChartTrackRowView(
                        entry: entry,
                        showsAlbumColumn: showsAlbumColumn,
                        isCurrentTrack: playbackStore.trackId == entry.track.trackId,
                        isPlaying: playbackStore.isPlaying,
                        shareURL: { viewModel.trackShareURL(for: entry.track.trackId) },
                        onPlay: { viewModel.playFromTrack(entry.track.trackId) },
                        onPlayNext: { Task { await viewModel.playNext(entry.track.trackId) } },
                        onPlayLast: { Task { await viewModel.playLast(entry.track.trackId) } },
                        onSelectArtist: onSelectArtist,
                        onSelectAlbum: onSelectAlbum,
                        onShare: { viewModel.shareTrack(entry.track.trackId) },
                        onCopyLink: { viewModel.copyTrackLink(entry.track.trackId) },
                        onOpenInBrowser: { viewModel.openTrackInBrowser(entry.track.trackId) }
                    )
                }
            }
            .padding(.horizontal, Self.horizontalInset)
            .padding(.top, 12)
            .padding(.bottom, 92)
        }
    }

    // MARK: - States

    private var loadingStateView: some View {
        VStack(spacing: 12) {
            ProgressView()
                .controlSize(.regular)
            Text("Loading chart…")
                .font(.subheadline)
                .foregroundStyle(.secondary)
        }
    }

    private var emptyStateView: some View {
        ContentUnavailableView(
            "No Listening History",
            systemImage: "chart.bar",
            description: Text(
                viewModel.selectedPeriod == .pastWeek
                    ? "No songs played in the past week."
                    : "No playback history available for this user."
            )
        )
    }

    private var errorStateView: some View {
        ContentUnavailableView {
            Label("Unable to Load Chart", systemImage: "chart.bar")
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

#if DEBUG
extension UserPlaybackChartSnapshot {
    static var previewSample: UserPlaybackChartSnapshot {
        let items = [
            PlaybackChartTrackItem(
                track: TrackItem(index: 1, trackId: 1, title: "Stick Season", subtitle: "", isExplicit: true, artists: [ArtistReference(artistId: 10, name: "Noah Kahan")], displayArtist: "Noah Kahan", albumId: 200, albumTitle: "Stick Season", albumArtworkUrl: nil, durationMilliseconds: 182_000),
                playCount: 64,
                relativeScore: 100
            ),
            PlaybackChartTrackItem(
                track: TrackItem(index: 2, trackId: 2, title: "Northern Attitude", subtitle: "", isExplicit: false, artists: [ArtistReference(artistId: 10, name: "Noah Kahan")], displayArtist: "Noah Kahan", albumId: 200, albumTitle: "Stick Season", albumArtworkUrl: nil, durationMilliseconds: 267_000),
                playCount: 42,
                relativeScore: 66
            ),
            PlaybackChartTrackItem(
                track: TrackItem(index: 3, trackId: 3, title: "Holocene", subtitle: "", isExplicit: false, artists: [ArtistReference(artistId: 11, name: "Bon Iver")], displayArtist: "Bon Iver", albumId: 201, albumTitle: "Bon Iver, Bon Iver", albumArtworkUrl: nil, durationMilliseconds: 336_000),
                playCount: 19,
                relativeScore: 30
            )
        ]

        return UserPlaybackChartSnapshot(
            userId: 1001,
            nickname: "Alex",
            isLoading: false,
            isLoadingWeekly: false,
            isLoadingAllTime: false,
            weeklyTracks: items,
            allTimeTracks: items,
            errorMessage: nil
        )
    }
}

#Preview("User Top Chart") {
    NavigationStack {
        ChartView(previewViewModel: ChartViewModel(previewSnapshot: .previewSample))
    }
    .environment(AccountStore.preview(signedIn: true))
    .environment(PlaybackStore.preview(isPlaying: true))
    .frame(width: 960, height: 680)
}
#endif
