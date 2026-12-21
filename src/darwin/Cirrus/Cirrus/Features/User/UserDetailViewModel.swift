import CirrusCore
import Foundation
import Observation

@Observable
final class UserDetailViewModel {
    let userId: UInt64

    private(set) var snapshot: UserDetailSnapshot
    private(set) var isUpdatingFollow = false
    private(set) var playingPlaylistId: UInt64?
    private(set) var isPlayingTopChart = false

    @ObservationIgnored private let toast = ToastController()
    @ObservationIgnored private var session: UserDetailSession?
    @ObservationIgnored private var observationTask: Task<Void, Never>?
    @ObservationIgnored private var playlistRemovedTask: Task<Void, Never>?
    @ObservationIgnored private var hasLoadedOnce = false
    @ObservationIgnored private let isPreview: Bool

    var toastMessage: String? {
        toast.message
    }

    init(userId: UInt64) {
        self.userId = userId
        self.isPreview = false
        self.snapshot = UserDetailSnapshot(
            userId: userId,
            isPersonalProfile: false,
            isLoading: true,
            profile: nil,
            level: 0,
            registeredDays: 0,
            isPlaybackRecordPublic: false,
            topChart: nil,
            musicPreferencePlaylists: [],
            contributedPlaylists: [],
            subscribedPlaylists: [],
            errorMessage: nil
        )
    }

    init(previewSnapshot: UserDetailSnapshot) {
        self.userId = previewSnapshot.userId
        self.isPreview = true
        self.snapshot = previewSnapshot
    }

    isolated deinit {
        observationTask?.cancel()
        playlistRemovedTask?.cancel()
    }

    var profile: UserProfile? {
        snapshot.profile
    }

    var hasMusicPreferenceSection: Bool {
        snapshot.topChart != nil || !snapshot.musicPreferencePlaylists.isEmpty
    }

    var hasContributedSection: Bool {
        !snapshot.contributedPlaylists.isEmpty
    }

    var hasSubscribedSection: Bool {
        !snapshot.subscribedPlaylists.isEmpty
    }

    var hasAnyPlaylistContent: Bool {
        hasMusicPreferenceSection || hasContributedSection || hasSubscribedSection
    }

    var profileShareURL: URL? {
        let resolved = isPreview ? nil : (try? session?.getProfileShareUrl())
        return NeteaseShareURL.user(userId, resolved: resolved)
    }

    func playlistShareURL(for playlistId: UInt64) -> URL? {
        let resolved = isPreview ? nil : (try? UserDetailSession.getPlaylistShareUrl(playlistId: playlistId))
        return NeteaseShareURL.playlist(playlistId, resolved: resolved)
    }

    func loadIfNeeded() async {
        guard !isPreview, !hasLoadedOnce else { return }
        hasLoadedOnce = true
        await load()
    }

    func refresh() async {
        guard !isPreview else { return }
        await load()
    }

    func toggleFollow() async {
        guard !isPreview,
              let session,
              let currentProfile = snapshot.profile,
              !snapshot.isPersonalProfile,
              !isUpdatingFollow else {
            return
        }

        isUpdatingFollow = true
        defer { isUpdatingFollow = false }

        let targetFollow = !currentProfile.isFollowing
        do {
            let succeeded = try await session.setFollowStatus(follow: targetFollow)
            if succeeded {
                toast.show(targetFollow ? String(localized: "Followed \(currentProfile.nickname).") : String(localized: "Unfollowed \(currentProfile.nickname)."))
            } else {
                toast.show(String(localized: "Cannot update follow status."))
            }
        } catch {
            toast.show(error.userFacingMessage)
        }
    }

    func playPlaylist(_ playlist: PlaylistReference) async {
        guard !isPreview, let session, playingPlaylistId != playlist.playlistId else { return }
        playingPlaylistId = playlist.playlistId
        defer {
            if playingPlaylistId == playlist.playlistId {
                playingPlaylistId = nil
            }
        }

        do {
            try await session.playPlaylist(playlistId: playlist.playlistId)
        } catch {
            toast.show(error.userFacingMessage)
        }
    }

    func playTopChart() async {
        guard !isPreview,
              let session,
              snapshot.topChart?.isAccessible == true,
              !isPlayingTopChart else {
            return
        }
        isPlayingTopChart = true
        defer { isPlayingTopChart = false }

        do {
            try await session.playTopChart()
        } catch {
            toast.show(error.userFacingMessage)
        }
    }

    func copyProfileLink() {
        guard let url = profileShareURL else { return }
        PasteboardService.copy(url)
        toast.show(String(localized: "Link copied."))
    }

    func copyPlaylistLink(_ playlistId: UInt64) {
        guard let url = playlistShareURL(for: playlistId) else { return }
        PasteboardService.copy(url)
        toast.show(String(localized: "Link copied."))
    }

    func openProfileInBrowser() {
        guard let url = profileShareURL else { return }
        PasteboardService.openInBrowser(url)
    }

    func openPlaylistInBrowser(_ playlistId: UInt64) {
        guard let url = playlistShareURL(for: playlistId) else { return }
        PasteboardService.openInBrowser(url)
    }

    private func load() async {
        do {
            let activeSession = try ensureSession()
            let updated = try await activeSession.load()
            snapshot = updated
        } catch is CancellationError {
            // Ignored.
        } catch {
            let message = error.userFacingMessage
            if snapshot.profile == nil {
                snapshot = UserDetailSnapshot(
                    userId: snapshot.userId,
                    isPersonalProfile: snapshot.isPersonalProfile,
                    isLoading: false,
                    profile: nil,
                    level: snapshot.level,
                    registeredDays: snapshot.registeredDays,
                    isPlaybackRecordPublic: snapshot.isPlaybackRecordPublic,
                    topChart: snapshot.topChart,
                    musicPreferencePlaylists: snapshot.musicPreferencePlaylists,
                    contributedPlaylists: snapshot.contributedPlaylists,
                    subscribedPlaylists: snapshot.subscribedPlaylists,
                    errorMessage: message
                )
            } else {
                toast.show(message)
            }
        }
    }

    private func ensureSession() throws -> UserDetailSession {
        if let session {
            return session
        }
        let created = try UserDetailSession.create(userId: userId)
        session = created
        startObserving(created)
        startObservingRemovedPlaylists()
        return created
    }

    /// Drops playlists the signed-in user deletes or unsubscribes from on their own profile page.
    private func startObservingRemovedPlaylists() {
        playlistRemovedTask?.cancel()
        guard let controller = try? LibraryController.current else { return }
        let stream = controller.playlistRemoved()
        playlistRemovedTask = Task { [weak self] in
            do {
                for try await removedPlaylistId in stream {
                    guard !Task.isCancelled else { break }
                    guard let self, self.snapshot.isPersonalProfile else { continue }
                    _ = try? self.session?.removePlaylist(playlistId: removedPlaylistId)
                }
            } catch {
                // Ignore stream cancellation / termination.
            }
        }
    }

    private func startObserving(_ session: UserDetailSession) {
        observationTask?.cancel()
        observationTask = Task { [weak self] in
            do {
                for try await updatedSnapshot in session.snapshotChanged() {
                    guard !Task.isCancelled else { break }
                    self?.snapshot = updatedSnapshot
                }
            } catch {
                // Ignore stream cancellation / termination.
            }
        }
    }
}
