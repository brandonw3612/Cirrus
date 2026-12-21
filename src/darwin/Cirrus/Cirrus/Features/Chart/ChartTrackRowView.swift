import CirrusCore
import SwiftUI

struct ChartTrackRowView: View {
    let entry: PlaybackChartTrackItem
    let showsAlbumColumn: Bool
    let isCurrentTrack: Bool
    let isPlaying: Bool

    let shareURL: () -> URL?
    let onPlay: () -> Void
    let onPlayNext: () -> Void
    let onPlayLast: () -> Void
    let onSelectArtist: ((UInt64) -> Void)?
    let onSelectAlbum: ((UInt64) -> Void)?
    let onShare: () -> Void
    let onCopyLink: () -> Void
    let onOpenInBrowser: () -> Void

    /// Optional so that previews work without a library.
    @Environment(LibraryStore.self) private var libraryStore: LibraryStore?

    @State private var isHovered = false
    @State private var isArtistHovered = false
    @State private var isAlbumHovered = false

    private var item: TrackItem { entry.track }

    private var navigableArtists: [ArtistReference] {
        item.artists.filter { $0.artistId > 0 }
    }

    var body: some View {
        HStack(spacing: 12) {
            leadingIndexOrPlay
                .frame(width: 30, alignment: .center)

            RemoteImage(url: NeteaseImageURL.resized(item.albumArtworkUrl, size: 100), maxPixelSize: 100) {
                Color.secondary.opacity(0.12)
                    .overlay {
                        Image(systemName: "music.note")
                            .font(.system(size: 14))
                            .foregroundStyle(.secondary.opacity(0.6))
                    }
            }
            .frame(width: 40, height: 40)
            .clipShape(RoundedRectangle(cornerRadius: 6, style: .continuous))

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

                if !item.subtitle.isEmpty {
                    Text(item.subtitle)
                        .font(.system(size: 11.5))
                        .foregroundStyle(.secondary)
                        .lineLimit(1)
                        .truncationMode(.tail)
                }
            }
            .frame(minWidth: 160, maxWidth: .infinity, alignment: .leading)

            artistColumn
                .frame(minWidth: 100, maxWidth: showsAlbumColumn ? 190 : 230, alignment: .leading)

            if showsAlbumColumn {
                albumColumn
                    .frame(minWidth: 110, maxWidth: 200, alignment: .leading)
            }

            playScoreMeter
                .frame(width: 116, alignment: .trailing)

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
        }
        .padding(.horizontal, 12)
        .frame(height: 54)
        .background(
            RoundedRectangle(cornerRadius: 8, style: .continuous)
                .fill(rowBackgroundColor)
        )
        .contentShape(Rectangle())
        .onHover { isHovered = $0 }
        .onTapGesture(count: 2, perform: onPlay)
        .nativeContextMenu(isActive: isHovered, entries: buildMenuEntries)
    }

    private var rowBackgroundColor: Color {
        if isHovered { return Color.primary.opacity(0.065) }
        if isCurrentTrack { return Color.accentColor.opacity(0.08) }
        return Color.clear
    }

    @ViewBuilder
    private var leadingIndexOrPlay: some View {
        if isHovered {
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
        } else if isCurrentTrack {
            Image(systemName: isPlaying ? "waveform.mid" : "speaker.wave.2.fill")
                .font(.body)
                .foregroundStyle(Color.accentColor)
                .symbolEffect(.variableColor.iterative, isActive: isPlaying)
        } else {
            Text("\(item.index)")
                .font(.body.monospacedDigit())
                .foregroundStyle(.secondary)
        }
    }

    private var playScoreMeter: some View {
        let ratio = CGFloat(max(0, min(100, entry.relativeScore))) / 100.0
        return VStack(alignment: .trailing, spacing: 4) {
            if entry.playCount > 0 {
                Text("\(entry.playCount) plays")
                    .font(.system(size: 11.5).monospacedDigit())
                    .foregroundStyle(.secondary)
                    .lineLimit(1)
            }

            GeometryReader { proxy in
                ZStack(alignment: .leading) {
                    Capsule(style: .continuous)
                        .fill(.primary.opacity(0.08))
                    Capsule(style: .continuous)
                        .fill(Color.accentColor.opacity(0.75))
                        .frame(width: max(ratio > 0 ? 4 : 0, proxy.size.width * ratio))
                }
            }
            .frame(height: 5)
        }
    }

    @ViewBuilder
    private var artistColumn: some View {
        let artists = navigableArtists
        if let onSelectArtist, artists.count == 1, let single = artists.first {
            Button { onSelectArtist(single.artistId) } label: {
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
    private var albumColumn: some View {
        if let onSelectAlbum, let albumId = item.albumId, albumId > 0 {
            Button { onSelectAlbum(albumId) } label: {
                Text(item.albumTitle)
                    .font(.system(size: 13))
                    .foregroundStyle(isAlbumHovered ? Color.accentColor : Color.secondary)
                    .underline(isAlbumHovered)
                    .lineLimit(1)
                    .truncationMode(.tail)
            }
            .buttonStyle(.plain)
            .onHover { isAlbumHovered = $0 }
        } else {
            Text(item.albumTitle)
                .font(.system(size: 13))
                .foregroundStyle(.secondary)
                .lineLimit(1)
                .truncationMode(.tail)
        }
    }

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

        var hasNav = false
        let artists = navigableArtists
        if let onSelectArtist, !artists.isEmpty {
            entries.append(.divider)
            hasNav = true
            if artists.count == 1 {
                entries.append(.item(title: String(localized: "Go to \"\(artists[0].name)\""), systemImage: "music.microphone") {
                    onSelectArtist(artists[0].artistId)
                })
            } else {
                entries.append(.submenu(title: String(localized: "Go to Artist"), systemImage: "music.microphone", entries: artists.map { artist in
                    .item(title: artist.name, systemImage: "music.microphone") {
                        onSelectArtist(artist.artistId)
                    }
                }))
            }
        }
        if let onSelectAlbum, let albumId = item.albumId, albumId > 0 {
            if !hasNav { entries.append(.divider) }
            let trimmedAlbumTitle = item.albumTitle.trimmingCharacters(in: .whitespacesAndNewlines)
            let albumMenuTitle = trimmedAlbumTitle.isEmpty
                ? String(localized: "Go to Album")
                : String(localized: "Go to \"\(trimmedAlbumTitle)\"")
            entries.append(.item(title: albumMenuTitle, systemImage: "square.stack") {
                onSelectAlbum(albumId)
            })
        }

        entries.append(.divider)
        if let url = shareURL() {
            entries.append(.share(url: url, subject: item.title))
        } else {
            entries.append(.item(title: String(localized: "Share"), systemImage: "square.and.arrow.up", action: onShare))
        }
        entries.append(.item(title: String(localized: "Copy Link"), systemImage: "link", action: onCopyLink))
        entries.append(.item(title: String(localized: "Open in Browser"), systemImage: "safari", action: onOpenInBrowser))
        return entries
    }
}

#if DEBUG
#Preview("Chart Track Row") {
    let entry = PlaybackChartTrackItem(
        track: TrackItem(
            index: 1,
            trackId: 1,
            title: "Stick Season",
            subtitle: "",
            isExplicit: true,
            artists: [ArtistReference(artistId: 10, name: "Noah Kahan")],
            displayArtist: "Noah Kahan",
            albumId: 200,
            albumTitle: "Stick Season",
            albumArtworkUrl: nil,
            durationMilliseconds: 182_000
        ),
        playCount: 64,
        relativeScore: 100
    )

    ChartTrackRowView(
        entry: entry,
        showsAlbumColumn: true,
        isCurrentTrack: true,
        isPlaying: true,
        shareURL: { nil },
        onPlay: {},
        onPlayNext: {},
        onPlayLast: {},
        onSelectArtist: { _ in },
        onSelectAlbum: { _ in },
        onShare: {},
        onCopyLink: {},
        onOpenInBrowser: {}
    )
    .padding(20)
    .frame(width: 820)
}
#endif
