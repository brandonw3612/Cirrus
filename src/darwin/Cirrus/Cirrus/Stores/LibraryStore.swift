import CirrusCore
import Foundation
import Observation
import OSLog

/// App-wide, observable view of `LibraryController`: the signed-in user's liked playlist
/// and quick-access playlists, as shown in the sidebar.
@Observable
final class LibraryStore {
    private(set) var likedPlaylist: PlaylistReference?
    private(set) var playlists: [PlaylistReference] = []
    private(set) var isLoading = false

    @ObservationIgnored private var controller: LibraryController?
    @ObservationIgnored private var observationTask: Task<Void, Never>?

    init(likedPlaylist: PlaylistReference? = nil, playlists: [PlaylistReference] = []) {
        self.likedPlaylist = likedPlaylist
        self.playlists = playlists
    }

    isolated deinit {
        observationTask?.cancel()
    }

    var isEmpty: Bool {
        likedPlaylist == nil && playlists.isEmpty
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

    private func apply(_ snapshot: LibrarySnapshot) {
        // Assign only on change so unrelated publishes (for example liked-track revisions) don't redraw the sidebar.
        if likedPlaylist != snapshot.likedPlaylist {
            likedPlaylist = snapshot.likedPlaylist
        }
        if playlists != snapshot.quickAccessPlaylists {
            playlists = snapshot.quickAccessPlaylists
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
        return LibraryStore(
            likedPlaylist: playlist(1, "Liked Songs", type: .likelist),
            playlists: [
                playlist(2, "Late Night Drive"),
                playlist(3, "Focus"),
                playlist(4, "A Very Long Playlist Title That Needs Truncation")
            ]
        )
    }
}
