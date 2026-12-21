import CirrusCore
import Foundation

/// Shared context menu entry builders for macOS media cards so playlist and album cards
/// stay consistent across For You, Browse, Library, Search, and User Detail pages.
enum MediaCardMenu {
    static func playlistEntries(
        for playlist: PlaylistReference,
        accountId: UInt64,
        libraryStore: LibraryStore?,
        excludedCreatorId: UInt64? = nil,
        shareURL: URL?,
        onPlay: (() -> Void)?,
        onSelectUser: ((UInt64) -> Void)?,
        onCopyLink: @escaping () -> Void,
        onOpenInBrowser: @escaping () -> Void
    ) -> [NativeMenuEntry] {
        var entries: [NativeMenuEntry] = []

        if let onPlay {
            entries.append(.item(title: String(localized: "Play"), systemImage: "play", action: onPlay))
        }

        let canSubscribe = libraryStore?.canSubscribe(playlist, accountId: accountId) ?? false
        let canUnsubscribe = libraryStore?.canUnsubscribe(playlist, accountId: accountId) ?? false
        let canDelete = libraryStore?.canDelete(playlist, accountId: accountId) ?? false

        if canSubscribe, let libraryStore {
            entries.append(.item(title: String(localized: "Subscribe"), systemImage: "plus") {
                Task { await libraryStore.subscribePlaylist(playlist) }
            })
        }

        if let onSelectUser,
           playlist.creatorId > 0,
           playlist.creatorId != excludedCreatorId {
            if !entries.isEmpty {
                entries.append(.divider)
            }
            let trimmedCreator = playlist.creatorNickname?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
            let creatorTitle = trimmedCreator.isEmpty
                ? String(localized: "Go to User")
                : String(localized: "Go to \"\(trimmedCreator)\"")
            entries.append(.item(title: creatorTitle, systemImage: "person") {
                onSelectUser(playlist.creatorId)
            })
        }

        if !entries.isEmpty {
            entries.append(.divider)
        }
        if let shareURL {
            entries.append(.share(url: shareURL, subject: playlist.title))
        }
        entries.append(.item(title: String(localized: "Copy Link"), systemImage: "link", action: onCopyLink))
        entries.append(.item(title: String(localized: "Open in Browser"), systemImage: "safari", action: onOpenInBrowser))

        if (canDelete || canUnsubscribe), let libraryStore {
            entries.append(.divider)
            if canDelete {
                entries.append(.item(title: String(localized: "Delete"), systemImage: "trash") {
                    libraryStore.requestDeletePlaylist(playlist)
                })
            }
            if canUnsubscribe {
                entries.append(.item(title: String(localized: "Unsubscribe"), systemImage: "minus.circle") {
                    libraryStore.requestUnsubscribePlaylist(playlist)
                })
            }
        }

        return entries
    }

    static func albumEntries(
        for album: AlbumReference,
        shareURL: URL?,
        onPlay: @escaping () -> Void,
        onSelectArtist: ((UInt64) -> Void)?,
        onCopyLink: @escaping () -> Void,
        onOpenInBrowser: @escaping () -> Void
    ) -> [NativeMenuEntry] {
        var entries: [NativeMenuEntry] = [
            .item(title: String(localized: "Play"), systemImage: "play", action: onPlay)
        ]

        if let onSelectArtist {
            let navigableArtists = album.artists.filter { $0.artistId > 0 }
            if navigableArtists.count == 1, let artist = navigableArtists.first {
                entries.append(.divider)
                entries.append(.item(title: String(localized: "Go to \"\(artist.name)\""), systemImage: "music.microphone") {
                    onSelectArtist(artist.artistId)
                })
            } else if navigableArtists.count > 1 {
                entries.append(.divider)
                entries.append(.submenu(
                    title: String(localized: "Go to Artist"),
                    systemImage: "music.microphone",
                    entries: navigableArtists.map { artist in
                        .item(title: artist.name, systemImage: "music.microphone") {
                            onSelectArtist(artist.artistId)
                        }
                    }
                ))
            }
        }

        entries.append(.divider)
        if let shareURL {
            entries.append(.share(url: shareURL, subject: album.title))
        }
        entries.append(.item(title: String(localized: "Copy Link"), systemImage: "link", action: onCopyLink))
        entries.append(.item(title: String(localized: "Open in Browser"), systemImage: "safari", action: onOpenInBrowser))
        return entries
    }
}
