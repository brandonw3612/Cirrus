import CirrusCore
import Foundation
import Observation

enum LibraryCategory: String, CaseIterable, Identifiable {
    case albums
    case artists

    var id: String { rawValue }

    var title: String {
        switch self {
        case .albums: return String(localized: "Albums")
        case .artists: return String(localized: "Artists")
        }
    }

    var systemImage: String {
        switch self {
        case .albums: return "square.stack"
        case .artists: return "music.microphone"
        }
    }
}

@Observable
final class LibraryViewModel {
    private(set) var snapshot: LibraryPageSnapshot
    private(set) var selectedCategory: LibraryCategory = .albums
    private(set) var playingAlbumId: UInt64?

    let isPreview: Bool

    @ObservationIgnored private let toast = ToastController()
    @ObservationIgnored private var session: LibrarySession?
    @ObservationIgnored private var observationTask: Task<Void, Never>?
    @ObservationIgnored private var hasLoadedOnce = false

    var toastMessage: String? {
        toast.message
    }

    init() {
        self.isPreview = false
        self.snapshot = Self.emptySnapshot(isSignedIn: false, isLoading: false)
    }

    init(previewSnapshot: LibraryPageSnapshot, selectedCategory: LibraryCategory = .albums) {
        self.isPreview = true
        self.snapshot = previewSnapshot
        self.selectedCategory = selectedCategory
    }

    isolated deinit {
        observationTask?.cancel()
        try? session?.cancelLoad()
    }

    var isCurrentCategoryLoading: Bool {
        switch selectedCategory {
        case .albums: return snapshot.isLoadingAlbums
        case .artists: return snapshot.isLoadingArtists
        }
    }

    var hasCurrentCategoryItems: Bool {
        switch selectedCategory {
        case .albums: return !snapshot.albums.isEmpty
        case .artists: return !snapshot.artists.isEmpty
        }
    }

    /// Whether the current category's content is known in full, so having no items means it is really empty.
    /// Before the first load starts (or finishes), it is not.
    var isCurrentCategoryComplete: Bool {
        switch selectedCategory {
        case .albums: return snapshot.hasLoadedAlbums
        case .artists: return !snapshot.hasMoreArtists
        }
    }

    /// Only artists are paginated: the session loads the complete album list with the page.
    var canLoadMoreCurrentCategory: Bool {
        switch selectedCategory {
        case .albums: return false
        case .artists: return snapshot.hasMoreArtists
        }
    }

    func albumShareURL(for albumId: UInt64) -> URL? {
        let resolved = isPreview ? nil : (try? LibrarySession.getAlbumShareUrl(albumId: albumId))
        return NeteaseShareURL.album(albumId, resolved: resolved)
    }

    func artistShareURL(for artistId: UInt64) -> URL? {
        let resolved = isPreview ? nil : (try? LibrarySession.getArtistShareUrl(artistId: artistId))
        return NeteaseShareURL.artist(artistId, resolved: resolved)
    }

    func loadIfNeeded(isLoggedIn: Bool) async {
        guard !isPreview else { return }
        guard isLoggedIn else {
            hasLoadedOnce = false
            snapshot = Self.emptySnapshot(isSignedIn: false, isLoading: false)
            return
        }
        guard !hasLoadedOnce else { return }
        hasLoadedOnce = true
        await refresh()
    }

    func handleAccountChange(isLoggedIn: Bool) async {
        guard !isPreview else { return }
        if !isLoggedIn {
            try? session?.cancelLoad()
            hasLoadedOnce = false
            await load()
            return
        }
        hasLoadedOnce = true
        await refresh()
    }

    func selectCategory(_ category: LibraryCategory, isLoggedIn: Bool) async {
        guard selectedCategory != category else { return }
        selectedCategory = category
        guard !isPreview, isLoggedIn else { return }
        await ensureCategoryLoaded(category)
    }

    func refresh() async {
        guard !isPreview else { return }
        await load()
        if selectedCategory == .artists && snapshot.isSignedIn && snapshot.artists.isEmpty && snapshot.hasMoreArtists {
            await ensureCategoryLoaded(.artists)
        }
    }

    func retryCurrentCategory() async {
        guard !isPreview else { return }
        switch selectedCategory {
        case .albums:
            await refresh()
        case .artists:
            await loadMore()
        }
    }

    /// Loads the next page of artists.
    func loadMore() async {
        guard !isPreview, selectedCategory == .artists else { return }
        do {
            let activeSession = try ensureSession()
            snapshot = try await activeSession.loadMoreArtists()
        } catch is CancellationError {
            // Ignored.
        } catch {
            let message = error.userFacingMessage
            if hasItems(for: .artists) {
                toast.show(message)
            } else {
                snapshot = Self.snapshotWithError(from: snapshot, message: message)
            }
        }
    }

    func playAlbum(_ album: AlbumReference) async {
        guard !isPreview, playingAlbumId == nil else { return }
        playingAlbumId = album.albumId
        defer { playingAlbumId = nil }
        do {
            let activeSession = try ensureSession()
            try await activeSession.playAlbum(albumId: album.albumId)
        } catch is CancellationError {
            // Ignored.
        } catch {
            toast.show(error.userFacingMessage)
        }
    }

    func copyAlbumLink(_ albumId: UInt64) {
        guard let url = albumShareURL(for: albumId) else { return }
        PasteboardService.copy(url)
        toast.show(String(localized: "Link copied."))
    }

    func copyArtistLink(_ artistId: UInt64) {
        guard let url = artistShareURL(for: artistId) else { return }
        PasteboardService.copy(url)
        toast.show(String(localized: "Link copied."))
    }

    func openAlbumInBrowser(_ albumId: UInt64) {
        guard let url = albumShareURL(for: albumId) else { return }
        PasteboardService.openInBrowser(url)
    }

    func openArtistInBrowser(_ artistId: UInt64) {
        guard let url = artistShareURL(for: artistId) else { return }
        PasteboardService.openInBrowser(url)
    }

    private func load() async {
        do {
            let activeSession = try ensureSession()
            let updated = try await activeSession.load()
            snapshot = updated
        } catch is CancellationError {
            // Ignored.
        } catch {
            let message = error.userFacingMessage
            if hasCurrentCategoryItems {
                toast.show(message)
            } else {
                snapshot = Self.snapshotWithError(from: snapshot, message: message)
            }
        }
    }

    /// Loads the first page of artists unless it is already loaded or loading.
    /// Albums need nothing: they load with the page.
    private func ensureCategoryLoaded(_ category: LibraryCategory) async {
        guard category == .artists else { return }
        do {
            let activeSession = try ensureSession()
            snapshot = try await activeSession.ensureArtistsLoaded()
        } catch is CancellationError {
            // Ignored.
        } catch {
            let message = error.userFacingMessage
            if hasItems(for: category) {
                toast.show(message)
            } else {
                snapshot = Self.snapshotWithError(from: snapshot, message: message)
            }
        }
    }

    private func hasItems(for category: LibraryCategory) -> Bool {
        switch category {
        case .albums: return !snapshot.albums.isEmpty
        case .artists: return !snapshot.artists.isEmpty
        }
    }

    private func ensureSession() throws -> LibrarySession {
        if let session {
            return session
        }
        let created = try LibrarySession.create()
        session = created
        startObserving(created)
        return created
    }

    private func startObserving(_ session: LibrarySession) {
        observationTask?.cancel()
        let stream = session.snapshotChanged(bufferingPolicy: .bufferingNewest(1))
        observationTask = Task { [weak self] in
            do {
                for try await updated in stream {
                    guard !Task.isCancelled else { break }
                    self?.snapshot = updated
                }
            } catch {
                // Ignore stream cancellation / termination.
            }
        }
    }

    private static func emptySnapshot(isSignedIn: Bool, isLoading: Bool) -> LibraryPageSnapshot {
        LibraryPageSnapshot(
            isSignedIn: isSignedIn,
            isLoading: isLoading,
            isLoadingAlbums: false,
            isLoadingArtists: false,
            albums: [],
            totalAlbumCount: 0,
            hasLoadedAlbums: false,
            artists: [],
            totalArtistCount: 0,
            hasMoreArtists: isSignedIn,
            errorMessage: nil
        )
    }

    private static func snapshotWithError(from current: LibraryPageSnapshot, message: String) -> LibraryPageSnapshot {
        LibraryPageSnapshot(
            isSignedIn: current.isSignedIn,
            isLoading: false,
            isLoadingAlbums: false,
            isLoadingArtists: false,
            albums: current.albums,
            totalAlbumCount: current.totalAlbumCount,
            hasLoadedAlbums: current.hasLoadedAlbums,
            artists: current.artists,
            totalArtistCount: current.totalArtistCount,
            hasMoreArtists: current.hasMoreArtists,
            errorMessage: message
        )
    }
}
