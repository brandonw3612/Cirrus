import CirrusCore
import Foundation
import Observation

@Observable
final class AlbumDetailViewModel {
    let albumId: UInt64

    private(set) var snapshot: AlbumDetailSnapshot
    private(set) var isUpdatingSubscription = false

    @ObservationIgnored private let toast = ToastController()
    @ObservationIgnored private var session: AlbumDetailSession?
    @ObservationIgnored private var observationTask: Task<Void, Never>?
    @ObservationIgnored private var hasLoadedOnce = false
    @ObservationIgnored private let isPreview: Bool

    var toastMessage: String? {
        toast.message
    }

    init(albumId: UInt64) {
        self.albumId = albumId
        self.isPreview = false
        self.snapshot = AlbumDetailSnapshot(
            albumId: albumId,
            isLoading: true,
            isLoadingTracks: false,
            isSubscribable: false,
            isSubscribed: false,
            isMultiDisc: false,
            album: nil,
            discs: [],
            totalDurationMilliseconds: 0,
            featuredArtists: [],
            errorMessage: nil
        )
    }

    init(previewSnapshot: AlbumDetailSnapshot) {
        self.albumId = previewSnapshot.albumId
        self.isPreview = true
        self.snapshot = previewSnapshot
    }

    isolated deinit {
        observationTask?.cancel()
    }

    var album: AlbumMetadata? {
        snapshot.album
    }

    var totalTrackCount: Int {
        snapshot.discs.reduce(0) { $0 + $1.tracks.count }
    }

    /// Album rows only show an artist column for tracks whose artists differ from the album's.
    func showsArtists(for track: TrackItem) -> Bool {
        let albumArtistIds = Set(album?.artists.map(\.artistId) ?? [])
        return Set(track.artists.map(\.artistId)) != albumArtistIds
    }

    var hasTracks: Bool {
        totalTrackCount > 0
    }

    var releaseDateLabel: String? {
        guard let album,
              let date = UnixDateFormatter.shortDate(milliseconds: album.publishTimestamp) else {
            return nil
        }
        return String(localized: "Released on \(date)")
    }

    var copyrightLabel: String? {
        guard let company = album?.company?.trimmingCharacters(in: .whitespacesAndNewlines),
              !company.isEmpty else {
            return nil
        }
        return "℗ \(company)"
    }

    var albumShareURL: URL? {
        let resolved = isPreview ? nil : (try? session?.getAlbumShareUrl())
        return NeteaseShareURL.album(albumId, resolved: resolved)
    }

    func trackShareURL(for trackId: UInt64) -> URL? {
        let resolved = isPreview ? nil : (try? AlbumDetailSession.getTrackShareUrl(trackId: trackId))
        return NeteaseShareURL.track(trackId, resolved: resolved)
    }

    func artistShareURL(for artistId: UInt64) -> URL? {
        NeteaseShareURL.artist(artistId)
    }

    func filteredDiscs(matching query: String) -> [AlbumDiscGroup] {
        let trimmed = query.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return snapshot.discs }
        return snapshot.discs.compactMap { disc in
            let matches = disc.tracks.filter { track in
                track.title.localizedCaseInsensitiveContains(trimmed) ||
                track.subtitle.localizedCaseInsensitiveContains(trimmed) ||
                track.displayArtist.localizedCaseInsensitiveContains(trimmed)
            }
            guard !matches.isEmpty else { return nil }
            return AlbumDiscGroup(discTitle: disc.discTitle, tracks: matches)
        }
    }

    func formattedDiscTitle(for disc: AlbumDiscGroup, fallbackIndex: Int) -> String {
        let trimmed = disc.discTitle.trimmingCharacters(in: .whitespacesAndNewlines)
        if trimmed.isEmpty {
            return String(localized: "Disc \(fallbackIndex)")
        }
        if let numeric = Int(trimmed) {
            return String(localized: "Disc \(numeric)")
        }
        return trimmed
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
                toast.show(subscribe ? String(localized: "Added to library.") : String(localized: "Removed from library."))
            } else {
                toast.show(String(localized: "Cannot update library."))
            }
        } catch {
            toast.show(error.userFacingMessage)
        }
    }

    func copyAlbumLink() {
        guard let url = albumShareURL else { return }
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

    func openAlbumInBrowser() {
        guard let url = albumShareURL else { return }
        PasteboardService.openInBrowser(url)
    }

    func openTrackInBrowser(_ trackId: UInt64) {
        guard let url = trackShareURL(for: trackId) else { return }
        PasteboardService.openInBrowser(url)
    }

    func openArtistInBrowser(_ artistId: UInt64) {
        guard let url = artistShareURL(for: artistId) else { return }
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
            if snapshot.album == nil {
                snapshot = AlbumDetailSnapshot(
                    albumId: snapshot.albumId,
                    isLoading: false,
                    isLoadingTracks: false,
                    isSubscribable: snapshot.isSubscribable,
                    isSubscribed: snapshot.isSubscribed,
                    isMultiDisc: snapshot.isMultiDisc,
                    album: nil,
                    discs: snapshot.discs,
                    totalDurationMilliseconds: snapshot.totalDurationMilliseconds,
                    featuredArtists: snapshot.featuredArtists,
                    errorMessage: message
                )
            } else {
                toast.show(message)
            }
        }
    }

    private func ensureSession() throws -> AlbumDetailSession {
        if let session {
            return session
        }
        let created = try AlbumDetailSession.create(albumId: albumId)
        session = created
        startObserving(created)
        return created
    }

    private func startObserving(_ session: AlbumDetailSession) {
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
