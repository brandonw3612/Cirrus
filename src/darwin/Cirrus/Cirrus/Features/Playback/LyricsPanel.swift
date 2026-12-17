import AppKit
import CirrusCore
import QuartzCore
import SwiftUI

/// Synced lyrics side panel of the playback detail page.
///
/// Lines are stacked manually rather than in a `ScrollView`, so that following the active line can
/// move each line with its own small delay (the "glide" of the WinUI `GlidyScroller`). Scrolling with
/// the wheel or trackpad lets the user browse freely; two seconds after scrolling stops the panel
/// returns to the active line.
struct LyricsPanel: View {
    let viewModel: PlaybackDetailViewModel

    var body: some View {
        let lyrics = viewModel.lyrics
        ZStack(alignment: .bottomTrailing) {
            if !lyrics.lines.isEmpty {
                LyricsScroller(viewModel: viewModel, lines: lyrics.lines)
                    .id(lyrics.trackId)
            } else if lyrics.isLoading {
                ProgressView()
                    .controlSize(.large)
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else if let message = lyrics.errorMessage ?? lyrics.additionalContent {
                ContentUnavailableView(
                    lyrics.errorMessage == nil ? "No Lyrics" : "Lyrics Unavailable",
                    systemImage: "quote.bubble",
                    description: Text(verbatim: message)
                )
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                ContentUnavailableView(
                    "No Lyrics",
                    systemImage: "quote.bubble",
                    description: Text("This track has no synced lyrics.")
                )
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            }

            LyricsOptionsButton(viewModel: viewModel, hasTranslation: lyrics.hasTranslation)
                .padding(8)
        }
    }
}

private struct LyricsScroller: View {
    /// Fraction of the viewport above the active line's center.
    private static let anchorRatio: CGFloat = 0.382
    private static let resumeFollowingDelay: Duration = .seconds(2)
    private static let followDuration: TimeInterval = 1
    private static let followDelayPerLine: TimeInterval = 0.06
    private static let wheelDuration: TimeInterval = 0.2

    @Environment(PlaybackStore.self) private var store
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    let viewModel: PlaybackDetailViewModel
    let lines: [LyricLineItem]

    @State private var match: LyricsTimeline.Match = .gap(nextIndex: 0)
    @State private var lineHeights: [CGFloat] = []
    @State private var viewport: CGSize = .zero
    @State private var animator = LyricsGlideAnimator()
    /// Offset while the user is browsing; `nil` while following playback.
    @State private var manualOffset: CGFloat?
    @State private var isHoldingTrackpad = false
    @State private var browseSequence = 0

    private struct BrowseResumeKey: Equatable {
        var sequence: Int
        var isHolding: Bool
        var isBrowsing: Bool
    }

    var body: some View {
        // Lines sit half a line height apart.
        let lineSpacing = LyricLineView.lineHeight(forFontSize: viewModel.lyricsFontSize) * 0.5
        let geometry = LineGeometry(heights: lineHeights, count: lines.count, spacing: lineSpacing)
        let scrollState = ScrollState(
            followOffset: followOffset(for: match, geometry: geometry),
            anchorIndex: match.anchorIndex,
            contentLength: geometry.contentLength,
            viewportHeight: viewport.height,
            isBrowsing: manualOffset != nil
        )
        // Leave room for the active line's scale-up; until the viewport is measured, let lines take
        // their natural width rather than wrapping every character onto its own line.
        let lineWidth: CGFloat? = viewport.width > 0 ? viewport.width / LyricLineView.activeScale : nil

        ZStack(alignment: .topLeading) {
            ForEach(lines.indices, id: \.self) { index in
                let line = lines[index]
                LyricLineView(
                    line: line,
                    isActive: match.contains(index),
                    clarity: clarity(of: index, match: match, geometry: geometry),
                    isPreviewed: scrollState.isBrowsing,
                    showsTranslation: viewModel.isTranslationVisible,
                    fontSize: viewModel.lyricsFontSize,
                    onSeek: { store.seek(toMilliseconds: line.startMilliseconds) }
                )
                .frame(width: lineWidth, alignment: .leading)
                .fixedSize(horizontal: false, vertical: true)
                .onGeometryChange(for: CGFloat.self) {
                    $0.size.height
                } action: { height in
                    setHeight(height, at: index)
                }
                .modifier(GlideOffset(animator: animator, index: index, lineOffset: geometry.offsets[index]))
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        .clipped()
        .contentShape(Rectangle())
        .onGeometryChange(for: CGSize.self) {
            $0.size
        } action: {
            viewport = $0
        }
        .background {
            LyricsMatchTracker(lines: lines, match: $match)
            GlideClock(animator: animator)
            ScrollWheelMonitor { event in
                scroll(event: event, geometry: geometry)
            }
        }
        .onChange(of: scrollState, initial: true) { old, new in
            update(from: old, to: new, geometry: geometry)
        }
        .task(
            id: BrowseResumeKey(
                sequence: browseSequence,
                isHolding: isHoldingTrackpad,
                isBrowsing: manualOffset != nil
            )
        ) {
            guard manualOffset != nil, !isHoldingTrackpad else { return }
            try? await Task.sleep(for: Self.resumeFollowingDelay)
            guard !Task.isCancelled else { return }
            manualOffset = nil
        }
    }

    // MARK: - Following

    private func followOffset(for match: LyricsTimeline.Match, geometry: LineGeometry) -> CGFloat {
        guard !lines.isEmpty, viewport.height > 0 else { return 0 }
        let index = min(max(match.anchorIndex, 0), lines.count - 1)
        let target = geometry.offsets[index] + geometry.heights[index] * 0.5 - viewport.height * Self.anchorRatio
        return min(max(target, 0), maxOffset(geometry))
    }

    private func maxOffset(_ geometry: LineGeometry) -> CGFloat {
        max(geometry.contentLength - viewport.height, 0)
    }

    private func update(from old: ScrollState, to new: ScrollState, geometry: LineGeometry) {
        let isRelayout = old.contentLength != new.contentLength || old.viewportHeight != new.viewportHeight
        if let manualOffset {
            if isRelayout {
                let clamped = min(max(manualOffset, 0), maxOffset(geometry))
                self.manualOffset = clamped
                animator.snap(to: clamped, lineCount: lines.count)
            }
            return
        }
        // A new layout (first appearance, resize, font size, translation) or Reduce Motion jumps into place.
        if reduceMotion || old == new || isRelayout || animator.lineCount != lines.count {
            animator.snap(to: new.followOffset, lineCount: lines.count)
            return
        }
        glide(to: new.followOffset, anchor: new.anchorIndex)
    }

    /// Port of `GlidyScroller.OnHighlightedChildIndexChanged`: every line slides for a second, and
    /// on a short hop the lines behind the active one (in the direction of travel) set off 60 ms
    /// later per line, so the list ripples into place.
    private func glide(to offset: CGFloat, anchor: Int) {
        let distance = offset - animator.targetOffset
        guard abs(distance) >= 0.001 else { return }
        let isScrollingDown = distance > 0
        let staggers = abs(distance) < viewport.height
        animator.animate(to: offset, lineCount: lines.count, duration: Self.followDuration) { index in
            guard staggers else { return 0 }
            let isTrailing = isScrollingDown ? index > anchor : index < anchor
            return isTrailing ? Self.followDelayPerLine * Double(abs(index - anchor)) : 0
        }
    }

    // MARK: - Clarity

    /// Lines fade with their distance from the active line, faster below it than above
    /// (port of the WinUI `PlaybackControlView.SyncLyrics` opacity curve).
    private func clarity(of index: Int, match: LyricsTimeline.Match, geometry: LineGeometry) -> Double {
        guard viewport.height > 0 else { return 1 }

        let anchor: CGFloat
        let isAboveAnchor: Bool
        switch match {
        case .active(let indices):
            guard let lower = indices.first, let upper = indices.last else { return 1 }
            if index >= lower && index <= upper { return 1 }
            anchor = geometry.centerOffset(atLine: lower)
            isAboveAnchor = index < lower

        case .gap(let nextIndex):
            anchor = nextIndex > 0 ? geometry.centerOffset(atLine: nextIndex - 1) : 0
            isAboveAnchor = index < nextIndex
        }

        let below = max(min(geometry.contentLength - anchor, viewport.height * 0.618), 1)
        let above = max(viewport.height - below, 1)
        var distance =
            isAboveAnchor
            ? (anchor - geometry.centerOffset(atLine: index + 1)) / above
            : (geometry.centerOffset(atLine: index) - anchor) / below
        distance = min(max(distance, 0), 1)
        return 0.7 * (1 - distance) * (1 - distance) + 0.1
    }

    // MARK: - Browsing

    private func scroll(event: ScrollWheelEvent, geometry: LineGeometry) {
        if event.phase == .began || event.phase == .changed {
            isHoldingTrackpad = true
        } else if event.phase == .ended || event.phase == .cancelled {
            isHoldingTrackpad = false
            browseSequence += 1
        }

        if event.deltaY != 0 {
            let step = event.isPrecise ? event.deltaY : event.deltaY * 40
            let offset = min(max((manualOffset ?? animator.targetOffset) - step, 0), maxOffset(geometry))
            manualOffset = offset
            if event.isPrecise || reduceMotion {
                // Trackpad deltas arrive every frame; follow the fingers directly.
                animator.snap(to: offset, lineCount: lines.count)
            } else {
                animator.animate(to: offset, lineCount: lines.count, duration: Self.wheelDuration) { _ in 0 }
            }

            if !isHoldingTrackpad {
                browseSequence += 1
            }
        }
    }

    private func setHeight(_ height: CGFloat, at index: Int) {
        if lineHeights.count != lines.count {
            lineHeights = Array(repeating: 0, count: lines.count)
        }
        guard index < lineHeights.count, abs(lineHeights[index] - height) > 0.5 else { return }
        lineHeights[index] = height
    }
}

/// Isolates high-frequency `PlaybackStore.currentPosition` observation so `LyricsScroller`
/// only re-evaluates its list when the active lyric match actually changes.
private struct LyricsMatchTracker: View {
    @Environment(PlaybackStore.self) private var store
    let lines: [LyricLineItem]
    @Binding var match: LyricsTimeline.Match

    var body: some View {
        Color.clear
            .onChange(of: store.currentPosition, initial: true) { _, position in
                let next = LyricsTimeline.match(lines, positionMilliseconds: position)
                if next != match {
                    match = next
                }
            }
    }
}

/// What decides where the lyrics should be scrolled to.
private struct ScrollState: Equatable {
    var followOffset: CGFloat
    var anchorIndex: Int
    var contentLength: CGFloat
    var viewportHeight: CGFloat
    var isBrowsing: Bool
}

/// Scroll offset of every lyric line, each animated on its own schedule.
///
/// SwiftUI's implicit animations can't give each line its own delay reliably while the lines also
/// re-render for highlighting, so the offsets are evaluated per frame instead (see `GlideClock`).
@Observable
private final class LyricsGlideAnimator {
    private struct Track {
        var from: CGFloat
        var to: CGFloat
        var start: CFTimeInterval
        var duration: CFTimeInterval

        func value(at time: CFTimeInterval) -> CGFloat {
            guard duration > 0, time < start + duration else { return to }
            guard time > start else { return from }
            let progress = LyricsGlideAnimator.easing.value(at: (time - start) / duration)
            return from + (to - from) * CGFloat(progress)
        }
    }

    /// Composition's default key-frame easing, which the WinUI scroller's animations use.
    nonisolated private static let easing = UnitCurve.bezier(
        startControlPoint: UnitPoint(x: 0.41, y: 0.52),
        endControlPoint: UnitPoint(x: 0, y: 0.94)
    )

    /// The monotonic timestamp the offsets were last evaluated at. Reading an offset depends on it,
    /// so every frame (and every new animation) redraws the lines' positions, and nothing else.
    private(set) var frameTime: CFTimeInterval = CACurrentMediaTime()
    private(set) var isAnimating = false
    /// Where the lines are heading.
    @ObservationIgnored private(set) var targetOffset: CGFloat = 0
    @ObservationIgnored private var tracks: [Track] = []
    @ObservationIgnored private var endTime: CFTimeInterval = 0

    var lineCount: Int { tracks.count }

    func offset(ofLine index: Int) -> CGFloat {
        let time = frameTime
        return index < tracks.count ? tracks[index].value(at: time) : targetOffset
    }

    func snap(to offset: CGFloat, lineCount: Int) {
        let now = CACurrentMediaTime()
        targetOffset = offset
        tracks = Array(repeating: Track(from: offset, to: offset, start: now, duration: 0), count: lineCount)
        endTime = now
        frameTime = now
        isAnimating = false
    }

    func animate(
        to offset: CGFloat,
        lineCount: Int,
        duration: CFTimeInterval,
        delay: (Int) -> CFTimeInterval
    ) {
        let now = CACurrentMediaTime()
        var end = now
        tracks = (0..<lineCount).map { index in
            let current = index < tracks.count ? tracks[index].value(at: now) : targetOffset
            let track = Track(from: current, to: offset, start: now + delay(index), duration: duration)
            end = max(end, track.start + duration)
            return track
        }
        targetOffset = offset
        endTime = end
        frameTime = now
        isAnimating = true
    }

    func advance(to time: CFTimeInterval) {
        guard isAnimating else { return }
        frameTime = time
        if time >= endTime {
            isAnimating = false
        }
    }
}

/// Ticks the animator once per display frame while any line is moving and the window is active.
private struct GlideClock: View {
    @Environment(\.appearsActive) private var appearsActive
    let animator: LyricsGlideAnimator

    var body: some View {
        TimelineView(.animation(paused: !animator.isAnimating || !appearsActive)) { context in
            Color.clear
                .onChange(of: context.date) { _, _ in
                    animator.advance(to: CACurrentMediaTime())
                }
        }
    }
}

/// Places a line at its scrolled position. Only this modifier re-renders per frame; the line
/// itself is left alone.
private struct GlideOffset: ViewModifier {
    let animator: LyricsGlideAnimator
    let index: Int
    let lineOffset: CGFloat

    func body(content: Content) -> some View {
        content.offset(y: lineOffset - animator.offset(ofLine: index))
    }
}

/// Vertical positions of the stacked lines, leaving room for the active line's scale-up.
private struct LineGeometry {
    let heights: [CGFloat]
    let offsets: [CGFloat]
    let contentLength: CGFloat

    init(heights measured: [CGFloat], count: Int, spacing: CGFloat) {
        let heights = (0..<count).map { index in
            (index < measured.count ? measured[index] : 0) * LyricLineView.activeScale
        }
        var offsets: [CGFloat] = []
        offsets.reserveCapacity(count)
        var cursor: CGFloat = 0
        for height in heights {
            offsets.append(cursor)
            cursor += height + spacing
        }
        self.heights = heights
        self.offsets = offsets
        self.contentLength = count > 0 ? cursor - spacing : 0
    }

    /// Center of the line at `index`, clamped to `[0, contentLength]` for out-of-range indices.
    func centerOffset(atLine index: Int) -> CGFloat {
        guard index >= 0 else { return 0 }
        guard index < offsets.count else { return contentLength }
        return offsets[index] + heights[index] * 0.5
    }
}

private struct LyricsOptionsButton: View {
    @Bindable var viewModel: PlaybackDetailViewModel
    let hasTranslation: Bool

    @State private var isPresented = false

    var body: some View {
        Button {
            isPresented.toggle()
        } label: {
            Label("Lyrics Options", systemImage: "gear")
                .labelStyle(.iconOnly)
                .font(.system(size: 15, weight: .medium))
                .frame(width: 24, height: 24)
        }
        .buttonStyle(.glass)
        .buttonBorderShape(.circle)
        .controlSize(.large)
        .help("Lyrics Options")
        .popover(isPresented: $isPresented, arrowEdge: .top) {
            VStack(alignment: .leading, spacing: 12) {
                Toggle(isOn: $viewModel.isTranslationVisible) {
                    Text("Show Translation")
                        .frame(maxWidth: .infinity, alignment: .leading)
                }
                .toggleStyle(.switch)
                .controlSize(.small)
                .disabled(!hasTranslation)
                HStack {
                    Text("Font Size")
                    Spacer(minLength: 20)
                    Button("Smaller", systemImage: "textformat.size.smaller") { viewModel.decreaseFontSize() }
                        .labelStyle(.iconOnly)
                        .disabled(!viewModel.canDecreaseFontSize)
                    Button("Larger", systemImage: "textformat.size.larger") { viewModel.increaseFontSize() }
                        .labelStyle(.iconOnly)
                        .disabled(!viewModel.canIncreaseFontSize)
                }
            }
            .padding(16)
            .frame(width: 240)
            .preferredColorScheme(.dark)
        }
    }
}

private struct ScrollWheelEvent {
    let deltaY: CGFloat
    let isPrecise: Bool
    let phase: NSEvent.Phase
    let momentumPhase: NSEvent.Phase
}

/// Forwards wheel / trackpad scrolling over its area without taking part in hit testing,
/// so clicks still reach the lyric lines above it.
private struct ScrollWheelMonitor: NSViewRepresentable {
    var onScroll: (ScrollWheelEvent) -> Void

    func makeNSView(context: Context) -> MonitorView {
        let view = MonitorView()
        view.onScroll = onScroll
        return view
    }

    func updateNSView(_ nsView: MonitorView, context: Context) {
        nsView.onScroll = onScroll
    }

    static func dismantleNSView(_ nsView: MonitorView, coordinator: ()) {
        nsView.removeMonitor()
    }

    final class MonitorView: NSView {
        var onScroll: ((ScrollWheelEvent) -> Void)?
        private var monitor: Any?

        isolated deinit {
            removeMonitor()
        }

        override func hitTest(_ point: NSPoint) -> NSView? { nil }

        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            removeMonitor()
            guard window != nil else { return }
            monitor = NSEvent.addLocalMonitorForEvents(matching: .scrollWheel) { [weak self] event in
                guard let self,
                    let window = self.window,
                    event.window === window,
                    window.attachedSheet == nil,
                    !self.isHiddenOrHasHiddenAncestor,
                    self.bounds.contains(self.convert(event.locationInWindow, from: nil))
                else {
                    return event
                }
                let isPhaseEnd = event.phase == .ended || event.phase == .cancelled
                guard event.scrollingDeltaY != 0 || isPhaseEnd else {
                    return event
                }
                let payload = ScrollWheelEvent(
                    deltaY: event.scrollingDeltaY,
                    isPrecise: event.hasPreciseScrollingDeltas,
                    phase: event.phase,
                    momentumPhase: event.momentumPhase
                )
                self.onScroll?(payload)
                return event.scrollingDeltaY != 0 ? nil : event
            }
        }

        func removeMonitor() {
            if let monitor {
                NSEvent.removeMonitor(monitor)
                self.monitor = nil
            }
        }
    }
}

#if DEBUG
#Preview("Lyrics Panel") {
    @Previewable @State var store = PlaybackStore.preview(isPlaying: true)
    @Previewable @State var viewModel = PlaybackDetailViewModel(previewMode: .lyrics, lyrics: .previewSample)
    LyricsPanel(viewModel: viewModel)
        .environment(store)
        .padding(24)
        .background(.black)
        .environment(\.colorScheme, .dark)
        .frame(width: 520, height: 560)
}
#endif
