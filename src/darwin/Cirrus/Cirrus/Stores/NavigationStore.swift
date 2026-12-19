import Foundation
import Observation

/// Every navigable page that can appear on the app's navigation stack.
nonisolated enum AppRoute: Hashable, Sendable {
    case search
    case forYou
    case browse
    case library
    case drive
    case userProfile(UInt64)
    case userTopChart(userId: UInt64, nickname: String)
    case playlist(UInt64)
    case artist(UInt64)
    case album(UInt64)
    case searchResult(String)
}

/// App-wide, observable in-memory navigation stack.
///
/// Survives window close/reopen while the app stays running, and starts fresh on each app launch
/// at the signed-in user's profile (or Browse when signed out). Completely decoupled from the
/// sidebar UI: callers simply push routes onto the stack, and any selection indicator derives
/// itself from ``currentRoute``.
@Observable
final class NavigationStore {
    static let defaultRootRoute: AppRoute = .browse
    static let maxPathCount = 100

    private(set) var rootRoute: AppRoute
    var path: [AppRoute] = []

    @ObservationIgnored private var hasUserNavigated = false
    @ObservationIgnored private var hasReconciledStartupRoute = false

    var currentRoute: AppRoute {
        path.last ?? rootRoute
    }

    var canGoBack: Bool {
        !path.isEmpty
    }

    init(
        rootRoute: AppRoute = NavigationStore.defaultRootRoute,
        path: [AppRoute] = []
    ) {
        self.rootRoute = rootRoute
        self.path = Self.sanitized(path, rootRoute: rootRoute)
    }

    /// Sets the initial landing page from cached account state before the window appears.
    func applyCachedInitialRoute(signedInUserId: UInt64?) {
        guard !hasUserNavigated, path.isEmpty else { return }
        rootRoute = Self.landingRoute(for: signedInUserId)
    }

    /// Reconciles the landing page once the startup network account refresh finishes.
    ///
    /// Runs at most once per launch and never overrides user-initiated navigation.
    /// Handles both cold-cache sign-in discovery and expired-cache fallback to Browse.
    func reconcileStartupRoute(signedInUserId: UInt64?) {
        guard !hasReconciledStartupRoute else { return }
        hasReconciledStartupRoute = true
        guard !hasUserNavigated, path.isEmpty else { return }

        let targetRoute = Self.landingRoute(for: signedInUserId)
        if rootRoute != targetRoute {
            rootRoute = targetRoute
        }
    }

    func push(_ route: AppRoute) {
        hasUserNavigated = true
        guard route != currentRoute else { return }
        var updated = path
        updated.append(route)
        path = Self.sanitized(updated, rootRoute: rootRoute)
    }

    func pop() {
        guard !path.isEmpty else { return }
        hasUserNavigated = true
        path.removeLast()
    }

    func popToRoot() {
        guard !path.isEmpty else { return }
        hasUserNavigated = true
        path.removeAll()
    }

    private static func landingRoute(for signedInUserId: UInt64?) -> AppRoute {
        if let signedInUserId {
            return .userProfile(signedInUserId)
        }
        return Self.defaultRootRoute
    }

    private static func sanitized(_ rawPath: [AppRoute], rootRoute: AppRoute) -> [AppRoute] {
        var result: [AppRoute] = []
        result.reserveCapacity(min(rawPath.count, maxPathCount))

        for route in rawPath {
            let previous = result.last ?? rootRoute
            guard route != previous else { continue }
            result.append(route)
        }

        if result.count > maxPathCount {
            result.removeFirst(result.count - maxPathCount)
            while result.first == rootRoute {
                result.removeFirst()
            }
        }

        return result
    }
}

extension NavigationStore {
    static func preview(
        rootRoute: AppRoute = NavigationStore.defaultRootRoute,
        path: [AppRoute] = []
    ) -> NavigationStore {
        NavigationStore(rootRoute: rootRoute, path: path)
    }
}
