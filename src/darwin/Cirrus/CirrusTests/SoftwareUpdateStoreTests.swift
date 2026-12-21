import Foundation
import Testing
@testable import Cirrus

@MainActor
struct SoftwareUpdateStoreTests {
    private func makeIsolatedDefaults() -> UserDefaults {
        let suiteName = "com.brandonw3612.CirrusTests.SoftwareUpdateStore.\(UUID().uuidString)"
        let defaults = UserDefaults(suiteName: suiteName)!
        defaults.removePersistentDomain(forName: suiteName)
        return defaults
    }

    // MARK: - UpdateSourceResolver

    @Test func resolvesOfficialGitHubAliases() {
        let aliases = [
            "brandonw3612/Cirrus",
            "  BRANDONW3612/CIRRUS/  ",
            "https://github.com/brandonw3612/Cirrus",
            "https://github.com/brandonw3612/Cirrus/",
            "https://github.com/brandonw3612/Cirrus/releases/latest/download/appcast.xml",
        ]

        for input in aliases {
            let resolved = UpdateSourceResolver.resolve(input)
            #expect(resolved == UpdateSourceResolver.defaultSource)
            #expect(resolved?.kind == .officialGitHub)
            #expect(resolved?.displayValue == "brandonw3612/Cirrus")
            #expect(
                resolved?.feedURL.absoluteString
                    == "https://github.com/brandonw3612/Cirrus/releases/latest/download/appcast.xml"
            )
        }
    }

    @Test func resolvesCustomStaticMirrorBaseURLs() {
        let withoutSlash = UpdateSourceResolver.resolve("https://mirror.example.com/cirrus")
        #expect(withoutSlash?.kind == .customStaticMirror)
        #expect(withoutSlash?.displayValue == "https://mirror.example.com/cirrus/")
        #expect(withoutSlash?.feedURL.absoluteString == "https://mirror.example.com/cirrus/appcast.xml")

        let withSlash = UpdateSourceResolver.resolve("http://127.0.0.1:8080/feeds/")
        #expect(withSlash?.kind == .customStaticMirror)
        #expect(withSlash?.displayValue == "http://127.0.0.1:8080/feeds/")
        #expect(withSlash?.feedURL.absoluteString == "http://127.0.0.1:8080/feeds/appcast.xml")

        let rootHost = UpdateSourceResolver.resolve("https://updates.example.com")
        #expect(rootHost?.kind == .customStaticMirror)
        #expect(rootHost?.displayValue == "https://updates.example.com/")
        #expect(rootHost?.feedURL.absoluteString == "https://updates.example.com/appcast.xml")
    }

    @Test func resolvesDirectXMLFeedURLsWithoutAppendingAppcast() {
        let direct = UpdateSourceResolver.resolve("https://mirror.example.com/cirrus/custom-feed.xml")
        #expect(direct?.kind == .customStaticMirror)
        #expect(direct?.displayValue == "https://mirror.example.com/cirrus/custom-feed.xml")
        #expect(direct?.feedURL.absoluteString == "https://mirror.example.com/cirrus/custom-feed.xml")
    }

    @Test func rejectsInvalidUpdateSources() {
        let invalidInputs: [String?] = [
            nil,
            "",
            "   ",
            "ftp://mirror.example.com/cirrus/",
            "file:///tmp/appcast.xml",
            "https://",
            "not a url",
            "https://mirror.example.com/has space",
            "https://invalid..host/cirrus/",
        ]

        for input in invalidInputs {
            #expect(UpdateSourceResolver.resolve(input) == nil)
            #expect(UpdateSourceResolver.resolveEffective(input) == UpdateSourceResolver.defaultSource)
        }
    }

    // MARK: - SoftwareUpdateStore

    @Test func defaultsWhenUnset() {
        let defaults = makeIsolatedDefaults()
        let store = SoftwareUpdateStore(userDefaults: defaults, startUpdater: false)

        #expect(store.activeUpdateSource == UpdateSourceResolver.defaultSource)
        #expect(!store.arePreviewBuildsEnabled)
        #expect(store.allowedChannels.isEmpty)
        #expect(!store.isUpdaterActive)
    }

    @Test func persistsPreviewChannelAndRestoresOnInit() {
        let defaults = makeIsolatedDefaults()
        let store = SoftwareUpdateStore(userDefaults: defaults, startUpdater: false)

        store.arePreviewBuildsEnabled = true
        #expect(store.allowedChannels == [SoftwareUpdateStore.previewChannelName])
        #expect(defaults.bool(forKey: SoftwareUpdateStore.previewBuildsStorageKey) == true)

        let restored = SoftwareUpdateStore(userDefaults: defaults, startUpdater: false)
        #expect(restored.arePreviewBuildsEnabled)
        #expect(restored.allowedChannels == ["preview"])

        restored.arePreviewBuildsEnabled = false
        #expect(restored.allowedChannels.isEmpty)
        #expect(defaults.bool(forKey: SoftwareUpdateStore.previewBuildsStorageKey) == false)
    }

    @Test func appliesPersistsAndRestoresCustomUpdateSource() {
        let defaults = makeIsolatedDefaults()
        let store = SoftwareUpdateStore(userDefaults: defaults, startUpdater: false)

        let applied = store.applyUpdateSource("https://mirror.example.com/cirrus")
        #expect(applied?.displayValue == "https://mirror.example.com/cirrus/")
        #expect(store.activeUpdateSource.feedURL.absoluteString == "https://mirror.example.com/cirrus/appcast.xml")
        #expect(
            defaults.string(forKey: SoftwareUpdateStore.updateSourceStorageKey)
                == "https://mirror.example.com/cirrus/"
        )

        // Invalid input leaves active source untouched.
        let rejected = store.applyUpdateSource("ftp://bad.example.com")
        #expect(rejected == nil)
        #expect(store.activeUpdateSource.feedURL.absoluteString == "https://mirror.example.com/cirrus/appcast.xml")

        // New instance restores persisted mirror.
        let restored = SoftwareUpdateStore(userDefaults: defaults, startUpdater: false)
        #expect(restored.activeUpdateSource.kind == .customStaticMirror)
        #expect(restored.activeUpdateSource.feedURL.absoluteString == "https://mirror.example.com/cirrus/appcast.xml")

        // Switching back to official GitHub preset works cleanly.
        let backToOfficial = restored.applyUpdateSource(UpdateSourceResolver.officialGitHubSlug)
        #expect(backToOfficial == UpdateSourceResolver.defaultSource)
        #expect(restored.activeUpdateSource == UpdateSourceResolver.defaultSource)
    }

    @Test func disablesUpdaterInPreviewAndTestEnvironments() {
        #expect(SoftwareUpdateStore.shouldDisableUpdater(environment: [:]) == false)
        #expect(SoftwareUpdateStore.shouldDisableUpdater(environment: ["XCODE_RUNNING_FOR_PREVIEWS": "1"]) == true)
        #expect(
            SoftwareUpdateStore.shouldDisableUpdater(environment: ["XCTestConfigurationFilePath": "/tmp/test.xctest"])
                == true
        )
        #expect(
            SoftwareUpdateStore.shouldDisableUpdater(environment: ["XCTestBundlePath": "/tmp/CirrusTests.xctest"])
                == true
        )
    }

    @Test func previewStoreDoesNotTouchUserDefaults() {
        let store = SoftwareUpdateStore.preview(
            arePreviewBuildsEnabled: true,
            updateSource: UpdateSourceResolver.defaultSource
        )
        #expect(store.isPreview)
        #expect(store.canCheckForUpdates)
        #expect(store.arePreviewBuildsEnabled)
        #expect(store.allowedChannels == ["preview"])
    }
}
