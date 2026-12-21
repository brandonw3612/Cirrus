import CirrusCore
import Foundation
import Observation

@Observable
final class PlaylistDetailViewModel {
    let playlistId: UInt64

    private(set) var snapshot: PlaylistDetailSnapshot
    private(set) var isUpdatingSubscription = false
    private(set) var isStartingStation = false

    @ObservationIgnored private let toast = ToastController()
    @ObservationIgnored private var session: PlaylistDetailSession?
    @ObservationIgnored private var observationTask: Task<Void, Never>?
    @ObservationIgnored private var tracksAddedTask: Task<Void, Never>?
    @ObservationIgnored private var hasLoadedOnce = false
    @ObservationIgnored private let isPreview: Bool

    var toastMessage: String? {
        toast.message
    }

    init(playlistId: UInt64) {
        self.playlistId = playlistId
        self.isPreview = false
        self.snapshot = PlaylistDetailSnapshot(
            playlistId: playlistId,
            isLoading: true,
            isLoadingTracks: false,
            isPersonalLikelist: false,
            isIntelligentListSupported: false,
            isSubscribable: false,
            isSubscribed: false,
            canRemoveTracks: false,
            playlist: nil,
            tracks: [],
            totalDurationMilliseconds: 0,
            featuredArtists: [],
            errorMessage: nil
        )
    }

    init(previewSnapshot: PlaylistDetailSnapshot) {
        self.playlistId = previewSnapshot.playlistId
        self.isPreview = true
        self.snapshot = previewSnapshot
    }

    isolated deinit {
        observationTask?.cancel()
        tracksAddedTask?.cancel()
    }

    var playlist: PlaylistMetadata? {
        snapshot.playlist
    }

    var displayTitle: String {
        guard let playlist else { return "" }
        if snapshot.isPersonalLikelist {
            return String(localized: "My Favorites")
        }
        return playlist.title
    }

    var updatedDateLabel: String? {
        guard let playlist else { return nil }
        if playlist.type == .annual || playlist.type == .mix {
            return nil
        }
        guard let date = UnixDateFormatter.shortDate(milliseconds: playlist.updatedTimestamp) else {
            return nil
        }
        return String(localized: "Updated on \(date)")
    }

    var createdDateLabel: String? {
        guard let playlist,
              let date = UnixDateFormatter.shortDate(milliseconds: playlist.createdTimestamp) else {
            return nil
        }
        return String(localized: "Created on \(date)")
    }

    var playlistShareURL: URL? {
        let resolved = isPreview ? nil : (try? session?.getPlaylistShareUrl())
        return NeteaseShareURL.playlist(playlistId, resolved: resolved)
    }

    func trackShareURL(for trackId: UInt64) -> URL? {
        let resolved = isPreview ? nil : (try? PlaylistDetailSession.getTrackShareUrl(trackId: trackId))
        return NeteaseShareURL.track(trackId, resolved: resolved)
    }

    func artistShareURL(for artistId: UInt64) -> URL? {
        NeteaseShareURL.artist(artistId)
    }

    func filteredTracks(matching query: String) -> [TrackItem] {
        let trimmed = query.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return snapshot.tracks }
        return snapshot.tracks.filter { track in
            track.title.localizedCaseInsensitiveContains(trimmed) ||
            track.subtitle.localizedCaseInsensitiveContains(trimmed) ||
            track.displayArtist.localizedCaseInsensitiveContains(trimmed) ||
            track.albumTitle.localizedCaseInsensitiveContains(trimmed)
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
    }

    func playAll() {
        guard !isPreview, let session else { return }
        do {
            _ = try session.playAll()
        } catch {
            toast.show(error.userFacingMessage)
        }
    }

    func playFromTrack(_ trackId: UInt64) {
        guard !isPreview, let session else { return }
        do {
            _ = try session.playFromTrack(trackId: trackId)
        } catch {
            toast.show(error.userFacingMessage)
        }
    }

    func startIntelligentStation() async {
        guard !isPreview, let session, !isStartingStation else { return }
        isStartingStation = true
        defer { isStartingStation = false }

        do {
            let started = try await session.startIntelligentStation()
            if !started {
                toast.show(String(localized: "Cannot start Heartbeat Mode."))
            }
        } catch {
            toast.show(error.userFacingMessage)
        }
    }

    func playNext(_ trackId: UInt64) async {
        guard !isPreview, let session else { return }
        do {
            if try await session.playNext(trackId: trackId) {
                toast.show(String(localized: "Added to Up Next."))
            }
        } catch {
            toast.show(error.userFacingMessage)
        }
    }

    func playLast(_ trackId: UInt64) async {
        guard !isPreview, let session else { return }
        do {
            if try await session.playLast(trackId: trackId) {
                toast.show(String(localized: "Added to end of queue."))
            }
        } catch {
            toast.show(error.userFacingMessage)
        }
    }

    func setSubscription(_ subscribe: Bool) async {
        guard !isPreview, let session, !isUpdatingSubscription else { return }
        isUpdatingSubscription = true
        defer { isUpdatingSubscription = false }

        do {
            let succeeded = try await session.setSubscription(subscribe: subscribe)
            if succeeded {
                toast.show(subscribe ? String(localized: "Subscribed to playlist.") : String(localized: "Unsubscribed from playlist."))
            } else {
                toast.show(String(localized: "Cannot update subscription."))
            }
        } catch {
            toast.show(error.userFacingMessage)
        }
    }

    func removeTrack(_ trackId: UInt64) async {
        guard !isPreview, let session, snapshot.canRemoveTracks else { return }
        let playlistTitle = playlist?.title
        do {
            let succeeded = try await session.removeTracks(trackIds: [trackId])
            if succeeded {
                if let playlistTitle, !playlistTitle.isEmpty {
                    toast.show(String(localized: "Removed from playlist \"\(playlistTitle)\"."))
                } else {
                    toast.show(String(localized: "Removed from playlist."))
                }
            } else {
                if let playlistTitle, !playlistTitle.isEmpty {
                    toast.show(String(localized: "Cannot remove from playlist \"\(playlistTitle)\"."))
                } else {
                    toast.show(String(localized: "Cannot remove from playlist."))
                }
            }
        } catch is CancellationError {
            // Ignored.
        } catch {
            toast.show(error.userFacingMessage)
        }
    }

    func copyPlaylistLink() {
        guard let url = playlistShareURL else { return }
        PasteboardService.copy(url)
        toast.show(String(localized: "Link copied."))
    }

    func copyTrackLink(_ trackId: UInt64) {
        guard let url = trackShareURL(for: trackId) else { return }
        PasteboardService.copy(url)
        toast.show(String(localized: "Link copied."))
    }

    func copyArtistLink(_ artistId: UInt64) {
        guard let url = artistShareURL(for: artistId) else { return }
        PasteboardService.copy(url)
        toast.show(String(localized: "Link copied."))
    }

    func openArtistInBrowser(_ artistId: UInt64) {
        guard let url = artistShareURL(for: artistId) else { return }
        PasteboardService.openInBrowser(url)
    }

    func openPlaylistInBrowser() {
        guard let url = playlistShareURL else { return }
        PasteboardService.openInBrowser(url)
    }

    func openTrackInBrowser(_ trackId: UInt64) {
        guard let url = trackShareURL(for: trackId) else { return }
        PasteboardService.openInBrowser(url)
    }

    func shareTrack(_ trackId: UInt64) {
        guard let url = trackShareURL(for: trackId) else { return }
        PasteboardService.presentSharePicker(for: url)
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
            if snapshot.playlist == nil {
                snapshot = PlaylistDetailSnapshot(
                    playlistId: snapshot.playlistId,
                    isLoading: false,
                    isLoadingTracks: false,
                    isPersonalLikelist: snapshot.isPersonalLikelist,
                    isIntelligentListSupported: snapshot.isIntelligentListSupported,
                    isSubscribable: snapshot.isSubscribable,
                    isSubscribed: snapshot.isSubscribed,
                    canRemoveTracks: snapshot.canRemoveTracks,
                    playlist: nil,
                    tracks: snapshot.tracks,
                    totalDurationMilliseconds: snapshot.totalDurationMilliseconds,
                    featuredArtists: snapshot.featuredArtists,
                    errorMessage: message
                )
            } else {
                toast.show(message)
            }
        }
    }

    private func ensureSession() throws -> PlaylistDetailSession {
        if let session {
            return session
        }
        let created = try PlaylistDetailSession.create(playlistId: playlistId)
        session = created
        startObserving(created)
        startObservingAddedTracks()
        return created
    }

    /// Reloads the playlist when tracks are added to it from any page, so they show up here.
    private func startObservingAddedTracks() {
        tracksAddedTask?.cancel()
        guard let controller = try? LibraryController.current else { return }
        let stream = controller.playlistTracksAdded()
        let playlistId = playlistId
        tracksAddedTask = Task { [weak self] in
            do {
                for try await addedPlaylistId in stream where addedPlaylistId == playlistId {
                    guard !Task.isCancelled else { break }
                    await self?.refresh()
                }
            } catch {
                // Ignore stream cancellation / termination.
            }
        }
    }

    private func startObserving(_ session: PlaylistDetailSession) {
        observationTask?.cancel()
        observationTask = Task { [weak self] in
            do {
                for try await updated in session.snapshotChanged() {
                    guard !Task.isCancelled else { break }
                    self?.snapshot = updated
                }
            } catch {
                // Ignore stream cancellation / termination.
            }
        }
    }
}
