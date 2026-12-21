import CirrusCore
import SwiftUI

enum BarLayoutMode {
    case compact   // <= 400
    case basic     // 400 < width <= 600
    case full      // > 600

    init(width: CGFloat) {
        switch width {
        case let w where w > 600: self = .full
        case let w where w > 400: self = .basic
        default: self = .compact
        }
    }
}

/// Borderless icon button with a subtle hover / press platter, shared by playback surfaces.
struct ControlBarButtonStyle: ButtonStyle {
    var size: CGFloat = 36

    func makeBody(configuration: Configuration) -> some View {
        HoverButtonBody(configuration: configuration, size: size)
    }

    private struct HoverButtonBody: View {
        let configuration: Configuration
        let size: CGFloat
        @State private var isHovered = false

        var body: some View {
            configuration.label
                .foregroundStyle(Color.primary.opacity(0.85))
                .frame(width: size, height: size)
                .background(
                    RoundedRectangle(cornerRadius: 6)
                        .fill(Color.primary.opacity(configuration.isPressed ? 0.14 : (isHovered ? 0.08 : 0)))
                )
                .scaleEffect(configuration.isPressed ? 0.94 : 1)
                .contentShape(RoundedRectangle(cornerRadius: 6))
                .onHover { isHovered = $0 }
                .animation(.easeOut(duration: 0.15), value: isHovered)
                .animation(.easeOut(duration: 0.1), value: configuration.isPressed)
        }
    }
}

struct PlaybackControlBar: View {
    @Bindable var store: PlaybackStore
    var onOpenDrawer: () -> Void = {}
    var onOpenArtist: ((UInt64) -> Void)? = nil
    var onOpenAlbum: ((UInt64) -> Void)? = nil
    var onOpenSource: ((AppRoute) -> Void)? = nil

    @Environment(LibraryStore.self) private var libraryStore: LibraryStore?

    @State private var layoutMode: BarLayoutMode = .full
    @State private var isHovered = false
    @State private var isScrubbing = false
    @State private var isAudioControlPresented = false

    private var isExpanded: Bool {
        isHovered || isScrubbing || isAudioControlPresented
    }

    private var artworkSize: CGFloat { isExpanded ? 60 : 40 }
    private var barHeight: CGFloat { isExpanded ? 80 : 60 }

    private var progressBinding: Binding<Double> {
        Binding(
            get: { store.currentPosition },
            set: { store.seek(toMilliseconds: $0) }
        )
    }

    var body: some View {
        HStack(alignment: .bottom, spacing: 8) {
            albumArtwork
                .padding(.vertical, 10)

            ZStack(alignment: .bottom) {
                HStack(spacing: 8) {
                    trackInfo
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .contentShape(Rectangle())
                        .onTapGesture { onOpenDrawer() }

                    if store.isControlAvailable && layoutMode != .compact {
                        operationButtons
                    }
                }
                .frame(height: 60)
                .padding(.bottom, isExpanded ? 2 : 0)
            }
            .frame(height: barHeight, alignment: .bottom)
            .overlay(alignment: .top) {
                GlidySlider(
                    value: progressBinding,
                    range: 0...max(store.duration, 1),
                    axis: .horizontal,
                    scaleFactor: 2,
                    updateOnInteraction: false,
                    onEditingChanged: { editing in
                        isScrubbing = editing
                        store.setScrubbing(editing)
                    }
                )
                .frame(height: 8)
                .padding(.top, isExpanded ? 16 : 2)
                .opacity(isExpanded && store.isControlAvailable && store.duration > 0 ? 1 : 0)
                .allowsHitTesting(isExpanded && store.isControlAvailable && store.duration > 0)
                .animation(.easeOut(duration: 0.2), value: isExpanded)
            }
        }
        .padding(.horizontal, isExpanded ? 30 : 20)
        .frame(height: barHeight, alignment: .bottom)
        .frame(maxWidth: .infinity)
        .glassEffect(.regular, in: .rect(cornerRadius: 40))
        .onHover { hovering in
            isHovered = hovering
        }
        .frame(height: 80, alignment: .bottom)
        .onGeometryChange(for: CGFloat.self) { $0.size.width } action: { width in
            layoutMode = BarLayoutMode(width: width)
        }
        .animation(
            isExpanded
                ? .spring(duration: 0.45, bounce: 0.12)
                : .spring(duration: 0.38, bounce: 0.08),
            value: isExpanded
        )
    }

    // MARK: - Subviews

    private var albumArtwork: some View {
        RemoteImage(url: store.artworkURL) {
            ZStack {
                Color.primary.opacity(0.08)
                Image(systemName: "music.note")
                    .font(.title3)
                    .foregroundStyle(.secondary)
            }
        }
        .frame(width: artworkSize, height: artworkSize)
        .clipShape(.rect(cornerRadius: isExpanded ? 6 : 4))
        .contentShape(.rect(cornerRadius: isExpanded ? 6 : 4))
        .onTapGesture { onOpenDrawer() }
    }

    private var trackInfo: some View {
        VStack(alignment: .leading, spacing: 2) {
            HStack(spacing: 4) {
                Text(store.trackTitle)
                    .font(.system(size: 14, weight: .medium))
                    .lineLimit(1)
                    .truncationMode(.tail)

                if store.isExplicit {
                    Image(systemName: "e.square.fill")
                        .font(.system(size: 13))
                        .foregroundStyle(.secondary)
                        .layoutPriority(1)
                }
            }

            Text(store.artists)
                .font(.system(size: 12))
                .foregroundStyle(.secondary)
                .lineLimit(1)
                .truncationMode(.tail)
        }
    }

    private var operationButtons: some View {
        HStack(spacing: 4) {
            basicOperationButtons

            if layoutMode == .full {
                extendedOperationButtons
                    .padding(.leading, 4)
            }
        }
    }

    private var basicOperationButtons: some View {
        HStack(spacing: 4) {
            Button { store.toggleLike() } label: {
                Image(systemName: store.isLiked ? "heart.fill" : "heart")
                    .font(.system(size: 15))
                    .foregroundStyle(store.isLiked ? Color.pink : Color.primary.opacity(store.canLike ? 0.85 : 0.35))
                    .contentTransition(.symbolEffect(.replace))
            }
            .buttonStyle(ControlBarButtonStyle(size: 36))
            .disabled(!store.canLike || store.isUpdatingLike)
            .help(store.isLiked ? "Unlike" : "Like")

            if store.isPreviousAvailable {
                Button { store.previous() } label: {
                    Image(systemName: "backward.fill")
                        .font(.system(size: 16))
                }
                .buttonStyle(ControlBarButtonStyle(size: 36))
                .help("Previous")
            }

            Button { store.togglePlayPause() } label: {
                Image(systemName: store.isPlaying ? "pause.fill" : "play.fill")
                    .font(.system(size: 24))
                    .contentTransition(.symbolEffect(.replace))
            }
            .buttonStyle(ControlBarButtonStyle(size: 48))
            .help(store.isPlaying ? "Pause" : "Play")

            if store.isNextAvailable {
                Button { store.next() } label: {
                    Image(systemName: "forward.fill")
                        .font(.system(size: 16))
                }
                .buttonStyle(ControlBarButtonStyle(size: 36))
                .help("Next")
            }
        }
    }

    private var extendedOperationButtons: some View {
        HStack(spacing: 4) {
            if store.isPlaybackModeSwitchable {
                Button { store.switchPlaybackMode() } label: {
                    Image(systemName: store.playbackMode.symbolName)
                        .font(.system(size: 15))
                        .contentTransition(.symbolEffect(.replace))
                }
                .buttonStyle(ControlBarButtonStyle(size: 36))
                .help(store.playbackMode.helpText)
            }

            Button { isAudioControlPresented.toggle() } label: {
                Image(systemName: store.volumeSymbolName)
                    .font(.system(size: 15))
                    .contentTransition(.symbolEffect(.replace))
            }
            .buttonStyle(ControlBarButtonStyle(size: 36))
            .help("Audio Controls")
            .popover(isPresented: $isAudioControlPresented, arrowEdge: .top) {
                AudioControlPanel(store: store)
            }

            NativeMenuButton(entries: {
                store.currentTrackMenuEntries(
                    library: libraryStore,
                    onOpenArtist: onOpenArtist,
                    onOpenAlbum: onOpenAlbum,
                    onOpenSource: onOpenSource
                )
            }) {
                Image(systemName: "ellipsis")
                    .font(.system(size: 15))
            }
            .buttonStyle(ControlBarButtonStyle(size: 36))
            .help("More")
        }
    }
}

extension PlaybackStore {
    /// Builds the shared "More" menu entries for the currently playing track across playback surfaces.
    func currentTrackMenuEntries(
        library: LibraryStore? = nil,
        onOpenArtist: ((UInt64) -> Void)? = nil,
        onOpenAlbum: ((UInt64) -> Void)? = nil,
        onOpenSource: ((AppRoute) -> Void)? = nil
    ) -> [NativeMenuEntry] {
        var entries: [NativeMenuEntry] = []

        if canLike, let trackId, let addToPlaylist = library?.addToPlaylistMenuEntry(trackIds: [trackId]) {
            entries.append(addToPlaylist)
        }

        let navigableArtists = artistReferences.filter { $0.artistId > 0 }
        let navigableAlbumId = albumId.flatMap { $0 > 0 ? $0 : nil }
        let navigableSource: (PlaybackSource, AppRoute)? = playbackSource.flatMap { source in
            guard let route = source.route else { return nil }
            return (source, route)
        }
        let hasNavigationItems = (onOpenArtist != nil && !navigableArtists.isEmpty)
            || (onOpenAlbum != nil && navigableAlbumId != nil)
            || (onOpenSource != nil && navigableSource != nil)

        if hasNavigationItems && !entries.isEmpty {
            entries.append(.divider)
        }

        if let onOpenArtist, !navigableArtists.isEmpty {
            if navigableArtists.count == 1 {
                entries.append(.item(title: String(localized: "Go to \"\(navigableArtists[0].name)\""), systemImage: "music.microphone") {
                    onOpenArtist(navigableArtists[0].artistId)
                })
            } else {
                entries.append(.submenu(
                    title: String(localized: "Go to Artist"),
                    systemImage: "music.microphone",
                    entries: navigableArtists.map { artist in
                        .item(title: artist.name, systemImage: "music.microphone") {
                            onOpenArtist(artist.artistId)
                        }
                    }
                ))
            }
        }

        if let navigableAlbumId, let onOpenAlbum {
            let trimmedAlbumTitle = albumTitle.trimmingCharacters(in: .whitespacesAndNewlines)
            let albumMenuTitle = trimmedAlbumTitle.isEmpty
                ? String(localized: "Go to Album")
                : String(localized: "Go to \"\(trimmedAlbumTitle)\"")
            entries.append(.item(title: albumMenuTitle, systemImage: "square.stack") {
                onOpenAlbum(navigableAlbumId)
            })
        }

        if let (source, route) = navigableSource, let onOpenSource {
            entries.append(.item(title: source.menuTitle, systemImage: PlaybackSource.menuSymbolName) {
                onOpenSource(route)
            })
        }

        if let shareURL = currentTrackShareURL {
            if !entries.isEmpty {
                entries.append(.divider)
            }
            entries.append(.share(url: shareURL, subject: trackTitle))
            entries.append(.item(title: String(localized: "Copy Link"), systemImage: "link") {
                self.copyCurrentTrackLink()
            })
            entries.append(.item(title: String(localized: "Open in Browser"), systemImage: "safari") {
                self.openCurrentTrackInBrowser()
            })
        }

        return entries
    }
}

#if DEBUG
#Preview("Full") {
    @Previewable @State var store = PlaybackStore.preview()
    ZStack(alignment: .bottom) {
        LinearGradient(
            colors: [.indigo.opacity(0.35), .purple.opacity(0.25), .cyan.opacity(0.2)],
            startPoint: .topLeading,
            endPoint: .bottomTrailing
        )
        PlaybackControlBar(store: store)
            .frame(maxWidth: 936)
            .padding(.horizontal, 32)
            .padding(.bottom, 16)
    }
    .frame(width: 800, height: 220)
}

#Preview("Basic") {
    @Previewable @State var store = PlaybackStore.preview()
    ZStack(alignment: .bottom) {
        LinearGradient(
            colors: [.indigo.opacity(0.35), .purple.opacity(0.25)],
            startPoint: .topLeading,
            endPoint: .bottomTrailing
        )
        PlaybackControlBar(store: store)
            .padding(.horizontal, 16)
            .padding(.bottom, 16)
    }
    .frame(width: 520, height: 220)
}

#Preview("Compact") {
    @Previewable @State var store = PlaybackStore.preview()
    ZStack(alignment: .bottom) {
        LinearGradient(
            colors: [.indigo.opacity(0.35), .purple.opacity(0.25)],
            startPoint: .topLeading,
            endPoint: .bottomTrailing
        )
        PlaybackControlBar(store: store)
            .padding(.horizontal, 16)
            .padding(.bottom, 16)
    }
    .frame(width: 360, height: 220)
}
#endif
