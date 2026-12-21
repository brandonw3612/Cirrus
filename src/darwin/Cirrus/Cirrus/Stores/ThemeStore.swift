import AppKit
import Foundation
import Observation
import SwiftUI

/// User-selectable color appearance for the macOS app.
enum AppTheme: String, CaseIterable, Identifiable, Sendable {
    case system
    case light
    case dark

    var id: String { rawValue }

    var displayName: String {
        switch self {
        case .system: String(localized: "System")
        case .light: String(localized: "Light")
        case .dark: String(localized: "Dark")
        }
    }

    var symbolName: String {
        switch self {
        case .system: "circle.lefthalf.filled"
        case .light: "sun.max"
        case .dark: "moon"
        }
    }

    var colorScheme: ColorScheme? {
        switch self {
        case .system: nil
        case .light: .light
        case .dark: .dark
        }
    }

    var nsAppearance: NSAppearance? {
        switch self {
        case .system: nil
        case .light: NSAppearance(named: .aqua)
        case .dark: NSAppearance(named: .darkAqua)
        }
    }
}

/// App-wide, observable store for the display theme preference.
///
/// Persists the selected ``AppTheme`` in `UserDefaults` and applies it directly to
/// `NSApp.appearance` so every window, sheet, popover, alert, and AppKit `NSMenu`
/// updates immediately—including resetting cleanly back to system appearance.
@Observable
final class ThemeStore {
    static let storageKey = "app.appearance.theme"

    var theme: AppTheme {
        didSet {
            guard theme != oldValue else { return }
            if let userDefaults {
                userDefaults.set(theme.rawValue, forKey: Self.storageKey)
            }
            apply()
        }
    }

    @ObservationIgnored private let userDefaults: UserDefaults?
    @ObservationIgnored let isPreview: Bool
    @ObservationIgnored private let applyAppearance: @MainActor (NSAppearance?) -> Void

    init(
        userDefaults: UserDefaults = .standard,
        isPreview: Bool = ProcessInfo.processInfo.environment["XCODE_RUNNING_FOR_PREVIEWS"] == "1",
        applyAppearance: (@MainActor (NSAppearance?) -> Void)? = nil
    ) {
        self.userDefaults = isPreview ? nil : userDefaults
        self.isPreview = isPreview
        self.applyAppearance = applyAppearance ?? { appearance in
            Self.defaultApplyAppearance(appearance)
        }
        self.theme = isPreview ? .system : Self.storedTheme(in: userDefaults)
        apply()
    }

    private init(previewTheme: AppTheme) {
        self.userDefaults = nil
        self.isPreview = true
        self.applyAppearance = { _ in }
        self.theme = previewTheme
    }

    func apply() {
        guard !isPreview else { return }
        applyAppearance(theme.nsAppearance)
    }

    static func storedTheme(in userDefaults: UserDefaults = .standard) -> AppTheme {
        guard let rawValue = userDefaults.string(forKey: storageKey),
              let theme = AppTheme(rawValue: rawValue) else {
            return .system
        }
        return theme
    }

    static func applyStoredAppearance(in userDefaults: UserDefaults = .standard) {
        guard ProcessInfo.processInfo.environment["XCODE_RUNNING_FOR_PREVIEWS"] != "1" else {
            return
        }
        defaultApplyAppearance(storedTheme(in: userDefaults).nsAppearance)
    }

    private static func defaultApplyAppearance(_ appearance: NSAppearance?) {
        NSApp?.appearance = appearance
    }
}

extension ThemeStore {
    static func preview(theme: AppTheme = .system) -> ThemeStore {
        ThemeStore(previewTheme: theme)
    }
}

extension View {
    @ViewBuilder
    func previewTheme(_ themeStore: ThemeStore) -> some View {
        if themeStore.isPreview {
            preferredColorScheme(themeStore.theme.colorScheme)
        } else {
            self
        }
    }
}
