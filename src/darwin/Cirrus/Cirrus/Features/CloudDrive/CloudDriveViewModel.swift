import CirrusCore
import Foundation
import Observation

@Observable
final class CloudDriveViewModel {
    private(set) var snapshot: CloudDriveSnapshot

    let isPreview: Bool

    @ObservationIgnored private let toast = ToastController()
    @ObservationIgnored private var session: CloudDriveSession?
    @ObservationIgnored private var observationTask: Task<Void, Never>?
    @ObservationIgnored private var hasLoadedOnce = false

    var toastMessage: String? {
        toast.message
    }

    init() {
        self.isPreview = false
        self.snapshot = Self.emptySnapshot(isSignedIn: false, isLoading: false)
    }

    init(previewSnapshot: CloudDriveSnapshot) {
        self.isPreview = true
        self.snapshot = previewSnapshot
    }

    isolated deinit {
        observationTask?.cancel()
        try? session?.cancelLoad()
    }

    var trackCount: Int {
        max(snapshot.tracks.count, Int(snapshot.totalTrackCount))
    }

    var summaryText: String? {
        guard !snapshot.tracks.isEmpty else { return nil }
        var parts: [String] = [
            String(localized: "\(trackCount) songs")
        ]
        if snapshot.totalDurationMilliseconds > 0 {
            parts.append(DurationFormatter.playlistSummary(milliseconds: snapshot.totalDurationMilliseconds))
        }
        if snapshot.totalFileSizeBytes > 0 {
            parts.append(ByteCountFormatter.string(fromByteCount: snapshot.totalFileSizeBytes, countStyle: .file))
        }
        return parts.joined(separator: " · ")
    }

    func trackShareURL(for trackId: UInt64) -> URL? {
        let resolved = isPreview ? nil : (try? CloudDriveSession.getTrackShareUrl(trackId: trackId))
        return NeteaseShareURL.track(trackId, resolved: resolved)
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

    func loadIfNeeded(isLoggedIn: Bool) async {
        guard !isPreview else { return }
        guard isLoggedIn else {
            hasLoadedOnce = false
            snapshot = Self.emptySnapshot(isSignedIn: false, isLoading: false)
            return
        }
        guard !hasLoadedOnce else { return }
        hasLoadedOnce = true
        await load()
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

    func copyTrackLink(_ trackId: UInt64) {
        guard let url = trackShareURL(for: trackId) else { return }
        PasteboardService.copy(url)
        toast.show(String(localized: "Link copied."))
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
            if snapshot.tracks.isEmpty {
                snapshot = Self.snapshotWithError(from: snapshot, message: message)
            } else {
                toast.show(message)
            }
        }
    }

    private func ensureSession() throws -> CloudDriveSession {
        if let session {
            return session
        }
        let created = try CloudDriveSession.create()
        session = created
        startObserving(created)
        return created
    }

    private func startObserving(_ session: CloudDriveSession) {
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

    private static func emptySnapshot(isSignedIn: Bool, isLoading: Bool) -> CloudDriveSnapshot {
        CloudDriveSnapshot(
            isSignedIn: isSignedIn,
            isLoading: isLoading,
            isLoadingTracks: false,
            tracks: [],
            totalTrackCount: 0,
            hasLoadedTracks: false,
            totalDurationMilliseconds: 0,
            totalFileSizeBytes: 0,
            errorMessage: nil
        )
    }

    private static func snapshotWithError(from current: CloudDriveSnapshot, message: String) -> CloudDriveSnapshot {
        CloudDriveSnapshot(
            isSignedIn: current.isSignedIn,
            isLoading: false,
            isLoadingTracks: false,
            tracks: current.tracks,
            totalTrackCount: current.totalTrackCount,
            hasLoadedTracks: current.hasLoadedTracks,
            totalDurationMilliseconds: current.totalDurationMilliseconds,
            totalFileSizeBytes: current.totalFileSizeBytes,
            errorMessage: message
        )
    }
}
