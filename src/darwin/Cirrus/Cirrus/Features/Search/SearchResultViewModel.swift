import CirrusCore
import Foundation
import Observation

enum SearchResultCategory: String, CaseIterable, Identifiable {
    case topResults
    case artists
    case albums
    case tracks
    case playlists
    case profiles

    var id: String { rawValue }

    var title: String {
        switch self {
        case .topResults: return String(localized: "Top Results")
        case .artists: return String(localized: "Artists")
        case .albums: return String(localized: "Albums")
        case .tracks: return String(localized: "Tracks")
        case .playlists: return String(localized: "Playlists")
        case .profiles: return String(localized: "Profiles")
        }
    }

    var systemImage: String {
        switch self {
        case .topResults: return "sparkles"
        case .artists: return "music.microphone"
        case .albums: return "square.stack"
        case .tracks: return "music.note"
        case .playlists: return "music.note.list"
        case .profiles: return "person.2"
        }
    }
}

@Observable
final class SearchResultViewModel {
    let keyword: String

    private(set) var snapshot: SearchResultSnapshot
    private(set) var selectedCategory: SearchResultCategory = .topResults
    private(set) var playingCollectionId: UInt64?

    let isPreview: Bool

    @ObservationIgnored private let toast = ToastController()
    @ObservationIgnored private var session: SearchResultSession?
    @ObservationIgnored private var observationTask: Task<Void, Never>?
    @ObservationIgnored private var hasLoadedOnce = false

    var toastMessage: String? {
        toast.message
    }

    init(keyword: String) {
        let trimmed = keyword.trimmingCharacters(in: .whitespacesAndNewlines)
        self.keyword = trimmed
        self.isPreview = false
        self.snapshot = Self.emptySnapshot(keyword: trimmed, isLoading: true)
    }

    init(previewSnapshot: SearchResultSnapshot, selectedCategory: SearchResultCategory = .topResults) {
        self.keyword = previewSnapshot.keyword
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
        case .topResults: return snapshot.isLoadingTopResults
        case .artists: return snapshot.isLoadingArtists
        case .albums: return snapshot.isLoadingAlbums
        case .tracks: return snapshot.isLoadingTracks
        case .playlists: return snapshot.isLoadingPlaylists
        case .profiles: return snapshot.isLoadingUsers
        }
    }

    var hasCurrentCategoryItems: Bool {
        switch selectedCategory {
        case .topResults: return !snapshot.topSectionOrder.isEmpty
        case .artists: return !snapshot.artists.isEmpty
        case .albums: return !snapshot.albums.isEmpty
        case .tracks: return !snapshot.tracks.isEmpty
        case .playlists: return !snapshot.playlists.isEmpty
        case .profiles: return !snapshot.users.isEmpty
        }
    }

    var canLoadMoreCurrentCategory: Bool {
        switch selectedCategory {
        case .topResults: return false
        case .artists: return snapshot.hasMoreArtists
        case .albums: return snapshot.hasMoreAlbums
        case .tracks: return snapshot.hasMoreTracks
        case .playlists: return snapshot.hasMorePlaylists
        case .profiles: return snapshot.hasMoreUsers
        }
    }

    func loadIfNeeded() async {
        guard !isPreview, !hasLoadedOnce else { return }
        hasLoadedOnce = true
        await load()
    }

    func refresh() async {
        guard !isPreview else { return }
        await load()
        if selectedCategory != .topResults {
            await ensureCategoryLoaded(selectedCategory)
        }
    }

    func selectCategory(_ category: SearchResultCategory) async {
        guard selectedCategory != category else { return }
        selectedCategory = category
        guard !isPreview, category != .topResults else { return }
        await ensureCategoryLoaded(category)
    }

    func loadMore() async {
        guard !isPreview, selectedCategory != .topResults else { return }
        let category = selectedCategory
        do {
            let activeSession = try ensureSession()
            let updated: SearchResultSnapshot
            switch category {
            case .topResults:
                return
            case .artists:
                updated = try await activeSession.loadMoreArtists()
            case .albums:
                updated = try await activeSession.loadMoreAlbums()
            case .tracks:
                updated = try await activeSession.loadMoreTracks()
            case .playlists:
                updated = try await activeSession.loadMorePlaylists()
            case .profiles:
                updated = try await activeSession.loadMoreUsers()
            }
            snapshot = updated
        } catch is CancellationError {
            // Ignored.
        } catch {
            toast.show(error.userFacingMessage)
        }
    }

    // MARK: - Playback

    func playTopTrack(_ trackId: UInt64) {
        guard !isPreview, let session else { return }
        do { _ = try session.playTopTrack(trackId: trackId) }
        catch { toast.show(error.userFacingMessage) }
    }

    func playTopTrackNext(_ trackId: UInt64) async {
        guard !isPreview, let session else { return }
        do {
            if try await session.playTopTrackNext(trackId: trackId) {
                toast.show(String(localized: "Added to Up Next."))
            }
        } catch { toast.show(error.userFacingMessage) }
    }

    func playTopTrackLast(_ trackId: UInt64) async {
        guard !isPreview, let session else { return }
        do {
            if try await session.playTopTrackLast(trackId: trackId) {
                toast.show(String(localized: "Added to end of queue."))
            }
        } catch { toast.show(error.userFacingMessage) }
    }

    func playTrack(_ trackId: UInt64) {
        guard !isPreview, let session else { return }
        do { _ = try session.playTrack(trackId: trackId) }
        catch { toast.show(error.userFacingMessage) }
    }

    func playTrackNext(_ trackId: UInt64) async {
        guard !isPreview, let session else { return }
        do {
            if try await session.playTrackNext(trackId: trackId) {
                toast.show(String(localized: "Added to Up Next."))
            }
        } catch { toast.show(error.userFacingMessage) }
    }

    func playTrackLast(_ trackId: UInt64) async {
        guard !isPreview, let session else { return }
        do {
            if try await session.playTrackLast(trackId: trackId) {
                toast.show(String(localized: "Added to end of queue."))
            }
        } catch { toast.show(error.userFacingMessage) }
    }

    func playAlbum(_ albumId: UInt64) async {
        guard !isPreview, playingCollectionId == nil else { return }
        playingCollectionId = albumId
        defer { playingCollectionId = nil }
        do {
            let activeSession = try ensureSession()
            try await activeSession.playAlbum(albumId: albumId)
        } catch is CancellationError {
            // Ignored.
        } catch {
            toast.show(error.userFacingMessage)
        }
    }

    func playPlaylist(_ playlistId: UInt64) async {
        guard !isPreview, playingCollectionId == nil else { return }
        playingCollectionId = playlistId
        defer { playingCollectionId = nil }
        do {
            let activeSession = try ensureSession()
            try await activeSession.playPlaylist(playlistId: playlistId)
        } catch is CancellationError {
            // Ignored.
        } catch {
            toast.show(error.userFacingMessage)
        }
    }

    // MARK: - Share Links

    func artistShareURL(_ id: UInt64) -> URL? {
        let resolved = isPreview ? nil : (try? SearchResultSession.getArtistShareUrl(artistId: id))
        return NeteaseShareURL.artist(id, resolved: resolved)
    }

    func albumShareURL(_ id: UInt64) -> URL? {
        let resolved = isPreview ? nil : (try? SearchResultSession.getAlbumShareUrl(albumId: id))
        return NeteaseShareURL.album(id, resolved: resolved)
    }

    func trackShareURL(_ id: UInt64) -> URL? {
        let resolved = isPreview ? nil : (try? SearchResultSession.getTrackShareUrl(trackId: id))
        return NeteaseShareURL.track(id, resolved: resolved)
    }

    func playlistShareURL(_ id: UInt64) -> URL? {
        let resolved = isPreview ? nil : (try? SearchResultSession.getPlaylistShareUrl(playlistId: id))
        return NeteaseShareURL.playlist(id, resolved: resolved)
    }

    func userShareURL(_ id: UInt64) -> URL? {
        let resolved = isPreview ? nil : (try? SearchResultSession.getUserShareUrl(userId: id))
        return NeteaseShareURL.user(id, resolved: resolved)
    }

    func copyLink(_ url: URL?) {
        guard let url else { return }
        PasteboardService.copy(url)
        toast.show(String(localized: "Link copied."))
    }

    func openInBrowser(_ url: URL?) {
        guard let url else { return }
        PasteboardService.openInBrowser(url)
    }

    func shareURLWithPicker(_ url: URL?) {
        guard let url else { return }
        PasteboardService.presentSharePicker(for: url)
    }

    // MARK: - Private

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

    private func ensureCategoryLoaded(_ category: SearchResultCategory) async {
        do {
            let activeSession = try ensureSession()
            let updated: SearchResultSnapshot
            switch category {
            case .topResults:
                return
            case .artists:
                updated = try await activeSession.ensureArtistsLoaded()
            case .albums:
                updated = try await activeSession.ensureAlbumsLoaded()
            case .tracks:
                updated = try await activeSession.ensureTracksLoaded()
            case .playlists:
                updated = try await activeSession.ensurePlaylistsLoaded()
            case .profiles:
                updated = try await activeSession.ensureUsersLoaded()
            }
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

    private func ensureSession() throws -> SearchResultSession {
        if let session {
            return session
        }
        let created = try SearchResultSession.create(keyword: keyword)
        session = created
        startObserving(created)
        return created
    }

    private func startObserving(_ session: SearchResultSession) {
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

    private static func emptySnapshot(keyword: String, isLoading: Bool) -> SearchResultSnapshot {
        SearchResultSnapshot(
            keyword: keyword,
            isLoading: isLoading,
            isLoadingTopResults: isLoading,
            isLoadingArtists: false,
            isLoadingAlbums: false,
            isLoadingTracks: false,
            isLoadingPlaylists: false,
            isLoadingUsers: false,
            topSectionOrder: [],
            topArtists: [],
            topAlbums: [],
            topTracks: [],
            topPlaylists: [],
            topUsers: [],
            similarQueries: [],
            artists: [],
            totalArtistCount: 0,
            hasMoreArtists: true,
            albums: [],
            totalAlbumCount: 0,
            hasMoreAlbums: true,
            tracks: [],
            totalTrackCount: 0,
            hasMoreTracks: true,
            playlists: [],
            totalPlaylistCount: 0,
            hasMorePlaylists: true,
            users: [],
            totalUserCount: 0,
            hasMoreUsers: true,
            errorMessage: nil
        )
    }

    private static func snapshotWithError(from current: SearchResultSnapshot, message: String) -> SearchResultSnapshot {
        SearchResultSnapshot(
            keyword: current.keyword,
            isLoading: false,
            isLoadingTopResults: false,
            isLoadingArtists: false,
            isLoadingAlbums: false,
            isLoadingTracks: false,
            isLoadingPlaylists: false,
            isLoadingUsers: false,
            topSectionOrder: current.topSectionOrder,
            topArtists: current.topArtists,
            topAlbums: current.topAlbums,
            topTracks: current.topTracks,
            topPlaylists: current.topPlaylists,
            topUsers: current.topUsers,
            similarQueries: current.similarQueries,
            artists: current.artists,
            totalArtistCount: current.totalArtistCount,
            hasMoreArtists: current.hasMoreArtists,
            albums: current.albums,
            totalAlbumCount: current.totalAlbumCount,
            hasMoreAlbums: current.hasMoreAlbums,
            tracks: current.tracks,
            totalTrackCount: current.totalTrackCount,
            hasMoreTracks: current.hasMoreTracks,
            playlists: current.playlists,
            totalPlaylistCount: current.totalPlaylistCount,
            hasMorePlaylists: current.hasMorePlaylists,
            users: current.users,
            totalUserCount: current.totalUserCount,
            hasMoreUsers: current.hasMoreUsers,
            errorMessage: message
        )
    }
}
