import CirrusCore
import Foundation
import Observation

@Observable
final class ArtistDetailViewModel {
    let artistId: UInt64

    private(set) var snapshot: ArtistDetailSnapshot
    private(set) var isUpdatingFollow = false
    private(set) var playingAlbumId: UInt64?

    @ObservationIgnored private let toast = ToastController()
    @ObservationIgnored private var session: ArtistDetailSession?
    @ObservationIgnored private var observationTask: Task<Void, Never>?
    @ObservationIgnored private var hasLoadedOnce = false
    @ObservationIgnored private let isPreview: Bool

    var toastMessage: String? {
        toast.message
    }

    init(artistId: UInt64) {
        self.artistId = artistId
        self.isPreview = false
        self.snapshot = ArtistDetailSnapshot(
            artistId: artistId,
            isLoading: true,
            isLoadingAlbums: false,
            isFollowable: false,
            isFollowing: false,
            artist: nil,
            topTracks: [],
            fullLengthAlbums: [],
            singleAlbums: [],
            liveAlbums: [],
            similarArtists: [],
            errorMessage: nil
        )
    }

    init(previewSnapshot: ArtistDetailSnapshot) {
        self.artistId = previewSnapshot.artistId
        self.isPreview = true
        self.snapshot = previewSnapshot
    }

    isolated deinit {
        observationTask?.cancel()
    }

    var artist: ArtistMetadata? {
        snapshot.artist
    }

    var aliasSubtitle: String? {
        guard let artist else { return nil }
        var parts: [String] = []
        if let translation = artist.nameTranslation?.trimmingCharacters(in: .whitespacesAndNewlines),
           !translation.isEmpty,
           translation.caseInsensitiveCompare(artist.name) != .orderedSame {
            parts.append(translation)
        }
        for alias in artist.alias {
            let trimmed = alias.trimmingCharacters(in: .whitespacesAndNewlines)
            if !trimmed.isEmpty,
               trimmed.caseInsensitiveCompare(artist.name) != .orderedSame,
               !parts.contains(where: { $0.caseInsensitiveCompare(trimmed) == .orderedSame }) {
                parts.append(trimmed)
            }
        }
        guard !parts.isEmpty else { return nil }
        return parts.joined(separator: " · ")
    }

    var hasAnyAlbums: Bool {
        !snapshot.fullLengthAlbums.isEmpty ||
        !snapshot.singleAlbums.isEmpty ||
        !snapshot.liveAlbums.isEmpty
    }

    var trimmedBiography: String {
        artist?.briefDescription.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
    }

    var artistShareURL: URL? {
        let resolved = isPreview ? nil : (try? session?.getArtistShareUrl())
        return NeteaseShareURL.artist(artistId, resolved: resolved)
    }

    func albumShareURL(for albumId: UInt64) -> URL? {
        let resolved = isPreview ? nil : (try? ArtistDetailSession.getAlbumShareUrl(albumId: albumId))
        return NeteaseShareURL.album(albumId, resolved: resolved)
    }

    func trackShareURL(for trackId: UInt64) -> URL? {
        let resolved = isPreview ? nil : (try? ArtistDetailSession.getTrackShareUrl(trackId: trackId))
        return NeteaseShareURL.track(trackId, resolved: resolved)
    }

    func otherArtistShareURL(for artistId: UInt64) -> URL? {
        NeteaseShareURL.artist(artistId)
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

    func playTopTracks() {
        guard !isPreview, let session else { return }
        do {
            _ = try session.playTopTracks()
        } catch {
            toast.show(error.userFacingMessage)
        }
    }

    func playFromTopTrack(_ trackId: UInt64) {
        guard !isPreview, let session else { return }
        do {
            _ = try session.playFromTopTrack(trackId: trackId)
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

    func playAlbum(_ album: AlbumReference) async {
        guard !isPreview, let session, playingAlbumId != album.albumId else { return }
        playingAlbumId = album.albumId
        defer {
            if playingAlbumId == album.albumId {
                playingAlbumId = nil
            }
        }

        do {
            try await session.playAlbum(albumId: album.albumId)
        } catch {
            toast.show(error.userFacingMessage)
        }
    }

    func toggleFollow() async {
        guard !isPreview,
              let session,
              let artist = snapshot.artist,
              snapshot.isFollowable,
              !isUpdatingFollow else {
            return
        }

        isUpdatingFollow = true
        defer { isUpdatingFollow = false }

        let targetFollow = !snapshot.isFollowing
        do {
            let succeeded = try await session.setFollowStatus(follow: targetFollow)
            if succeeded {
                toast.show(targetFollow ? String(localized: "Followed \(artist.name).") : String(localized: "Unfollowed \(artist.name)."))
            } else {
                toast.show(String(localized: "Cannot update follow status."))
            }
        } catch {
            toast.show(error.userFacingMessage)
        }
    }

    func copyArtistLink() {
        guard let url = artistShareURL else { return }
        PasteboardService.copy(url)
        toast.show(String(localized: "Link copied."))
    }

    func copyOtherArtistLink(_ artistId: UInt64) {
        guard let url = otherArtistShareURL(for: artistId) else { return }
        PasteboardService.copy(url)
        toast.show(String(localized: "Link copied."))
    }

    func copyAlbumLink(_ albumId: UInt64) {
        guard let url = albumShareURL(for: albumId) else { return }
        PasteboardService.copy(url)
        toast.show(String(localized: "Link copied."))
    }

    func copyTrackLink(_ trackId: UInt64) {
        guard let url = trackShareURL(for: trackId) else { return }
        PasteboardService.copy(url)
        toast.show(String(localized: "Link copied."))
    }

    func openArtistInBrowser() {
        guard let url = artistShareURL else { return }
        PasteboardService.openInBrowser(url)
    }

    func openOtherArtistInBrowser(_ artistId: UInt64) {
        guard let url = otherArtistShareURL(for: artistId) else { return }
        PasteboardService.openInBrowser(url)
    }

    func openAlbumInBrowser(_ albumId: UInt64) {
        guard let url = albumShareURL(for: albumId) else { return }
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
            if snapshot.artist == nil {
                snapshot = ArtistDetailSnapshot(
                    artistId: snapshot.artistId,
                    isLoading: false,
                    isLoadingAlbums: false,
                    isFollowable: snapshot.isFollowable,
                    isFollowing: snapshot.isFollowing,
                    artist: nil,
                    topTracks: snapshot.topTracks,
                    fullLengthAlbums: snapshot.fullLengthAlbums,
                    singleAlbums: snapshot.singleAlbums,
                    liveAlbums: snapshot.liveAlbums,
                    similarArtists: snapshot.similarArtists,
                    errorMessage: message
                )
            } else {
                toast.show(message)
            }
        }
    }

    private func ensureSession() throws -> ArtistDetailSession {
        if let session {
            return session
        }
        let created = try ArtistDetailSession.create(artistId: artistId)
        session = created
        startObserving(created)
        return created
    }

    private func startObserving(_ session: ArtistDetailSession) {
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
