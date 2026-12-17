import SwiftUI

private struct ToastOverlayModifier: ViewModifier {
    let message: String?
    let topPadding: CGFloat

    func body(content: Content) -> some View {
        content.overlay(alignment: .top) {
            if let message {
                Text(message)
                    .font(.subheadline.weight(.medium))
                    .foregroundStyle(.primary)
                    .padding(.horizontal, 16)
                    .padding(.vertical, 8)
                    .glassEffect(.regular, in: .capsule)
                    .shadow(color: .black.opacity(0.12), radius: 10, y: 4)
                    .padding(.top, topPadding)
                    .transition(.move(edge: .top).combined(with: .opacity))
            }
        }
    }
}

extension View {
    func toastOverlay(message: String?, topPadding: CGFloat = 12) -> some View {
        modifier(ToastOverlayModifier(message: message, topPadding: topPadding))
    }
}

#if DEBUG
#Preview("Toast Overlay") {
    Color.clear
        .frame(width: 420, height: 140)
        .toastOverlay(message: "Added to Up Next.")
}
#endif
