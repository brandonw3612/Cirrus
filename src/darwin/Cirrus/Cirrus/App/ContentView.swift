import AppKit
import CirrusCore
import SwiftUI

enum Destination: String, CaseIterable, Identifiable {
    case search
    case forYou
    case browse
    case library
    case drive

    var id: String { rawValue }

    var label: String {
        switch self {
        case .search: return String(localized: "Search")
        case .forYou: return String(localized: "For You")
        case .browse: return String(localized: "Discover")
        case .library: return String(localized: "Library")
        case .drive: return String(localized: "Cloud Drive")
        }
    }

    var icon: String {
        switch self {
        case .search: return "magnifyingglass"
        case .forYou: return "star.hexagon"
        case .browse: return "globe"
        case .library: return "square.stack"
        case .drive: return "cloud"
        }
    }

    var route: AppRoute {
        switch self {
        case .search: return .search
        case .forYou: return .forYou
        case .browse: return .browse
        case .library: return .library
        case .drive: return .drive
        }
    }
}

nonisolated private struct DetailColumnMetrics: Equatable, Sendable {
    var minX: CGFloat = 0
    var width: CGFloat = 0
}

private struct TrackDetailColumnModifier: ViewModifier {
    let coordinateSpaceName: String
    let onChange: (DetailColumnMetrics) -> Void

    func body(content: Content) -> some View {
        content.onGeometryChange(for: DetailColumnMetrics.self) { proxy in
            let frame = proxy.frame(in: .named(coordinateSpaceName))
            return DetailColumnMetrics(minX: frame.minX, width: frame.width)
        } action: { _, metrics in
            guard metrics.width > 0 else { return }
            onChange(metrics)
        }
    }
}

struct ContentView: View {
    private static let splitCoordinateSpace = "cirrusSplitRoot"

    @Environment(ThemeStore.self) private var themeStore
    @Environment(LanguageStore.self) private var languageStore
    @Environment(SoftwareUpdateStore.self) private var softwareUpdateStore
    @Environment(AccountStore.self) private var accountStore
    @Environment(PlaybackStore.self) private var playbackStore
    @Environment(LibraryStore.self) private var libraryStore
    @Environment(NavigationStore.self) private var navigationStore
    @State private var detailColumnMetrics = DetailColumnMetrics()
    @State private var isSettingsPresented = false
    @State private var isPlaybackDetailPresented = false
    @State private var playbackDetailViewModel: PlaybackDetailViewModel
    /// Height of the title bar / toolbar area, which Now Playing leaves to the window buttons.
    @State private var titleBarHeight: CGFloat = 0
    /// Whether the window's traffic lights are currently visible on screen (false in full screen
    /// when the title bar is hidden).
    @State private var areTrafficLightsVisible: Bool = true
    #if DEBUG
    private let isPreview: Bool
    #endif

    init() {
        #if DEBUG
        self.isPreview = false
        #endif
        _playbackDetailViewModel = State(initialValue: PlaybackDetailViewModel())
    }

    #if DEBUG
    init(isPreview: Bool) {
        self.isPreview = isPreview
        _playbackDetailViewModel = State(
            initialValue: isPreview
                ? PlaybackDetailViewModel(previewMode: .cover, lyrics: .previewSample)
                : PlaybackDetailViewModel()
        )
    }
    #endif

    private var isViewingOwnProfile: Bool {
        guard let currentUserId = accountStore.user?.userId else { return false }
        return navigationStore.currentRoute == .userProfile(currentUserId)
    }

    var body: some View {
        @Bindable var navigationStore = navigationStore
        @Bindable var libraryStore = libraryStore

        NavigationSplitView {
            // Intentionally avoid `List(selection:)` here: in `NavigationSplitView`, a
            // selection-bound sidebar list causes SwiftUI to reset the detail `NavigationStack`
            // path whenever selection changes (including clearing selection for non-sidebar routes).
            List {
                Section("Cirrus") {
                    ForEach(Destination.allCases) { item in
                        SidebarRowButton(
                            isSelected: navigationStore.currentRoute == item.route
                        ) {
                            navigationStore.push(item.route)
                        } label: {
                            Label {
                                Text(item.label)
                                    .lineLimit(1)
                            } icon: {
                                Image(systemName: item.icon)
                                    .foregroundStyle(.tint)
                                    .frame(width: 20, height: 20)
                            }
                        }
                    }
                }
                if accountStore.isLoggedIn {
                    playlistsSection
                }
            }
            .listStyle(.sidebar)
            .environment(\.defaultMinListRowHeight, 28)
            .background(SidebarWidthConfigurator(defaultWidth: 300))
            .safeAreaInset(edge: .bottom) {
                GlassEffectContainer(spacing: 0) {
                    VStack(spacing: 8) {
                        Button {
                            playbackStore.startPersonalStation()
                        } label: {
                            HStack {
                                Label("Station", systemImage: "radio")
                                    .labelIconToTitleSpacing(8)
                                    .font(.title3)
                                    .padding(4)
                                Spacer()
                                if playbackStore.isStartingPersonalStation {
                                    ProgressView()
                                        .controlSize(.small)
                                        .padding(.trailing, 4)
                                }
                            }
                        }
                        .buttonBorderShape(.capsule)
                        .buttonStyle(.glass)
                        .disabled(!accountStore.isLoggedIn || playbackStore.isStartingPersonalStation)
                        .help("Play your personal station")
                        HStack(spacing: 8) {
                            AccountButton(isSelected: isViewingOwnProfile) {
                                guard let userId = accountStore.user?.userId else { return }
                                navigationStore.push(.userProfile(userId))
                            }

                            Button(action: { isSettingsPresented = true }) {
                                Image(systemName: "gear")
                                    .font(.title2)
                                    .frame(width: 28, height: 28)
                            }
                            .buttonStyle(.glass)
                            .buttonBorderShape(.circle)
                            .help("Settings")
                        }
                    }
                }
                .padding(8)
            }
            .navigationSplitViewColumnWidth(min: 200, ideal: 300, max: 300)
        } detail: {
            NavigationStack(path: $navigationStore.path) {
                routeView(for: navigationStore.rootRoute)
                    .navigationDestination(for: AppRoute.self) { route in
                        routeView(for: route)
                    }
            }
            .modifier(TrackDetailColumnModifier(coordinateSpaceName: Self.splitCoordinateSpace) {
                detailColumnMetrics = $0
            })
            .navigationSplitViewColumnWidth(min: 800, ideal: 800)
        }
        .coordinateSpace(name: Self.splitCoordinateSpace)
        .onGeometryChange(for: CGFloat.self) { $0.safeAreaInsets.top } action: { titleBarHeight = $0 }
        // The Now Playing page covers the window; keep VoiceOver from reaching the content beneath it.
        .accessibilityHidden(isPlaybackDetailPresented)
        // Keep the title bar (and its window buttons) while Now Playing covers the window: the
        // toolbar items and title of the page beneath give way to the page's close button.
        .suppressesWindowToolbar(
            isPlaybackDetailPresented,
            onTrafficLightsVisibleChange: { areTrafficLightsVisible = $0 }
        ) {
            PlaybackDetailCloseButton { setPlaybackDetailPresented(false) }
        }
        .overlay(alignment: .bottomLeading) {
            if detailColumnMetrics.width > 0 && !isPlaybackDetailPresented {
                PlaybackControlBar(
                    store: playbackStore,
                    onOpenDrawer: { setPlaybackDetailPresented(true) },
                    onOpenArtist: { artistId in
                        navigationStore.push(.artist(artistId))
                    },
                    onOpenAlbum: { albumId in
                        navigationStore.push(.album(albumId))
                    },
                    onOpenSource: { route in
                        navigationStore.push(route)
                    }
                )
                    .frame(maxWidth: min(max(detailColumnMetrics.width - 32, 0), 1000))
                    .padding(16)
                    .frame(width: detailColumnMetrics.width, alignment: .center)
                    .offset(x: detailColumnMetrics.minX)
                    .transition(.opacity)
            }
        }
        .overlay {
            if isPlaybackDetailPresented {
                PlaybackDetailView(
                    viewModel: playbackDetailViewModel,
                    titleBarHeight: titleBarHeight,
                    showsPinnedCloseButton: !areTrafficLightsVisible,
                    onClose: { setPlaybackDetailPresented(false) },
                    onOpenArtist: { artistId in
                        setPlaybackDetailPresented(false)
                        navigationStore.push(.artist(artistId))
                    },
                    onOpenAlbum: { albumId in
                        setPlaybackDetailPresented(false)
                        navigationStore.push(.album(albumId))
                    },
                    onOpenSource: { route in
                        setPlaybackDetailPresented(false)
                        navigationStore.push(route)
                    }
                )
                // Slide the page as one piece: without a geometry group, content that appears
                // mid-slide (the artwork once loaded) would land at its final position at once.
                .geometryGroup()
                // Cover the title bar too, so the page slides in whole; it pads its content below it.
                .ignoresSafeArea()
                .transition(.move(edge: .bottom))
            }
        }
        // "Add to Playlist" runs from menus on any page, so its feedback is centered over the detail column
        // above every page, Now Playing included.
        .overlay(alignment: .topLeading) {
            if detailColumnMetrics.width > 0 {
                Color.clear
                    .frame(width: detailColumnMetrics.width, height: 120)
                    .toastOverlay(message: libraryStore.toastMessage)
                    .offset(x: detailColumnMetrics.minX)
            }
        }
        .sheet(item: $libraryStore.playlistCreationRequest) { request in
            NewPlaylistSheet(request: request) { created in
                // Created from the sidebar: open the new, empty playlist.
                if request.trackIds.isEmpty {
                    navigationStore.push(.playlist(created.playlistId))
                }
            }
            .environment(libraryStore)
        }
        .alert(
            libraryStore.playlistConfirmationRequest?.action == .delete ? "Delete Playlist" : "Unsubscribe Playlist",
            isPresented: Binding(
                get: { libraryStore.playlistConfirmationRequest != nil },
                set: { if !$0 { libraryStore.playlistConfirmationRequest = nil } }
            ),
            presenting: libraryStore.playlistConfirmationRequest
        ) { request in
            Button(request.action == .delete ? "Delete" : "Unsubscribe", role: .destructive) {
                libraryStore.playlistConfirmationRequest = nil
                Task { await libraryStore.confirmPlaylistAction(request) }
            }
            Button("Cancel", role: .cancel) {
                libraryStore.playlistConfirmationRequest = nil
            }
        } message: { request in
            if request.action == .delete {
                Text("Are you sure you want to delete playlist \"\(request.playlist.title)\"? This action cannot be undone.")
            } else {
                Text("Are you sure you want to remove \"\(request.playlist.title)\" from your subscribed playlists?")
            }
        }
        .sheet(isPresented: $isSettingsPresented) {
            #if DEBUG
            if isPreview {
                SettingsSheet(previewViewModel: SettingsViewModel.previewSignedIn())
                    .environment(themeStore)
                    .environment(languageStore)
                    .environment(softwareUpdateStore)
                    .environment(accountStore)
            } else {
                SettingsSheet()
                    .environment(themeStore)
                    .environment(languageStore)
                    .environment(softwareUpdateStore)
                    .environment(accountStore)
            }
            #else
            SettingsSheet()
                .environment(themeStore)
                .environment(languageStore)
                .environment(softwareUpdateStore)
                .environment(accountStore)
            #endif
        }
        .background {
            SpaceKeyPlayPauseMonitor(
                isEnabled: { playbackStore.isControlAvailable },
                onTogglePlayPause: { playbackStore.togglePlayPause() }
            )
        }
        .previewTheme(themeStore)
        .focusedSceneValue(\.isSettingsPresented, $isSettingsPresented)
        .focusedSceneValue(
            \.mainWindowActions,
            MainWindowCommandActions(
                canGoBack: navigationStore.canGoBack,
                isPlaybackDetailPresented: isPlaybackDetailPresented,
                goBack: { navigationStore.pop() },
                navigate: { route in
                    if isPlaybackDetailPresented {
                        setPlaybackDetailPresented(false)
                    }
                    navigationStore.push(route)
                },
                togglePlaybackDetail: {
                    setPlaybackDetailPresented(!isPlaybackDetailPresented)
                }
            )
        )
    }

    /// Slides Now Playing up from, or back down to, the bottom edge, with the timing of the WinUI
    /// drawer: 500 ms, ease-in-out on the way up and a slightly sharper start on the way down.
    private func setPlaybackDetailPresented(_ presented: Bool) {
        let animation: Animation = presented
            ? .timingCurve(0.4, 0, 0.4, 1, duration: 0.5)
            : .timingCurve(0.6, 0, 0.4, 1, duration: 0.5)
        withAnimation(animation) {
            isPlaybackDetailPresented = presented
        }
    }

    @ViewBuilder
    private var playlistsSection: some View {
        Section {
            if let liked = libraryStore.likedPlaylist {
                SidebarRowButton(
                    isSelected: navigationStore.currentRoute == .playlist(liked.playlistId)
                ) {
                    navigationStore.push(.playlist(liked.playlistId))
                } label: {
                    Label {
                        Text("Liked Songs")
                            .lineLimit(1)
                    } icon: {
                        Image(systemName: "heart")
                            .foregroundStyle(.tint)
                            .frame(width: 20, height: 20)
                    }
                }
                .help(liked.title)
            }
            ForEach(libraryStore.playlists, id: \.playlistId) { playlist in
                SidebarRowButton(
                    isSelected: navigationStore.currentRoute == .playlist(playlist.playlistId)
                ) {
                    navigationStore.push(.playlist(playlist.playlistId))
                } label: {
                    SidebarPlaylistLabel(playlist: playlist)
                }
                .help(playlist.title)
            }
            if libraryStore.isEmpty {
                if libraryStore.isLoading {
                    ProgressView()
                        .controlSize(.small)
                        .frame(maxWidth: .infinity, alignment: .leading)
                } else {
                    Text("No playlists")
                        .foregroundStyle(.secondary)
                }
            }
        } header: {
            HStack {
                Text("Playlists")
                Spacer()
                if libraryStore.canEditPlaylists {
                    Button {
                        libraryStore.requestNewPlaylist()
                    } label: {
                        Image(systemName: "plus")
                            .padding(4)
                    }
                    .buttonBorderShape(.circle)
                    .buttonStyle(.glass)
                    .help("New Playlist")
                    .padding(.trailing, 4)
                }
            }
            .padding(.vertical, 4)
        }
        .contextMenu {
            Button("New Playlist…") {
                libraryStore.requestNewPlaylist()
            }
            .disabled(!libraryStore.canEditPlaylists)
            Button("Refresh Playlists") {
                Task { await libraryStore.refresh() }
            }
            .disabled(libraryStore.isLoading)
        }
    }

    @ViewBuilder
    private func routeView(for route: AppRoute) -> some View {
        #if DEBUG
        if isPreview {
            previewRouteView(for: route)
        } else {
            liveRouteView(for: route)
        }
        #else
        liveRouteView(for: route)
        #endif
    }

    @ViewBuilder
    private func liveRouteView(for route: AppRoute) -> some View {
        switch route {
        case .search:
            SearchView(
                onSubmitSearch: { keyword in
                    navigationStore.push(.searchResult(keyword))
                }
            )

        case .forYou:
            ForYouView(
                onSelectPlaylist: { playlistId in
                    navigationStore.push(.playlist(playlistId))
                },
                onSelectAlbum: { albumId in
                    navigationStore.push(.album(albumId))
                },
                onSelectArtist: { artistId in
                    navigationStore.push(.artist(artistId))
                },
                onSelectUser: { userId in
                    navigationStore.push(.userProfile(userId))
                }
            )

        case .browse:
            BrowseView(
                onSelectPlaylist: { playlistId in
                    navigationStore.push(.playlist(playlistId))
                },
                onSelectAlbum: { albumId in
                    navigationStore.push(.album(albumId))
                },
                onSelectArtist: { artistId in
                    navigationStore.push(.artist(artistId))
                },
                onSelectUser: { userId in
                    navigationStore.push(.userProfile(userId))
                }
            )

        case .library:
            LibraryView(
                onSelectAlbum: { albumId in
                    navigationStore.push(.album(albumId))
                },
                onSelectArtist: { artistId in
                    navigationStore.push(.artist(artistId))
                }
            )

        case .drive:
            CloudDriveView(
                onSelectArtist: { artistId in
                    navigationStore.push(.artist(artistId))
                },
                onSelectAlbum: { albumId in
                    navigationStore.push(.album(albumId))
                }
            )

        case .userProfile(let userId):
            UserDetailView(
                userId: userId,
                onSelectCreator: { creatorId in
                    navigationStore.push(.userProfile(creatorId))
                },
                onSelectPlaylist: { playlist in
                    navigationStore.push(.playlist(playlist.playlistId))
                },
                onSelectTopChart: { topChart in
                    if topChart.isAccessible {
                        navigationStore.push(.userTopChart(userId: topChart.userId, nickname: topChart.nickname))
                    }
                }
            )
            .id(userId)

        case .userTopChart(let userId, let nickname):
            ChartView(
                userId: userId,
                nickname: nickname,
                onSelectArtist: { artistId in
                    navigationStore.push(.artist(artistId))
                },
                onSelectAlbum: { albumId in
                    navigationStore.push(.album(albumId))
                }
            )
            .id(userId)

        case .playlist(let playlistId):
            PlaylistDetailView(
                playlistId: playlistId,
                onSelectCreator: { creatorId in
                    navigationStore.push(.userProfile(creatorId))
                },
                onSelectArtist: { artistId in
                    navigationStore.push(.artist(artistId))
                },
                onSelectAlbum: { albumId in
                    navigationStore.push(.album(albumId))
                }
            )
            .id(playlistId)

        case .artist(let artistId):
            ArtistDetailView(
                artistId: artistId,
                onSelectAlbum: { albumId in
                    navigationStore.push(.album(albumId))
                },
                onSelectArtist: { similarArtistId in
                    navigationStore.push(.artist(similarArtistId))
                }
            )
            .id(artistId)

        case .album(let albumId):
            AlbumDetailView(
                albumId: albumId,
                onSelectArtist: { artistId in
                    navigationStore.push(.artist(artistId))
                }
            )
            .id(albumId)

        case .searchResult(let keyword):
            SearchResultView(
                keyword: keyword,
                onSelectArtist: { artistId in
                    navigationStore.push(.artist(artistId))
                },
                onSelectAlbum: { albumId in
                    navigationStore.push(.album(albumId))
                },
                onSelectPlaylist: { playlistId in
                    navigationStore.push(.playlist(playlistId))
                },
                onSelectUser: { userId in
                    navigationStore.push(.userProfile(userId))
                },
                onSelectQuery: { nextKeyword in
                    navigationStore.push(.searchResult(nextKeyword))
                }
            )
            .id(keyword)
        }
    }

    #if DEBUG
    @ViewBuilder
    private func previewRouteView(for route: AppRoute) -> some View {
        switch route {
        case .search:
            SearchView(
                previewViewModel: SearchViewModel(previewSnapshot: .previewSample),
                onSubmitSearch: { keyword in
                    navigationStore.push(.searchResult(keyword))
                }
            )

        case .forYou:
            ForYouView(
                previewViewModel: ForYouViewModel(previewSnapshot: .previewSample),
                onSelectPlaylist: { playlistId in
                    navigationStore.push(.playlist(playlistId))
                },
                onSelectAlbum: { albumId in
                    navigationStore.push(.album(albumId))
                },
                onSelectArtist: { artistId in
                    navigationStore.push(.artist(artistId))
                },
                onSelectUser: { userId in
                    navigationStore.push(.userProfile(userId))
                }
            )

        case .browse:
            BrowseView(
                previewViewModel: BrowseViewModel(previewSnapshot: .previewSample),
                onSelectPlaylist: { playlistId in
                    navigationStore.push(.playlist(playlistId))
                },
                onSelectAlbum: { albumId in
                    navigationStore.push(.album(albumId))
                },
                onSelectArtist: { artistId in
                    navigationStore.push(.artist(artistId))
                },
                onSelectUser: { userId in
                    navigationStore.push(.userProfile(userId))
                }
            )

        case .library:
            LibraryView(
                previewViewModel: LibraryViewModel(previewSnapshot: .previewSample),
                onSelectAlbum: { albumId in
                    navigationStore.push(.album(albumId))
                },
                onSelectArtist: { artistId in
                    navigationStore.push(.artist(artistId))
                }
            )

        case .drive:
            CloudDriveView(
                previewViewModel: CloudDriveViewModel(previewSnapshot: .previewSample),
                onSelectArtist: { artistId in
                    navigationStore.push(.artist(artistId))
                },
                onSelectAlbum: { albumId in
                    navigationStore.push(.album(albumId))
                }
            )

        case .userProfile(let userId):
            UserDetailView(
                previewViewModel: UserDetailViewModel(previewSnapshot: .previewSample),
                onSelectCreator: { creatorId in
                    navigationStore.push(.userProfile(creatorId))
                },
                onSelectPlaylist: { playlist in
                    navigationStore.push(.playlist(playlist.playlistId))
                },
                onSelectTopChart: { topChart in
                    if topChart.isAccessible {
                        navigationStore.push(.userTopChart(userId: topChart.userId, nickname: topChart.nickname))
                    }
                }
            )
            .id(userId)

        case .userTopChart(let userId, _):
            ChartView(
                previewViewModel: ChartViewModel(previewSnapshot: .previewSample),
                onSelectArtist: { artistId in
                    navigationStore.push(.artist(artistId))
                },
                onSelectAlbum: { albumId in
                    navigationStore.push(.album(albumId))
                }
            )
            .id(userId)

        case .playlist(let playlistId):
            PlaylistDetailView(
                previewViewModel: PlaylistDetailViewModel(previewSnapshot: .previewSample),
                onSelectCreator: { creatorId in
                    navigationStore.push(.userProfile(creatorId))
                },
                onSelectArtist: { artistId in
                    navigationStore.push(.artist(artistId))
                },
                onSelectAlbum: { albumId in
                    navigationStore.push(.album(albumId))
                }
            )
            .id(playlistId)

        case .artist(let artistId):
            ArtistDetailView(
                previewViewModel: ArtistDetailViewModel(previewSnapshot: .previewSample),
                onSelectAlbum: { albumId in
                    navigationStore.push(.album(albumId))
                },
                onSelectArtist: { similarArtistId in
                    navigationStore.push(.artist(similarArtistId))
                }
            )
            .id(artistId)

        case .album(let albumId):
            AlbumDetailView(
                previewViewModel: AlbumDetailViewModel(previewSnapshot: .previewSample),
                onSelectArtist: { artistId in
                    navigationStore.push(.artist(artistId))
                }
            )
            .id(albumId)

        case .searchResult(let keyword):
            SearchResultView(
                previewViewModel: SearchResultViewModel(previewSnapshot: .previewSample(keyword: keyword)),
                onSelectArtist: { artistId in
                    navigationStore.push(.artist(artistId))
                },
                onSelectAlbum: { albumId in
                    navigationStore.push(.album(albumId))
                },
                onSelectPlaylist: { playlistId in
                    navigationStore.push(.playlist(playlistId))
                },
                onSelectUser: { userId in
                    navigationStore.push(.userProfile(userId))
                },
                onSelectQuery: { nextKeyword in
                    navigationStore.push(.searchResult(nextKeyword))
                }
            )
            .id(keyword)
        }
    }
    #endif
}

#if DEBUG
#Preview("Cirrus") {
    ContentView(isPreview: true)
        .environment(ThemeStore.preview())
        .environment(LanguageStore.preview())
        .environment(SoftwareUpdateStore.preview())
        .environment(AccountStore.preview(signedIn: true))
        .environment(PlaybackStore.preview(isPlaying: true))
        .environment(LibraryStore.preview())
        .environment(NavigationStore.preview())
        .frame(width: 1200, height: 760)
}
#endif

/// Applies the initial sidebar width to the enclosing `NSSplitView` when a window is created,
/// working around SwiftUI `NavigationSplitView` starting at the column's minimum width on macOS.
private struct SidebarWidthConfigurator: NSViewRepresentable {
    let defaultWidth: CGFloat

    func makeNSView(context: Context) -> SidebarWidthAnchorView {
        let view = SidebarWidthAnchorView()
        view.defaultWidth = defaultWidth
        return view
    }

    func updateNSView(_ nsView: SidebarWidthAnchorView, context: Context) {
        nsView.defaultWidth = defaultWidth
    }
}

private final class SidebarWidthAnchorView: NSView {
    var defaultWidth: CGFloat = 300
    private weak var appliedWindow: NSWindow?

    override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()
        guard let window, appliedWindow !== window else { return }
        appliedWindow = window
        scheduleApply(for: window, remainingAttempts: 5)
    }

    private func scheduleApply(for window: NSWindow, remainingAttempts: Int) {
        DispatchQueue.main.async { [weak self, weak window] in
            guard let self, let window, self.window === window else { return }
            if self.applyDefaultSidebarWidth() {
                return
            }
            if remainingAttempts > 1 {
                self.scheduleApply(for: window, remainingAttempts: remainingAttempts - 1)
            }
        }
    }

    private func applyDefaultSidebarWidth() -> Bool {
        guard let splitView = enclosingSidebarSplitView(),
              splitView.bounds.width > 0,
              let sidebarView = splitView.arrangedSubviews.first else {
            return false
        }
        if !splitView.isSubviewCollapsed(sidebarView) {
            splitView.setPosition(defaultWidth, ofDividerAt: 0)
            splitView.layoutSubtreeIfNeeded()
        }
        return true
    }

    private func enclosingSidebarSplitView() -> NSSplitView? {
        var current = superview
        while let candidate = current {
            if let splitView = candidate as? NSSplitView,
               splitView.isVertical,
               splitView.arrangedSubviews.count >= 2 {
                return splitView
            }
            current = candidate.superview
        }
        return nil
    }
}

/// A sidebar row button that pushes onto the navigation stack without coupling to `List(selection:)`.
private struct SidebarRowButton<LabelContent: View>: View {
    private static var rowHeight: CGFloat { 28 }

    let isSelected: Bool
    let action: () -> Void
    @ViewBuilder let label: () -> LabelContent

    @State private var isHovered = false

    var body: some View {
        Button(action: action) {
            label()
                .frame(maxWidth: .infinity, minHeight: Self.rowHeight, maxHeight: Self.rowHeight, alignment: .leading)
                .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .listRowInsets(EdgeInsets(top: 1, leading: 0, bottom: 1, trailing: 0))
        .listRowBackground(
            RoundedRectangle(cornerRadius: 8, style: .continuous)
                .fill(rowBackgroundColor)
                .padding(.horizontal, 8)
                .padding(.vertical, 1)
        )
        .onHover { isHovered = $0 }
    }

    private var rowBackgroundColor: Color {
        if isSelected {
            return Color.primary.opacity(0.12)
        }
        if isHovered {
            return Color.primary.opacity(0.06)
        }
        return .clear
    }
}

/// A sidebar row for a library playlist: a small cover thumbnail beside the title.
private struct SidebarPlaylistLabel: View {
    let playlist: PlaylistReference

    var body: some View {
        Label {
            Text(playlist.title)
                .lineLimit(1)
        } icon: {
            RemoteImage(url: NeteaseImageURL.resized(playlist.coverImageUrl, size: 48), maxPixelSize: 48) {
                RoundedRectangle(cornerRadius: 4, style: .continuous)
                    .fill(.quaternary)
                    .overlay {
                        Image(systemName: "music.note.list")
                            .font(.system(size: 9))
                            .foregroundStyle(.secondary)
                    }
            }
            .frame(width: 20, height: 20)
            .clipShape(RoundedRectangle(cornerRadius: 4, style: .continuous))
        }
    }
}
