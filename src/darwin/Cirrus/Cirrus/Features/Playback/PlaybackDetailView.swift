import CirrusCore
import SwiftUI

/// Full-window "now playing" page: large artwork and transport controls, with lyrics or the
/// upcoming queue in a second column. Port of the WinUI `PlaybackControlView` drawer.
struct PlaybackDetailView: View {
    @Environment(PlaybackStore.self) private var store
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    let viewModel: PlaybackDetailViewModel
    /// Height of the window's title bar. The page extends beneath it, but keeps its content at
    /// least this far from the top and bottom edges.
    var titleBarHeight: CGFloat = 0
    /// Whether Now Playing renders its own top-left close button (used when the window's
    /// traffic lights are hidden off-screen, such as in full screen).
    var showsPinnedCloseButton: Bool = false
    var onClose: () -> Void
    var onOpenArtist: ((UInt64) -> Void)?
    var onOpenAlbum: ((UInt64) -> Void)?
    var onOpenSource: ((AppRoute) -> Void)?

    @State private var contentSize: CGSize = .zero

    private static let minimumVerticalMargin: CGFloat = 16

    private var sidePanel: PlaybackDetailMode.SidePanel? {
        viewModel.mode.sidePanel
    }

    var body: some View {
        ZStack {
            ArtworkAmbientBackground(artworkURL: store.artworkURL, isPlaying: store.isPlaying)
                .ignoresSafeArea()

            PlaybackDetailLayout(showsSidePanel: sidePanel != nil) {
                artwork
                    .playbackDetailSlot(.artwork)
                PlaybackDetailControls(
                    viewModel: viewModel,
                    onOpenArtist: onOpenArtist,
                    onOpenAlbum: onOpenAlbum,
                    onOpenSource: onOpenSource
                )
                    .playbackDetailSlot(.controls)
                if let sidePanel {
                    sidePanelView(for: sidePanel)
                        .playbackDetailSlot(.sidePanel)
                        .geometryGroup()
                        .id(sidePanel)
                        .transition(
                            SidePanelTransition(
                                distance: reduceMotion
                                    ? 0 : PlaybackDetailLayout.sidePanelSlideDistance(for: contentSize)
                            )
                        )
                }
            }
            .animation(reduceMotion ? nil : .spring(duration: 0.4, bounce: 0), value: viewModel.mode)
            .onGeometryChange(for: CGSize.self) {
                $0.size
            } action: {
                contentSize = $0
            }
            .padding(.horizontal, 32)
            // Equal margins above and below, each at least the title bar's height, so the
            // content is centered in the whole window and never runs under the title bar.
            .padding(.vertical, max(titleBarHeight, Self.minimumVerticalMargin))
        }
        .environment(\.colorScheme, .dark)
        .overlay(alignment: .topLeading) {
            if showsPinnedCloseButton {
                PlaybackDetailCloseButton(action: onClose)
                    .padding(.leading, 16)
                    .padding(.top, 16)
                    .transition(.opacity)
            }
        }
        .animation(reduceMotion ? nil : .easeInOut(duration: 0.18), value: showsPinnedCloseButton)
        .task(id: viewModel.mode == .lyrics) {
            guard viewModel.mode == .lyrics else { return }
            await viewModel.trackLyrics(currentTrackId: store.trackId)
        }
        .background {
            // Esc closes the page. Kept inside the window content view rather than on
            // `PlaybackDetailCloseButton` because AppKit's `performKeyEquivalent` does not
            // traverse custom views hosted in the title bar.
            Button("Close Now Playing", action: onClose)
                .keyboardShortcut(.cancelAction)
                .opacity(0)
                .allowsHitTesting(false)
                .accessibilityHidden(true)
        }
    }

    // MARK: - Subviews

    private var artwork: some View {
        RemoteImage(url: store.artworkURL(size: 600), maxPixelSize: 600) {
            // The bar's smaller rendition is usually cached already; show it until the large one arrives.
            RemoteImage(url: store.artworkURL) {
                ZStack {
                    Color.primary.opacity(0.08)
                    Image(systemName: "music.note")
                        .font(.system(size: 64))
                        .foregroundStyle(.secondary)
                }
            }
        }
        .aspectRatio(1, contentMode: .fill)
        .clipShape(.rect(cornerRadius: 8, style: .continuous))
        .shadow(color: .black.opacity(0.25), radius: 24, y: 8)
        .accessibilityHidden(true)
    }

    @ViewBuilder
    private func sidePanelView(for panel: PlaybackDetailMode.SidePanel) -> some View {
        switch panel {
        case .lyrics:
            LyricsPanel(viewModel: viewModel)
        case .queue:
            PlaybackQueueList(onOpenSource: onOpenSource)
        }
    }
}

private struct SidePanelTransition: Transition {
    let distance: CGFloat

    func body(content: Content, phase: TransitionPhase) -> some View {
        content
            .opacity(phase.isIdentity ? 1 : 0)
            .offset(x: phase.isIdentity ? 0 : distance)
    }
}

/// Liquid Glass close button for Now Playing, shown in the window's title bar beside the traffic
/// lights (see `suppressesWindowToolbar(_:leading:)`).
struct PlaybackDetailCloseButton: View {
    var action: () -> Void

    var body: some View {
        Button(action: action) {
            Label("Close Now Playing", systemImage: "xmark")
                .labelStyle(.iconOnly)
                .font(.system(size: 14, weight: .semibold))
                .frame(width: 24, height: 24)
        }
        .buttonStyle(.glass)
        .buttonBorderShape(.circle)
        .controlSize(.large)
        .environment(\.colorScheme, .dark)
        .help("Close Now Playing")
    }
}

#if DEBUG
    #Preview("Cover") {
        @Previewable @State var store = PlaybackStore.preview(isPlaying: true)
        @Previewable @State var viewModel = PlaybackDetailViewModel(previewMode: .cover, lyrics: .previewSample)
        PlaybackDetailView(viewModel: viewModel, onClose: {})
            .environment(store)
            .frame(width: 1100, height: 720)
    }

    #Preview("Lyrics") {
        @Previewable @State var store = PlaybackStore.preview(isPlaying: true)
        @Previewable @State var viewModel = PlaybackDetailViewModel(previewMode: .lyrics, lyrics: .previewSample)
        PlaybackDetailView(viewModel: viewModel, onClose: {})
            .environment(store)
            .frame(width: 1100, height: 720)
    }

    #Preview("Queue") {
        @Previewable @State var store = PlaybackStore.preview(isPlaying: true)
        @Previewable @State var viewModel = PlaybackDetailViewModel(previewMode: .queue, lyrics: .previewSample)
        PlaybackDetailView(viewModel: viewModel, onClose: {})
            .environment(store)
            .frame(width: 1100, height: 720)
    }
#endif
