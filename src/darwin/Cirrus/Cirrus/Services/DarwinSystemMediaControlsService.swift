import AppKit
import CirrusCore
import Foundation
import MediaPlayer

nonisolated final class DarwinSystemMediaControlsService: SystemMediaControlsBridge, @unchecked Sendable {
    private static let artworkPixelSize = 600
    private static let artworkRetryDelay: Duration = .seconds(2)

    private var commandDispatcher: SystemMediaCommandDispatcher?
    private var commandTargets: [(command: MPRemoteCommand, target: Any)] = []

    private var capabilities = SystemMediaControlCapabilities(
        isEnabled: false,
        canPlay: false,
        canPause: false,
        canStop: false,
        canNext: false,
        canPrevious: false,
        canSeek: false
    )
    private var playbackStatus: SystemMediaPlaybackStatus = .stopped
    private var currentTimeline: SystemMediaTimeline?
    private var currentTrack: SystemMediaTrackMetadata?
    private var currentArtwork: MPMediaItemArtwork?
    private var artworkTask: Task<Void, Never>?
    private var isDisposed = false

    init() {
        DispatchQueue.main.async { [self] in
            registerRemoteCommandsOnMain()
        }
    }

    func attachCommandDispatcher(dispatcher: SystemMediaCommandDispatcher) throws {
        DispatchQueue.main.async { [self] in
            guard !isDisposed else { return }
            commandDispatcher = dispatcher
        }
    }

    func updateCapabilities(capabilities: SystemMediaControlCapabilities) throws {
        DispatchQueue.main.async { [self] in
            guard !isDisposed else { return }
            let enabledChanged = self.capabilities.isEnabled != capabilities.isEnabled
            self.capabilities = capabilities
            applyCapabilitiesOnMain()
            if enabledChanged {
                applyNowPlayingOnMain()
            }
        }
    }

    func updatePlaybackStatus(status: SystemMediaPlaybackStatus) throws {
        DispatchQueue.main.async { [self] in
            guard !isDisposed else { return }
            playbackStatus = status
            applyNowPlayingOnMain()
        }
    }

    func updateTimeline(position: SystemMediaTimeline?) throws {
        DispatchQueue.main.async { [self] in
            guard !isDisposed else { return }
            currentTimeline = position
            applyNowPlayingOnMain()
        }
    }

    func updateMetadata(track: SystemMediaTrackMetadata?) throws {
        DispatchQueue.main.async { [self] in
            guard !isDisposed else { return }

            let previousTrackId = currentTrack?.trackId
            currentTrack = track
            if track == nil || previousTrackId != track?.trackId {
                currentTimeline = nil
            }

            artworkTask?.cancel()
            artworkTask = nil
            currentArtwork = nil

            applyNowPlayingOnMain()

            if let track,
               let imageUrl = NeteaseImageURL.resized(
                   track.albumArtworkUri?.absoluteString,
                   size: Self.artworkPixelSize
               ),
               imageUrl.scheme?.lowercased() == "https" {
                let trackId = track.trackId
                artworkTask = Task { [weak self] in
                    await self?.loadArtwork(from: imageUrl, trackId: trackId)
                }
            }
        }
    }

    func reset() throws {
        performOnMain { [self] in
            guard !isDisposed else { return }
            artworkTask?.cancel()
            artworkTask = nil
            capabilities = SystemMediaControlCapabilities(
                isEnabled: false,
                canPlay: false,
                canPause: false,
                canStop: false,
                canNext: false,
                canPrevious: false,
                canSeek: false
            )
            playbackStatus = .stopped
            currentTimeline = nil
            currentTrack = nil
            currentArtwork = nil

            applyCapabilitiesOnMain()
            applyNowPlayingOnMain()
        }
    }

    func dispose() throws {
        performOnMain { [self] in
            guard !isDisposed else { return }
            isDisposed = true

            artworkTask?.cancel()
            artworkTask = nil
            commandDispatcher = nil
            currentTimeline = nil
            currentTrack = nil
            currentArtwork = nil

            for entry in commandTargets {
                entry.command.removeTarget(entry.target)
                entry.command.isEnabled = false
            }
            commandTargets.removeAll()

            let center = MPNowPlayingInfoCenter.default()
            center.playbackState = .stopped
            center.nowPlayingInfo = nil
        }
    }

    private func performOnMain(_ block: @escaping @Sendable () -> Void) {
        if Thread.isMainThread {
            block()
        } else {
            DispatchQueue.main.async(execute: block)
        }
    }

    private func registerRemoteCommandsOnMain() {
        guard !isDisposed else { return }

        let commandCenter = MPRemoteCommandCenter.shared()
        registerCommand(commandCenter.playCommand) { [weak self] _ in
            self?.handleCommand(.play) ?? .commandFailed
        }
        registerCommand(commandCenter.pauseCommand) { [weak self] _ in
            self?.handleCommand(.pause) ?? .commandFailed
        }
        registerCommand(commandCenter.togglePlayPauseCommand) { [weak self] _ in
            self?.handleCommand(.togglePlayPause) ?? .commandFailed
        }
        registerCommand(commandCenter.stopCommand) { [weak self] _ in
            self?.handleCommand(.stop) ?? .commandFailed
        }
        registerCommand(commandCenter.previousTrackCommand) { [weak self] _ in
            self?.handleCommand(.previous) ?? .commandFailed
        }
        registerCommand(commandCenter.nextTrackCommand) { [weak self] _ in
            self?.handleCommand(.next) ?? .commandFailed
        }
        registerCommand(commandCenter.changePlaybackPositionCommand) { [weak self] event in
            self?.handleSeekCommand(event) ?? .commandFailed
        }

        applyCapabilitiesOnMain()
    }

    private func registerCommand(
        _ command: MPRemoteCommand,
        handler: @escaping (MPRemoteCommandEvent) -> MPRemoteCommandHandlerStatus
    ) {
        let target = command.addTarget(handler: handler)
        commandTargets.append((command, target))
    }

    private func applyCapabilitiesOnMain() {
        let commandCenter = MPRemoteCommandCenter.shared()
        let enabled = capabilities.isEnabled
        commandCenter.playCommand.isEnabled = enabled && capabilities.canPlay
        commandCenter.pauseCommand.isEnabled = enabled && capabilities.canPause
        commandCenter.togglePlayPauseCommand.isEnabled = enabled && (capabilities.canPlay || capabilities.canPause)
        commandCenter.stopCommand.isEnabled = enabled && capabilities.canStop
        commandCenter.nextTrackCommand.isEnabled = enabled && capabilities.canNext
        commandCenter.previousTrackCommand.isEnabled = enabled && capabilities.canPrevious
        commandCenter.changePlaybackPositionCommand.isEnabled = enabled && capabilities.canSeek
    }

    private func applyNowPlayingOnMain() {
        let center = MPNowPlayingInfoCenter.default()
        guard let track = currentTrack, capabilities.isEnabled || playbackStatus != .stopped else {
            center.playbackState = .stopped
            center.nowPlayingInfo = nil
            return
        }

        var info: [String: Any] = [
            MPNowPlayingInfoPropertyMediaType: MPNowPlayingInfoMediaType.audio.rawValue,
            MPNowPlayingInfoPropertyIsLiveStream: false,
            MPMediaItemPropertyTitle: track.title,
            MPMediaItemPropertyArtist: track.displayArtist,
            MPMediaItemPropertyAlbumTitle: track.displayAlbum,
            MPMediaItemPropertyPersistentID: NSNumber(value: track.trackId),
            MPNowPlayingInfoPropertyDefaultPlaybackRate: 1.0,
            MPNowPlayingInfoPropertyPlaybackRate: (playbackStatus == .playing && currentTimeline != nil) ? 1.0 : 0.0
        ]

        let totalDuration: TimeInterval?
        if let timeline = currentTimeline, timeline.total > 0 {
            totalDuration = timeline.total
        } else if track.duration > 0 {
            totalDuration = track.duration
        } else {
            totalDuration = nil
        }

        if let totalDuration {
            info[MPMediaItemPropertyPlaybackDuration] = totalDuration
        }

        let rawElapsed = max(0, currentTimeline?.current ?? 0)
        let elapsed = totalDuration.map { min(rawElapsed, $0) } ?? rawElapsed
        info[MPNowPlayingInfoPropertyElapsedPlaybackTime] = elapsed

        if let currentArtwork {
            info[MPMediaItemPropertyArtwork] = currentArtwork
        }

        center.nowPlayingInfo = info
        center.playbackState = mapPlaybackState(playbackStatus)
    }

    private func loadArtwork(from url: URL, trackId: UInt64) async {
        let maxPixelSize = CGFloat(Self.artworkPixelSize)
        var loadedImage = await ImageCacheStore.shared.loadImage(from: url, maxPixelSize: maxPixelSize)

        // Metadata is only pushed once per track, so retry once to recover from transient network failures.
        if loadedImage == nil {
            try? await Task.sleep(for: Self.artworkRetryDelay)
            guard !Task.isCancelled else { return }
            loadedImage = await ImageCacheStore.shared.loadImage(from: url, maxPixelSize: maxPixelSize)
        }

        guard !Task.isCancelled, let cgImage = loadedImage else { return }

        DispatchQueue.main.async { [weak self] in
            guard let self,
                  !self.isDisposed,
                  self.currentTrack?.trackId == trackId else {
                return
            }

            let size = NSSize(width: cgImage.width, height: cgImage.height)
            let image = NSImage(cgImage: cgImage, size: size)
            self.currentArtwork = MPMediaItemArtwork(boundsSize: size) { _ in image }
            self.applyNowPlayingOnMain()
        }
    }

    private func handleCommand(_ command: SystemMediaCommand) -> MPRemoteCommandHandlerStatus {
        guard !isDisposed else { return .commandFailed }
        guard let dispatcher = commandDispatcher else { return .noActionableNowPlayingItem }

        do {
            try dispatcher.dispatch(command: command, requestedPosition: nil)
            return .success
        } catch {
            return .commandFailed
        }
    }

    private func handleSeekCommand(_ event: MPRemoteCommandEvent) -> MPRemoteCommandHandlerStatus {
        guard !isDisposed else { return .commandFailed }
        guard let positionEvent = event as? MPChangePlaybackPositionCommandEvent,
              positionEvent.positionTime.isFinite else {
            return .commandFailed
        }
        guard let dispatcher = commandDispatcher else { return .noActionableNowPlayingItem }

        do {
            let position = max(0, positionEvent.positionTime)
            try dispatcher.dispatch(command: .seek, requestedPosition: position)
            return .success
        } catch {
            return .commandFailed
        }
    }

    private func mapPlaybackState(_ status: SystemMediaPlaybackStatus) -> MPNowPlayingPlaybackState {
        switch status {
        case .playing:
            return .playing
        case .paused, .buffering:
            return .paused
        case .stopped, .unknown:
            return .stopped
        }
    }
}
