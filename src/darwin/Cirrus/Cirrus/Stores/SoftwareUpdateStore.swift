import Foundation
import Observation
import OSLog
import Sparkle

/// Origin category for the Sparkle appcast feed.
nonisolated enum UpdateSourceKind: Equatable, Sendable {
    case officialGitHub
    case customStaticMirror
}

/// Normalized Sparkle update source resolved from user input or defaults.
nonisolated struct ResolvedUpdateSource: Equatable, Sendable {
    let kind: UpdateSourceKind
    let displayValue: String
    let feedURL: URL
}

/// Parses and validates Cirrus software update sources, mirroring the Windows Velopack rules:
/// accepts either the official GitHub slug (`brandonw3612/Cirrus`) / repo URL, or a
/// custom static HTTP(S) mirror base URL (appending `appcast.xml`) or direct `.xml` feed URL.
nonisolated enum UpdateSourceResolver {
    static let officialGitHubSlug = "brandonw3612/Cirrus"
    static let officialGitHubRepoURLString = "https://github.com/brandonw3612/Cirrus"
    static let defaultAppcastFileName = "appcast.xml"

    static let officialFeedURL = URL(
        string: "https://github.com/brandonw3612/Cirrus/releases/latest/download/appcast.xml"
    )!

    static let defaultSource = ResolvedUpdateSource(
        kind: .officialGitHub,
        displayValue: officialGitHubSlug,
        feedURL: officialFeedURL
    )

    static let presetSources: [String] = [
        officialGitHubSlug
    ]

    static func resolve(_ rawInput: String?) -> ResolvedUpdateSource? {
        guard let rawInput else { return nil }
        let trimmed = rawInput.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return nil }

        let canonical = stripTrailingSlashes(trimmed)
        if canonical.caseInsensitiveCompare(officialGitHubSlug) == .orderedSame
            || canonical.caseInsensitiveCompare(officialGitHubRepoURLString) == .orderedSame
            || canonical.caseInsensitiveCompare(officialFeedURL.absoluteString) == .orderedSame {
            return defaultSource
        }

        // Reject inputs with embedded whitespace before parsing as URL.
        guard trimmed.rangeOfCharacter(from: .whitespacesAndNewlines) == nil,
              var components = URLComponents(string: trimmed),
              let scheme = components.scheme?.lowercased(),
              scheme == "http" || scheme == "https",
              let host = components.host,
              isValidHost(host) else {
            return nil
        }

        components.scheme = scheme
        guard let parsedURL = components.url else { return nil }

        if parsedURL.pathExtension.lowercased() == "xml" {
            return ResolvedUpdateSource(
                kind: .customStaticMirror,
                displayValue: parsedURL.absoluteString,
                feedURL: parsedURL
            )
        }

        // Treat as a static mirror directory base URL and append `appcast.xml`.
        var normalizedBaseComponents = components
        let currentPath = normalizedBaseComponents.percentEncodedPath
        if currentPath.isEmpty {
            normalizedBaseComponents.percentEncodedPath = "/"
        } else if !currentPath.hasSuffix("/") {
            normalizedBaseComponents.percentEncodedPath = currentPath + "/"
        }
        guard let normalizedBaseURL = normalizedBaseComponents.url else { return nil }

        var feedComponents = normalizedBaseComponents
        feedComponents.percentEncodedPath = normalizedBaseComponents.percentEncodedPath + defaultAppcastFileName
        guard let feedURL = feedComponents.url else { return nil }

        return ResolvedUpdateSource(
            kind: .customStaticMirror,
            displayValue: normalizedBaseURL.absoluteString,
            feedURL: feedURL
        )
    }

    static func resolveEffective(_ rawInput: String?) -> ResolvedUpdateSource {
        resolve(rawInput) ?? defaultSource
    }

    private static func stripTrailingSlashes(_ value: String) -> String {
        var result = value
        while result.last == "/" {
            result.removeLast()
        }
        return result
    }

    private static func isValidHost(_ host: String) -> Bool {
        guard !host.isEmpty else { return false }
        guard host.rangeOfCharacter(from: .whitespacesAndNewlines) == nil else { return false }
        // Reject degenerate hosts like "." or ".." or empty labels like "a..b".
        if host.hasPrefix(".") || host.hasSuffix(".") || host.contains("..") {
            return false
        }
        return true
    }
}

/// Bridges `SPUUpdaterDelegate` callbacks to `SoftwareUpdateStore` without requiring
/// `SoftwareUpdateStore` itself to inherit from `NSObject`.
private final class SparkleUpdaterDelegateProxy: NSObject, SPUUpdaterDelegate {
    weak var store: SoftwareUpdateStore?

    init(store: SoftwareUpdateStore) {
        self.store = store
    }

    func feedURLString(for updater: SPUUpdater) -> String? {
        store?.activeUpdateSource.feedURL.absoluteString ?? UpdateSourceResolver.officialFeedURL.absoluteString
    }

    func allowedChannels(for updater: SPUUpdater) -> Set<String> {
        store?.allowedChannels ?? []
    }

    func updater(_ updater: SPUUpdater, didFinishLoading appcast: SUAppcast) {
        AppLogger.updates.info("Loaded Sparkle appcast with \(appcast.items.count, privacy: .public) item(s)")
        store?.syncStateFromUpdater()
    }

    func updater(_ updater: SPUUpdater, didFindValidUpdate item: SUAppcastItem) {
        AppLogger.updates.info(
            "Found available update \(item.displayVersionString, privacy: .public) (\(item.versionString, privacy: .public))"
        )
        store?.syncStateFromUpdater()
    }

    func updaterDidNotFindUpdate(_ updater: SPUUpdater, error: any Error) {
        AppLogger.updates.debug("No newer update available: \(error.localizedDescription, privacy: .public)")
        store?.syncStateFromUpdater()
    }

    func updater(
        _ updater: SPUUpdater,
        didFinishUpdateCycleFor updateCheck: SPUUpdateCheck,
        error: (any Error)?
    ) {
        if let error {
            let nsError = error as NSError
            let isNoUpdate = nsError.domain == SUSparkleErrorDomain && nsError.code == SUError.noUpdateError.rawValue
            if !isNoUpdate {
                AppLogger.updates.error(
                    "Sparkle update cycle failed [\(nsError.domain, privacy: .public):\(nsError.code, privacy: .public)]: \(nsError.localizedDescription, privacy: .public)"
                )
            }
        }
        store?.syncStateFromUpdater()
    }

    func updaterWillRelaunchApplication(_ updater: SPUUpdater) {
        AppLogger.updates.info("Sparkle will relaunch Cirrus to apply the downloaded update")
    }
}

/// App-wide, observable store managing macOS in-app software updates via Sparkle 2.
///
/// Owns `SPUStandardUpdaterController`, bridges dynamic feed URLs (`brandonw3612/Cirrus`
/// or custom static HTTP/HTTPS mirrors) and preview build channel opt-in (`preview`), and keeps
/// SwiftUI menu items and Settings controls synchronized with Sparkle's live updater state.
@Observable
final class SoftwareUpdateStore {
    static let updateSourceStorageKey = "app.updates.source"
    static let previewBuildsStorageKey = "app.updates.previewBuildsEnabled"
    static let previewChannelName = "preview"

    private(set) var canCheckForUpdates: Bool
    private(set) var allowsAutomaticUpdates: Bool
    private(set) var lastUpdateCheckDate: Date?
    private(set) var activeUpdateSource: ResolvedUpdateSource

    var automaticallyChecksForUpdates: Bool {
        didSet {
            guard automaticallyChecksForUpdates != oldValue else { return }
            guard !isSyncingFromUpdater, let updater = updaterController?.updater else { return }
            if updater.automaticallyChecksForUpdates != automaticallyChecksForUpdates {
                updater.automaticallyChecksForUpdates = automaticallyChecksForUpdates
            }
        }
    }

    var automaticallyDownloadsUpdates: Bool {
        didSet {
            guard automaticallyDownloadsUpdates != oldValue else { return }
            guard !isSyncingFromUpdater, let updater = updaterController?.updater else { return }
            if updater.automaticallyDownloadsUpdates != automaticallyDownloadsUpdates {
                updater.automaticallyDownloadsUpdates = automaticallyDownloadsUpdates
            }
        }
    }

    var arePreviewBuildsEnabled: Bool {
        didSet {
            guard arePreviewBuildsEnabled != oldValue else { return }
            userDefaults?.set(arePreviewBuildsEnabled, forKey: Self.previewBuildsStorageKey)
            updaterController?.updater.resetUpdateCycleAfterShortDelay()
        }
    }

    var allowedChannels: Set<String> {
        arePreviewBuildsEnabled ? [Self.previewChannelName] : []
    }

    var isUpdaterActive: Bool {
        updaterController != nil
    }

    @ObservationIgnored let isPreview: Bool
    @ObservationIgnored private let userDefaults: UserDefaults?
    @ObservationIgnored private var updaterDelegateProxy: SparkleUpdaterDelegateProxy?
    @ObservationIgnored private var updaterController: SPUStandardUpdaterController?
    @ObservationIgnored private var observations: [NSKeyValueObservation] = []
    @ObservationIgnored private var isSyncingFromUpdater = false

    init(
        userDefaults: UserDefaults = .standard,
        startUpdater: Bool = !SoftwareUpdateStore.shouldDisableUpdater()
    ) {
        self.isPreview = false
        self.userDefaults = userDefaults
        self.activeUpdateSource = UpdateSourceResolver.resolveEffective(
            userDefaults.string(forKey: Self.updateSourceStorageKey)
        )
        self.arePreviewBuildsEnabled = userDefaults.bool(forKey: Self.previewBuildsStorageKey)
        self.canCheckForUpdates = false
        self.allowsAutomaticUpdates = true
        self.automaticallyChecksForUpdates = true
        self.automaticallyDownloadsUpdates = false
        self.lastUpdateCheckDate = nil

        guard startUpdater else { return }

        let delegateProxy = SparkleUpdaterDelegateProxy(store: self)
        let controller = SPUStandardUpdaterController(
            startingUpdater: true,
            updaterDelegate: delegateProxy,
            userDriverDelegate: nil
        )
        self.updaterDelegateProxy = delegateProxy
        self.updaterController = controller

        syncStateFromUpdater()
        observeUpdater(controller.updater)
    }

    private init(
        previewCanCheckForUpdates: Bool,
        previewAutomaticallyChecks: Bool,
        previewAutomaticallyDownloads: Bool,
        previewIncludePrerelease: Bool,
        previewUpdateSource: ResolvedUpdateSource,
        previewLastCheckedDate: Date?
    ) {
        self.isPreview = true
        self.userDefaults = nil
        self.canCheckForUpdates = previewCanCheckForUpdates
        self.allowsAutomaticUpdates = true
        self.automaticallyChecksForUpdates = previewAutomaticallyChecks
        self.automaticallyDownloadsUpdates = previewAutomaticallyDownloads
        self.arePreviewBuildsEnabled = previewIncludePrerelease
        self.activeUpdateSource = previewUpdateSource
        self.lastUpdateCheckDate = previewLastCheckedDate
    }

    isolated deinit {
        for observation in observations {
            observation.invalidate()
        }
        observations.removeAll()
    }

    static func shouldDisableUpdater(
        environment: [String: String] = ProcessInfo.processInfo.environment
    ) -> Bool {
        if environment["XCODE_RUNNING_FOR_PREVIEWS"] == "1" {
            return true
        }
        if environment["XCTestConfigurationFilePath"] != nil || environment["XCTestBundlePath"] != nil {
            return true
        }
        return false
    }

    func checkForUpdates() {
        guard !isPreview, let updaterController else { return }
        updaterController.checkForUpdates(nil)
    }

    @discardableResult
    func applyUpdateSource(_ rawInput: String) -> ResolvedUpdateSource? {
        guard let resolved = UpdateSourceResolver.resolve(rawInput) else {
            return nil
        }

        let changed = activeUpdateSource != resolved
        activeUpdateSource = resolved
        userDefaults?.set(resolved.displayValue, forKey: Self.updateSourceStorageKey)

        if changed {
            AppLogger.updates.info("Updated Sparkle feed source to \(resolved.feedURL.absoluteString, privacy: .public)")
            updaterController?.updater.resetUpdateCycleAfterShortDelay()
        }

        return resolved
    }

    func syncStateFromUpdater() {
        guard let updater = updaterController?.updater else { return }
        isSyncingFromUpdater = true
        defer { isSyncingFromUpdater = false }

        if canCheckForUpdates != updater.canCheckForUpdates {
            canCheckForUpdates = updater.canCheckForUpdates
        }
        if allowsAutomaticUpdates != updater.allowsAutomaticUpdates {
            allowsAutomaticUpdates = updater.allowsAutomaticUpdates
        }
        if automaticallyChecksForUpdates != updater.automaticallyChecksForUpdates {
            automaticallyChecksForUpdates = updater.automaticallyChecksForUpdates
        }
        if automaticallyDownloadsUpdates != updater.automaticallyDownloadsUpdates {
            automaticallyDownloadsUpdates = updater.automaticallyDownloadsUpdates
        }
        if lastUpdateCheckDate != updater.lastUpdateCheckDate {
            lastUpdateCheckDate = updater.lastUpdateCheckDate
        }
    }

    private func observeUpdater(_ updater: SPUUpdater) {
        observations = [
            updater.observe(\.canCheckForUpdates, options: [.initial, .new]) { [weak self] updater, _ in
                Task { @MainActor [weak self] in
                    guard let self else { return }
                    let value = updater.canCheckForUpdates
                    if self.canCheckForUpdates != value {
                        self.canCheckForUpdates = value
                    }
                }
            },
            updater.observe(\.allowsAutomaticUpdates, options: [.initial, .new]) { [weak self] updater, _ in
                Task { @MainActor [weak self] in
                    guard let self else { return }
                    let value = updater.allowsAutomaticUpdates
                    if self.allowsAutomaticUpdates != value {
                        self.allowsAutomaticUpdates = value
                    }
                }
            },
            updater.observe(\.automaticallyChecksForUpdates, options: [.initial, .new]) { [weak self] updater, _ in
                Task { @MainActor [weak self] in
                    guard let self else { return }
                    let value = updater.automaticallyChecksForUpdates
                    self.isSyncingFromUpdater = true
                    if self.automaticallyChecksForUpdates != value {
                        self.automaticallyChecksForUpdates = value
                    }
                    self.isSyncingFromUpdater = false
                }
            },
            updater.observe(\.automaticallyDownloadsUpdates, options: [.initial, .new]) { [weak self] updater, _ in
                Task { @MainActor [weak self] in
                    guard let self else { return }
                    let value = updater.automaticallyDownloadsUpdates
                    self.isSyncingFromUpdater = true
                    if self.automaticallyDownloadsUpdates != value {
                        self.automaticallyDownloadsUpdates = value
                    }
                    self.isSyncingFromUpdater = false
                }
            },
        ]
    }
}

extension SoftwareUpdateStore {
    static func preview(
        canCheckForUpdates: Bool = true,
        automaticallyChecksForUpdates: Bool = true,
        automaticallyDownloadsUpdates: Bool = false,
        arePreviewBuildsEnabled: Bool = false,
        updateSource: ResolvedUpdateSource = UpdateSourceResolver.defaultSource,
        lastUpdateCheckDate: Date? = Date().addingTimeInterval(-3600)
    ) -> SoftwareUpdateStore {
        SoftwareUpdateStore(
            previewCanCheckForUpdates: canCheckForUpdates,
            previewAutomaticallyChecks: automaticallyChecksForUpdates,
            previewAutomaticallyDownloads: automaticallyDownloadsUpdates,
            previewIncludePrerelease: arePreviewBuildsEnabled,
            previewUpdateSource: updateSource,
            previewLastCheckedDate: lastUpdateCheckDate
        )
    }
}
