import CirrusCore
import Foundation
import Observation
import OSLog

/// A request to create a playlist and add `trackIds` to it, which is empty when made from the sidebar.
struct PlaylistCreationRequest: Identifiable {
    let id = UUID()
    let trackIds: [UInt64]
}

/// Why a playlist could not be created, as shown to the user.
struct PlaylistCreationFailure: Error {
    let message: String
}

/// A pending destructive playlist action awaiting confirmation in the main window.
struct PlaylistConfirmationRequest: Identifiable {
    enum Action {
        case unsubscribe
        case delete
    }

    let id = UUID()
    let playlist: PlaylistReference
    let action: Action
}

/// App-wide, observable view of `LibraryController`: the signed-in user's liked playlist
/// and quick-access playlists, as shown in the sidebar, and the playlists tracks can be added to.
@Observable
final class LibraryStore {
    private(set) var likedPlaylist: PlaylistReference?
    private(set) var playlists: [PlaylistReference] = []
    private(set) var editablePlaylists: [PlaylistReference] = []
    private(set) var isLoading = false

    /// The pending "New Playlist" request, presented as a sheet by the main window.
    var playlistCreationRequest: PlaylistCreationRequest?
    /// The pending destructive playlist action (unsubscribe or delete), confirmed by the main window.
    var playlistConfirmationRequest: PlaylistConfirmationRequest?

    @ObservationIgnored private let toast = ToastController()
    @ObservationIgnored private var controller: LibraryController?
    @ObservationIgnored private var observationTask: Task<Void, Never>?
    @ObservationIgnored private var playlistRemovedTask: Task<Void, Never>?
    private var localPlaylistSubscriptions: [UInt64: Bool] = [:]
    private var playlistsInFlight: Set<UInt64> = []

    init(
        likedPlaylist: PlaylistReference? = nil,
        playlists: [PlaylistReference] = [],
        editablePlaylists: [PlaylistReference] = []
    ) {
        self.likedPlaylist = likedPlaylist
        self.playlists = playlists
        self.editablePlaylists = editablePlaylists
    }

    isolated deinit {
        observationTask?.cancel()
        playlistRemovedTask?.cancel()
    }

    var isEmpty: Bool {
        likedPlaylist == nil && playlists.isEmpty
    }

    /// Feedback for "Add to Playlist" actions, shown by the main window.
    var toastMessage: String? {
        toast.message
    }

    /// Whether a signed-in user's library has loaded, so that playlists can be created and added to.
    var canEditPlaylists: Bool {
        // The liked playlist is present whenever a signed-in user's library has loaded.
        likedPlaylist != nil || !editablePlaylists.isEmpty
    }

    /// Asks the main window to present the "New Playlist" sheet, adding `trackIds` to the playlist once created.
    func requestNewPlaylist(trackIds: [UInt64] = []) {
        playlistCreationRequest = PlaylistCreationRequest(trackIds: trackIds)
    }

    /// Builds the "Add to Playlist" submenu for the specified tracks, or `nil` while there is no library to add to.
    func addToPlaylistMenuEntry(trackIds: [UInt64]) -> NativeMenuEntry? {
        let ids = trackIds.filter { $0 > 0 }
        guard !ids.isEmpty, canEditPlaylists else { return nil }

        var entries: [NativeMenuEntry] = [
            .item(title: String(localized: "New Playlist…"), systemImage: "plus") { [weak self] in
                self?.requestNewPlaylist(trackIds: ids)
            }
        ]
        if !editablePlaylists.isEmpty {
            entries.append(.divider)
            entries += editablePlaylists.map { playlist in
                .item(title: playlist.title) { [weak self] in
                    Task { await self?.addTracks(ids, to: playlist) }
                }
            }
        }
        return .submenu(title: String(localized: "Add to Playlist"), systemImage: "text.badge.plus", entries: entries)
    }

    func addTracks(_ trackIds: [UInt64], to playlist: PlaylistReference) async {
        guard let controller else { return }
        do {
            let result = try await controller.addTracksToPlaylist(playlistId: playlist.playlistId, trackIds: trackIds)
            switch result {
            case .added:
                toast.show(String(localized: "Added to playlist \"\(playlist.title)\"."))
            case .alreadyInPlaylist:
                toast.show(String(localized: "Already in playlist \"\(playlist.title)\"."))
            case .signedOut:
                toast.show(String(localized: "Sign in to add to playlists."))
            case .rejected, .unknown:
                toast.show(String(localized: "Cannot add to playlist \"\(playlist.title)\"."))
            }
        } catch is CancellationError {
            // Ignored.
        } catch {
            logError("Add tracks", error)
            toast.show(error.userFacingMessage)
        }
    }

    /// Creates a playlist, then adds the request's tracks to it, if any, and reports that by toast.
    func createPlaylist(
        title: String,
        isPrivate: Bool,
        for request: PlaylistCreationRequest
    ) async -> Result<PlaylistReference, PlaylistCreationFailure> {
        let fallback = PlaylistCreationFailure(message: String(localized: "Cannot create playlist."))
        guard let controller else { return .failure(fallback) }
        let created: PlaylistReference?
        do {
            created = try await controller.createPlaylist(title: title, isPrivate: isPrivate)
        } catch is CancellationError {
            return .failure(fallback)
        } catch {
            logError("Create playlist", error)
            return .failure(PlaylistCreationFailure(message: error.userFacingMessage))
        }
        guard let created else {
            return .failure(fallback)
        }
        if !request.trackIds.isEmpty {
            // Reported by toast, which shows once the sheet has closed.
            Task { await addTracks(request.trackIds, to: created) }
        }
        return .success(created)
    }

    // MARK: - Playlist Subscription & Deletion

    private func isSubscribable(_ playlist: PlaylistReference, accountId: UInt64) -> Bool {
        (playlist.creatorId > 0 && accountId != playlist.creatorId) || playlist.type == .chart
    }

    func isPlaylistSubscribed(_ playlist: PlaylistReference, accountId: UInt64) -> Bool {
        guard accountId > 0 else { return false }
        if let override = localPlaylistSubscriptions[playlist.playlistId] {
            return override
        }
        if playlist.isSubscribed {
            return true
        }
        if playlist.creatorId != accountId,
           playlists.contains(where: { $0.playlistId == playlist.playlistId }) {
            return true
        }
        return false
    }

    func canSubscribe(_ playlist: PlaylistReference, accountId: UInt64) -> Bool {
        accountId > 0 && !isPlaylistSubscribed(playlist, accountId: accountId) && isSubscribable(playlist, accountId: accountId)
    }

    func canUnsubscribe(_ playlist: PlaylistReference, accountId: UInt64) -> Bool {
        accountId > 0 && isPlaylistSubscribed(playlist, accountId: accountId) && isSubscribable(playlist, accountId: accountId)
    }

    func canDelete(_ playlist: PlaylistReference, accountId: UInt64) -> Bool {
        accountId > 0 && playlist.creatorId > 0 && accountId == playlist.creatorId && playlist.type != .likelist
    }

    func subscribePlaylist(_ playlist: PlaylistReference) async {
        guard let controller, !playlistsInFlight.contains(playlist.playlistId) else { return }
        playlistsInFlight.insert(playlist.playlistId)
        defer { playlistsInFlight.remove(playlist.playlistId) }

        do {
            let succeeded = try await controller.setPlaylistSubscription(playlistId: playlist.playlistId, subscribe: true)
            if succeeded {
                localPlaylistSubscriptions[playlist.playlistId] = true
                toast.show(String(localized: "Subscribed to playlist."))
            } else {
                toast.show(String(localized: "Cannot subscribe to playlist."))
            }
        } catch is CancellationError {
            // Ignored.
        } catch {
            logError("Subscribe playlist", error)
            toast.show(error.userFacingMessage)
        }
    }

    func requestUnsubscribePlaylist(_ playlist: PlaylistReference) {
        playlistConfirmationRequest = PlaylistConfirmationRequest(playlist: playlist, action: .unsubscribe)
    }

    func requestDeletePlaylist(_ playlist: PlaylistReference) {
        playlistConfirmationRequest = PlaylistConfirmationRequest(playlist: playlist, action: .delete)
    }

    func confirmPlaylistAction(_ request: PlaylistConfirmationRequest) async {
        switch request.action {
        case .unsubscribe:
            await unsubscribePlaylist(request.playlist)
        case .delete:
            await deletePlaylist(request.playlist)
        }
    }

    func unsubscribePlaylist(_ playlist: PlaylistReference) async {
        guard let controller, !playlistsInFlight.contains(playlist.playlistId) else { return }
        playlistsInFlight.insert(playlist.playlistId)
        defer { playlistsInFlight.remove(playlist.playlistId) }

        do {
            let succeeded = try await controller.setPlaylistSubscription(playlistId: playlist.playlistId, subscribe: false)
            if succeeded {
                localPlaylistSubscriptions[playlist.playlistId] = false
                toast.show(String(localized: "Unsubscribed from playlist."))
            } else {
                toast.show(String(localized: "Cannot unsubscribe from playlist."))
            }
        } catch is CancellationError {
            // Ignored.
        } catch {
            logError("Unsubscribe playlist", error)
            toast.show(error.userFacingMessage)
        }
    }

    func deletePlaylist(_ playlist: PlaylistReference) async {
        guard let controller, !playlistsInFlight.contains(playlist.playlistId) else { return }
        playlistsInFlight.insert(playlist.playlistId)
        defer { playlistsInFlight.remove(playlist.playlistId) }

        do {
            let succeeded = try await controller.deletePlaylist(playlistId: playlist.playlistId)
            if succeeded {
                localPlaylistSubscriptions.removeValue(forKey: playlist.playlistId)
                toast.show(String(localized: "Playlist deleted."))
            } else {
                toast.show(String(localized: "Cannot delete playlist."))
            }
        } catch is CancellationError {
            // Ignored.
        } catch {
            logError("Delete playlist", error)
            toast.show(error.userFacingMessage)
        }
    }

    func attach() {
        guard controller == nil else { return }
        do {
            let current = try LibraryController.current
            controller = current
            // Create the stream before reading the snapshot: the stream registers with the controller
            // synchronously, so no change published between the two is missed.
            let stream = current.snapshotChanged(bufferingPolicy: .bufferingNewest(1))
            observationTask = Task { [weak self] in
                do {
                    for try await snapshot in stream {
                        guard !Task.isCancelled else { break }
                        self?.apply(snapshot)
                    }
                } catch {
                    // Ignore stream cancellation / termination.
                }
            }
            let removedStream = current.playlistRemoved()
            playlistRemovedTask = Task { [weak self] in
                do {
                    for try await removedPlaylistId in removedStream {
                        guard !Task.isCancelled else { break }
                        self?.localPlaylistSubscriptions[removedPlaylistId] = false
                    }
                } catch {
                    // Ignore stream cancellation / termination.
                }
            }
            apply(try current.snapshot)
        } catch let error as DotSwiftError {
            AppLogger.library.error("Attach failed [\(error.typeName, privacy: .public)]: \(error.message, privacy: .public)")
        } catch {
            AppLogger.library.error("Failed to attach library controller: \(error.localizedDescription, privacy: .public)")
        }
    }

    func refresh() async {
        guard let controller else { return }
        do {
            apply(try await controller.refresh())
        } catch is CancellationError {
            // Ignored.
        } catch let error as DotSwiftError {
            AppLogger.library.error("Refresh failed [\(error.typeName, privacy: .public)]: \(error.message, privacy: .public)")
        } catch {
            AppLogger.library.error("Failed to refresh library: \(error.localizedDescription, privacy: .public)")
        }
    }

    private func logError(_ operation: String, _ error: Error) {
        if let error = error as? DotSwiftError {
            AppLogger.library.error("\(operation, privacy: .public) failed [\(error.typeName, privacy: .public)]: \(error.message, privacy: .public)")
        } else {
            AppLogger.library.error("\(operation, privacy: .public) failed: \(error.localizedDescription, privacy: .public)")
        }
    }

    private func apply(_ snapshot: LibrarySnapshot) {
        // Clear session overrides when the signed-in user changes or signs out.
        if likedPlaylist?.playlistId != snapshot.likedPlaylist?.playlistId {
            localPlaylistSubscriptions.removeAll()
        }
        // Assign only on change so unrelated publishes (for example liked-track revisions) don't redraw the sidebar.
        if likedPlaylist != snapshot.likedPlaylist {
            likedPlaylist = snapshot.likedPlaylist
        }
        if playlists != snapshot.quickAccessPlaylists {
            playlists = snapshot.quickAccessPlaylists
        }
        if editablePlaylists != snapshot.editablePlaylists {
            editablePlaylists = snapshot.editablePlaylists
        }
        if isLoading != snapshot.isLoading {
            isLoading = snapshot.isLoading
        }
    }
}

extension LibraryStore {
    static func preview() -> LibraryStore {
        func playlist(_ id: UInt64, _ title: String, type: PlaylistType = .normal) -> PlaylistReference {
            PlaylistReference(
                playlistId: id,
                title: title,
                trackCount: 42,
                plays: 1_024,
                subscriberCount: 8,
                creatorId: 1,
                isPrivate: false,
                isSubscribed: false,
                type: type,
                updatedTimestamp: 0
            )
        }
        let playlists = [
            playlist(2, "Late Night Drive"),
            playlist(3, "Focus"),
            playlist(4, "A Very Long Playlist Title That Needs Truncation")
        ]
        return LibraryStore(
            likedPlaylist: playlist(1, "Liked Songs", type: .likelist),
            playlists: playlists,
            editablePlaylists: playlists
        )
    }
}
