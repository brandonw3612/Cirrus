import AppKit
import CirrusCore
import SwiftUI

/// Display layout variants for `TrackRowView`, sharing a single visual style anchored on `AlbumDetailView`.
enum TrackRowStyle: Equatable {
    /// Full playlist row with leading track index, artwork thumbnail, artist column, and optional album column.
    case playlist(showsAlbumColumn: Bool)
    /// Album track row with leading track index, no artwork/album column, and conditional guest artists column.
    case album(showsArtists: Bool)
    /// Compact artist top-songs row with artwork play/now-playing overlay and clickable album subtitle.
    case artist

    var rowHeight: CGFloat {
        switch self {
        case .album:
            return 48
        case .playlist, .artist:
            return 54
        }
    }
}

/// Native macOS unified track list row modeled after Apple Music and `AlbumDetailView`.
/// Optimized for high-FPS scrolling in large lists: avoids eager AppKit `Menu` / `ShareLink`
/// instantiation per row and decodes thumbnails off the main thread.
struct TrackRowView: View {
    private static let artworkSize: CGFloat = 40
    private static let artworkCornerRadius: CGFloat = 6

    let item: TrackItem
    let style: TrackRowStyle
    let isCurrentTrack: Bool
    let isPlaying: Bool

    var shareURL: (() -> URL?)? = nil
    var onPlay: () -> Void
    var onPlayNext: () -> Void
    var onPlayLast: () -> Void
    var onRemoveFromPlaylist: (() -> Void)? = nil
    var onSelectArtist: ((UInt64) -> Void)? = nil
    var onSelectAlbum: ((UInt64) -> Void)? = nil
    var onShare: () -> Void
    var onCopyLink: () -> Void
    var onOpenInBrowser: () -> Void

    /// Optional so that previews and lists outside the main window work without a library.
    @Environment(LibraryStore.self) private var libraryStore: LibraryStore?

    @State private var isHovered = false
    @State private var isArtistHovered = false
    @State private var isAlbumHovered = false

    init(
        track: TrackItem,
        style: TrackRowStyle,
        isCurrentTrack: Bool,
        isPlaying: Bool,
        shareURL: (() -> URL?)? = nil,
        onPlay: @escaping () -> Void,
        onPlayNext: @escaping () -> Void,
        onPlayLast: @escaping () -> Void,
        onRemoveFromPlaylist: (() -> Void)? = nil,
        onSelectArtist: ((UInt64) -> Void)? = nil,
        onSelectAlbum: ((UInt64) -> Void)? = nil,
        onShare: @escaping () -> Void,
        onCopyLink: @escaping () -> Void,
        onOpenInBrowser: @escaping () -> Void
    ) {
        self.item = track
        self.style = style
        self.isCurrentTrack = isCurrentTrack
        self.isPlaying = isPlaying
        self.shareURL = shareURL
        self.onPlay = onPlay
        self.onPlayNext = onPlayNext
        self.onPlayLast = onPlayLast
        self.onRemoveFromPlaylist = onRemoveFromPlaylist
        self.onSelectArtist = onSelectArtist
        self.onSelectAlbum = onSelectAlbum
        self.onShare = onShare
        self.onCopyLink = onCopyLink
        self.onOpenInBrowser = onOpenInBrowser
    }

    init(
        albumTrack: TrackItem,
        showsArtists: Bool,
        isCurrentTrack: Bool,
        isPlaying: Bool,
        shareURL: (() -> URL?)? = nil,
        onPlay: @escaping () -> Void,
        onPlayNext: @escaping () -> Void,
        onPlayLast: @escaping () -> Void,
        onSelectArtist: ((UInt64) -> Void)? = nil,
        onShare: @escaping () -> Void,
        onCopyLink: @escaping () -> Void,
        onOpenInBrowser: @escaping () -> Void
    ) {
        self.item = albumTrack
        self.style = .album(showsArtists: showsArtists)
        self.isCurrentTrack = isCurrentTrack
        self.isPlaying = isPlaying
        self.shareURL = shareURL
        self.onPlay = onPlay
        self.onPlayNext = onPlayNext
        self.onPlayLast = onPlayLast
        self.onRemoveFromPlaylist = nil
        self.onSelectArtist = onSelectArtist
        self.onSelectAlbum = nil
        self.onShare = onShare
        self.onCopyLink = onCopyLink
        self.onOpenInBrowser = onOpenInBrowser
    }

    private var artworkURL: URL? {
        NeteaseImageURL.resized(item.albumArtworkUrl, size: 100)
    }

    private var navigableArtists: [ArtistReference] {
        item.artists.filter { $0.artistId > 0 }
    }

    var body: some View {
        HStack(spacing: 12) {
            leadingSection
            titleSection
            metadataColumns
            trailingSection
        }
        .padding(.horizontal, 12)
        .frame(height: style.rowHeight)
        .background(
            RoundedRectangle(cornerRadius: 8, style: .continuous)
                .fill(rowBackgroundColor)
        )
        .contentShape(Rectangle())
        .onHover { hovering in
            isHovered = hovering
        }
        .onTapGesture(count: 2) {
            onPlay()
        }
        .nativeContextMenu(isActive: isHovered, entries: buildMenuEntries)
    }

    private var rowBackgroundColor: Color {
        if isHovered {
            return Color.primary.opacity(0.065)
        }
        if isCurrentTrack {
            return Color.accentColor.opacity(0.08)
        }
        return Color.clear
    }

    // MARK: - Leading Controls & Artwork

    @ViewBuilder
    private var leadingSection: some View {
        switch style {
        case .album:
            indexOrPlayControl
                .frame(width: 30, alignment: .center)

        case .playlist:
            indexOrPlayControl
                .frame(width: 30, alignment: .center)
            artworkThumbnail

        case .artist:
            ZStack {
                artworkThumbnail

                if isHovered {
                    RoundedRectangle(cornerRadius: Self.artworkCornerRadius, style: .continuous)
                        .fill(.black.opacity(0.35))
                        .frame(width: Self.artworkSize, height: Self.artworkSize)

                    playButton
                } else if isCurrentTrack {
                    RoundedRectangle(cornerRadius: Self.artworkCornerRadius, style: .continuous)
                        .fill(.black.opacity(0.45))
                        .frame(width: Self.artworkSize, height: Self.artworkSize)

                    playingIndicator(foregroundStyle: .white)
                }
            }
            .frame(width: Self.artworkSize, height: Self.artworkSize)
        }
    }

    private var artworkThumbnail: some View {
        RemoteImage(url: artworkURL, maxPixelSize: 100) {
            Color.secondary.opacity(0.12)
                .overlay {
                    Image(systemName: "music.note")
                        .font(.system(size: 14))
                        .foregroundStyle(.secondary.opacity(0.6))
                }
        }
        .frame(width: Self.artworkSize, height: Self.artworkSize)
        .clipShape(RoundedRectangle(cornerRadius: Self.artworkCornerRadius, style: .continuous))
    }

    @ViewBuilder
    private var indexOrPlayControl: some View {
        if isHovered {
            playButton
        } else if isCurrentTrack {
            playingIndicator(foregroundStyle: Color.accentColor)
        } else {
            Text("\(item.index)")
                .font(.body.monospacedDigit())
                .foregroundStyle(.secondary)
        }
    }

    private var playButton: some View {
        Button(action: onPlay) {
            Image(systemName: "play.fill")
                .font(.body)
                .foregroundStyle(Color.primary)
                .frame(width: 18, height: 18)
                .contentShape(Rectangle())
        }
        .buttonBorderShape(.circle)
        .buttonStyle(.glassProminent)
        .help("Play")
    }

    private func playingIndicator(foregroundStyle: Color) -> some View {
        Image(systemName: isPlaying ? "waveform.mid" : "speaker.wave.2.fill")
            .font(.body)
            .foregroundStyle(foregroundStyle)
            .symbolEffect(.variableColor.iterative, isActive: isPlaying)
    }

    // MARK: - Title & Subtitle

    @ViewBuilder
    private var titleSection: some View {
        VStack(alignment: .leading, spacing: 2) {
            HStack(spacing: 4) {
                Text(item.title)
                    .font(.system(size: 13.5, weight: isCurrentTrack ? .semibold : .medium))
                    .foregroundStyle(isCurrentTrack ? Color.accentColor : Color.primary)
                    .lineLimit(1)
                    .truncationMode(.tail)

                if item.isExplicit {
                    Image(systemName: "e.square.fill")
                        .font(.system(size: 12))
                        .foregroundStyle(.secondary)
                        .layoutPriority(1)
                }
            }

            switch style {
            case .artist:
                if !item.albumTitle.isEmpty {
                    albumLink(fontSize: 11.5)
                }

            case .album, .playlist:
                if !item.subtitle.isEmpty {
                    Text(item.subtitle)
                        .font(.system(size: 11.5))
                        .foregroundStyle(.secondary)
                        .lineLimit(1)
                        .truncationMode(.tail)
                }
            }
        }
        .frame(minWidth: titleMinWidth, maxWidth: .infinity, alignment: .leading)
    }

    private var titleMinWidth: CGFloat? {
        switch style {
        case .album:
            return 180
        case .playlist:
            return 160
        case .artist:
            return nil
        }
    }

    // MARK: - Metadata Columns

    @ViewBuilder
    private var metadataColumns: some View {
        switch style {
        case .album(let showsArtists):
            if showsArtists {
                artistColumn
                    .frame(minWidth: 110, maxWidth: 240, alignment: .leading)
            }

        case .playlist(let showsAlbumColumn):
            artistColumn
                .frame(minWidth: 110, maxWidth: showsAlbumColumn ? 210 : 240, alignment: .leading)

            if showsAlbumColumn {
                albumLink(fontSize: 13)
                    .frame(minWidth: 120, maxWidth: 230, alignment: .leading)
            }

        case .artist:
            EmptyView()
        }
    }

    @ViewBuilder
    private var artistColumn: some View {
        let artists = navigableArtists
        if let onSelectArtist, artists.count == 1, let single = artists.first {
            Button {
                onSelectArtist(single.artistId)
            } label: {
                Text(item.displayArtist)
                    .font(.system(size: 13))
                    .foregroundStyle(isArtistHovered ? Color.accentColor : Color.secondary)
                    .underline(isArtistHovered)
                    .lineLimit(1)
                    .truncationMode(.tail)
            }
            .buttonStyle(.plain)
            .onHover { isArtistHovered = $0 }
        } else if let onSelectArtist, artists.count > 1 {
            NativeMenuButton(entries: {
                artists.map { artist in
                    .item(title: artist.name, systemImage: "music.microphone") {
                        onSelectArtist(artist.artistId)
                    }
                }
            }) {
                Text(item.displayArtist)
                    .font(.system(size: 13))
                    .foregroundStyle(isArtistHovered ? Color.accentColor : Color.secondary)
                    .underline(isArtistHovered)
                    .lineLimit(1)
                    .truncationMode(.tail)
            }
            .buttonStyle(.plain)
            .onHover { isArtistHovered = $0 }
        } else {
            Text(item.displayArtist)
                .font(.system(size: 13))
                .foregroundStyle(.secondary)
                .lineLimit(1)
                .truncationMode(.tail)
        }
    }

    @ViewBuilder
    private func albumLink(fontSize: CGFloat) -> some View {
        if let onSelectAlbum, let albumId = item.albumId, albumId > 0 {
            Button {
                onSelectAlbum(albumId)
            } label: {
                Text(item.albumTitle)
                    .font(.system(size: fontSize))
                    .foregroundStyle(isAlbumHovered ? Color.accentColor : Color.secondary)
                    .underline(isAlbumHovered)
                    .lineLimit(1)
                    .truncationMode(.tail)
            }
            .buttonStyle(.plain)
            .onHover { isAlbumHovered = $0 }
        } else {
            Text(item.albumTitle)
                .font(.system(size: fontSize))
                .foregroundStyle(.secondary)
                .lineLimit(1)
                .truncationMode(.tail)
        }
    }

    // MARK: - Trailing Menu & Duration

    private var trailingSection: some View {
        HStack(spacing: 8) {
            ZStack {
                if isHovered {
                    NativeMenuButton(entries: buildMenuEntries) {
                        Image(systemName: "ellipsis")
                            .font(.body)
                            .foregroundStyle(.secondary)
                            .frame(width: 18, height: 18)
                            .contentShape(Rectangle())
                    }
                    .buttonBorderShape(.circle)
                    .buttonStyle(.glass)
                    .help("More")
                }
            }
            .frame(width: 24, height: 24)

            Text(DurationFormatter.trackDuration(milliseconds: item.durationMilliseconds))
                .font(.system(size: 12.5).monospacedDigit())
                .foregroundStyle(.secondary)
                .frame(width: 46, alignment: .trailing)
        }
    }

    // MARK: - Context Menu

    private func buildMenuEntries() -> [NativeMenuEntry] {
        var entries: [NativeMenuEntry] = [
            .item(title: String(localized: "Play"), systemImage: "play", action: onPlay),
            .item(title: String(localized: "Play Next"), systemImage: "text.line.first.and.arrowtriangle.forward", action: onPlayNext),
            .item(title: String(localized: "Play Last"), systemImage: "text.line.last.and.arrowtriangle.forward", action: onPlayLast)
        ]
        if let addToPlaylist = libraryStore?.addToPlaylistMenuEntry(trackIds: [item.trackId]) {
            entries.append(.divider)
            entries.append(addToPlaylist)
        }

        var hasNavigationItems = false
        let artists = navigableArtists
        if let onSelectArtist, !artists.isEmpty {
            entries.append(.divider)
            hasNavigationItems = true
            if artists.count == 1 {
                entries.append(.item(title: String(localized: "Go to \"\(artists[0].name)\""), systemImage: "music.microphone") {
                    onSelectArtist(artists[0].artistId)
                })
            } else {
                entries.append(.submenu(title: String(localized: "Go to Artist"), systemImage: "music.microphone", entries: artists.map({ artist in
                        .item(title: artist.name, systemImage: "music.microphone") {
                            onSelectArtist(artist.artistId)
                        }
                })))
            }
        }
        if let onSelectAlbum, let albumId = item.albumId, albumId > 0 {
            if !hasNavigationItems {
                entries.append(.divider)
            }
            let trimmedAlbumTitle = item.albumTitle.trimmingCharacters(in: .whitespacesAndNewlines)
            let albumMenuTitle = trimmedAlbumTitle.isEmpty
                ? String(localized: "Go to Album")
                : String(localized: "Go to \"\(trimmedAlbumTitle)\"")
            entries.append(.item(title: albumMenuTitle, systemImage: "square.stack") {
                onSelectAlbum(albumId)
            })
        }

        entries.append(.divider)
        if let url = shareURL?() {
            entries.append(.share(url: url, subject: item.title))
        } else {
            entries.append(.item(title: String(localized: "Share"), systemImage: "square.and.arrow.up", action: onShare))
        }
        entries.append(.item(title: String(localized: "Copy Link"), systemImage: "link", action: onCopyLink))
        entries.append(.item(title: String(localized: "Open in Browser"), systemImage: "safari", action: onOpenInBrowser))
        if let onRemoveFromPlaylist {
            entries.append(.divider)
            entries.append(.item(title: String(localized: "Remove from Playlist"), systemImage: "trash", action: onRemoveFromPlaylist))
        }
        return entries
    }
}

#if DEBUG
#Preview("Track Row Styles") {
    let track = TrackItem(
        index: 1,
        trackId: 1,
        title: "The View Between Villages",
        subtitle: "Extended",
        isExplicit: true,
        artists: [ArtistReference(artistId: 10, name: "Noah Kahan")],
        displayArtist: "Noah Kahan",
        albumId: 200,
        albumTitle: "Stick Season (We'll All Be Here Forever)",
        albumArtworkUrl: "https://p1.music.126.net/8ntqHPDwLCVZZcn3PXqREw==/109951168666900730.jpg",
        durationMilliseconds: 215_000
    )

    VStack(spacing: 8) {
        TrackRowView(
            track: track,
            style: .playlist(showsAlbumColumn: true),
            isCurrentTrack: true,
            isPlaying: true,
            onPlay: {},
            onPlayNext: {},
            onPlayLast: {},
            onSelectArtist: { _ in },
            onSelectAlbum: { _ in },
            onShare: {},
            onCopyLink: {},
            onOpenInBrowser: {}
        )

        TrackRowView(
            albumTrack: track,
            showsArtists: true,
            isCurrentTrack: false,
            isPlaying: false,
            onPlay: {},
            onPlayNext: {},
            onPlayLast: {},
            onSelectArtist: { _ in },
            onShare: {},
            onCopyLink: {},
            onOpenInBrowser: {}
        )

        TrackRowView(
            track: track,
            style: .artist,
            isCurrentTrack: false,
            isPlaying: false,
            onPlay: {},
            onPlayNext: {},
            onPlayLast: {},
            onSelectArtist: { _ in },
            onSelectAlbum: { _ in },
            onShare: {},
            onCopyLink: {},
            onOpenInBrowser: {}
        )
        .frame(width: 340)
    }
    .padding(20)
    .frame(width: 780)
}
#endif
