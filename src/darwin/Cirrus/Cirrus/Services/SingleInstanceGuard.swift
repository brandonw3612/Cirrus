import AppKit
import Darwin
import Foundation

/// Snapshot of a running app process used to decide whether this launch is a duplicate instance.
nonisolated struct RunningAppInstance: Equatable, Sendable {
    let processIdentifier: pid_t
    let launchDate: Date?
    let isFinishedLaunching: Bool
    let isTerminated: Bool

    init(
        processIdentifier: pid_t,
        launchDate: Date?,
        isFinishedLaunching: Bool,
        isTerminated: Bool = false
    ) {
        self.processIdentifier = processIdentifier
        self.launchDate = launchDate
        self.isFinishedLaunching = isFinishedLaunching
        self.isTerminated = isTerminated
    }

    init(_ application: NSRunningApplication) {
        self.processIdentifier = application.processIdentifier
        self.launchDate = application.launchDate
        self.isFinishedLaunching = application.isFinishedLaunching
        self.isTerminated = application.isTerminated
    }
}

/// Prevents multiple instances of Cirrus from running simultaneously.
///
/// When a duplicate launch is detected, activates the existing primary instance, asks it to
/// reopen/focus its main window via `DistributedNotificationCenter`, and terminates the duplicate
/// before core services are bootstrapped.
enum SingleInstanceGuard {
    static let reopenNotificationName = Notification.Name("com.brandonw3612.Cirrus.reopenMainWindow")

    static func shouldSkipEnforcement(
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

    /// Returns the existing primary instance to defer to, or `nil` if `current` should continue launching.
    static func primaryExistingInstance(
        current: RunningAppInstance,
        candidates: [RunningAppInstance]
    ) -> RunningAppInstance? {
        let others = candidates.filter {
            $0.processIdentifier != current.processIdentifier && !$0.isTerminated
        }
        guard !others.isEmpty else { return nil }

        let launchedOthers = others.filter(\.isFinishedLaunching)
        if let primaryLaunched = earliestInstance(in: launchedOthers) {
            return primaryLaunched
        }

        // Handle simultaneous launches deterministically: the earlier launchDate (or smaller PID on tie) wins.
        let earlierOthers = others.filter { precedes($0, current) }
        return earliestInstance(in: earlierOthers)
    }

    /// Ensures only a single instance of the app runs. If another primary instance is already running,
    /// activates it, requests that it show its main window, and exits this process immediately.
    @discardableResult
    static func enforceSingleInstanceOrExit(
        bundleIdentifier: String? = Bundle.main.bundleIdentifier,
        currentApplication: NSRunningApplication = .current,
        environment: [String: String] = ProcessInfo.processInfo.environment
    ) -> Bool {
        guard !shouldSkipEnforcement(environment: environment),
              let bundleIdentifier,
              !bundleIdentifier.isEmpty else {
            return true
        }

        let runningApps = NSRunningApplication.runningApplications(withBundleIdentifier: bundleIdentifier)
        let currentSnapshot = RunningAppInstance(currentApplication)
        let candidateSnapshots = runningApps.map(RunningAppInstance.init)

        guard let primary = primaryExistingInstance(current: currentSnapshot, candidates: candidateSnapshots),
              let primaryApp = runningApps.first(where: { $0.processIdentifier == primary.processIdentifier }) else {
            return true
        }

        primaryApp.activate()
        DistributedNotificationCenter.default().postNotificationName(
            reopenNotificationName,
            object: bundleIdentifier,
            userInfo: nil,
            deliverImmediately: true
        )
        Darwin.exit(0)
    }

    static func observeReopenRequests(
        bundleIdentifier: String? = Bundle.main.bundleIdentifier,
        handler: @escaping @MainActor () -> Void
    ) -> NSObjectProtocol {
        DistributedNotificationCenter.default().addObserver(
            forName: reopenNotificationName,
            object: bundleIdentifier,
            queue: .main
        ) { _ in
            Task { @MainActor in
                handler()
            }
        }
    }

    private nonisolated static func earliestInstance(in instances: [RunningAppInstance]) -> RunningAppInstance? {
        instances.min(by: precedes)
    }

    private nonisolated static func precedes(_ lhs: RunningAppInstance, _ rhs: RunningAppInstance) -> Bool {
        switch (lhs.launchDate, rhs.launchDate) {
        case let (left?, right?) where left != right:
            return left < right
        case (.some, .none):
            return true
        case (.none, .some):
            return false
        default:
            return lhs.processIdentifier < rhs.processIdentifier
        }
    }
}
