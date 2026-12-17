import AppKit
import SwiftUI

/// Segmented picker on Liquid Glass, drawn by a native `NSSegmentedControl` so it gets the
/// system's glass thumb and press-and-drag magnifying lens.
///
/// Segments show an icon and a title, an icon alone or a title alone, depending on the
/// initializer. Size follows `controlSize`, from `.mini` to `.extraLarge`, and the picker is
/// disabled by `.disabled(_:)`.
///
/// The picker always draws its own interactive glass capsule. In a toolbar, hide the item's
/// shared background (`.sharedBackgroundVisibility(.hidden)`) so the glass isn't doubled.
///
/// ```swift
/// GlassPicker(LibraryCategory.allCases, selection: $category, title: \.title, systemImage: \.systemImage)
/// ```
struct GlassPicker<Option: Hashable>: View {
    typealias Distribution = NSSegmentedControl.Distribution

    let options: [Option]
    @Binding var selection: Option
    let distribution: Distribution
    /// Fixed width of every segment; `nil` sizes segments by `distribution`.
    let segmentWidth: CGFloat?
    /// Point size of the segments' symbols; `nil` uses the control size's default.
    let symbolPointSize: CGFloat?
    let title: ((Option) -> String)?
    let systemImage: ((Option) -> String)?
    let toolTip: ((Option) -> String)?

    @Environment(\.controlSize) private var controlSize
    @Environment(\.isEnabled) private var isEnabled

    /// Icon and title segments.
    init<Options: Sequence>(
        _ options: Options,
        selection: Binding<Option>,
        distribution: Distribution = .fit,
        segmentWidth: CGFloat? = nil,
        symbolPointSize: CGFloat? = nil,
        toolTip: ((Option) -> String)? = nil,
        title: @escaping (Option) -> String,
        systemImage: @escaping (Option) -> String
    ) where Options.Element == Option {
        self.init(
            options, selection: selection, distribution: distribution, segmentWidth: segmentWidth,
            symbolPointSize: symbolPointSize, title: title, systemImage: systemImage, toolTip: toolTip
        )
    }

    /// Icon-only segments. The tooltip, if any, is also the segment's accessibility label.
    init<Options: Sequence>(
        _ options: Options,
        selection: Binding<Option>,
        distribution: Distribution = .fillEqually,
        segmentWidth: CGFloat? = nil,
        symbolPointSize: CGFloat? = nil,
        toolTip: ((Option) -> String)? = nil,
        systemImage: @escaping (Option) -> String
    ) where Options.Element == Option {
        self.init(
            options, selection: selection, distribution: distribution, segmentWidth: segmentWidth,
            symbolPointSize: symbolPointSize, title: nil, systemImage: systemImage, toolTip: toolTip
        )
    }

    /// Title-only segments.
    init<Options: Sequence>(
        _ options: Options,
        selection: Binding<Option>,
        distribution: Distribution = .fit,
        segmentWidth: CGFloat? = nil,
        toolTip: ((Option) -> String)? = nil,
        title: @escaping (Option) -> String
    ) where Options.Element == Option {
        self.init(
            options, selection: selection, distribution: distribution, segmentWidth: segmentWidth,
            symbolPointSize: nil, title: title, systemImage: nil, toolTip: toolTip
        )
    }

    private init<Options: Sequence>(
        _ options: Options,
        selection: Binding<Option>,
        distribution: Distribution,
        segmentWidth: CGFloat?,
        symbolPointSize: CGFloat?,
        title: ((Option) -> String)?,
        systemImage: ((Option) -> String)?,
        toolTip: ((Option) -> String)?
    ) where Options.Element == Option {
        self.options = Array(options)
        self._selection = selection
        self.distribution = distribution
        self.segmentWidth = segmentWidth
        self.symbolPointSize = symbolPointSize
        self.title = title
        self.systemImage = systemImage
        self.toolTip = toolTip
    }

    var body: some View {
        SegmentedControlRepresentable(
            options: options,
            selection: $selection,
            style: SegmentedControlStyle(
                controlSize: NSControl.ControlSize(controlSize),
                isEnabled: isEnabled,
                distribution: distribution,
                segmentWidth: segmentWidth,
                symbolPointSize: symbolPointSize
            ),
            title: title,
            systemImage: systemImage,
            toolTip: toolTip
        )
        .glassEffect(.regular.interactive(isEnabled), in: .capsule)
    }
}

private struct SegmentedControlStyle {
    var controlSize: NSControl.ControlSize
    var isEnabled: Bool
    var distribution: NSSegmentedControl.Distribution
    var segmentWidth: CGFloat?
    var symbolPointSize: CGFloat?
}

private struct SegmentedControlRepresentable<Option: Hashable>: NSViewRepresentable {
    /// Extra trailing space on a symbol shown beside a title, so AppKit's ~4 pt icon-to-title
    /// gap matches the 8 pt of SwiftUI's labels.
    private static var extraIconToTitleSpacing: CGFloat { 4 }

    let options: [Option]
    @Binding var selection: Option
    let style: SegmentedControlStyle
    let title: ((Option) -> String)?
    let systemImage: ((Option) -> String)?
    let toolTip: ((Option) -> String)?

    func makeCoordinator() -> Coordinator {
        Coordinator(selection: $selection)
    }

    func makeNSView(context: Context) -> NSSegmentedControl {
        let control = NSSegmentedControl()
        control.trackingMode = .selectOne
        control.segmentStyle = .automatic
        // The tabs role with a capsule border is the glass style with the press-and-drag lens.
        if #available(macOS 27, *) {
            control.role = .tabs
        }
        control.borderShape = .capsule
        control.target = context.coordinator
        control.action = #selector(Coordinator.valueChanged(_:))
        update(control, coordinator: context.coordinator)
        return control
    }

    func updateNSView(_ control: NSSegmentedControl, context: Context) {
        update(control, coordinator: context.coordinator)
    }

    func sizeThatFits(_ proposal: ProposedViewSize, nsView: NSSegmentedControl, context: Context) -> CGSize? {
        let size = nsView.intrinsicContentSize
        guard size.width > 0, size.height > 0 else { return nil }
        return size
    }

    private func update(_ control: NSSegmentedControl, coordinator: Coordinator) {
        coordinator.selection = $selection
        coordinator.options = options

        if control.controlSize != style.controlSize {
            control.controlSize = style.controlSize
        }
        if control.segmentDistribution != style.distribution {
            control.segmentDistribution = style.distribution
        }
        // Segments are set on every update: the closures that describe them can't be compared.
        configureSegments(on: control)

        let selectedIndex = options.firstIndex(of: selection) ?? -1
        if control.selectedSegment != selectedIndex {
            control.selectedSegment = selectedIndex
        }
        if control.isEnabled != style.isEnabled {
            control.isEnabled = style.isEnabled
        }
    }

    private func configureSegments(on control: NSSegmentedControl) {
        if control.segmentCount != options.count {
            control.segmentCount = options.count
        }
        for (index, option) in options.enumerated() {
            let label = title?(option) ?? ""
            let tip = toolTip?(option)
            control.setLabel(label, forSegment: index)
            control.setToolTip(tip, forSegment: index)
            control.setWidth(style.segmentWidth ?? 0, forSegment: index)
            control.setImage(image(for: option, label: label, toolTip: tip), forSegment: index)
            control.setImageScaling(.scaleProportionallyDown, forSegment: index)
        }
    }

    private func image(for option: Option, label: String, toolTip: String?) -> NSImage? {
        guard let symbolName = systemImage?(option),
              var image = NSImage(
                  systemSymbolName: symbolName,
                  accessibilityDescription: label.isEmpty ? (toolTip ?? symbolName) : label
              )
        else { return nil }
        if let pointSize = style.symbolPointSize,
           let sized = image.withSymbolConfiguration(NSImage.SymbolConfiguration(pointSize: pointSize, weight: .regular)) {
            image = sized
        }
        return label.isEmpty ? image : Self.image(image, withTrailingSpacing: Self.extraIconToTitleSpacing)
    }

    private static func image(_ image: NSImage, withTrailingSpacing spacing: CGFloat) -> NSImage {
        let size = image.size
        let alignmentRect = image.alignmentRect
        let padded = NSImage(size: NSSize(width: size.width + spacing, height: size.height), flipped: false) { _ in
            image.draw(in: NSRect(origin: .zero, size: size))
            return true
        }
        padded.alignmentRect = NSRect(
            x: alignmentRect.origin.x,
            y: alignmentRect.origin.y,
            width: alignmentRect.width + spacing,
            height: alignmentRect.height
        )
        padded.isTemplate = true
        padded.accessibilityDescription = image.accessibilityDescription
        return padded
    }

    final class Coordinator: NSObject {
        var options: [Option] = []
        var selection: Binding<Option>

        init(selection: Binding<Option>) {
            self.selection = selection
        }

        @objc func valueChanged(_ sender: NSSegmentedControl) {
            let index = sender.selectedSegment
            guard options.indices.contains(index) else { return }
            let chosen = options[index]
            if selection.wrappedValue != chosen {
                selection.wrappedValue = chosen
            }
        }
    }
}

private extension NSControl.ControlSize {
    init(_ controlSize: ControlSize) {
        switch controlSize {
        case .mini: self = .mini
        case .small: self = .small
        case .large: self = .large
        case .extraLarge: self = .extraLarge
        default: self = .regular
        }
    }
}

#if DEBUG
#Preview("Glass Picker") {
    @Previewable @State var category: LibraryCategory = .albums
    @Previewable @State var mode: PlaybackDetailMode = .lyrics
    @Previewable @State var period: PlaybackChartPeriod = .pastWeek

    VStack(spacing: 20) {
        GlassPicker(
            LibraryCategory.allCases,
            selection: $category,
            distribution: .fillEqually,
            title: \.title,
            systemImage: \.systemImage
        )
        .controlSize(.extraLarge)

        GlassPicker(
            PlaybackDetailMode.allCases,
            selection: $mode,
            segmentWidth: 29,
            symbolPointSize: 17,
            toolTip: \.helpText,
            systemImage: \.systemImage
        )
        .controlSize(.extraLarge)

        GlassPicker(
            PlaybackChartPeriod.allCases,
            selection: $period,
            title: \.title
        )
        .controlSize(.large)
    }
    .padding(32)
}
#endif
