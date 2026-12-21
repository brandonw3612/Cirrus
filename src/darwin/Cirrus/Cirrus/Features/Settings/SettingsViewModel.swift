import CirrusCore
import Foundation
import Observation

extension AudioQuality {
    var displayName: String {
        switch self {
        case .standard: String(localized: "Standard (128 kbps)")
        case .higher: String(localized: "Higher (320 kbps)")
        case .lossless: String(localized: "Lossless")
        case .hiRes: String(localized: "Hi-Res")
        case .spatial: String(localized: "Spatial Audio")
        case .surround: String(localized: "Surround")
        case .master: String(localized: "Master")
        case .unknown: String(localized: "Unknown")
        }
    }
}

extension ProxyMode {
    static let selectableCases: [ProxyMode] = [.noProxy, .systemProxy, .customProxy]

    var displayName: String {
        switch self {
        case .noProxy: String(localized: "Off")
        case .systemProxy: String(localized: "System")
        case .customProxy: String(localized: "Custom")
        case .unknown: String(localized: "Off")
        }
    }
}

@Observable
final class SettingsViewModel {
    private(set) var snapshot: SettingsSnapshot
    private(set) var lastFm: LastFmStateSnapshot

    var proxyModeDraft: ProxyMode
    var customProxyHostDraft: String
    var customProxyPortDraft: String
    var proxyValidationError: String?
    var proxyStatusMessage: String?

    @ObservationIgnored let isPreview: Bool

    @ObservationIgnored private var settingsController: SettingsController?
    @ObservationIgnored private var lastFmController: LastFmController?
    @ObservationIgnored private var settingsTask: Task<Void, Never>?
    @ObservationIgnored private var lastFmTask: Task<Void, Never>?
    @ObservationIgnored private var hasAttached = false

    init() {
        self.isPreview = false
        let initialSettings = Self.defaultSnapshot()
        self.snapshot = initialSettings
        self.lastFm = Self.defaultLastFmSnapshot()
        self.proxyModeDraft = initialSettings.proxyMode
        self.customProxyHostDraft = initialSettings.customProxyHost
        self.customProxyPortDraft = initialSettings.customProxyPort.map(String.init) ?? ""
    }

    init(
        previewSnapshot: SettingsSnapshot = SettingsViewModel.defaultSnapshot(),
        previewLastFm: LastFmStateSnapshot = SettingsViewModel.defaultLastFmSnapshot()
    ) {
        self.isPreview = true
        self.snapshot = previewSnapshot
        self.lastFm = previewLastFm
        self.proxyModeDraft = previewSnapshot.proxyMode
        self.customProxyHostDraft = previewSnapshot.customProxyHost
        self.customProxyPortDraft = previewSnapshot.customProxyPort.map(String.init) ?? ""
    }

    isolated deinit {
        settingsTask?.cancel()
        lastFmTask?.cancel()
    }

    var availableAudioQualities: [AudioQuality] {
        let base = snapshot.availableAudioQualities
        if base.isEmpty {
            return [.standard, .higher]
        }
        return base
    }

    var selectedAudioQuality: AudioQuality {
        let qualities = availableAudioQualities
        if qualities.contains(snapshot.audioQuality) {
            return snapshot.audioQuality
        }
        return qualities.contains(.higher) ? .higher : (qualities.first ?? .standard)
    }

    var hasPendingCustomProxyChanges: Bool {
        guard proxyModeDraft == .customProxy else { return false }
        let trimmedHost = customProxyHostDraft.trimmingCharacters(in: .whitespacesAndNewlines)
        let savedPort = snapshot.customProxyPort.map(String.init) ?? ""
        let trimmedPort = customProxyPortDraft.trimmingCharacters(in: .whitespacesAndNewlines)
        return snapshot.proxyMode != .customProxy
            || trimmedHost != snapshot.customProxyHost
            || trimmedPort != savedPort
    }

    func attachIfNeeded(isCoreReady: Bool) {
        guard !isPreview, isCoreReady, !hasAttached else { return }
        hasAttached = true

        if let controller = try? SettingsController.current {
            settingsController = controller
            if let current = try? controller.state {
                applySettingsSnapshot(current, syncProxyDraft: true)
            }
            let stream = controller.stateChanged(bufferingPolicy: .bufferingNewest(1))
            settingsTask = Task { [weak self] in
                do {
                    for try await updated in stream {
                        guard !Task.isCancelled else { break }
                        self?.applySettingsSnapshot(updated, syncProxyDraft: false)
                    }
                } catch {
                    // Ignore stream cancellation / termination.
                }
            }
        }

        if let controller = try? LastFmController.current {
            lastFmController = controller
            if let current = try? controller.state {
                lastFm = current
            }
            let stream = controller.stateChanged(bufferingPolicy: .bufferingNewest(1))
            lastFmTask = Task { [weak self] in
                do {
                    for try await updated in stream {
                        guard !Task.isCancelled else { break }
                        self?.lastFm = updated
                    }
                } catch {
                    // Ignore stream cancellation / termination.
                }
            }
        }
    }

    func setAudioQuality(_ quality: AudioQuality) {
        if isPreview {
            snapshot = copySnapshot(audioQuality: quality)
            return
        }
        try? settingsController?.setAudioQuality(quality: quality)
    }

    func setDirectSwitchEnabled(_ enabled: Bool) {
        if isPreview {
            snapshot = copySnapshot(isDirectSwitchEnabled: enabled)
            return
        }
        try? settingsController?.setDirectSwitchEnabled(enabled: enabled)
    }

    func setAudioCrossfadeEnabled(_ enabled: Bool) {
        if isPreview {
            snapshot = copySnapshot(isAudioCrossfadeEnabled: enabled)
            return
        }
        try? settingsController?.setAudioCrossfadeEnabled(enabled: enabled)
    }

    func setAudioCrossfadeDuration(_ duration: Double) {
        let clamped = min(max(duration.rounded(), 3), 12)
        if isPreview {
            snapshot = copySnapshot(audioCrossfadeDuration: clamped)
            return
        }
        try? settingsController?.setAudioCrossfadeDuration(durationSeconds: clamped)
    }

    func setIpFixEnabled(_ enabled: Bool) {
        if isPreview {
            snapshot = copySnapshot(isIpFixEnabled: enabled)
            return
        }
        try? settingsController?.setIpFixEnabled(enabled: enabled)
    }

    func setHttpFallbackEnabled(_ enabled: Bool) {
        if isPreview {
            snapshot = copySnapshot(isHttpFallbackEnabled: enabled)
            return
        }
        try? settingsController?.setHttpFallbackEnabled(enabled: enabled)
    }

    func selectProxyMode(_ mode: ProxyMode) {
        proxyModeDraft = mode
        proxyValidationError = nil
        proxyStatusMessage = nil

        if mode == .customProxy {
            if customProxyHostDraft.isEmpty && !snapshot.customProxyHost.isEmpty {
                customProxyHostDraft = snapshot.customProxyHost
                customProxyPortDraft = snapshot.customProxyPort.map(String.init) ?? ""
            }
            return
        }

        if isPreview {
            snapshot = copySnapshot(proxyMode: mode)
            return
        }

        _ = try? settingsController?.tryApplyNetworkProxy(
            mode: mode,
            customHost: nil,
            customPort: nil
        )
    }

    func applyCustomProxy() {
        proxyValidationError = nil
        proxyStatusMessage = nil

        let trimmedHost = customProxyHostDraft.trimmingCharacters(in: .whitespacesAndNewlines)
        let trimmedPort = customProxyPortDraft.trimmingCharacters(in: .whitespacesAndNewlines)
        let parsedPort = Int32(trimmedPort)

        if isPreview {
            guard !trimmedHost.isEmpty, let port = parsedPort, (1...65535).contains(port) else {
                proxyValidationError = String(localized: "Enter a valid hostname or IP address and a port between 1 and 65535.")
                return
            }
            snapshot = copySnapshot(
                proxyMode: .customProxy,
                customProxyHost: trimmedHost,
                customProxyPort: port
            )
            proxyStatusMessage = String(localized: "Proxy settings saved.")
            return
        }

        let succeeded = (try? settingsController?.tryApplyNetworkProxy(
            mode: .customProxy,
            customHost: trimmedHost,
            customPort: parsedPort
        )) ?? false

        if succeeded {
            customProxyHostDraft = trimmedHost
            if let parsedPort {
                customProxyPortDraft = String(parsedPort)
            }
            proxyStatusMessage = String(localized: "Proxy settings saved.")
        } else {
            proxyValidationError = String(localized: "Enter a valid hostname or IP address and a port between 1 and 65535.")
        }
    }

    func lastFmAuthenticationURL() -> URL? {
        guard !isPreview,
              let raw = try? lastFmController?.getAuthenticationUrl(),
              let url = URL(string: raw) else {
            return nil
        }
        return url
    }

    func completeLastFmCallback(_ callbackUrl: String) async -> Bool {
        guard !isPreview, let controller = lastFmController else { return false }
        return (try? await controller.completeAuthenticationFromCallback(callbackUrl: callbackUrl)) ?? false
    }

    func disconnectLastFm() {
        if isPreview {
            lastFm = LastFmStateSnapshot(
                isAvailable: true,
                isConfigured: true,
                isAuthenticated: false,
                isAuthenticating: false,
                username: nil
            )
            return
        }
        try? lastFmController?.logOut()
    }

    private func applySettingsSnapshot(_ updated: SettingsSnapshot, syncProxyDraft: Bool) {
        let previous = snapshot
        snapshot = updated
        if syncProxyDraft || previous.proxyMode != updated.proxyMode {
            proxyModeDraft = updated.proxyMode
        }
        if syncProxyDraft || previous.customProxyHost != updated.customProxyHost {
            customProxyHostDraft = updated.customProxyHost
        }
        if syncProxyDraft || previous.customProxyPort != updated.customProxyPort {
            customProxyPortDraft = updated.customProxyPort.map(String.init) ?? ""
        }
    }

    private func copySnapshot(
        audioQuality: AudioQuality? = nil,
        isDirectSwitchEnabled: Bool? = nil,
        isAudioCrossfadeEnabled: Bool? = nil,
        audioCrossfadeDuration: Double? = nil,
        proxyMode: ProxyMode? = nil,
        customProxyHost: String? = nil,
        customProxyPort: Int32?? = nil,
        isIpFixEnabled: Bool? = nil,
        isHttpFallbackEnabled: Bool? = nil
    ) -> SettingsSnapshot {
        SettingsSnapshot(
            audioQuality: audioQuality ?? snapshot.audioQuality,
            availableAudioQualities: snapshot.availableAudioQualities,
            isDirectSwitchEnabled: isDirectSwitchEnabled ?? snapshot.isDirectSwitchEnabled,
            isAudioCrossfadeEnabled: isAudioCrossfadeEnabled ?? snapshot.isAudioCrossfadeEnabled,
            audioCrossfadeDuration: audioCrossfadeDuration ?? snapshot.audioCrossfadeDuration,
            proxyMode: proxyMode ?? snapshot.proxyMode,
            customProxyHost: customProxyHost ?? snapshot.customProxyHost,
            customProxyPort: customProxyPort ?? snapshot.customProxyPort,
            isIpFixEnabled: isIpFixEnabled ?? snapshot.isIpFixEnabled,
            isHttpFallbackEnabled: isHttpFallbackEnabled ?? snapshot.isHttpFallbackEnabled
        )
    }

    nonisolated static func defaultSnapshot() -> SettingsSnapshot {
        SettingsSnapshot(
            audioQuality: .higher,
            availableAudioQualities: [.standard, .higher],
            isDirectSwitchEnabled: false,
            isAudioCrossfadeEnabled: true,
            audioCrossfadeDuration: 6,
            proxyMode: .noProxy,
            customProxyHost: "",
            customProxyPort: nil,
            isIpFixEnabled: false,
            isHttpFallbackEnabled: false
        )
    }

    nonisolated static func defaultLastFmSnapshot() -> LastFmStateSnapshot {
        LastFmStateSnapshot(
            isAvailable: false,
            isConfigured: false,
            isAuthenticated: false,
            isAuthenticating: false,
            username: nil
        )
    }
}
