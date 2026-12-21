import CirrusCore
import Foundation
import OSLog
import Observation

/// Which secondary panel the playback detail page shows beside the artwork.
/// Raw values match the shared `PlaybackControlViewMode` preference on Windows.
enum PlaybackDetailMode: Int, CaseIterable, Identifiable {
    /// Non-cover side panel modes, eliminating unreachable `.cover` branches when rendering the panel.
    enum SidePanel: Hashable {
        case lyrics
        case queue
    }

    case cover = 0
    case lyrics = 1
    case queue = 2

    var id: Int { rawValue }

    var sidePanel: SidePanel? {
        switch self {
        case .cover: nil
        case .lyrics: .lyrics
        case .queue: .queue
        }
    }

    var systemImage: String {
        switch self {
        case .cover: "opticaldisc"
        case .lyrics: "quote.bubble"
        case .queue: "list.bullet"
        }
    }

    var helpText: String {
        switch self {
        case .cover: String(localized: "Artwork")
        case .lyrics: String(localized: "Lyrics")
        case .queue: String(localized: "Up Next")
        }
    }
}

/// Playback detail page state: view-mode / lyrics preferences and on-demand lyrics
/// for the current track through ``LyricsSession`` (mirrors the WinUI `PlaybackControlViewModel`).
@Observable
final class PlaybackDetailViewModel {
    static let minLyricsFontSize: Double = 16
    static let maxLyricsFontSize: Double = 40
    private static let lyricsFontSizeStep: Double = 4

    private enum DefaultsKey {
        static let viewMode = "PlaybackDetail.ViewMode"
        static let isTranslationVisible = "PlaybackDetail.IsLyricsTranslationVisible"
        static let lyricsFontSize = "PlaybackDetail.LyricsBaseFontSize"
    }

    var mode: PlaybackDetailMode {
        didSet {
            guard mode != oldValue else { return }
            defaults?.set(mode.rawValue, forKey: DefaultsKey.viewMode)
        }
    }

    var isTranslationVisible: Bool {
        didSet {
            defaults?.set(isTranslationVisible, forKey: DefaultsKey.isTranslationVisible)
        }
    }

    private(set) var lyricsFontSize: Double {
        didSet {
            defaults?.set(lyricsFontSize, forKey: DefaultsKey.lyricsFontSize)
        }
    }

    private(set) var lyrics: LyricsSnapshot = PlaybackDetailViewModel.emptyLyrics

    @ObservationIgnored private let defaults: UserDefaults?
    @ObservationIgnored private let isPreview: Bool
    @ObservationIgnored private var session: LyricsSession?
    @ObservationIgnored private var trackingGeneration = 0

    var canIncreaseFontSize: Bool { lyricsFontSize < Self.maxLyricsFontSize }
    var canDecreaseFontSize: Bool { lyricsFontSize > Self.minLyricsFontSize }

    init(
        defaults: UserDefaults = .standard,
        isPreview: Bool = ProcessInfo.processInfo.environment["XCODE_RUNNING_FOR_PREVIEWS"] == "1"
    ) {
        self.defaults = isPreview ? nil : defaults
        self.isPreview = isPreview
        if isPreview {
            self.mode = .cover
            self.isTranslationVisible = true
            self.lyricsFontSize = 24
        } else {
            self.mode = PlaybackDetailMode(rawValue: defaults.integer(forKey: DefaultsKey.viewMode)) ?? .cover
            self.isTranslationVisible = defaults.object(forKey: DefaultsKey.isTranslationVisible) as? Bool ?? false
            let storedFontSize = defaults.object(forKey: DefaultsKey.lyricsFontSize) as? Double ?? 24
            self.lyricsFontSize = min(max(storedFontSize, Self.minLyricsFontSize), Self.maxLyricsFontSize)
        }
    }

    #if DEBUG
        init(previewMode: PlaybackDetailMode, lyrics: LyricsSnapshot) {
            self.defaults = nil
            self.isPreview = true
            self.mode = previewMode
            self.isTranslationVisible = true
            self.lyricsFontSize = 24
            self.lyrics = lyrics
        }
    #endif

    isolated deinit {
        try? session?.dispose()
    }

    func increaseFontSize() {
        lyricsFontSize = min(lyricsFontSize + Self.lyricsFontSizeStep, Self.maxLyricsFontSize)
    }

    func decreaseFontSize() {
        lyricsFontSize = max(lyricsFontSize - Self.lyricsFontSizeStep, Self.minLyricsFontSize)
    }

    /// Tracks lyrics updates for the lifetime of the calling task (intended for SwiftUI `.task(id:)`).
    /// Cancelling the task cancels both the snapshot stream and any in-flight load, then stops tracking.
    func trackLyrics(currentTrackId: UInt64?) async {
        guard !isPreview else { return }

        trackingGeneration += 1
        let generation = trackingGeneration

        do {
            let session = try self.session ?? LyricsSession.create()
            self.session = session

            await withTaskGroup(of: Void.self) { group in
                // Subscribe before calling `startTracking()` / reading `snapshot` so no update is missed.
                group.addTask { @MainActor [weak self] in
                    do {
                        for try await snapshot in session.snapshotChanged(bufferingPolicy: .bufferingNewest(1)) {
                            guard !Task.isCancelled else { break }
                            self?.apply(snapshot)
                        }
                    } catch {
                        // Ignore stream cancellation / termination.
                    }
                }

                do {
                    try session.startTracking()
                    let snapshot = try session.snapshot
                    apply(snapshot)

                    if let currentTrackId,
                        snapshot.trackId != currentTrackId || (!snapshot.hasLyrics && !snapshot.isLoading)
                    {
                        group.addTask { @MainActor [weak self] in
                            do {
                                _ = try await session.load()
                            } catch is CancellationError {
                                // Superseded by a newer load or by hiding the page.
                            } catch {
                                // Failure is retained on the snapshot's error message.
                                self?.logError("LoadLyrics", error)
                            }
                        }
                    }
                } catch {
                    logError("ActivateLyrics", error)
                    group.cancelAll()
                }

                await group.waitForAll()
            }

            if trackingGeneration == generation {
                do {
                    try session.stopTracking()
                } catch {
                    logError("StopTracking", error)
                }
            }
        } catch {
            logError("ActivateLyrics", error)
        }
    }

    private func apply(_ snapshot: LyricsSnapshot) {
        guard snapshot != lyrics else { return }
        lyrics = snapshot
    }

    private func logError(_ operation: String, _ error: Error) {
        if let dotSwiftError = error as? DotSwiftError {
            AppLogger.playback.error(
                "Lyrics \(operation, privacy: .public) failed [\(dotSwiftError.typeName, privacy: .public)]: \(dotSwiftError.message, privacy: .public)"
            )
        } else {
            AppLogger.playback.error(
                "Lyrics \(operation, privacy: .public) failed: \(error.localizedDescription, privacy: .public)"
            )
        }
    }

    private static let emptyLyrics = LyricsSnapshot(
        trackId: nil,
        isLoading: false,
        hasLyrics: false,
        hasTranslation: false,
        hasWordByWordLyrics: false,
        lines: [],
        additionalContent: nil,
        syncedLyricsContributor: nil,
        translationContributor: nil,
        errorMessage: nil
    )
}
