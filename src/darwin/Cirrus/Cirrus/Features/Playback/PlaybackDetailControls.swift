import CirrusCore
import SwiftUI

/// Track info, timeline and transport controls shown beneath the artwork on the playback detail page,
/// followed by the artwork / lyrics / queue mode switcher.
struct PlaybackDetailControls: View {
    @Environment(PlaybackStore.self) private var store
    @Environment(LibraryStore.self) private var libraryStore: LibraryStore?
    @Bindable var viewModel: PlaybackDetailViewModel
    var onOpenArtist: ((UInt64) -> Void)?
    var onOpenAlbum: ((UInt64) -> Void)?
    var onOpenSource: ((AppRoute) -> Void)?

    @State private var isAudioControlPresented = false

    var body: some View {
        VStack(spacing: 0) {
            header
                .padding(.vertical, 16)

            if store.isControlAvailable {
                PlaybackDetailTimeline()
                transportControls
                    .padding(.vertical, 16)
            }

            GlassPicker(
                PlaybackDetailMode.allCases,
                selection: $viewModel.mode,
                segmentWidth: 29,
                symbolPointSize: 17,
                toolTip: \.helpText,
                systemImage: \.systemImage
            )
            .controlSize(.extraLarge)
            .fixedSize()
            .padding(.top, store.isControlAvailable ? 0 : 16)
        }
    }

    // MARK: - Sections

    private var header: some View {
        HStack(spacing: 2) {
            VStack(alignment: .leading, spacing: 4) {
                HStack(spacing: 4) {
                    Text(store.trackTitle)
                        .font(.title2.bold())
                        .lineLimit(1)
                        .truncationMode(.tail)
                    if store.isExplicit {
                        Image(systemName: "e.square.fill")
                            .font(.callout)
                            .foregroundStyle(.secondary)
                            .layoutPriority(1)
                            .accessibilityLabel("Explicit")
                    }
                }
                Text(store.artists)
                    .font(.body)
                    .foregroundStyle(.secondary)
                    .lineLimit(1)
                    .truncationMode(.tail)
            }
            .frame(maxWidth: .infinity, alignment: .leading)

            Button {
                store.toggleLike()
            } label: {
                Label(store.isLiked ? "Unlike" : "Like", systemImage: store.isLiked ? "heart.fill" : "heart")
                    .labelStyle(.iconOnly)
                    .font(.system(size: 18))
                    .foregroundStyle(store.isLiked ? Color.pink : Color.primary.opacity(store.canLike ? 0.85 : 0.35))
                    .contentTransition(.symbolEffect(.replace))
            }
            .buttonStyle(ControlBarButtonStyle(size: 40))
            .disabled(!store.canLike || store.isUpdatingLike)
            .help(store.isLiked ? "Unlike" : "Like")

            NativeMenuButton(entries: {
                store.currentTrackMenuEntries(
                    library: libraryStore,
                    onOpenArtist: onOpenArtist,
                    onOpenAlbum: onOpenAlbum,
                    onOpenSource: onOpenSource
                )
            }) {
                Label("More", systemImage: "ellipsis")
                    .labelStyle(.iconOnly)
                    .font(.system(size: 18))
            }
            .buttonStyle(ControlBarButtonStyle(size: 40))
            .help("More")
        }
    }

    private var transportControls: some View {
        ZStack {
            HStack {
                if store.isPlaybackModeSwitchable {
                    Button {
                        store.switchPlaybackMode()
                    } label: {
                        Label(store.playbackMode.helpText, systemImage: store.playbackMode.symbolName)
                            .labelStyle(.iconOnly)
                            .font(.system(size: 18))
                            .contentTransition(.symbolEffect(.replace))
                    }
                    .buttonStyle(ControlBarButtonStyle(size: 40))
                    .help(store.playbackMode.helpText)
                }

                Spacer()

                Button {
                    isAudioControlPresented.toggle()
                } label: {
                    Label("Audio Controls", systemImage: store.volumeSymbolName)
                        .labelStyle(.iconOnly)
                        .font(.system(size: 18))
                        .contentTransition(.symbolEffect(.replace))
                }
                .buttonStyle(ControlBarButtonStyle(size: 40))
                .help("Audio Controls")
                .popover(isPresented: $isAudioControlPresented, arrowEdge: .top) {
                    // `PlaybackDetailView` forces dark mode via `\.colorScheme`, which does not
                    // tint the AppKit `NSPopover` window chrome; `preferredColorScheme(.dark)`
                    // switches the popover background itself to dark under light app themes.
                    AudioControlPanel(store: store)
                        .preferredColorScheme(.dark)
                }
            }

            HStack(spacing: 12) {
                Button {
                    store.previous()
                } label: {
                    Label("Previous", systemImage: "backward.fill")
                        .labelStyle(.iconOnly)
                        .font(.system(size: 26))
                }
                .buttonStyle(ControlBarButtonStyle(size: 48))
                .opacity(store.isPreviousAvailable ? 1 : 0)
                .disabled(!store.isPreviousAvailable)
                .accessibilityHidden(!store.isPreviousAvailable)
                .help("Previous")

                Button {
                    store.togglePlayPause()
                } label: {
                    Label(store.isPlaying ? "Pause" : "Play", systemImage: store.isPlaying ? "pause.fill" : "play.fill")
                        .labelStyle(.iconOnly)
                        .font(.system(size: 36))
                        .contentTransition(.symbolEffect(.replace))
                }
                .buttonStyle(ControlBarButtonStyle(size: 60))
                .help(store.isPlaying ? "Pause" : "Play")

                Button {
                    store.next()
                } label: {
                    Label("Next", systemImage: "forward.fill")
                        .labelStyle(.iconOnly)
                        .font(.system(size: 26))
                }
                .buttonStyle(ControlBarButtonStyle(size: 48))
                .opacity(store.isNextAvailable ? 1 : 0)
                .disabled(!store.isNextAvailable)
                .accessibilityHidden(!store.isNextAvailable)
                .help("Next")
            }
        }
    }
}

/// Isolated timeline subview so high-frequency `PlaybackStore.currentPosition` ticks
/// do not re-evaluate the surrounding track header, transport buttons, or segmented control.
private struct PlaybackDetailTimeline: View {
    @Environment(PlaybackStore.self) private var store

    private var progressBinding: Binding<Double> {
        Binding(
            get: { store.currentPosition },
            set: { store.seek(toMilliseconds: $0) }
        )
    }

    var body: some View {
        VStack(spacing: 6) {
            GlidySlider(
                value: progressBinding,
                range: 0...max(store.duration, 1),
                axis: .horizontal,
                scaleFactor: 2,
                updateOnInteraction: false,
                backgroundColor: .primary.opacity(0.25),
                foregroundColor: .primary,
                onEditingChanged: { store.setScrubbing($0) }
            )
            .frame(height: 10)
            .accessibilityLabel("Playback Position")

            HStack {
                Text(DurationFormatter.trackDuration(milliseconds: store.currentPosition))
                Spacer()
                Text(DurationFormatter.trackDuration(milliseconds: store.duration))
            }
            .font(.caption.weight(.medium).monospacedDigit())
            .foregroundStyle(.secondary)
        }
    }
}

#if DEBUG
#Preview("Playback Detail Controls") {
    @Previewable @State var store = PlaybackStore.preview(isPlaying: true)
    @Previewable @State var viewModel = PlaybackDetailViewModel(previewMode: .cover, lyrics: .previewSample)
    PlaybackDetailControls(viewModel: viewModel)
        .environment(store)
        .padding(24)
        .background(.black)
        .environment(\.colorScheme, .dark)
        .frame(width: 420)
}
#endif
