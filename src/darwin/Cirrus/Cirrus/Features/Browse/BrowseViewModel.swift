import CirrusCore
import Foundation
import Observation

@Observable
final class BrowseViewModel {
    private(set) var snapshot: BrowseSnapshot
    private(set) var playingCollectionId: UInt64?

    let isPreview: Bool

    @ObservationIgnored private let toast = ToastController()
    @ObservationIgnored private var session: BrowseSession?
    @ObservationIgnored private var observationTask: Task<Void, Never>?
    @ObservationIgnored private var hasLoadedOnce = false

    var toastMessage: String? {
        toast.message
    }

    init() {
        self.isPreview = false
        self.snapshot = BrowseSnapshot(
            isLoading: true,
            banners: [],
            featuredPlaylists: [],
            newTracks: [],
            newAlbums: [],
            charts: [],
            topArtists: [],
            errorMessage: nil
        )
    }

    init(previewSnapshot: BrowseSnapshot) {
        self.isPreview = true
        self.snapshot = previewSnapshot
    }

    isolated deinit {
        observationTask?.cancel()
        try? session?.cancelLoad()
    }

    var hasAnyContent: Bool {
        !snapshot.banners.isEmpty ||
        !snapshot.featuredPlaylists.isEmpty ||
        !snapshot.newTracks.isEmpty ||
        !snapshot.newAlbums.isEmpty ||
        !snapshot.charts.isEmpty ||
        !snapshot.topArtists.isEmpty
    }

    func loadIfNeeded() async {
        guard !isPreview, !hasLoadedOnce else { return }
        hasLoadedOnce = true
        await load()
    }

    func refresh() async {
        guard !isPreview else { return }
        await load()
    }

    // MARK: - Playback

    func playAllNewTracks() {
        guard !isPreview, let session else { return }
        do { _ = try session.playAll() }
        catch { toast.show(error.userFacingMessage) }
    }

    func playFromNewTrack(_ trackId: UInt64) {
        guard !isPreview, let session else { return }
        do { _ = try session.playFromTrack(trackId: trackId) }
        catch { toast.show(error.userFacingMessage) }
    }

    func playNewTrackNext(_ trackId: UInt64) async {
        guard !isPreview, let session else { return }
        do {
            if try await session.playNext(trackId: trackId) {
                toast.show(String(localized: "Added to Up Next."))
            }
        } catch { toast.show(error.userFacingMessage) }
    }

    func playNewTrackLast(_ trackId: UInt64) async {
        guard !isPreview, let session else { return }
        do {
            if try await session.playLast(trackId: trackId) {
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

    func playBannerTrack(_ trackId: UInt64) async {
        guard !isPreview else { return }
        do {
            let activeSession = try ensureSession()
            try await activeSession.playBannerTrack(trackId: trackId)
        } catch is CancellationError {
            // Ignored.
        } catch {
            toast.show(error.userFacingMessage)
        }
    }

    // MARK: - Share Links

    func albumShareURL(_ id: UInt64) -> URL? {
        let resolved = isPreview ? nil : (try? BrowseSession.getAlbumShareUrl(albumId: id))
        return NeteaseShareURL.album(id, resolved: resolved)
    }

    func artistShareURL(_ id: UInt64) -> URL? {
        let resolved = isPreview ? nil : (try? BrowseSession.getArtistShareUrl(artistId: id))
        return NeteaseShareURL.artist(id, resolved: resolved)
    }

    func playlistShareURL(_ id: UInt64) -> URL? {
        let resolved = isPreview ? nil : (try? BrowseSession.getPlaylistShareUrl(playlistId: id))
        return NeteaseShareURL.playlist(id, resolved: resolved)
    }

    func trackShareURL(_ id: UInt64) -> URL? {
        let resolved = isPreview ? nil : (try? BrowseSession.getTrackShareUrl(trackId: id))
        return NeteaseShareURL.track(id, resolved: resolved)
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
            if hasAnyContent {
                toast.show(message)
            } else {
                snapshot = BrowseSnapshot(
                    isLoading: false,
                    banners: [],
                    featuredPlaylists: [],
                    newTracks: [],
                    newAlbums: [],
                    charts: [],
                    topArtists: [],
                    errorMessage: message
                )
            }
        }
    }

    private func ensureSession() throws -> BrowseSession {
        if let session {
            return session
        }
        let created = try BrowseSession.create()
        session = created
        startObserving(created)
        return created
    }

    private func startObserving(_ session: BrowseSession) {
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
}
