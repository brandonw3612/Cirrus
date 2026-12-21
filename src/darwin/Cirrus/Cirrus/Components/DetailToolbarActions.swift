import SwiftUI

/// Animated Liquid Glass toolbar action capsule shared by track-list detail pages
/// (`PlaylistDetailView`, `AlbumDetailView`, `ArtistDetailView`).
///
/// Keeping all actions inside a single SwiftUI-managed glass capsule with a trailing-anchored
/// container allows the compact "Play" button to expand and collapse the capsule smoothly on
/// scroll without AppKit `NSToolbarItem` insertion/removal snapping or clipping the exit animation.
struct DetailToolbarActions: View {
    private static let capsuleHeight: CGFloat = 36
    private static let capsuleHorizontalPadding: CGFloat = 4
    private static let buttonWidth: CGFloat = 32
    private static let buttonHeight: CGFloat = 28
    private static let buttonSpacing: CGFloat = 2
    private static let loadingSize: CGFloat = 24
    private static let loadingSpacing: CGFloat = 8

    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    let isLoading: Bool
    let loadingHelp: LocalizedStringKey
    let showsPlay: Bool
    let playTitle: LocalizedStringKey
    let onPlay: () -> Void
    let isRefreshDisabled: Bool
    let onRefresh: () -> Void
    let shareURL: URL?
    let shareSubject: String?
    let showsMenu: Bool
    let menuEntries: () -> [NativeMenuEntry]

    private var transitionAnimation: Animation {
        reduceMotion
            ? .easeInOut(duration: 0.18)
            : .spring(duration: 0.34, bounce: 0.12)
    }

    private var playButtonTransition: AnyTransition {
        reduceMotion
            ? .opacity
            : .scale(scale: 0.55).combined(with: .opacity)
    }

    private var loadingTransition: AnyTransition {
        reduceMotion
            ? .opacity
            : .scale(scale: 0.75).combined(with: .opacity)
    }

    private var reservedWidth: CGFloat {
        let baseButtonCount = 1 + (shareURL != nil ? 1 : 0) + (showsMenu ? 1 : 0)
        let maxButtonCount = baseButtonCount + 1
        let maxCapsuleWidth =
            CGFloat(maxButtonCount) * Self.buttonWidth
            + CGFloat(max(maxButtonCount - 1, 0)) * Self.buttonSpacing
            + Self.capsuleHorizontalPadding * 2
        return maxCapsuleWidth + Self.loadingSize + Self.loadingSpacing
    }

    var body: some View {
        GlassEffectContainer(spacing: Self.loadingSpacing) {
            HStack(spacing: Self.loadingSpacing) {
                if isLoading {
                    ProgressView()
                        .controlSize(.small)
                        .frame(width: Self.loadingSize, height: Self.loadingSize)
                        .help(loadingHelp)
                        .transition(loadingTransition)
                }

                HStack(spacing: Self.buttonSpacing) {
                    if showsPlay {
                        Button(action: onPlay) {
                            Label(playTitle, systemImage: "play")
                                .labelStyle(.iconOnly)
                        }
                        .buttonStyle(ToolbarCapsuleButtonStyle())
                        .help(playTitle)
                        .geometryGroup()
                        .transition(playButtonTransition)
                    }

                    Button(action: onRefresh) {
                        Label("Refresh", systemImage: "arrow.clockwise")
                            .labelStyle(.iconOnly)
                    }
                    .buttonStyle(ToolbarCapsuleButtonStyle())
                    .disabled(isRefreshDisabled)
                    .help("Refresh")

                    if let shareURL {
                        ShareLink(item: shareURL, subject: Text(shareSubject ?? "")) {
                            Label("Share", systemImage: "square.and.arrow.up")
                                .labelStyle(.iconOnly)
                        }
                        .buttonStyle(ToolbarCapsuleButtonStyle())
                        .help("Share")
                    }

                    if showsMenu {
                        NativeMenuButton(entries: menuEntries) {
                            Label("Action", systemImage: "ellipsis.circle")
                                .labelStyle(.iconOnly)
                        }
                        .buttonStyle(ToolbarCapsuleButtonStyle())
                        .help("Action")
                    }
                }
                .padding(.horizontal, Self.capsuleHorizontalPadding)
                .frame(height: Self.capsuleHeight)
                .glassEffect(.regular, in: .capsule)
            }
            .animation(transitionAnimation, value: showsPlay)
            .animation(transitionAnimation, value: isLoading)
            .frame(width: reservedWidth, height: Self.capsuleHeight, alignment: .trailing)
        }
    }
}

private struct ToolbarCapsuleButtonStyle: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        ButtonContent(configuration: configuration)
    }

    private struct ButtonContent: View {
        @Environment(\.isEnabled) private var isEnabled

        let configuration: Configuration
        @State private var isHovered = false

        var body: some View {
            configuration.label
                .font(.system(size: 14, weight: .medium))
                .foregroundStyle(isEnabled ? Color.primary.opacity(0.88) : Color.primary.opacity(0.32))
                .frame(width: 32, height: 28)
                .background(
                    Capsule(style: .continuous)
                        .fill(backgroundColor)
                )
                .scaleEffect(configuration.isPressed && isEnabled ? 0.92 : 1)
                .contentShape(Capsule(style: .continuous))
                .onHover { hovering in
                    isHovered = hovering
                }
                .animation(.easeOut(duration: 0.14), value: isHovered)
                .animation(.easeOut(duration: 0.1), value: configuration.isPressed)
        }

        private var backgroundColor: Color {
            guard isEnabled else { return .clear }
            if configuration.isPressed {
                return Color.primary.opacity(0.14)
            }
            if isHovered {
                return Color.primary.opacity(0.08)
            }
            return .clear
        }
    }
}

#if DEBUG
#Preview("Detail Toolbar Actions") {
    @Previewable @State var showsPlay = false
    @Previewable @State var isLoading = false

    VStack(spacing: 24) {
        DetailToolbarActions(
            isLoading: isLoading,
            loadingHelp: "Loading tracks…",
            showsPlay: showsPlay,
            playTitle: "Play All",
            onPlay: {},
            isRefreshDisabled: isLoading,
            onRefresh: {},
            shareURL: URL(string: "https://music.163.com/playlist?id=100"),
            shareSubject: "Midnight Coding Session",
            showsMenu: true,
            menuEntries: {
                [
                    .item(title: "Copy Link", systemImage: "link", action: {}),
                    .item(title: "Open in Browser", systemImage: "safari", action: {})
                ]
            }
        )

        HStack(spacing: 12) {
            Toggle("Scrolled (Show Play)", isOn: $showsPlay)
            Toggle("Loading", isOn: $isLoading)
        }
    }
    .padding(32)
    .frame(width: 420)
}
#endif
