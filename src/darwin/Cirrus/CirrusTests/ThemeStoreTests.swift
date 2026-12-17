import AppKit
import Foundation
import SwiftUI
import Testing
@testable import Cirrus

@MainActor
struct ThemeStoreTests {
    private func makeIsolatedDefaults() -> UserDefaults {
        let suiteName = "com.brandonw3612.CirrusTests.ThemeStore.\(UUID().uuidString)"
        let defaults = UserDefaults(suiteName: suiteName)!
        defaults.removePersistentDomain(forName: suiteName)
        return defaults
    }

    @Test func defaultsToSystemWhenUnset() {
        let defaults = makeIsolatedDefaults()
        var appliedAppearances: [NSAppearance.Name?] = []

        let store = ThemeStore(
            userDefaults: defaults,
            isPreview: false,
            applyAppearance: { appliedAppearances.append($0?.name) }
        )

        #expect(store.theme == .system)
        #expect(appliedAppearances == [nil])
    }

    @Test func persistsAndAppliesThemeChanges() {
        let defaults = makeIsolatedDefaults()
        var appliedAppearances: [NSAppearance.Name?] = []

        let store = ThemeStore(
            userDefaults: defaults,
            isPreview: false,
            applyAppearance: { appliedAppearances.append($0?.name) }
        )

        store.theme = .dark
        #expect(defaults.string(forKey: ThemeStore.storageKey) == "dark")

        store.theme = .light
        #expect(defaults.string(forKey: ThemeStore.storageKey) == "light")

        store.theme = .system
        #expect(defaults.string(forKey: ThemeStore.storageKey) == "system")

        #expect(appliedAppearances == [nil, .darkAqua, .aqua, nil])
    }

    @Test func restoresPersistedThemeOnInit() {
        let defaults = makeIsolatedDefaults()
        defaults.set(AppTheme.dark.rawValue, forKey: ThemeStore.storageKey)
        var appliedAppearances: [NSAppearance.Name?] = []

        let store = ThemeStore(
            userDefaults: defaults,
            isPreview: false,
            applyAppearance: { appliedAppearances.append($0?.name) }
        )

        #expect(store.theme == .dark)
        #expect(appliedAppearances == [.darkAqua])
    }

    @Test func ignoresInvalidStoredValue() {
        let defaults = makeIsolatedDefaults()
        defaults.set("invalid_theme", forKey: ThemeStore.storageKey)

        #expect(ThemeStore.storedTheme(in: defaults) == .system)
    }

    @Test func previewStoreDoesNotMutateDefaultsOrApply() {
        let store = ThemeStore.preview(theme: .light)
        #expect(store.isPreview)
        #expect(store.theme == .light)
        #expect(store.theme.colorScheme == .light)

        store.theme = .dark
        #expect(store.theme == .dark)
        #expect(store.theme.colorScheme == .dark)
    }
}
