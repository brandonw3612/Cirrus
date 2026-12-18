import CirrusCore
import Foundation
import SwiftUI

struct LibraryView: View {
    private static let horizontalInset: CGFloat = 32

    @Environment(AccountStore.self) private var accountStore

    @State private var viewModel: LibraryViewModel

    var onSelectAlbum: ((UInt64) -> Void)? = nil
    var onSelectArtist: ((UInt64) -> Void)? = nil

    private let albumGridColumns = [
        GridItem(.adaptive(minimum: 160, maximum: 220), spacing: 18, alignment: .top)
    ]

    private let artistGridColumns = [
        GridItem(.adaptive(minimum: 124, maximum: 156), spacing: 16, alignment: .top)
    ]

    init(
        onSelectAlbum: ((UInt64) -> Void)? = nil,
        onSelectArtist: ((UInt64) -> Void)? = nil
    ) {
        _viewModel = State(initialValue: LibraryViewModel())
        self.onSelectAlbum = onSelectAlbum
        self.onSelectArtist = onSelectArtist
    }

    #if DEBUG
    init(
        previewViewModel: LibraryViewModel,
        onSelectAlbum: ((UInt64) -> Void)? = nil,
        onSelectArtist: ((UInt64) -> Void)? = nil
    ) {
        _viewModel = State(initialValue: previewViewModel)
        self.onSelectAlbum = onSelectAlbum
        self.onSelectArtist = onSelectArtist
    }
    #endif

    private var isSignedIn: Bool {
        viewModel.isPreview ? viewModel.snapshot.isSignedIn : accountStore.isLoggedIn
    }

    private var categorySelectionBinding: Binding<LibraryCategory> {
        Binding(
            get: { viewModel.selectedCategory },
            set: { newCategory in
                Task {
                    await viewModel.selectCategory(newCategory, isLoggedIn: isSignedIn)
                }
            }
        )
    }

    var body: some View {
        Group {
            if !isSignedIn {
                signedOutStateView
            } else if viewModel.hasCurrentCategoryItems {
                contentScrollView
            } else if viewModel.snapshot.isLoading || viewModel.isCurrentCategoryLoading {
                loadingStateView
            } else if viewModel.snapshot.errorMessage != nil {
                errorStateView
            } else if viewModel.isCurrentCategoryComplete {
                emptyStateView
            } else {
                // Not loaded yet, e.g. before the core is ready or the first load has started.
                loadingStateView
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .navigationTitle("Library")
        .toolbar {
            ToolbarItem(placement: .principal) {
                GlassPicker(
                    LibraryCategory.allCases,
                    selection: categorySelectionBinding,
                    distribution: .fillEqually,
                    title: \.title,
                    systemImage: \.systemImage
                )
                .controlSize(.extraLarge)
                .disabled(!isSignedIn)
            }
            .sharedBackgroundVisibility(.hidden)

            if (viewModel.snapshot.isLoading || viewModel.isCurrentCategoryLoading) && viewModel.hasCurrentCategoryItems {
                ToolbarItem(placement: .primaryAction) {
                    ProgressView()
                        .controlSize(.small)
                        .frame(width: 24, height: 24)
                        .help("Refreshing library…")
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

    // MARK: - Main Scrollable Content

    private var contentScrollView: some View {
        ScrollView(.vertical) {
            VStack(alignment: .leading, spacing: 24) {
                switch viewModel.selectedCategory {
                case .albums:
                    albumsGrid
                case .artists:
                    artistsGrid
                }

                if viewModel.canLoadMoreCurrentCategory {
                    loadMoreFooter
                }
            }
            .padding(Self.horizontalInset)
            .padding(.bottom, 60)
        }
    }

    private var albumsGrid: some View {
        LazyVGrid(columns: albumGridColumns, spacing: 22) {
            ForEach(viewModel.snapshot.albums, id: \.albumId) { album in
                albumCard(album)
            }
        }
    }

    private var artistsGrid: some View {
        LazyVGrid(columns: artistGridColumns, spacing: 20) {
            ForEach(viewModel.snapshot.artists, id: \.artistId) { artist in
                ArtistAvatarCard(
                    artist: artist,
                    avatarSize: 112,
                    onSelect: onSelectArtist.map { handler in
                        { handler(artist.artistId) }
                    },
                    menuEntries: {
                        artistMenuEntries(for: artist)
                    }
                )
            }
        }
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
                    Task {
                        await viewModel.loadMore()
                    }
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
        .padding(.top, 8)
    }

    // MARK: - Cards & Menus

    private func albumCard(_ album: AlbumReference) -> some View {
        let isPlayingThis = viewModel.playingAlbumId == album.albumId
        let subtitle: String? = album.displayArtist.isEmpty ? nil : album.displayArtist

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

    private func albumMenuEntries(for album: AlbumReference) -> [NativeMenuEntry] {
        var entries: [NativeMenuEntry] = [
            .item(title: "Play", systemImage: "play") {
                Task { await viewModel.playAlbum(album) }
            }
        ]

        if let onSelectArtist {
            let navigableArtists = album.artists.filter { $0.artistId > 0 }
            if navigableArtists.count == 1, let artist = navigableArtists.first {
                entries.append(.divider)
                entries.append(.item(title: "Go to \(artist.name)", systemImage: "music.microphone") {
                    onSelectArtist(artist.artistId)
                })
            } else if navigableArtists.count > 1 {
                entries.append(.divider)
                entries.append(.submenu(
                    title: "Go to Artist",
                    systemImage: "music.microphone",
                    entries: navigableArtists.map { artist in
                        .item(title: artist.name, systemImage: "music.microphone") {
                            onSelectArtist(artist.artistId)
                        }
                    }
                ))
            }
        }

        entries.append(.divider)

        if let shareURL = viewModel.albumShareURL(for: album.albumId) {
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

    private func artistMenuEntries(for artist: ArtistReference) -> [NativeMenuEntry] {
        var entries: [NativeMenuEntry] = []

        if let shareURL = viewModel.artistShareURL(for: artist.artistId) {
            entries.append(.share(url: shareURL, subject: artist.name))
        }

        entries.append(.item(title: "Copy Link", systemImage: "link") {
            viewModel.copyArtistLink(artist.artistId)
        })

        entries.append(.item(title: "Open in Browser", systemImage: "safari") {
            viewModel.openArtistInBrowser(artist.artistId)
        })

        return entries
    }

    // MARK: - Empty, Signed-Out, Loading & Error States

    private var signedOutStateView: some View {
        ContentUnavailableView(
            "Sign In to View Library",
            systemImage: "square.stack",
            description: Text("Your subscribed albums and followed artists will appear here once you sign in.")
        )
    }

    private var loadingStateView: some View {
        VStack(spacing: 12) {
            ProgressView()
                .controlSize(.regular)
            Text(viewModel.selectedCategory == .albums ? "Loading albums…" : "Loading artists…")
                .font(.subheadline)
                .foregroundStyle(.secondary)
        }
    }

    private var emptyStateView: some View {
        ContentUnavailableView(
            viewModel.selectedCategory == .albums ? "No Subscribed Albums" : "No Followed Artists",
            systemImage: viewModel.selectedCategory.systemImage,
            description: Text(
                viewModel.selectedCategory == .albums
                    ? "Albums you subscribe to will appear here."
                    : "Artists you follow will appear here."
            )
        )
    }

    private var errorStateView: some View {
        ContentUnavailableView {
            Label("Unable to Load Library", systemImage: "square.stack")
        } description: {
            Text(viewModel.snapshot.errorMessage ?? "Please check your network connection and try again.")
        } actions: {
            Button {
                Task { await viewModel.retryCurrentCategory() }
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
