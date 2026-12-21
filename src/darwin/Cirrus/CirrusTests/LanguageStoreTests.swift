import Foundation
import Testing
@testable import Cirrus

@MainActor
struct LanguageStoreTests {
    private func makeIsolatedDefaults() -> (UserDefaults, String) {
        let suiteName = "com.brandonw3612.CirrusTests.LanguageStore.\(UUID().uuidString)"
        let defaults = UserDefaults(suiteName: suiteName)!
        defaults.removePersistentDomain(forName: suiteName)
        return (defaults, suiteName)
    }

    @Test func defaultsToSystemWhenUnset() {
        let (defaults, suiteName) = makeIsolatedDefaults()
        defer { defaults.removePersistentDomain(forName: suiteName) }

        let store = LanguageStore(
            userDefaults: defaults,
            domainName: suiteName,
            isPreview: false,
            terminateApplication: {}
        )

        #expect(store.launchLanguage == .system)
        #expect(store.language == .system)
        #expect(!store.requiresRestart)
    }

    @Test func persistsAppleLanguagesAndTracksRestartRequirement() {
        let (defaults, suiteName) = makeIsolatedDefaults()
        defer { defaults.removePersistentDomain(forName: suiteName) }

        let store = LanguageStore(
            userDefaults: defaults,
            domainName: suiteName,
            isPreview: false,
            terminateApplication: {}
        )

        store.language = .simplifiedChinese
        #expect(defaults.persistentDomain(forName: suiteName)?[LanguageStore.appleLanguagesKey] as? [String] == ["zh-Hans"])
        #expect(store.requiresRestart)

        store.language = .traditionalChinese
        #expect(defaults.persistentDomain(forName: suiteName)?[LanguageStore.appleLanguagesKey] as? [String] == ["zh-Hant"])
        #expect(store.requiresRestart)

        store.language = .english
        #expect(defaults.persistentDomain(forName: suiteName)?[LanguageStore.appleLanguagesKey] as? [String] == ["en"])
        #expect(store.requiresRestart)

        store.language = .system
        #expect(defaults.persistentDomain(forName: suiteName)?[LanguageStore.appleLanguagesKey] == nil)
        #expect(!store.requiresRestart)
    }

    @Test func restoresPersistedLanguageOnInit() {
        let (defaults, suiteName) = makeIsolatedDefaults()
        defer { defaults.removePersistentDomain(forName: suiteName) }
        defaults.set(["zh-Hans"], forKey: LanguageStore.appleLanguagesKey)

        let store = LanguageStore(
            userDefaults: defaults,
            domainName: suiteName,
            isPreview: false,
            terminateApplication: {}
        )

        #expect(store.launchLanguage == .simplifiedChinese)
        #expect(store.language == .simplifiedChinese)
        #expect(!store.requiresRestart)

        store.language = .english
        #expect(store.requiresRestart)
    }

    @Test func matchesRegionalLanguageCodes() {
        #expect(AppLanguage.matching(languageCode: "en") == .english)
        #expect(AppLanguage.matching(languageCode: "en-US") == .english)
        #expect(AppLanguage.matching(languageCode: "en_GB") == .english)

        #expect(AppLanguage.matching(languageCode: "zh") == .simplifiedChinese)
        #expect(AppLanguage.matching(languageCode: "zh-Hans") == .simplifiedChinese)
        #expect(AppLanguage.matching(languageCode: "zh-Hans-CN") == .simplifiedChinese)
        #expect(AppLanguage.matching(languageCode: "zh-CN") == .simplifiedChinese)
        #expect(AppLanguage.matching(languageCode: "zh-SG") == .simplifiedChinese)

        #expect(AppLanguage.matching(languageCode: "zh-Hant") == .traditionalChinese)
        #expect(AppLanguage.matching(languageCode: "zh-Hant-TW") == .traditionalChinese)
        #expect(AppLanguage.matching(languageCode: "zh-TW") == .traditionalChinese)
        #expect(AppLanguage.matching(languageCode: "zh-HK") == .traditionalChinese)
        #expect(AppLanguage.matching(languageCode: "zh-MO") == .traditionalChinese)

        #expect(AppLanguage.matching(languageCode: "fr-FR") == nil)
        #expect(AppLanguage.matching(languageCode: "") == nil)
    }

    @Test func fallsBackToSystemForUnsupportedStoredLanguage() {
        let (defaults, suiteName) = makeIsolatedDefaults()
        defer { defaults.removePersistentDomain(forName: suiteName) }
        defaults.set(["ja-JP"], forKey: LanguageStore.appleLanguagesKey)

        #expect(LanguageStore.storedLanguage(in: defaults, domainName: suiteName) == .system)
    }

    @Test func quitToApplyLanguageInvokesTerminationHandler() {
        let (defaults, suiteName) = makeIsolatedDefaults()
        defer { defaults.removePersistentDomain(forName: suiteName) }
        var terminateCount = 0

        let store = LanguageStore(
            userDefaults: defaults,
            domainName: suiteName,
            isPreview: false,
            terminateApplication: { terminateCount += 1 }
        )

        store.quitToApplyLanguage()
        #expect(terminateCount == 1)
    }

    @Test func previewStoreDoesNotMutateDefaultsOrTerminate() {
        let store = LanguageStore.preview(language: .simplifiedChinese, launchLanguage: .system)
        #expect(store.isPreview)
        #expect(store.language == .simplifiedChinese)
        #expect(store.requiresRestart)

        store.language = .system
        #expect(!store.requiresRestart)
        store.quitToApplyLanguage()
    }

    @Test func compiledStringCatalogResolvesSupportedLanguages() {
        let appBundle = Bundle.main
        #expect(appBundle.localizations.contains("en"))
        #expect(appBundle.localizations.contains("zh-Hans"))
        #expect(appBundle.localizations.contains("zh-Hant"))

        let hansBundle = appBundle.path(forResource: "zh-Hans", ofType: "lproj").flatMap(Bundle.init(path:))
        let hantBundle = appBundle.path(forResource: "zh-Hant", ofType: "lproj").flatMap(Bundle.init(path:))
        #expect(hansBundle != nil)
        #expect(hantBundle != nil)

        #expect(hansBundle?.localizedString(forKey: "Settings", value: nil, table: nil) == "设置")
        #expect(hantBundle?.localizedString(forKey: "Settings", value: nil, table: nil) == "設置")
        #expect(hansBundle?.localizedString(forKey: "user.stats.following", value: nil, table: nil) == "正在关注")
        #expect(hantBundle?.localizedString(forKey: "user.stats.following", value: nil, table: nil) == "正在關注")
        #expect(hansBundle?.localizedString(forKey: "Following", value: nil, table: nil) == "已关注")
        #expect(hantBundle?.localizedString(forKey: "Following", value: nil, table: nil) == "已關注")
    }
}
