import AppKit
import CirrusCore
import SwiftUI

/// One lyric line on the playback detail page: word-by-word highlighting while active,
/// optional translation, distance-based clarity, hover platter, and click-to-seek.
/// Port of the WinUI `LyricLineControl`.
struct LyricLineView: View {
    static let activeScale: CGFloat = 1.03
    private static let inactiveTextOpacity = 0.6

    let line: LyricLineItem
    let isActive: Bool
    /// Opacity from the distance to the active line, in 0...1.
    let clarity: Double
    /// While the user browses the lyrics, every line is shown at full clarity.
    let isPreviewed: Bool
    let showsTranslation: Bool
    let fontSize: Double
    let onSeek: () -> Void

    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @State private var isHovered = false

    /// Default line height of the primary lyric font at `fontSize`.
    static func lineHeight(forFontSize fontSize: Double) -> CGFloat {
        let font = NSFont.systemFont(ofSize: fontSize, weight: .bold)
        return font.ascender - font.descender + font.leading
    }

    private var accessibilityText: String {
        if showsTranslation, !line.translation.isEmpty {
            return "\(line.text), \(line.translation)"
        }
        return line.text
    }

    var body: some View {
        Button(action: onSeek) {
            VStack(alignment: .leading, spacing: 4) {
                primaryText
                if showsTranslation, !line.translation.isEmpty {
                    Text(line.translation)
                        .font(.system(size: fontSize * 0.7, weight: .bold))
                        .opacity(Self.inactiveTextOpacity)
                }
            }
            .multilineTextAlignment(.leading)
            // Hug the text so the hover platter spans only the lyric, not the whole row.
            .padding(8)
            .background(
                RoundedRectangle(cornerRadius: 8, style: .continuous)
                    .fill(Color.primary.opacity(isHovered ? 0.1 : 0))
            )
            .contentShape(.rect(cornerRadius: 8, style: .continuous))
        }
        .buttonStyle(.plain)
        .scaleEffect(isActive && !reduceMotion ? Self.activeScale : 1, anchor: .leading)
        .opacity(isPreviewed ? 1 : clarity)
        // Grow into place over roughly the time the lines take to glide, rather than snapping.
        .animation(reduceMotion ? nil : .spring(duration: 0.6, bounce: 0.1), value: isActive)
        .animation(reduceMotion ? nil : .spring(duration: 0.25), value: clarity)
        .animation(reduceMotion ? nil : .spring(duration: 0.25), value: isPreviewed)
        .onHover { isHovered = $0 }
        .accessibilityLabel(accessibilityText)
        .accessibilityHint("Seek to this line")
        .accessibilityAddTraits(isActive ? .isSelected : [])
    }

    @ViewBuilder
    private var primaryText: some View {
        let font = Font.system(size: fontSize, weight: .bold)
        if line.fragments.isEmpty {
            Text(line.text)
                .font(font)
                .opacity(isActive ? 1 : Self.inactiveTextOpacity)
        } else if isActive {
            ActiveKaraokeText(
                text: Self.buildFragmentedText(line.fragments),
                font: font,
                fragments: line.fragments,
                dimOpacity: Self.inactiveTextOpacity
            )
        } else {
            Self.buildFragmentedText(line.fragments)
                .font(font)
                .textRenderer(
                    KaraokeTextRenderer(
                        fragments: line.fragments,
                        position: nil,
                        dimOpacity: Self.inactiveTextOpacity
                    ))
        }
    }

    /// Builds the line as one `Text`, tagging every fragment's runs with its index for the renderer.
    private static func buildFragmentedText(_ fragments: [LyricFragmentItem]) -> Text {
        fragments.enumerated().reduce(Text(verbatim: "")) { partial, element in
            let fragment = Text(verbatim: element.element.text)
                .customAttribute(LyricFragmentAttribute(index: element.offset))
            return Text("\(partial)\(fragment)")
        }
    }
}

/// Drives word-by-word karaoke highlighting only for the currently active line.
/// Isolates `PlaybackStore.currentPosition` observation to this single line and pauses
/// frame updates when playback is paused or the window is inactive.
private struct ActiveKaraokeText: View {
    @Environment(PlaybackStore.self) private var store
    @Environment(\.appearsActive) private var appearsActive

    let text: Text
    let font: Font
    let fragments: [LyricFragmentItem]
    let dimOpacity: Double

    var body: some View {
        let isPlaying = store.isPlaying
        let pausedPosition = store.currentPosition
        TimelineView(.animation(paused: !isPlaying || !appearsActive)) { context in
            let position = isPlaying ? store.estimatedPosition(at: context.date) : pausedPosition
            text
                .font(font)
                .textRenderer(
                    KaraokeTextRenderer(
                        fragments: fragments,
                        position: position,
                        dimOpacity: dimOpacity
                    ))
        }
    }
}

/// Tags the text runs that belong to a lyric fragment.
nonisolated private struct LyricFragmentAttribute: TextAttribute {
    let index: Int
}

/// Draws a lyric line dimmed, then overlays a full-opacity copy masked up to the playback position,
/// with a short soft edge, line by line (the WinUI control animates composition gradient stops instead).
nonisolated private struct KaraokeTextRenderer: TextRenderer {
    private enum LineHighlight {
        case none
        case partial(edgeX: CGFloat)
        case full
    }

    private static let softEdgeWidth: CGFloat = 16

    let fragments: [LyricFragmentItem]
    /// Playback position in milliseconds, or `nil` to draw the whole line dimmed.
    let position: Double?
    let dimOpacity: Double

    func draw(layout: Text.Layout, in context: inout GraphicsContext) {
        let highlights = lineHighlights(in: layout)

        for (lineIndex, line) in layout.enumerated() {
            switch highlights[lineIndex] {
            case .full:
                context.draw(line)

            case .none:
                var dimmed = context
                dimmed.opacity = dimOpacity
                dimmed.draw(line)

            case .partial(let edgeX):
                var dimmed = context
                dimmed.opacity = dimOpacity
                dimmed.draw(line)

                let bounds = line.typographicBounds.rect.insetBy(
                    dx: -Self.softEdgeWidth,
                    dy: -line.typographicBounds.rect.height
                )
                context.drawLayer { layer in
                    layer.draw(line)
                    layer.blendMode = .destinationIn
                    layer.fill(
                        Path(bounds),
                        with: .linearGradient(
                            Gradient(colors: [.white, .white.opacity(0)]),
                            startPoint: CGPoint(x: edgeX, y: bounds.midY),
                            endPoint: CGPoint(x: edgeX + Self.softEdgeWidth, y: bounds.midY)
                        )
                    )
                }
            }
        }
    }

    /// For each wrapped layout line, determines whether it is unhighlighted, partially masked, or fully highlighted.
    private func lineHighlights(in layout: Text.Layout) -> [LineHighlight] {
        let lineCount = layout.count
        guard let position, let first = fragments.first, let last = fragments.last else {
            return Array(repeating: .none, count: lineCount)
        }
        if position < first.startMilliseconds {
            return Array(repeating: .none, count: lineCount)
        }
        if position >= last.startMilliseconds + last.durationMilliseconds {
            return Array(repeating: .full, count: lineCount)
        }

        let currentIndex = fragments.lastIndex { $0.startMilliseconds <= position } ?? 0
        let current = fragments[currentIndex]
        let fraction =
            current.durationMilliseconds > 0
            ? min(max((position - current.startMilliseconds) / current.durationMilliseconds, 0), 1)
            : 1

        // Runs of the current fragment, in reading order; a fragment may wrap onto the next line.
        var regions: [(line: Int, minX: CGFloat, width: CGFloat)] = []
        for (lineIndex, line) in layout.enumerated() {
            for run in line {
                guard run[LyricFragmentAttribute.self]?.index == currentIndex else { continue }
                let rect = run.typographicBounds.rect
                regions.append((lineIndex, rect.minX, rect.width))
            }
        }
        guard !regions.isEmpty else { return Array(repeating: .none, count: lineCount) }

        var remaining = regions.reduce(0) { $0 + $1.width } * fraction
        var target = (
            line: regions[regions.count - 1].line,
            x: regions[regions.count - 1].minX + regions[regions.count - 1].width
        )
        for region in regions {
            if remaining > region.width {
                remaining -= region.width
            } else {
                target = (region.line, region.minX + remaining)
                break
            }
        }

        return (0..<lineCount).map { lineIndex in
            if lineIndex < target.line { return .full }
            if lineIndex == target.line { return .partial(edgeX: target.x) }
            return .none
        }
    }
}
