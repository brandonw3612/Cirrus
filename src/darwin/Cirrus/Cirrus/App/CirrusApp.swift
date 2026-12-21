import AppKit
import CirrusCore
import Foundation
import OSLog
import SwiftUI

private final class CirrusAppDelegate: NSObject, NSApplicationDelegate {
    private var reopenObserver: NSObjectProtocol?
    private var isShuttingDown = false
    var openMainWindow: (@MainActor () -> Void)?

    func applicationWillFinishLaunching(_ notification: Notification) {
        NSWindow.allowsAutomaticWindowTabbing = false
        ThemeStore.applyStoredAppearance()
        reopenObserver = SingleInstanceGuard.observeReopenRequests { [weak self] in
            _ = self?.showMainWindow()
        }
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool {
        false
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        if !flag, showMainWindow() {
            return false
        }
        return true
    }

    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        guard ProcessInfo.processInfo.environment["XCODE_RUNNING_FOR_PREVIEWS"] != "1" else {
            return .terminateNow
        }
        guard !isShuttingDown else {
            return .terminateLater
        }
        isShuttingDown = true

        // Fade out and stop the audio engine off the main thread before AppKit starts
        // closing windows and tearing down UI/Metal resources.
        DispatchQueue.global(qos: .userInitiated).async {
            do {
                try AppCore.shutdown()
            } catch let error as DotSwiftError {
                AppLogger.app.error("Core shutdown failed [\(error.typeName, privacy: .public)]: \(error.message, privacy: .public)")
            } catch {
                AppLogger.app.error("Unexpected shutdown error: \(error.localizedDescription, privacy: .public)")
            }
            // Enqueued after any main-queue cleanup dispatched by shutdown() (FIFO).
            DispatchQueue.main.async {
                sender.reply(toApplicationShouldTerminate: true)
            }
        }
        return .terminateLater
    }

    func applicationWillTerminate(_ notification: Notification) {
        if let reopenObserver {
            DistributedNotificationCenter.default().removeObserver(reopenObserver)
            self.reopenObserver = nil
        }
        guard !isShuttingDown,
              ProcessInfo.processInfo.environment["XCODE_RUNNING_FOR_PREVIEWS"] != "1" else {
            return
        }
        isShuttingDown = true
        do {
            try AppCore.shutdown()
        } catch let error as DotSwiftError {
            AppLogger.app.error("Core shutdown failed [\(error.typeName, privacy: .public)]: \(error.message, privacy: .public)")
        } catch {
            AppLogger.app.error("Unexpected shutdown error: \(error.localizedDescription, privacy: .public)")
        }
    }

    private static func isMainWindow(_ window: NSWindow) -> Bool {
        guard window.canBecomeMain, !window.isSheet else { return false }
        return window.identifier?.rawValue != CirrusApp.aboutWindowID
    }

    @discardableResult
    func showMainWindow() -> Bool {
        if let miniaturized = NSApp.windows.first(where: { $0.isMiniaturized && Self.isMainWindow($0) }) {
            NSApp.activate()
            miniaturized.deminiaturize(nil)
            miniaturized.makeKeyAndOrderFront(nil)
            return true
        }
        if let visible = NSApp.windows.first(where: { $0.isVisible && Self.isMainWindow($0) }) {
            NSApp.activate()
            visible.makeKeyAndOrderFront(nil)
            return true
        }
        if let openMainWindow {
            openMainWindow()
            NSApp.activate()
            return true
        }
        return false
    }
}

@main
struct CirrusApp: App {
    static let mainWindowID = "main"
    static let aboutWindowID = "about"

    @NSApplicationDelegateAdaptor(CirrusAppDelegate.self) private var appDelegate
    @Environment(\.openWindow) private var openWindow
    @State private var activeLocale: Locale = .autoupdatingCurrent
    @State private var themeStore: ThemeStore
    @State private var languageStore: LanguageStore
    @State private var softwareUpdateStore: SoftwareUpdateStore
    @State private var accountStore: AccountStore
    @State private var playbackStore: PlaybackStore
    @State private var libraryStore: LibraryStore
    @State private var navigationStore: NavigationStore

    init() {
        SingleInstanceGuard.enforceSingleInstanceOrExit()

        let themeStore = ThemeStore()
        let languageStore = LanguageStore()
        let softwareUpdateStore = SoftwareUpdateStore()
        let accountStore = AccountStore()
        let playbackStore = PlaybackStore()
        let libraryStore = LibraryStore()
        let navigationStore = NavigationStore()
        _themeStore = State(initialValue: themeStore)
        _languageStore = State(initialValue: languageStore)
        _softwareUpdateStore = State(initialValue: softwareUpdateStore)
        _accountStore = State(initialValue: accountStore)
        _playbackStore = State(initialValue: playbackStore)
        _libraryStore = State(initialValue: libraryStore)
        _navigationStore = State(initialValue: navigationStore)

        guard ProcessInfo.processInfo.environment["XCODE_RUNNING_FOR_PREVIEWS"] != "1" else {
            return
        }

        do {
            try AppCore.bootstrap(
                localizationServiceF: { DarwinLocalizationService() },
                systemMediaControlsBridgeF: { DarwinSystemMediaControlsService() }
            )
            accountStore.attach()
            navigationStore.applyCachedInitialRoute(signedInUserId: accountStore.user?.userId)
            playbackStore.attach()
            libraryStore.attach()

            Task {
                async let services: Void = Self.initializeServices(
                    accountStore: accountStore,
                    playbackStore: playbackStore
                )
                await accountStore.reload()
                navigationStore.reconcileStartupRoute(signedInUserId: accountStore.user?.userId)
                _ = await services
            }
        } catch let error as DotSwiftError {
            AppLogger.app.error("Core bootstrap failed [\(error.typeName, privacy: .public)]: \(error.message, privacy: .public)")
        } catch {
            AppLogger.app.error("Unexpected bootstrap error: \(error.localizedDescription, privacy: .public)")
        }
    }

    private static func initializeServices(
        accountStore: AccountStore,
        playbackStore: PlaybackStore
    ) async {
        await accountStore.initializeServices()
        playbackStore.refreshSnapshot()
    }

    var body: some Scene {
        Window("Cirrus", id: Self.mainWindowID) {
            ContentView()
                .frame(minWidth: 1280, minHeight: 720)
                .environment(\.locale, activeLocale)
                .environment(themeStore)
                .environment(languageStore)
                .environment(softwareUpdateStore)
                .environment(accountStore)
                .environment(playbackStore)
                .environment(libraryStore)
                .environment(navigationStore)
                .onAppear {
                    appDelegate.openMainWindow = { [openWindow] in
                        openWindow(id: Self.mainWindowID)
                    }
                    themeStore.apply()
                }
        }
        .defaultSize(width: 1280, height: 780)
        .windowResizability(.contentMinSize)
        .commands {
            AppAboutCommands(softwareUpdateStore: softwareUpdateStore) {
                openWindow(id: Self.aboutWindowID)
            }
            CommandGroup(replacing: .newItem) {}
            AppSettingsCommands()
            AppViewCommands()
            AppPlaybackCommands(playbackStore: playbackStore)
        }

        Window("About \(AppAboutInfo.appName)", id: Self.aboutWindowID) {
            AboutView()
                .environment(\.locale, activeLocale)
                .environment(themeStore)
        }
        .windowStyle(.hiddenTitleBar)
        .windowResizability(.contentSize)
        .defaultPosition(.center)
        .restorationBehavior(.disabled)
        .commandsRemoved()
    }
}
