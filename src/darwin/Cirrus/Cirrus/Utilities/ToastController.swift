import Observation
import SwiftUI

/// Manages a transient, auto-dismissing toast message for a view model.
@Observable
final class ToastController {
    private(set) var message: String?

    @ObservationIgnored private var dismissTask: Task<Void, Never>?

    isolated deinit {
        dismissTask?.cancel()
    }

    func show(_ message: String, duration: Duration = .seconds(2)) {
        dismissTask?.cancel()
        withAnimation(.snappy(duration: 0.22)) {
            self.message = message
        }
        dismissTask = Task { [weak self] in
            try? await Task.sleep(for: duration)
            guard !Task.isCancelled else { return }
            withAnimation(.easeOut(duration: 0.2)) {
                self?.message = nil
            }
        }
    }
}
