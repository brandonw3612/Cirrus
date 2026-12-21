import CirrusCore
import Foundation
import Observation
import OSLog

extension PlaybackMode {
    static let selectableCases: [PlaybackMode] = [
        .sequential,
        .repeatAll,
        .repeatOne,
        .shuffle,
    ]

    var symbolName: String {
        switch self {
        case .sequential: "text.line.first.and.arrowtriangle.forward"
        case .repeatAll: "repeat"
        case .repeatOne: "repeat.1"
        case .shuffle: "shuffle"
        case .unknown: "text.line.first.and.arrowtriangle.forward"
        }
    }

    var helpText: String {
        switch self {
        case .sequential: String(localized: "Sequential")
        case .repeatAll: String(localized: "Repeat All")
        case .repeatOne: String(localized: "Repeat One")
        case .shuffle: String(localized: "Shuffle")
        case .unknown: String(localized: "Playback Mode")
        }
    }
}

extension PlaybackSource {
    var isDisplayable: Bool {
        switch kind {
        case .unknown, .unknownValue:
            return false
        default:
            return true
        }
    }

    var symbolName: String {
        switch kind {
        case .playlist: "music.note.list"
        case .intelligentStation: "waveform.path.ecg"
        case .album: "square.stack"
        case .artistTopTracks: "music.microphone"
        case .searchResult: "magnifyingglass"
        case .dailyMix: "star.hexagon"
        case .browseNewTracks, .browseBanner: "globe"
        case .cloudDrive: "cloud"
        case .userTopChart: "chart.bar"
        case .personalStation: "radio"
        case .unknown, .unknownValue: "music.note"
        }
    }

    /// Secondary eyebrow label shown above the source title in the queue header.
    var headerEyebrow: String {
        switch kind {
        case .playlist: String(localized: "Playing from Playlist")
        case .intelligentStation: String(localized: "Playing from Heartbeat Mode")
        case .album: String(localized: "Playing from Album")
        case .artistTopTracks: String(localized: "Playing from Artist")
        case .searchResult: String(localized: "Playing from Search")
        case .dailyMix, .browseNewTracks, .browseBanner, .cloudDrive, .userTopChart, .personalStation:
            String(localized: "Playing from")
        case .unknown, .unknownValue: ""
        }
    }

    /// Primary display title for the source.
    var displayTitle: String {
        let trimmed = title?.trimmingCharacters(in: .whitespacesAndNewlines)
        let nonEmptyTitle = (trimmed?.isEmpty == false) ? trimmed : nil

        switch kind {
        case .playlist:
            return nonEmptyTitle ?? String(localized: "Playlist")
        case .intelligentStation:
            return nonEmptyTitle ?? String(localized: "Heartbeat Mode")
        case .album:
            return nonEmptyTitle ?? String(localized: "Album")
        case .artistTopTracks:
            return nonEmptyTitle ?? String(localized: "Artist")
        case .searchResult:
            return nonEmptyTitle ?? String(localized: "Search")
        case .dailyMix:
            return String(localized: "Daily Mix")
        case .browseNewTracks:
            return String(localized: "New Songs")
        case .browseBanner:
            return String(localized: "Featured")
        case .cloudDrive:
            return String(localized: "Cloud Drive")
        case .userTopChart:
            if let nickname = nonEmptyTitle {
                return String(localized: "\(nickname)'s Top Chart")
            }
            return String(localized: "Top Chart")
        case .personalStation:
            return String(localized: "Personal Station")
        case .unknown, .unknownValue:
            return ""
        }
    }

    static let menuSymbolName = "dot.radiowaves.left.and.right"

    var isCircularArtwork: Bool {
        kind == .artistTopTracks
    }

    func artworkURL(size: Int = 120) -> URL? {
        NeteaseImageURL.resized(artworkUrl, size: size)
    }

    /// Menu item label used in playback "More" menus when the source is navigable.
    var menuTitle: String {
        String(localized: "Go to Source (\(displayTitle))")
    }

    /// Navigable app route for this playback source, or `nil` when navigation is not supported.
    var route: AppRoute? {
        switch kind {
        case .playlist, .intelligentStation:
            guard let targetId, targetId > 0 else { return nil }
            return .playlist(targetId)
        case .album:
            guard let targetId, targetId > 0 else { return nil }
            return .album(targetId)
        case .artistTopTracks:
            guard let targetId, targetId > 0 else { return nil }
            return .artist(targetId)
        case .dailyMix:
            return .forYou
        case .browseNewTracks:
            return .browse
        case .cloudDrive:
            return .drive
        case .userTopChart:
            guard let targetId, targetId > 0 else { return nil }
            let nickname = title?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
            return .userTopChart(userId: targetId, nickname: nickname)
        case .searchResult, .browseBanner, .personalStation, .unknown, .unknownValue:
            return nil
        }
    }
}

@Observable
final class PlaybackStore {
    private(set) var trackId: UInt64?
    private(set) var trackTitle: String = "Cirrus"
    private(set) var artists: String = String(localized: "Dedicated to creators")
    private(set) var artistReferences: [ArtistReference] = []
    private(set) var albumTitle: String = ""
    private(set) var albumId: UInt64?
    private(set) var isExplicit: Bool = false
    private(set) var artworkURL: URL?
    /// Unresized artwork address of the current track, for surfaces that need a larger rendition.
    private(set) var artworkSourceURL: String?
    private(set) var playbackSource: PlaybackSource?

    private(set) var isControlAvailable: Bool = false
    private(set) var isPlaying: Bool = false
    private(set) var isPreviousAvailable: Bool = false
    private(set) var isNextAvailable: Bool = false
    private(set) var isPlaybackModeSwitchable: Bool = false
    private(set) var isQueueAvailable: Bool = false
    private(set) var isLiked: Bool = false
    private(set) var canLike: Bool = false
    private(set) var isUpdatingLike: Bool = false
    private(set) var isStartingPersonalStation: Bool = false

    private(set) var playbackMode: PlaybackMode = .sequential
    private(set) var duration: Double = 0
    private(set) var currentPosition: Double = 0
    private(set) var volume: Double = 1.0

    private(set) var equalizerPresetKey: String = "Off"
    private(set) var availableEqualizerPresetKeys: [String] = PlaybackStore.defaultEqualizerPresetKeys
    private(set) var equalizerBandFrequencies: [Double] = PlaybackStore.defaultEqualizerBandFrequencies
    private(set) var equalizerBandGains: [Double] = Array(repeating: 0, count: 10)
    private(set) var equalizerMaxGainAbsolute: Double = 12.0
    private(set) var canSelectOutputDevice: Bool = false
    private(set) var isSwitchingOutputDevice: Bool = false
    private(set) var selectedOutputDeviceId: String? = nil
    private(set) var availableOutputDevices: [AudioOutputDeviceOption] = []

    private(set) var upcomingTracks: [TrackItem] = []
    private(set) var canSkipToQueuedTrack: Bool = false
    private(set) var canRemoveFromQueue: Bool = false

    @ObservationIgnored private var session: PlaybackController?
    @ObservationIgnored private var stateTask: Task<Void, Never>?
    @ObservationIgnored private var positionTask: Task<Void, Never>?
    @ObservationIgnored private var audioSettingsTask: Task<Void, Never>?
    @ObservationIgnored private var queueTask: Task<Void, Never>?
    /// When ``currentPosition`` was last taken from the engine (or set by a seek),
    /// so smooth animations can extrapolate between the engine's coarse position ticks.
    @ObservationIgnored private var positionTimestamp: Date = .now
    @ObservationIgnored private var isScrubbing: Bool = false
    @ObservationIgnored private var suppressPositionUpdatesUntil: Date = .distantPast
    @ObservationIgnored private var hasAttached: Bool = false
    @ObservationIgnored private var isPreview: Bool = false
    @ObservationIgnored private var volumeBeforeMute: Double = 0.5

    private static let defaultEqualizerBandFrequencies: [Double] = [
        32, 64, 125, 250, 500, 1000, 2000, 4000, 8000, 16000
    ]

    private static let defaultEqualizerPresetKeys: [String] = [
        "Off",
        "Acoustic",
        "BassBooster",
        "BassReducer",
        "Classical",
        "Dance",
        "Deep",
        "Electronic",
        "HipHop",
        "Jazz",
        "Latin",
        "Loudness",
        "Lounge",
        "Piano",
        "Pop",
        "RNB",
        "Rock",
        "SmallSpeakers",
        "SpokenWord",
        "TrebleBooster",
        "TrebleReducer",
        "VocalBooster",
        "Custom"
    ]

    var isMuted: Bool {
        volume <= 0.001
    }

    var volumePercentageText: String {
        "\(Int(round(min(max(volume, 0), 1) * 100)))%"
    }

    var resolvedSelectedOutputDeviceId: String? {
        guard let selectedOutputDeviceId,
              availableOutputDevices.contains(where: { $0.id == selectedOutputDeviceId }) else {
            return nil
        }
        return selectedOutputDeviceId
    }

    var volumeSymbolName: String {
        switch volume {
        case ...0.001: "speaker.slash.fill"
        case ..<0.33: "speaker.wave.1.fill"
        case ..<0.67: "speaker.wave.2.fill"
        default: "speaker.wave.3.fill"
        }
    }

    var currentTrackShareURL: URL? {
        guard let trackId else {
            if let session, let raw = try? session.getCurrentTrackShareUrl() {
                return URL(string: raw)
            }
            return nil
        }
        let resolved = try? session?.getCurrentTrackShareUrl()
        return NeteaseShareURL.track(trackId, resolved: resolved)
    }

    /// Current track artwork resized to `size` pixels on its long side.
    func artworkURL(size: Int) -> URL? {
        NeteaseImageURL.resized(artworkSourceURL, size: size)
    }

    /// Playback position extrapolated to `date` from the last engine tick, clamped to the track duration.
    func estimatedPosition(at date: Date) -> Double {
        guard isPlaying, !isScrubbing else { return currentPosition }
        let elapsed = max(date.timeIntervalSince(positionTimestamp), 0) * 1000
        // Never extrapolate further than a few engine ticks, so a stalled engine does not run away.
        let extrapolated = currentPosition + min(elapsed, 500)
        return duration > 0 ? min(extrapolated, duration) : extrapolated
    }

    init() {}

    static func preview(
        isPlaying: Bool = false,
        isControlAvailable: Bool = true
    ) -> PlaybackStore {
        let store = PlaybackStore()
        store.isPreview = true
        store.trackId = 1
        store.trackTitle = "The View Between Villages"
        store.artists = "Noah Kahan"
        store.artistReferences = [ArtistReference(artistId: 10, name: "Noah Kahan")]
        store.albumTitle = "Stick Season"
        store.albumId = 200
        store.isExplicit = true
        store.artworkSourceURL = "https://p1.music.126.net/8ntqHPDwLCVZZcn3PXqREw==/109951168666900730.jpg"
        store.artworkURL = NeteaseImageURL.resized(store.artworkSourceURL, size: 240)
        store.playbackSource = PlaybackSource(
            kind: .album,
            title: "Stick Season",
            targetId: 200,
            artworkUrl: store.artworkSourceURL
        )
        store.isControlAvailable = isControlAvailable
        store.isPlaying = isPlaying
        store.isPreviousAvailable = true
        store.isNextAvailable = true
        store.isPlaybackModeSwitchable = true
        store.isQueueAvailable = true
        store.canLike = true
        store.duration = 200_000
        store.currentPosition = 64_000
        store.volume = 0.7
        store.canSelectOutputDevice = true
        store.availableOutputDevices = [
            AudioOutputDeviceOption(id: "MacBook Pro Speakers", name: "MacBook Pro Speakers", isDefault: true),
            AudioOutputDeviceOption(id: "AirPods Pro", name: "AirPods Pro", isDefault: false),
            AudioOutputDeviceOption(id: "Studio Display Speakers", name: "Studio Display Speakers", isDefault: false)
        ]
        store.canSkipToQueuedTrack = true
        store.canRemoveFromQueue = true
        let upcomingTitles: [String] = [
            "Northern Attitude", "Orange Juice", "Strawberry Wine", "Come Over", "Homesick", "She Calls Me Back"
        ]
        store.upcomingTracks = upcomingTitles.enumerated().map { offset, title -> TrackItem in
            let duration: Double = 180_000 + Double(offset) * 9_000
            return TrackItem(
                index: Int32(offset),
                trackId: UInt64(100 + offset),
                title: title,
                subtitle: "",
                isExplicit: offset == 2,
                artists: [],
                displayArtist: "Noah Kahan",
                albumId: nil,
                albumTitle: "Stick Season",
                albumArtworkUrl: store.artworkSourceURL,
                durationMilliseconds: duration
            )
        }
        return store
    }

    isolated deinit {
        stateTask?.cancel()
        positionTask?.cancel()
        audioSettingsTask?.cancel()
        queueTask?.cancel()
    }

    func attach() {
        guard !hasAttached else { return }
        do {
            let currentSession = try PlaybackController.current
            session = currentSession
            hasAttached = true

            refreshSnapshot()
            startObserving(currentSession)
        } catch {
            logError("Attach", error)
        }
    }

    func refreshSnapshot() {
        guard let session else { return }
        if let initialState = try? session.state {
            applyState(initialState)
        }
        if let initialTimeline = try? session.timeline {
            applyTimeline(initialTimeline, force: true)
        }
        if let initialAudioSettings = try? session.audioSettings {
            applyAudioSettings(initialAudioSettings)
        }
        if let initialQueue = try? session.queue {
            applyQueue(initialQueue)
        }
    }

    func setScrubbing(_ scrubbing: Bool) {
        isScrubbing = scrubbing
    }

    func togglePlayPause() {
        if isPreview {
            isPlaying.toggle()
            positionTimestamp = .now
            return
        }
        guard let session else { return }
        Task {
            do {
                try await session.playPause()
            } catch {
                logError("PlayPause", error)
            }
        }
    }

    func previous() {
        guard let session else { return }
        Task {
            do {
                try await session.previous()
            } catch {
                logError("Previous", error)
            }
        }
    }

    func next() {
        guard let session else { return }
        Task {
            do {
                try await session.next()
            } catch {
                logError("Next", error)
            }
        }
    }

    func seek(toMilliseconds positionMs: Double) {
        let clamped = min(max(positionMs, 0), max(duration, 0))
        currentPosition = clamped
        positionTimestamp = .now
        suppressPositionUpdatesUntil = Date().addingTimeInterval(0.35)

        guard let session else { return }
        Task {
            do {
                try await session.seek(positionMilliseconds: clamped)
            } catch {
                logError("Seek", error)
            }
        }
    }

    func setVolume(_ newVolume: Double) {
        let clamped = min(max(newVolume, 0), 1)
        if clamped > 0.001 {
            volumeBeforeMute = clamped
        }
        volume = clamped
        guard let session else { return }
        do {
            try session.setVolume(volume: clamped)
        } catch {
            logError("SetVolume", error)
        }
    }

    func increaseVolume(by step: Double = 0.1) {
        setVolume(volume + step)
    }

    func decreaseVolume(by step: Double = 0.1) {
        setVolume(volume - step)
    }

    func toggleMute() {
        if volume > 0.001 {
            volumeBeforeMute = volume
            setVolume(0)
        } else {
            setVolume(volumeBeforeMute > 0.001 ? volumeBeforeMute : 0.5)
        }
    }

    func selectEqualizerPreset(_ presetKey: String) {
        equalizerPresetKey = presetKey
        guard let session else {
            if presetKey == "Off" {
                equalizerBandGains = Array(repeating: 0, count: equalizerBandGains.count)
            }
            return
        }
        do {
            try session.selectEqualizerPreset(presetKey: presetKey)
            if let updated = try? session.audioSettings {
                applyAudioSettings(updated)
            }
        } catch {
            logError("SelectEqualizerPreset", error)
        }
    }

    func setEqualizerBandGain(at index: Int, gainDb: Double) {
        guard index >= 0, index < equalizerBandGains.count else { return }
        let limit = max(equalizerMaxGainAbsolute, 1)
        let clamped = min(max(gainDb, -limit), limit)
        equalizerBandGains[index] = clamped
        equalizerPresetKey = "Custom"

        guard let session else { return }
        do {
            try session.setEqualizerBandGain(bandIndex: Int32(index), gainDb: clamped)
        } catch {
            logError("SetEqualizerBandGain", error)
        }
    }

    func refreshOutputDevices() {
        guard let session else { return }
        do {
            let devices = try session.refreshOutputDevices()
            availableOutputDevices = devices
            if let updated = try? session.audioSettings {
                applyAudioSettings(updated)
            }
        } catch {
            logError("RefreshOutputDevices", error)
        }
    }

    func selectOutputDevice(_ deviceId: String?) {
        let normalizedTarget = (deviceId?.isEmpty == true || deviceId == "Default") ? nil : deviceId
        guard normalizedTarget != resolvedSelectedOutputDeviceId else { return }

        guard let session else {
            selectedOutputDeviceId = normalizedTarget
            return
        }

        Task {
            do {
                _ = try await session.switchOutputDevice(deviceId: normalizedTarget)
                if let updated = try? session.audioSettings {
                    applyAudioSettings(updated)
                }
            } catch {
                logError("SwitchOutputDevice", error)
            }
        }
    }

    /// Jumps playback to a track that is already in the upcoming queue.
    func skipTo(trackId: UInt64) {
        guard let session, canSkipToQueuedTrack else { return }
        Task {
            do {
                if !(try await session.skipTo(trackId: trackId)) {
                    AppLogger.playback.warning("SkipTo: track is not in the queue")
                }
            } catch {
                logError("SkipTo", error)
            }
        }
    }

    func removeFromQueue(trackId: UInt64) {
        guard let session, canRemoveFromQueue else { return }
        Task {
            do {
                _ = try await session.removeFromQueue(trackId: trackId)
            } catch {
                logError("RemoveFromQueue", error)
            }
        }
    }

    func switchPlaybackMode() {
        if isPreview {
            let cases = PlaybackMode.selectableCases
            if let currentIndex = cases.firstIndex(of: playbackMode) {
                playbackMode = cases[(currentIndex + 1) % cases.count]
            } else {
                playbackMode = .sequential
            }
            return
        }
        guard let session else { return }
        do {
            try session.switchPlaybackMode()
        } catch {
            logError("SwitchPlaybackMode", error)
        }
    }

    func setPlaybackMode(_ mode: PlaybackMode) {
        guard isPlaybackModeSwitchable, mode != playbackMode else { return }
        guard let session else {
            playbackMode = mode
            return
        }
        do {
            try session.setPlaybackMode(mode: mode)
            playbackMode = mode
        } catch {
            logError("SetPlaybackMode", error)
        }
    }

    func toggleLike() {
        if isPreview {
            guard canLike else { return }
            isLiked.toggle()
            return
        }
        guard let session, canLike, !isUpdatingLike else { return }
        isUpdatingLike = true
        Task {
            defer { isUpdatingLike = false }
            do {
                _ = try await session.toggleLike()
            } catch {
                logError("ToggleLike", error)
            }
        }
    }

    /// Replaces the queue with the signed-in user's personal radio station and starts playing it.
    func startPersonalStation() {
        guard let session, !isStartingPersonalStation else { return }
        isStartingPersonalStation = true
        Task {
            defer { isStartingPersonalStation = false }
            do {
                if !(try await session.startPersonalStation()) {
                    AppLogger.playback.warning("StartPersonalStation: station was not started")
                }
            } catch {
                logError("StartPersonalStation", error)
            }
        }
    }

    func copyCurrentTrackLink() {
        guard let url = currentTrackShareURL else { return }
        PasteboardService.copy(url)
    }

    func openCurrentTrackInBrowser() {
        guard let url = currentTrackShareURL else { return }
        PasteboardService.openInBrowser(url)
    }

    private func startObserving(_ session: PlaybackController) {
        stateTask?.cancel()
        stateTask = Task { [weak self] in
            do {
                for try await snapshot in session.stateChanged() {
                    guard !Task.isCancelled else { break }
                    self?.applyState(snapshot)
                }
            } catch {
                // Ignore stream cancellation / termination.
            }
        }

        positionTask?.cancel()
        positionTask = Task { [weak self] in
            do {
                for try await timeline in session.positionChanged(bufferingPolicy: .bufferingNewest(1)) {
                    guard !Task.isCancelled else { break }
                    self?.applyTimeline(timeline, force: false)
                }
            } catch {
                // Ignore stream cancellation / termination.
            }
        }

        audioSettingsTask?.cancel()
        audioSettingsTask = Task { [weak self] in
            do {
                for try await settings in session.audioSettingsChanged(bufferingPolicy: .bufferingNewest(1)) {
                    guard !Task.isCancelled else { break }
                    self?.applyAudioSettings(settings)
                }
            } catch {
                // Ignore stream cancellation / termination.
            }
        }

        queueTask?.cancel()
        queueTask = Task { [weak self] in
            do {
                for try await queue in session.queueChanged(bufferingPolicy: .bufferingNewest(1)) {
                    guard !Task.isCancelled else { break }
                    self?.applyQueue(queue)
                }
            } catch {
                // Ignore stream cancellation / termination.
            }
        }
    }

    private func applyState(_ snapshot: PlaybackStateSnapshot) {
        isControlAvailable = snapshot.isControlAvailable
        isPlaying = snapshot.isPlaying
        isPreviousAvailable = snapshot.isPreviousAvailable
        isNextAvailable = snapshot.isNextAvailable
        isPlaybackModeSwitchable = snapshot.isPlaybackModeSwitchable
        isQueueAvailable = snapshot.isQueueAvailable
        playbackMode = snapshot.playbackMode
        isLiked = snapshot.isLiked
        canLike = snapshot.canLike
        playbackSource = snapshot.playbackSource

        if abs(volume - snapshot.volume) >= 0.002 {
            volume = snapshot.volume
        }

        if let track = snapshot.currentTrack {
            let trackChanged = trackId != track.trackId
            trackId = track.trackId
            trackTitle = track.title
            artists = track.displayArtist
            artistReferences = track.artists
            albumTitle = track.albumTitle
            albumId = track.albumId
            isExplicit = track.isExplicit
            artworkSourceURL = track.albumArtworkUrl
            artworkURL = NeteaseImageURL.resized(track.albumArtworkUrl, size: 240)

            if snapshot.durationMilliseconds > 0 {
                duration = snapshot.durationMilliseconds
            } else if track.durationMilliseconds > 0 {
                duration = track.durationMilliseconds
            }
            if trackChanged {
                currentPosition = snapshot.positionMilliseconds
                positionTimestamp = .now
            }
        } else {
            trackId = nil
            trackTitle = "Cirrus"
            artists = String(localized: "Dedicated to creators")
            artistReferences = []
            albumTitle = ""
            albumId = nil
            isExplicit = false
            artworkSourceURL = nil
            artworkURL = nil
            duration = 0
            currentPosition = 0
        }
    }

    private func applyTimeline(_ timeline: PlaybackTimelineSnapshot, force: Bool) {
        if timeline.durationMilliseconds > 0 {
            duration = timeline.durationMilliseconds
        }
        guard force || (!isScrubbing && Date() >= suppressPositionUpdatesUntil) else {
            return
        }
        currentPosition = timeline.positionMilliseconds
        positionTimestamp = .now
    }

    private func applyQueue(_ queue: PlaybackQueueSnapshot) {
        canSkipToQueuedTrack = queue.isAvailable && queue.canSkipTo
        canRemoveFromQueue = queue.isAvailable && queue.canRemove
        let tracks = queue.isAvailable ? queue.upcomingTracks : []
        if tracks != upcomingTracks {
            upcomingTracks = tracks
        }
    }

    private func applyAudioSettings(_ settings: AudioSettingsSnapshot) {
        equalizerPresetKey = settings.equalizerPresetKey
        if !settings.availableEqualizerPresetKeys.isEmpty {
            availableEqualizerPresetKeys = settings.availableEqualizerPresetKeys
        }
        if !settings.equalizerBandFrequencies.isEmpty {
            equalizerBandFrequencies = settings.equalizerBandFrequencies
        }
        if !settings.equalizerBandGains.isEmpty {
            equalizerBandGains = settings.equalizerBandGains
        }
        if settings.equalizerMaxGainAbsolute > 0 {
            equalizerMaxGainAbsolute = settings.equalizerMaxGainAbsolute
        }
        canSelectOutputDevice = settings.canSelectOutputDevice
        isSwitchingOutputDevice = settings.isSwitchingOutputDevice
        selectedOutputDeviceId = settings.selectedOutputDeviceId
        availableOutputDevices = settings.availableOutputDevices
    }

    private func logError(_ operation: String, _ error: Error) {
        if let dotSwiftError = error as? DotSwiftError {
            AppLogger.playback.error(
                "\(operation, privacy: .public) failed [\(dotSwiftError.typeName, privacy: .public)]: \(dotSwiftError.message, privacy: .public)"
            )
        } else {
            AppLogger.playback.error(
                "\(operation, privacy: .public) failed: \(error.localizedDescription, privacy: .public)"
            )
        }
    }
}
