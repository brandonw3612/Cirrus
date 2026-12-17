import CirrusCore
import Foundation
import Observation
import OSLog

@Observable
final class AccountStore {
    private(set) var user: UserProfile?
    private(set) var membershipType: MembershipType = .none
    private(set) var canUseLosslessAudio: Bool = false
    private(set) var canUseMasterAudio: Bool = false
    private(set) var isCoreReady: Bool = false
    private(set) var isLoading: Bool = false

    @ObservationIgnored private var session: AccountController?
    @ObservationIgnored private var observationTask: Task<Void, Never>?
    @ObservationIgnored private var hasStartedInitialization = false

    var isLoggedIn: Bool {
        user != nil
    }

    init(user: UserProfile? = nil, isCoreReady: Bool = false) {
        self.user = user
        self.isCoreReady = isCoreReady
    }

    isolated deinit {
        observationTask?.cancel()
    }

    func avatarURL(size: Int = 56) -> URL? {
        NeteaseImageURL.resized(user?.avatarImageUrl, size: size)
    }

    func attach() {
        guard session == nil else { return }
        do {
            let currentSession = try AccountController.current
            session = currentSession
            startObserving(currentSession)
            apply(try currentSession.snapshot)
        } catch let error as DotSwiftError {
            AppLogger.account.error("Attach failed [\(error.typeName, privacy: .public)]: \(error.message, privacy: .public)")
        } catch {
            AppLogger.account.error("Unexpected account attach error: \(error.localizedDescription, privacy: .public)")
        }
    }

    func initializeServices() async {
        guard !hasStartedInitialization else { return }
        hasStartedInitialization = true

        do {
            try await AppCore.initializeServices()
            attach()
            isCoreReady = true
        } catch let error as DotSwiftError {
            hasStartedInitialization = false
            AppLogger.account.error("Service initialization failed [\(error.typeName, privacy: .public)]: \(error.message, privacy: .public)")
        } catch {
            hasStartedInitialization = false
            AppLogger.account.error("Unexpected initialization error: \(error.localizedDescription, privacy: .public)")
        }
    }

    func reload() async {
        guard let session else { return }
        isLoading = true
        defer { isLoading = false }

        do {
            apply(try await session.reload())
        } catch let error as DotSwiftError {
            AppLogger.account.error("Reload failed [\(error.typeName, privacy: .public)]: \(error.message, privacy: .public)")
        } catch {
            AppLogger.account.error("Failed to load login status: \(error.localizedDescription, privacy: .public)")
        }
    }

    func logOut() async {
        guard isCoreReady, let session else { return }
        isLoading = true
        defer { isLoading = false }

        do {
            try await session.logOut()
            apply(try session.snapshot)
        } catch let error as DotSwiftError {
            AppLogger.account.error("Log out failed [\(error.typeName, privacy: .public)]: \(error.message, privacy: .public)")
        } catch {
            AppLogger.account.error("Failed to log out: \(error.localizedDescription, privacy: .public)")
        }
    }

    private func apply(_ snapshot: AccountSnapshot) {
        user = snapshot.user
        membershipType = snapshot.membershipType
        canUseLosslessAudio = snapshot.canUseLosslessAudio
        canUseMasterAudio = snapshot.canUseMasterAudio
    }

    private func startObserving(_ session: AccountController) {
        observationTask?.cancel()
        observationTask = Task { [weak self] in
            do {
                for try await snapshot in session.snapshotChanged(bufferingPolicy: .bufferingNewest(1)) {
                    guard !Task.isCancelled else { break }
                    self?.apply(snapshot)
                }
            } catch {
                // Ignore stream cancellation / termination.
            }
        }
    }
}

#if DEBUG
extension UserProfile {
    static func previewSample(
        avatarImageUrl: String? = nil,
        backgroundImageUrl: String? = nil
    ) -> UserProfile {
        UserProfile(
            avatarImageUrl: avatarImageUrl,
            backgroundImageUrl: backgroundImageUrl,
            cityCode: 0,
            registeredTimestamp: 1500000000000,
            postCount: 12,
            isFollowing: false,
            followerCount: 248,
            isFollower: false,
            followingCount: 96,
            gender: 0,
            nickname: "Alex",
            playlistSubscriberCount: 1520,
            playlistCount: 14,
            provinceCode: 0,
            bio: "Indie folk, ambient electronics, and late-night soundtracks.\nAlways looking for the next favorite album.",
            userId: 1001,
            userType: 0,
            membershipType: 11,
            trackCount: 18432
        )
    }
}

extension AccountStore {
    static func preview(
        signedIn: Bool = false,
        avatarImageUrl: String? = nil
    ) -> AccountStore {
        AccountStore(
            user: signedIn ? .previewSample(avatarImageUrl: avatarImageUrl) : nil,
            isCoreReady: true
        )
    }
}
#endif
