import CirrusCore
import Foundation
import Observation

enum PlaybackChartPeriod: String, CaseIterable, Identifiable {
    case pastWeek
    case allTime

    var id: String { rawValue }

    var title: String {
        switch self {
        case .pastWeek: return String(localized: "Past Week")
        case .allTime: return String(localized: "All Time")
        }
    }

    var isRecentWeek: Bool {
        self == .pastWeek
    }
}

@Observable
final class ChartViewModel {
    let userId: UInt64
    let nickname: String

    private(set) var snapshot: UserPlaybackChartSnapshot
    private(set) var selectedPeriod: PlaybackChartPeriod = .pastWeek

    let isPreview: Bool

    @ObservationIgnored private let toast = ToastController()
    @ObservationIgnored private var session: UserPlaybackChartSession?
    @ObservationIgnored private var observationTask: Task<Void, Never>?
    @ObservationIgnored private var hasLoadedOnce = false

    var toastMessage: String? {
        toast.message
    }

    init(userId: UInt64, nickname: String) {
        self.userId = userId
        self.nickname = nickname
        self.isPreview = false
        self.snapshot = UserPlaybackChartSnapshot(
            userId: userId,
            nickname: nickname,
            isLoading: true,
            isLoadingWeekly: true,
            isLoadingAllTime: false,
            weeklyTracks: [],
            allTimeTracks: [],
            errorMessage: nil
        )
    }

    init(previewSnapshot: UserPlaybackChartSnapshot, selectedPeriod: PlaybackChartPeriod = .pastWeek) {
        self.userId = previewSnapshot.userId
        self.nickname = previewSnapshot.nickname
        self.isPreview = true
        self.snapshot = previewSnapshot
        self.selectedPeriod = selectedPeriod
    }

    isolated deinit {
        observationTask?.cancel()
        try? session?.cancelLoad()
    }

    var displayTitle: String {
        nickname.isEmpty ? String(localized: "Top Chart") : String(localized: "\(nickname)'s Top Chart")
    }

    var currentTracks: [PlaybackChartTrackItem] {
        switch selectedPeriod {
        case .pastWeek: return snapshot.weeklyTracks
        case .allTime: return snapshot.allTimeTracks
        }
    }

    var isCurrentPeriodLoading: Bool {
        switch selectedPeriod {
        case .pastWeek: return snapshot.isLoadingWeekly
        case .allTime: return snapshot.isLoadingAllTime
        }
    }

    func trackShareURL(for trackId: UInt64) -> URL? {
        let resolved = isPreview ? nil : (try? UserPlaybackChartSession.getTrackShareUrl(trackId: trackId))
        return NeteaseShareURL.track(trackId, resolved: resolved)
    }

    func loadIfNeeded() async {
        guard !isPreview, !hasLoadedOnce else { return }
        hasLoadedOnce = true
        await load()
    }

    func refresh() async {
        guard !isPreview else { return }
        await load()
        if selectedPeriod == .allTime && snapshot.allTimeTracks.isEmpty {
            await ensurePeriodLoaded(.allTime)
        }
    }

    func selectPeriod(_ period: PlaybackChartPeriod) async {
        guard selectedPeriod != period else { return }
        selectedPeriod = period
        guard !isPreview else { return }
        await ensurePeriodLoaded(period)
    }

    func playAll() {
        guard !isPreview, let session else { return }
        do { _ = try session.playAll(recentWeek: selectedPeriod.isRecentWeek) }
        catch { toast.show(error.userFacingMessage) }
    }

    func playFromTrack(_ trackId: UInt64) {
        guard !isPreview, let session else { return }
        do { _ = try session.playFromTrack(trackId: trackId, recentWeek: selectedPeriod.isRecentWeek) }
        catch { toast.show(error.userFacingMessage) }
    }

    func playNext(_ trackId: UInt64) async {
        guard !isPreview, let session else { return }
        do {
            if try await session.playNext(trackId: trackId, recentWeek: selectedPeriod.isRecentWeek) {
                toast.show(String(localized: "Added to Up Next."))
            }
        } catch { toast.show(error.userFacingMessage) }
    }

    func playLast(_ trackId: UInt64) async {
        guard !isPreview, let session else { return }
        do {
            if try await session.playLast(trackId: trackId, recentWeek: selectedPeriod.isRecentWeek) {
                toast.show(String(localized: "Added to end of queue."))
            }
        } catch { toast.show(error.userFacingMessage) }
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
            if currentTracks.isEmpty {
                snapshot = Self.snapshotWithError(from: snapshot, message: message)
            } else {
                toast.show(message)
            }
        }
    }

    private func ensurePeriodLoaded(_ period: PlaybackChartPeriod) async {
        do {
            let activeSession = try ensureSession()
            let updated = period == .pastWeek
                ? try await activeSession.ensureWeeklyLoaded()
                : try await activeSession.ensureAllTimeLoaded()
            snapshot = updated
        } catch is CancellationError {
            // Ignored.
        } catch {
            let message = error.userFacingMessage
            if currentTracks.isEmpty {
                snapshot = Self.snapshotWithError(from: snapshot, message: message)
            } else {
                toast.show(message)
            }
        }
    }

    private func ensureSession() throws -> UserPlaybackChartSession {
        if let session {
            return session
        }
        let created = try UserPlaybackChartSession.create(userId: userId, nickname: nickname)
        session = created
        startObserving(created)
        return created
    }

    private func startObserving(_ session: UserPlaybackChartSession) {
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

    private static func snapshotWithError(from current: UserPlaybackChartSnapshot, message: String) -> UserPlaybackChartSnapshot {
        UserPlaybackChartSnapshot(
            userId: current.userId,
            nickname: current.nickname,
            isLoading: false,
            isLoadingWeekly: false,
            isLoadingAllTime: false,
            weeklyTracks: current.weeklyTracks,
            allTimeTracks: current.allTimeTracks,
            errorMessage: message
        )
    }
}
