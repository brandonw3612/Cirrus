import CirrusCore
import SwiftUI

struct BrowseBannerCard: View {
    let banner: BrowseBanner
    let onTap: () -> Void

    @State private var isHovered = false

    private var normalizedImageURL: URL? {
        let trimmed = banner.imageUrl.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return nil }
        let https = trimmed.hasPrefix("http://")
            ? "https://" + trimmed.dropFirst("http://".count)
            : (trimmed.hasPrefix("//") ? "https:" + trimmed : trimmed)
        return URL(string: https)
    }

    private var isInteractive: Bool {
        if case .unknown = banner.targetKind { return false }
        if case .unknownValue = banner.targetKind { return false }
        return true
    }

    var body: some View {
        Button(action: onTap) {
            ZStack(alignment: .bottomTrailing) {
                RemoteImage(url: normalizedImageURL, maxPixelSize: 960) {
                    ZStack {
                        Color.secondary.opacity(0.14)
                        Image(systemName: "photo")
                            .font(.system(size: 28))
                            .foregroundStyle(.secondary.opacity(0.5))
                    }
                }
                .frame(width: 460, height: 170)
                .clipped()

                if let badge = banner.typeTitle, !badge.isEmpty {
                    Text(badge)
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundStyle(.white)
                        .padding(.horizontal, 10)
                        .padding(.vertical, 4)
                        .background(Color.accentColor.opacity(0.88), in: Capsule(style: .continuous))
                        .padding(10)
                }
            }
            .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
            .overlay {
                RoundedRectangle(cornerRadius: 12, style: .continuous)
                    .strokeBorder(.primary.opacity(isHovered && isInteractive ? 0.16 : 0.08), lineWidth: 0.75)
            }
            .shadow(
                color: .black.opacity(isHovered && isInteractive ? 0.16 : 0.08),
                radius: isHovered && isInteractive ? 12 : 6,
                y: isHovered && isInteractive ? 5 : 2
            )
            .scaleEffect(isHovered && isInteractive ? 1.01 : 1.0)
        }
        .buttonStyle(.plain)
        .disabled(!isInteractive)
        .onHover { hovering in
            withAnimation(.easeOut(duration: 0.16)) {
                isHovered = hovering
            }
        }
    }
}

struct BrowseChartCard: View {
    let chart: ChartReference
    let isPlayLoading: Bool
    let onTap: () -> Void
    let onPlay: () -> Void
    let menuEntries: () -> [NativeMenuEntry]

    @State private var isHovered = false

    var body: some View {
        HStack(spacing: 12) {
            ZStack {
                RemoteImage(url: NeteaseImageURL.resized(chart.coverImageUrl, size: 160), maxPixelSize: 160) {
                    ZStack {
                        Color.secondary.opacity(0.14)
                        Image(systemName: "chart.bar.fill")
                            .font(.system(size: 18))
                            .foregroundStyle(.secondary.opacity(0.6))
                    }
                }
                .frame(width: 50, height: 50)
                .clipShape(RoundedRectangle(cornerRadius: 8, style: .continuous))

                if isHovered || isPlayLoading {
                    RoundedRectangle(cornerRadius: 8, style: .continuous)
                        .fill(.black.opacity(0.38))
                        .frame(width: 50, height: 50)

                    Button(action: onPlay) {
                        Group {
                            if isPlayLoading {
                                ProgressView()
                                    .controlSize(.small)
                                    .tint(.white)
                            } else {
                                Image(systemName: "play.fill")
                                    .font(.system(size: 14, weight: .semibold))
                                    .foregroundStyle(.white)
                                    .offset(x: 1)
                            }
                        }
                        .frame(width: 24, height: 24)
                    }
                    .buttonStyle(.glassProminent)
                    .buttonBorderShape(.circle)
                    .disabled(isPlayLoading)
                    .help("Play")
                }
            }

            VStack(alignment: .leading, spacing: 3) {
                Text(chart.title)
                    .font(.system(size: 13.5, weight: .medium))
                    .foregroundStyle(.primary)
                    .lineLimit(1)
                    .truncationMode(.tail)

                if let freq = chart.updateFrequency, !freq.isEmpty {
                    Text(freq)
                        .font(.system(size: 11.5))
                        .foregroundStyle(.secondary)
                        .lineLimit(1)
                        .truncationMode(.tail)
                }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
        }
        .padding(7)
        .background(
            RoundedRectangle(cornerRadius: 10, style: .continuous)
                .fill(.primary.opacity(isHovered ? 0.065 : 0.025))
        )
        .overlay {
            RoundedRectangle(cornerRadius: 10, style: .continuous)
                .strokeBorder(.primary.opacity(isHovered ? 0.1 : 0.05), lineWidth: 0.75)
        }
        .contentShape(RoundedRectangle(cornerRadius: 10, style: .continuous))
        .onTapGesture(perform: onTap)
        .onHover { hovering in
            withAnimation(.easeOut(duration: 0.15)) {
                isHovered = hovering
            }
        }
        .nativeContextMenu(isActive: isHovered, entries: menuEntries)
    }
}

#if DEBUG
#Preview("Browse Cards") {
    VStack(alignment: .leading, spacing: 20) {
        BrowseBannerCard(
            banner: BrowseBanner(
                imageUrl: "",
                typeTitle: "New Release",
                targetId: 200,
                targetKind: .album,
                targetUrl: nil,
                isExclusive: true
            ),
            onTap: {}
        )

        BrowseChartCard(
            chart: ChartReference(
                playlistId: 19723756,
                title: "Soaring Chart",
                coverImageUrl: nil,
                updateFrequency: "Updated daily",
                trackCount: 100,
                plays: 95_000_000
            ),
            isPlayLoading: false,
            onTap: {},
            onPlay: {},
            menuEntries: { [] }
        )
        .frame(width: 280)
    }
    .padding(24)
}
#endif
