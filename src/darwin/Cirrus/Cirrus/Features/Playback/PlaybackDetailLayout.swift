import SwiftUI

/// Explicit slot role for subviews arranged by ``PlaybackDetailLayout``.
nonisolated enum PlaybackDetailSlot: Sendable {
    case artwork
    case controls
    case sidePanel
}

nonisolated private struct PlaybackDetailSlotKey: LayoutValueKey {
    static let defaultValue: PlaybackDetailSlot? = nil
}

extension View {
    func playbackDetailSlot(_ slot: PlaybackDetailSlot) -> some View {
        layoutValue(key: PlaybackDetailSlotKey.self, value: slot)
    }
}

/// Arranges the playback detail page: artwork stacked above the core controls in the first column,
/// and an optional side panel (lyrics or queue) in a second column, all centered in the available space.
///
/// Subviews identify their role via ``View/playbackDetailSlot(_:)``.
/// Port of the WinUI `PlaybackControlPanel` measure / arrange logic.
struct PlaybackDetailLayout: Layout {
    var showsSidePanel: Bool

    static let horizontalSpacing: CGFloat = 32

    struct Cache {
        var artworkIndex: Int?
        var controlsIndex: Int?
        var sidePanelIndex: Int?
        var measuredSize: CGSize?
        var measuredHasSidePanel: Bool = false
        var measuredCoreHeight: CGFloat = 0
    }

    private struct Metrics {
        var firstColumnWidth: CGFloat
        var secondColumnWidth: CGFloat
        var artworkSize: CGFloat
        var coreHeight: CGFloat

        var totalWidth: CGFloat {
            secondColumnWidth > 0
                ? firstColumnWidth + PlaybackDetailLayout.horizontalSpacing + secondColumnWidth
                : firstColumnWidth
        }

        var totalHeight: CGFloat { artworkSize + coreHeight }
    }

    func makeCache(subviews: Subviews) -> Cache {
        var cache = Cache()
        resolveSlots(in: subviews, cache: &cache)
        return cache
    }

    func updateCache(_ cache: inout Cache, subviews: Subviews) {
        cache.measuredSize = nil
        resolveSlots(in: subviews, cache: &cache)
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout Cache) -> CGSize {
        // The page always fills the space it is offered and centers its columns inside.
        proposal.replacingUnspecifiedDimensions(by: CGSize(width: 900, height: 600))
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout Cache) {
        guard let artworkIndex = cache.artworkIndex,
            let controlsIndex = cache.controlsIndex
        else {
            return
        }
        let sidePanelIndex = cache.sidePanelIndex
        let hasSidePanel = showsSidePanel && sidePanelIndex != nil
        let metrics = metrics(
            for: bounds.size,
            controls: subviews[controlsIndex],
            hasSidePanel: hasSidePanel,
            cache: &cache
        )

        let originX = bounds.minX + (bounds.width - metrics.totalWidth) / 2
        let originY = bounds.minY + max((bounds.height - metrics.totalHeight) / 2, 0)

        subviews[artworkIndex].place(
            at: CGPoint(x: originX + (metrics.firstColumnWidth - metrics.artworkSize) / 2, y: originY),
            anchor: .topLeading,
            proposal: ProposedViewSize(width: metrics.artworkSize, height: metrics.artworkSize)
        )
        subviews[controlsIndex].place(
            at: CGPoint(x: originX, y: originY + metrics.artworkSize),
            anchor: .topLeading,
            proposal: ProposedViewSize(width: metrics.firstColumnWidth, height: metrics.coreHeight)
        )
        if let sidePanelIndex {
            let sideWidth = hasSidePanel ? metrics.secondColumnWidth : Self.secondColumnWidth(for: bounds.size)
            subviews[sidePanelIndex].place(
                at: CGPoint(x: originX + metrics.firstColumnWidth + Self.horizontalSpacing, y: originY),
                anchor: .topLeading,
                proposal: ProposedViewSize(width: sideWidth, height: metrics.totalHeight)
            )
        }
    }

    private func resolveSlots(in subviews: Subviews, cache: inout Cache) {
        cache.artworkIndex = nil
        cache.controlsIndex = nil
        cache.sidePanelIndex = nil
        for (index, subview) in subviews.enumerated() {
            switch subview[PlaybackDetailSlotKey.self] {
            case .artwork: cache.artworkIndex = index
            case .controls: cache.controlsIndex = index
            case .sidePanel: cache.sidePanelIndex = index
            case nil: break
            }
        }
    }

    private func metrics(
        for size: CGSize,
        controls: LayoutSubview,
        hasSidePanel: Bool,
        cache: inout Cache
    ) -> Metrics {
        let maxCoverSize = Self.maxCoverSize(for: size)
        let firstColumnWidth =
            hasSidePanel
            ? min((size.width - Self.horizontalSpacing) * 0.5, maxCoverSize)
            : min(size.width, maxCoverSize)
        let secondColumnWidth = hasSidePanel ? Self.secondColumnWidth(for: size) : 0

        let coreHeight: CGFloat
        if cache.measuredSize == size && cache.measuredHasSidePanel == hasSidePanel {
            coreHeight = cache.measuredCoreHeight
        } else {
            coreHeight = controls.sizeThatFits(ProposedViewSize(width: firstColumnWidth, height: nil)).height
            cache.measuredSize = size
            cache.measuredHasSidePanel = hasSidePanel
            cache.measuredCoreHeight = coreHeight
        }

        let artworkSize = max(min(firstColumnWidth, size.height - coreHeight), 0)
        return Metrics(
            firstColumnWidth: max(firstColumnWidth, 0),
            secondColumnWidth: max(secondColumnWidth, 0),
            artworkSize: artworkSize,
            coreHeight: coreHeight
        )
    }

    private static func maxCoverSize(for size: CGSize) -> CGFloat {
        let shortSide = min(size.width, size.height)
        return max(300, (floor(shortSide / 200) + 1) * 100)
    }

    private static func secondColumnWidth(for size: CGSize) -> CGFloat {
        let maxCoverSize = maxCoverSize(for: size)
        let firstColumnWidth = min((size.width - horizontalSpacing) * 0.5, maxCoverSize)
        return min(size.width - horizontalSpacing - firstColumnWidth, maxCoverSize * 1.5)
    }

    /// Horizontal distance the side panel travels when it slides in from the single-column position,
    /// matching the WinUI `RightTranslationX`.
    static func sidePanelSlideDistance(for size: CGSize) -> CGFloat {
        let maxCoverSize = maxCoverSize(for: size)
        let singleColumnWidth = min(size.width, maxCoverSize)
        let firstColumnWidth = min((size.width - horizontalSpacing) * 0.5, maxCoverSize)
        return 0.5 * (singleColumnWidth + secondColumnWidth(for: size) - firstColumnWidth)
    }
}
