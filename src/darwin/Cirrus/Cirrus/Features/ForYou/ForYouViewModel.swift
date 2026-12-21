import CirrusCore
import Foundation
import Observation

@Observable
final class ForYouViewModel {
    private(set) var snapshot: ForYouSnapshot
    private(set) var playingCollectionId: UInt64?

    let isPreview: Bool

    @ObservationIgnored private let toast = ToastController()
    @ObservationIgnored private var session: ForYouSession?
    @ObservationIgnored private var observationTask: Task<Void, Never>?
    @ObservationIgnored private var hasLoadedOnce = false

    var toastMessage: String? {
        toast.message
    }

    init() {
        self.isPreview = false
        self.snapshot = Self.emptySnapshot(isSignedIn: true, isLoading: true)
    }

    init(previewSnapshot: ForYouSnapshot) {
        self.isPreview = true
        self.snapshot = previewSnapshot
    }

    isolated deinit {
        observationTask?.cancel()
        try? session?.cancelLoad()
    }

    var hasAnyContent: Bool {
        !snapshot.dailyMixTracks.isEmpty ||
        !snapshot.dailyPlaylists.isEmpty ||
        !snapshot.newReleases.isEmpty
    }

    /// Loads once per page. The session shows the local cache and requests only what it lacks,
    /// so reopening the page does not send requests again.
    func loadIfNeeded(isLoggedIn: Bool) async {
        guard !isPreview else { return }
        guard isLoggedIn else {
            hasLoadedOnce = false
            snapshot = Self.emptySnapshot(isSignedIn: false, isLoading: false)
            return
        }
        guard !hasLoadedOnce else { return }
        hasLoadedOnce = true
        await load(refreshing: false)
    }

    func handleAccountChange(isLoggedIn: Bool) async {
        guard !isPreview else { return }
        try? session?.cancelLoad()
        hasLoadedOnce = isLoggedIn
        await load(refreshing: false)
    }

    /// Requests every section again, unless a refresh ran within the session's cooldown.
    func refresh() async {
        guard !isPreview else { return }
        await load(refreshing: true)
    }

    // MARK: - Playback

    func playAllDailyMix() {
        guard !isPreview, let session else { return }
        do { _ = try session.playAll() }
        catch { toast.show(error.userFacingMessage) }
    }

    func playFromDailyMixTrack(_ trackId: UInt64) {
        guard !isPreview, let session else { return }
        do { _ = try session.playFromTrack(trackId: trackId) }
        catch { toast.show(error.userFacingMessage) }
    }

    func playDailyMixTrackNext(_ trackId: UInt64) async {
        guard !isPreview, let session else { return }
        do {
            if try await session.playNext(trackId: trackId) {
                toast.show(String(localized: "Added to Up Next."))
            }
        } catch { toast.show(error.userFacingMessage) }
    }

    func playDailyMixTrackLast(_ trackId: UInt64) async {
        guard !isPreview, let session else { return }
        do {
            if try await session.playLast(trackId: trackId) {
                toast.show(String(localized: "Added to end of queue."))
            }
        } catch { toast.show(error.userFacingMessage) }
    }

    /// Plays a release with the tracks already on the page, without a request.
    func playNewRelease(_ albumId: UInt64) {
        guard !isPreview, let session else { return }
        do {
            if !(try session.playNewRelease(albumId: albumId)) {
                toast.show(String(localized: "This release has no playable tracks."))
            }
        } catch { toast.show(error.userFacingMessage) }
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

    func albumShareURL(_ id: UInt64) -> URL? {
        let resolved = isPreview ? nil : (try? ForYouSession.getAlbumShareUrl(albumId: id))
        return NeteaseShareURL.album(id, resolved: resolved)
    }

    func playlistShareURL(_ id: UInt64) -> URL? {
        let resolved = isPreview ? nil : (try? ForYouSession.getPlaylistShareUrl(playlistId: id))
        return NeteaseShareURL.playlist(id, resolved: resolved)
    }

    func trackShareURL(_ id: UInt64) -> URL? {
        let resolved = isPreview ? nil : (try? ForYouSession.getTrackShareUrl(trackId: id))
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

    private func load(refreshing: Bool) async {
        do {
            let activeSession = try ensureSession()
            let updated = refreshing ? try await activeSession.refresh() : try await activeSession.load()
            snapshot = updated
        } catch is CancellationError {
            // Ignored.
        } catch {
            let message = error.userFacingMessage
            if hasAnyContent {
                // Sections that loaded stay on the page; only the failure is reported.
                toast.show(message)
            } else {
                snapshot = Self.emptySnapshot(isSignedIn: snapshot.isSignedIn, isLoading: false, errorMessage: message)
            }
        }
    }

    private func ensureSession() throws -> ForYouSession {
        if let session {
            return session
        }
        let created = try ForYouSession.create()
        session = created
        startObserving(created)
        return created
    }

    private func startObserving(_ session: ForYouSession) {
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

    private static func emptySnapshot(isSignedIn: Bool, isLoading: Bool, errorMessage: String? = nil) -> ForYouSnapshot {
        ForYouSnapshot(
            isLoading: isLoading,
            isSignedIn: isSignedIn,
            dailyMixTracks: [],
            dailyPlaylists: [],
            newReleases: [],
            errorMessage: errorMessage
        )
    }
}
