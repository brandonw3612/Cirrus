import SwiftUI

/// Native macOS square media card inspired by Apple Music and Windows `NavigatiableDisplayCard`.
struct MediaDisplayCard<Artwork: View, BadgeOverlay: View>: View {
    let title: String
    let subtitle: String?
    var isExplicit: Bool = false
    var isPlayable: Bool = true
    var isPlayLoading: Bool = false
    /// Keeps the subtitle's line even without a subtitle, so cards in a grid stay aligned.
    var reservesSubtitleLine: Bool = false
    var onTap: (() -> Void)? = nil
    var onPlay: (() -> Void)? = nil
    @ViewBuilder var artwork: () -> Artwork
    @ViewBuilder var badgeOverlay: () -> BadgeOverlay
    var menuEntries: () -> [NativeMenuEntry]

    @State private var isHovered = false

    private let cornerRadius: CGFloat = 10

    var body: some View {
        VStack(alignment: .leading, spacing: 7) {
            Color.clear
                .aspectRatio(1, contentMode: .fit)
                .overlay {
                    artwork()
                        .frame(maxWidth: .infinity, maxHeight: .infinity)
                        .clipped()
                }
                .overlay {
                    badgeOverlay()
                }
                .overlay {
                    if isHovered || isPlayLoading {
                        // Bottom hover gradient scrim
                        LinearGradient(
                            colors: [.clear, .black.opacity(0.45)],
                            startPoint: .center,
                            endPoint: .bottom
                        )
                        .allowsHitTesting(false)
                        .transition(.opacity)
                    }
                }
                .overlay(alignment: .bottom) {
                    if isHovered || isPlayLoading {
                        // Hover action buttons (Play & More)
                        HStack {
                            if isPlayable, let onPlay {
                                Button(action: onPlay) {
                                    Group {
                                        if isPlayLoading {
                                            ProgressView()
                                                .controlSize(.small)
                                                .tint(.white)
                                        } else {
                                            Image(systemName: "play.fill")
                                                .font(.system(size: 16, weight: .semibold))
                                                .foregroundStyle(.white)
                                                .offset(x: 1)
                                        }
                                    }
                                    .frame(width: 24, height: 24)
                                }
                                .buttonBorderShape(.circle)
                                .buttonStyle(.glassProminent)
                                .disabled(isPlayLoading)
                                .help("Play")
                            }

                            Spacer()

                            NativeMenuButton(entries: menuEntries) {
                                Image(systemName: "ellipsis")
                                    .font(.system(size: 16, weight: .semibold))
                                    .frame(width: 24, height: 24)
                            }
                            .buttonBorderShape(.circle)
                            .buttonStyle(.glass)
                            .help("More")
                        }
                        .padding(10)
                        .transition(.opacity)
                    }
                }
                .clipShape(RoundedRectangle(cornerRadius: cornerRadius, style: .continuous))
                .overlay {
                    RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                        .strokeBorder(.primary.opacity(isHovered ? 0.14 : 0.08), lineWidth: 0.75)
                }
                .shadow(
                    color: .black.opacity(isHovered ? 0.16 : 0.08),
                    radius: isHovered ? 12 : 5,
                    y: isHovered ? 6 : 2
                )
                .contentShape(RoundedRectangle(cornerRadius: cornerRadius, style: .continuous))
                .onTapGesture {
                    onTap?()
                }

            VStack(alignment: .leading, spacing: 2) {
                HStack(spacing: 4) {
                    Text(title)
                        .font(.system(size: 13.5, weight: .medium))
                        .foregroundStyle(.primary)
                        .lineLimit(1)
                        .truncationMode(.tail)

                    if isExplicit {
                        Image(systemName: "e.square.fill")
                            .font(.system(size: 11.5))
                            .foregroundStyle(.secondary)
                            .layoutPriority(1)
                    }
                }

                if let subtitle, !subtitle.isEmpty {
                    Text(subtitle)
                        .font(.system(size: 12))
                        .foregroundStyle(.secondary)
                        .lineLimit(1)
                        .truncationMode(.tail)
                } else if reservesSubtitleLine {
                    Text(verbatim: " ")
                        .font(.system(size: 12))
                        .accessibilityHidden(true)
                }
            }
            .padding(.horizontal, 1)
        }
        .contentShape(Rectangle())
        .onHover { hovering in
            withAnimation(.easeOut(duration: 0.16)) {
                isHovered = hovering
            }
        }
        .nativeContextMenu(isActive: isHovered, entries: menuEntries)
    }
}

/// Vector artwork for a user's Top Chart / Playback Record card, echoing Windows `PlaybackRecord.svg`
/// in a refined macOS native style.
struct TopChartArtworkView: View {
    let isAccessible: Bool

    var body: some View {
        ZStack {
            LinearGradient(
                colors: isAccessible
                    ? [Color.accentColor.opacity(0.24), Color.accentColor.opacity(0.08)]
                    : [Color.secondary.opacity(0.16), Color.secondary.opacity(0.07)],
                startPoint: .topLeading,
                endPoint: .bottomTrailing
            )

            GeometryReader { proxy in
                let side = min(proxy.size.width, proxy.size.height)
                let barWidth = side * 0.15
                let corner = barWidth * 0.33
                let spacing = side * 0.075

                HStack(alignment: .bottom, spacing: spacing) {
                    RoundedRectangle(cornerRadius: corner, style: .continuous)
                        .frame(width: barWidth, height: side * 0.30)
                    RoundedRectangle(cornerRadius: corner, style: .continuous)
                        .frame(width: barWidth, height: side * 0.60)
                    RoundedRectangle(cornerRadius: corner, style: .continuous)
                        .frame(width: barWidth, height: side * 0.45)
                }
                .foregroundStyle(isAccessible ? AnyShapeStyle(.tint.opacity(0.72)) : AnyShapeStyle(.secondary.opacity(0.55)))
                .frame(width: proxy.size.width, height: proxy.size.height, alignment: .center)
                .offset(y: side * 0.05)
            }
        }
    }
}

#if DEBUG
#Preview("Media Display Card") {
    HStack(spacing: 20) {
        MediaDisplayCard(
            title: "Stick Season (We'll All Be Here Forever)",
            subtitle: "Noah Kahan",
            isExplicit: true,
            onTap: {},
            onPlay: {},
            artwork: {
                RemoteImage(
                    url: NeteaseImageURL.resized("https://p1.music.126.net/8ntqHPDwLCVZZcn3PXqREw==/109951168666900730.jpg", size: 320),
                    maxPixelSize: 320
                ) {
                    Color.secondary.opacity(0.14)
                }
            },
            badgeOverlay: { EmptyView() },
            menuEntries: { [] }
        )
        .frame(width: 180)

        MediaDisplayCard(
            title: "Top Chart",
            subtitle: "18,432 plays",
            onTap: {},
            onPlay: {},
            artwork: {
                TopChartArtworkView(isAccessible: true)
            },
            badgeOverlay: { EmptyView() },
            menuEntries: { [] }
        )
        .frame(width: 180)
    }
    .padding(24)
}
#endif
