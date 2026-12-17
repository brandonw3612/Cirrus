import Testing
@testable import Cirrus

@MainActor
struct NavigationStoreTests {
    @Test func defaultsToBrowseRoot() {
        let store = NavigationStore()

        #expect(store.rootRoute == .browse)
        #expect(store.path.isEmpty)
        #expect(store.currentRoute == .browse)
        #expect(!store.canGoBack)
    }

    @Test func appliesCachedInitialRouteWhenSignedIn() {
        let store = NavigationStore()

        store.applyCachedInitialRoute(signedInUserId: 42)

        #expect(store.rootRoute == .userProfile(42))
        #expect(store.path.isEmpty)
        #expect(store.currentRoute == .userProfile(42))
        #expect(!store.canGoBack)
    }

    @Test func fallsBackToBrowseWhenCachedSessionExpiresDuringStartupRefresh() {
        let store = NavigationStore()

        store.applyCachedInitialRoute(signedInUserId: 42)
        #expect(store.rootRoute == .userProfile(42))

        store.reconcileStartupRoute(signedInUserId: nil)
        #expect(store.rootRoute == .browse)
        #expect(store.path.isEmpty)
    }

    @Test func switchesToUserProfileOnColdCacheMissWhenStartupRefreshFindsAccount() {
        let store = NavigationStore()

        store.applyCachedInitialRoute(signedInUserId: nil)
        #expect(store.rootRoute == .browse)

        store.reconcileStartupRoute(signedInUserId: 77)
        #expect(store.rootRoute == .userProfile(77))
        #expect(store.path.isEmpty)
    }

    @Test func reconcilesStartupRouteOnlyOnce() {
        let store = NavigationStore()

        store.reconcileStartupRoute(signedInUserId: nil)
        store.reconcileStartupRoute(signedInUserId: 99)

        #expect(store.rootRoute == .browse)
    }

    @Test func doesNotOverrideUserNavigationWhenStartupRefreshCompletesLate() {
        let store = NavigationStore()

        store.applyCachedInitialRoute(signedInUserId: 42)
        store.push(.library)
        store.reconcileStartupRoute(signedInUserId: nil)

        #expect(store.rootRoute == .userProfile(42))
        #expect(store.path == [.library])
        #expect(store.currentRoute == .library)
    }

    @Test func pushingSidebarAndDetailRoutesBuildsUnifiedStack() {
        let store = NavigationStore()

        store.push(.library)
        store.push(.album(42))
        store.push(.browse)
        store.push(.playlist(99))
        store.push(.userProfile(7))

        #expect(store.path == [.library, .album(42), .browse, .playlist(99), .userProfile(7)])
        #expect(store.currentRoute == .userProfile(7))
        #expect(store.canGoBack)

        store.pop()
        #expect(store.currentRoute == .playlist(99))
        store.pop()
        #expect(store.currentRoute == .browse)
        store.pop()
        #expect(store.currentRoute == .album(42))
        store.pop()
        #expect(store.currentRoute == .library)
        store.pop()
        #expect(store.currentRoute == .browse)
        #expect(!store.canGoBack)
    }

    @Test func ignoresConsecutiveDuplicatePushes() {
        let store = NavigationStore()

        store.push(.browse)
        #expect(store.path.isEmpty)

        store.push(.search)
        store.push(.search)
        #expect(store.path == [.search])

        store.push(.searchResult("cirrus"))
        store.push(.searchResult("cirrus"))
        #expect(store.path == [.search, .searchResult("cirrus")])
    }

    @Test func popToRootClearsStack() {
        let store = NavigationStore()

        store.push(.drive)
        store.push(.artist(101))
        store.popToRoot()

        #expect(store.path.isEmpty)
        #expect(store.currentRoute == .browse)
    }

    @Test func trimsHistoryBeyondMaxPathCountWithoutDuplicatingRoot() {
        let store = NavigationStore()

        for index in 1...(NavigationStore.maxPathCount + 5) {
            store.push(index.isMultiple(of: 2) ? .browse : .album(UInt64(index)))
        }

        #expect(store.path.count <= NavigationStore.maxPathCount)
        #expect(store.path.first != store.rootRoute)
    }
}
