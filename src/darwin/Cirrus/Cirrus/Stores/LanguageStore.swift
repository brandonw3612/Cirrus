import AppKit
import Foundation
import Observation

/// User-selectable display language for the macOS app.
///
/// Persists the override to the app's `AppleLanguages` preference in `UserDefaults`,
/// which macOS applies automatically at next launch across SwiftUI, AppKit menus,
/// system dialogs, Sparkle, and `DarwinLocalizationService`.
enum AppLanguage: String, CaseIterable, Identifiable, Sendable {
    case system
    case english = "en"
    case simplifiedChinese = "zh-Hans"
    case traditionalChinese = "zh-Hant"

    var id: String { rawValue }

    /// Language tag written to `AppleLanguages`, or `nil` when following the system setting.
    var appleLanguageCode: String? {
        switch self {
        case .system: nil
        case .english: "en"
        case .simplifiedChinese: "zh-Hans"
        case .traditionalChinese: "zh-Hant"
        }
    }

    /// Display label shown in the Settings language picker.
    ///
    /// Concrete languages use their native endonyms so users can always recognize
    /// and switch back regardless of the current UI language.
    var displayName: String {
        switch self {
        case .system: String(localized: "System")
        case .english: "English"
        case .simplifiedChinese: "简体中文"
        case .traditionalChinese: "繁體中文"
        }
    }

    static func matching(languageCode: String) -> AppLanguage? {
        let normalized = languageCode
            .trimmingCharacters(in: .whitespacesAndNewlines)
            .replacingOccurrences(of: "_", with: "-")
            .lowercased()

        guard !normalized.isEmpty else { return nil }

        if normalized == "zh-hant"
            || normalized.hasPrefix("zh-hant-")
            || normalized == "zh-tw"
            || normalized == "zh-hk"
            || normalized == "zh-mo" {
            return .traditionalChinese
        }

        if normalized == "zh"
            || normalized == "zh-hans"
            || normalized.hasPrefix("zh-hans-")
            || normalized == "zh-cn"
            || normalized == "zh-sg" {
            return .simplifiedChinese
        }

        if normalized == "en" || normalized.hasPrefix("en-") {
            return .english
        }

        return nil
    }
}

/// App-wide, observable store for the display language preference.
///
/// Tracks the language active when the process launched so Settings can prompt the
/// user to restart whenever a different language is selected.
@Observable
final class LanguageStore {
    static let appleLanguagesKey = "AppleLanguages"

    /// The language preference that was in effect when this app process launched.
    let launchLanguage: AppLanguage

    var language: AppLanguage {
        didSet {
            guard language != oldValue else { return }
            persist(language)
        }
    }

    var requiresRestart: Bool {
        language != launchLanguage
    }

    @ObservationIgnored private let userDefaults: UserDefaults?
    @ObservationIgnored let isPreview: Bool
    @ObservationIgnored private let terminateApplication: @MainActor () -> Void

    init(
        userDefaults: UserDefaults = .standard,
        domainName: String? = Bundle.main.bundleIdentifier,
        isPreview: Bool = ProcessInfo.processInfo.environment["XCODE_RUNNING_FOR_PREVIEWS"] == "1",
        terminateApplication: (@MainActor () -> Void)? = nil
    ) {
        self.userDefaults = isPreview ? nil : userDefaults
        self.isPreview = isPreview
        self.terminateApplication = terminateApplication ?? {
            NSApp?.terminate(nil)
        }
        let initial = isPreview ? .system : Self.storedLanguage(in: userDefaults, domainName: domainName)
        self.launchLanguage = initial
        self.language = initial
    }

    private init(previewLanguage: AppLanguage, launchLanguage: AppLanguage) {
        self.userDefaults = nil
        self.isPreview = true
        self.terminateApplication = {}
        self.launchLanguage = launchLanguage
        self.language = previewLanguage
    }

    func quitToApplyLanguage() {
        guard !isPreview else { return }
        terminateApplication()
    }

    private func persist(_ language: AppLanguage) {
        guard let userDefaults else { return }
        if let code = language.appleLanguageCode {
            userDefaults.set([code], forKey: Self.appleLanguagesKey)
        } else {
            userDefaults.removeObject(forKey: Self.appleLanguagesKey)
        }
    }

    /// Reads the app-domain `AppleLanguages` override without falling through to `NSGlobalDomain`.
    static func storedLanguage(
        in userDefaults: UserDefaults = .standard,
        domainName: String? = Bundle.main.bundleIdentifier
    ) -> AppLanguage {
        guard let domainName,
              let domain = userDefaults.persistentDomain(forName: domainName),
              let languages = domain[appleLanguagesKey] as? [String],
              let primary = languages.first else {
            return .system
        }
        return AppLanguage.matching(languageCode: primary) ?? .system
    }
}

extension LanguageStore {
    static func preview(
        language: AppLanguage = .system,
        launchLanguage: AppLanguage? = nil
    ) -> LanguageStore {
        LanguageStore(
            previewLanguage: language,
            launchLanguage: launchLanguage ?? language
        )
    }
}
