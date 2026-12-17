import SwiftUI

struct GlidySlider: View {
    enum Axis { case horizontal, vertical }

    @Binding var value: Double
    var range: ClosedRange<Double> = 0...1
    var axis: Axis = .horizontal
    var cornerRadius: CGFloat? = nil
    var scaleFactor: CGFloat = 2
    var updateOnInteraction: Bool = false
    var backgroundColor: Color = .primary.opacity(0.18)
    var foregroundColor: Color = .primary.opacity(1)
    var onEditingChanged: (Bool) -> Void = { _ in }

    @State private var isHovered = false
    @State private var isDragging = false
    @State private var hasMoved = false
    @State private var dragRatio: Double? = nil

    private var isActive: Bool { isHovered || isDragging }

    private var displayRatio: Double {
        if let dragRatio { return dragRatio }
        let span = range.upperBound - range.lowerBound
        guard abs(span) > 1e-3 else { return 0 }
        return min(max((value - range.lowerBound) / span, 0), 1)
    }

    var body: some View {
        GeometryReader { proxy in
            let size = proxy.size
            let trackThickness = axis == .horizontal
                ? (isActive ? size.height : size.height / scaleFactor)
                : (isActive ? size.width : size.width / scaleFactor)
            let radius = cornerRadius ?? (trackThickness * 0.5)

            ZStack(alignment: axis == .horizontal ? .leading : .bottom) {
                backgroundColor
                foregroundColor
                    .opacity(isActive ? 1 : 0.5)
                    .frame(
                        width: axis == .horizontal ? max(0, size.width * displayRatio) : nil,
                        height: axis == .vertical ? max(0, size.height * displayRatio) : nil
                    )
                    .animation(
                        hasMoved ? nil : .spring(duration: 0.35, bounce: 0.15),
                        value: displayRatio
                    )
            }
            .frame(
                width: axis == .horizontal ? size.width : trackThickness,
                height: axis == .horizontal ? trackThickness : size.height
            )
            .clipShape(.rect(cornerRadius: radius))
            .animation(.spring(duration: 0.28, bounce: 0.15), value: isActive)
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .center)
            .contentShape(Rectangle())
            .onHover { hovering in
                isHovered = hovering
            }
            .gesture(
                DragGesture(minimumDistance: 0)
                    .onChanged { gesture in
                        let ratio: Double = switch axis {
                        case .horizontal:
                            min(max(gesture.location.x / max(size.width, 1), 0), 1)
                        case .vertical:
                            min(max(1 - gesture.location.y / max(size.height, 1), 0), 1)
                        }

                        if !isDragging {
                            isDragging = true
                            hasMoved = false
                            onEditingChanged(true)
                            dragRatio = ratio
                        } else {
                            let distance = hypot(gesture.translation.width, gesture.translation.height)
                            guard hasMoved || distance >= 3 else { return }
                            hasMoved = true
                            dragRatio = ratio
                        }

                        if updateOnInteraction {
                            value = range.lowerBound + (range.upperBound - range.lowerBound) * ratio
                        }
                    }
                    .onEnded { _ in
                        if let ratio = dragRatio {
                            value = range.lowerBound + (range.upperBound - range.lowerBound) * ratio
                        }
                        dragRatio = nil
                        isDragging = false
                        hasMoved = false
                        onEditingChanged(false)
                    }
            )
        }
    }
}

#if DEBUG
#Preview("Horizontal & Vertical") {
    @Previewable @State var progress: Double = 80
    @Previewable @State var volume: Double = 0.65

    VStack(spacing: 24) {
        VStack(alignment: .leading, spacing: 6) {
            Text("Progress (Updated on Release): \(Int(progress)) / 200")
                .font(.caption)
                .foregroundStyle(.secondary)
            GlidySlider(
                value: $progress,
                range: 0...200,
                axis: .horizontal,
                scaleFactor: 4,
                updateOnInteraction: false
            )
            .frame(width: 320, height: 16)
        }

        VStack(spacing: 6) {
            Text("Volume (Updated Live): \(Int(volume * 100))%")
                .font(.caption)
                .foregroundStyle(.secondary)
            GlidySlider(
                value: $volume,
                range: 0...1,
                axis: .vertical,
                scaleFactor: 1,
                updateOnInteraction: true
            )
            .frame(width: 32, height: 120)
        }
    }
    .padding(32)
}
#endif
