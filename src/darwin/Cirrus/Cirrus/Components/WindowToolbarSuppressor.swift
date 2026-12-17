import AppKit
import QuartzCore
import SwiftUI

extension View {
    /// While `isSuppressed` is true, hides everything in the window's title bar except the window
    /// buttons (toolbar items, their glass platters and the title), and shows `leading` in the
    /// title bar right after the traffic lights whenever the traffic lights are visible on screen.
    ///
    /// When the traffic lights are hidden off-screen (such as in full screen before hovering the
    /// top edge), `onTrafficLightsVisibleChange` reports `false` and `leading` is removed from the
    /// title bar so the caller can show an interactive fallback control directly inside SwiftUI's
    /// content view (where hit-testing works reliably without `NSThemeFrame` intercepting clicks).
    func suppressesWindowToolbar<Leading: View>(
        _ isSuppressed: Bool,
        onTrafficLightsVisibleChange: ((Bool) -> Void)? = nil,
        @ViewBuilder leading: () -> Leading
    ) -> some View {
        background(
            WindowToolbarSuppressor(
                isSuppressed: isSuppressed,
                onTrafficLightsVisibleChange: onTrafficLightsVisibleChange,
                leading: AnyView(leading())
            )
        )
    }
}

private struct WindowToolbarSuppressor: NSViewRepresentable {
    let isSuppressed: Bool
    let onTrafficLightsVisibleChange: ((Bool) -> Void)?
    let leading: AnyView

    func makeNSView(context: Context) -> NSView {
        let view = NSView()
        view.setFrameSize(.zero)
        return view
    }

    func updateNSView(_ view: NSView, context: Context) {
        let coordinator = context.coordinator
        coordinator.onTrafficLightsVisibleChange = onTrafficLightsVisibleChange
        coordinator.leading = leading
        coordinator.isSuppressed = isSuppressed
        // The view may not be in a window yet on its first update.
        DispatchQueue.main.async { [weak view] in
            coordinator.window = view?.window
        }
    }

    static func dismantleNSView(_ view: NSView, coordinator: Coordinator) {
        coordinator.isSuppressed = false
        coordinator.window = nil
    }

    func makeCoordinator() -> Coordinator { Coordinator() }

    final class Coordinator {
        /// Gap between the traffic lights and the first toolbar platter in a macOS 26 window.
        private static let leadingGap: CGFloat = 17
        /// Starting horizontal inset used when sliding from the pinned top-left corner to the
        /// right of the traffic lights.
        private static let pinnedLeadingInset: CGFloat = 16
        /// Pointer proximity band (in points from the top edge) used to schedule follow-up checks
        /// while the full-screen title bar slides in or out.
        private static let fullScreenRevealBand: CGFloat = 96

        var isSuppressed = false {
            didSet {
                if isSuppressed != oldValue {
                    updateMouseMonitor()
                    apply()
                }
            }
        }

        var onTrafficLightsVisibleChange: ((Bool) -> Void)?

        var leading = AnyView(EmptyView()) {
            didSet { accessory?.rootView = leading }
        }

        weak var window: NSWindow? {
            didSet {
                guard window !== oldValue else { return }
                restore(animated: false)
                observeWindowUpdates()
                updateMouseMonitor()
                apply()
            }
        }

        private var hiddenViews: [NSView] = []
        private var accessory: NSHostingView<AnyView>?
        private var reportedTrafficLightsVisible: Bool?

        private var windowObservers: [NSObjectProtocol] = []
        private var titlebarObservers: [NSObjectProtocol] = []
        private var titlebarKVOObservations: [NSKeyValueObservation] = []
        private weak var observedTitlebarWindow: NSWindow?
        private weak var observedTitlebarView: NSView?
        private var mouseMonitor: Any?
        private var scheduledRechecks: [DispatchWorkItem] = []

        isolated deinit {
            clearWindowObservers()
            clearTitlebarObservers()
            removeMouseMonitor()
            cancelScheduledRechecks()
        }

        /// SwiftUI may rebuild the toolbar while suppressed; hide whatever it adds and track
        /// full-screen transitions so the close button follows the traffic lights cleanly.
        private func observeWindowUpdates() {
            clearWindowObservers()
            clearTitlebarObservers()
            guard let window else { return }

            let center = NotificationCenter.default
            let names: [Notification.Name] = [
                NSWindow.didUpdateNotification,
                NSWindow.didResizeNotification,
                NSWindow.willEnterFullScreenNotification,
                NSWindow.didEnterFullScreenNotification,
                NSWindow.willExitFullScreenNotification,
                NSWindow.didExitFullScreenNotification,
            ]
            for name in names {
                let observer = center.addObserver(forName: name, object: window, queue: .main) { [weak self] _ in
                    MainActor.assumeIsolated {
                        guard let self, self.isSuppressed else { return }
                        self.updateMouseMonitor()
                        self.apply()
                    }
                }
                windowObservers.append(observer)
            }
        }

        /// Observes the detached full-screen title bar window and container view so revealing or
        /// hiding the traffic lights in full screen updates the button placement immediately.
        private func observeTitlebarIfNeeded(titlebar: NSView, mainWindow: NSWindow) {
            let titlebarWindow = titlebar.window
            let detachedWindow = (titlebarWindow !== mainWindow) ? titlebarWindow : nil
            guard detachedWindow !== observedTitlebarWindow || titlebar !== observedTitlebarView else { return }

            clearTitlebarObservers()
            observedTitlebarWindow = detachedWindow
            observedTitlebarView = titlebar

            guard let detachedWindow else { return }

            let center = NotificationCenter.default
            let windowNames: [Notification.Name] = [
                NSWindow.didMoveNotification,
                NSWindow.didResizeNotification,
                NSWindow.didUpdateNotification,
                NSWindow.didChangeOcclusionStateNotification,
            ]
            for name in windowNames {
                let observer = center.addObserver(forName: name, object: detachedWindow, queue: .main) { [weak self] _ in
                    MainActor.assumeIsolated {
                        guard let self, self.isSuppressed else { return }
                        self.apply()
                    }
                }
                titlebarObservers.append(observer)
            }

            for trackedView in [titlebar, titlebar.superview].compactMap({ $0 }) {
                trackedView.postsFrameChangedNotifications = true
                let observer = center.addObserver(
                    forName: NSView.frameDidChangeNotification,
                    object: trackedView,
                    queue: .main
                ) { [weak self] _ in
                    MainActor.assumeIsolated {
                        guard let self, self.isSuppressed else { return }
                        self.apply()
                    }
                }
                titlebarObservers.append(observer)
            }

            titlebarKVOObservations.append(
                detachedWindow.observe(\.isVisible, options: [.new]) { [weak self] _, _ in
                    Task { @MainActor [weak self] in
                        guard let self, self.isSuppressed else { return }
                        self.apply()
                    }
                }
            )
            titlebarKVOObservations.append(
                detachedWindow.observe(\.alphaValue, options: [.new]) { [weak self] _, _ in
                    Task { @MainActor [weak self] in
                        guard let self, self.isSuppressed else { return }
                        self.apply()
                    }
                }
            )
        }

        private func updateMouseMonitor() {
            let shouldMonitor = isSuppressed && (window?.styleMask.contains(.fullScreen) == true)
            if shouldMonitor {
                guard mouseMonitor == nil else { return }
                mouseMonitor = NSEvent.addLocalMonitorForEvents(matching: [.mouseMoved, .mouseEntered, .mouseExited]) {
                    [weak self] event in
                    self?.handleFullScreenPointerEvent()
                    return event
                }
            } else {
                removeMouseMonitor()
                cancelScheduledRechecks()
            }
        }

        private func handleFullScreenPointerEvent() {
            guard isSuppressed,
                  let window,
                  window.styleMask.contains(.fullScreen) else { return }

            let pointer = NSEvent.mouseLocation
            let nearTopEdge = pointer.y >= window.frame.maxY - Self.fullScreenRevealBand
            if nearTopEdge || reportedTrafficLightsVisible == true {
                apply()
                scheduleFullScreenRechecks()
            }
        }

        /// Re-checks traffic light visibility after macOS finishes its full-screen title bar slide
        /// animation, in case the pointer stops moving before the reveal or hide completes.
        private func scheduleFullScreenRechecks() {
            cancelScheduledRechecks()
            for delay in [0.12, 0.35] {
                let item = DispatchWorkItem { [weak self] in
                    guard let self, self.isSuppressed else { return }
                    self.apply()
                }
                scheduledRechecks.append(item)
                DispatchQueue.main.asyncAfter(deadline: .now() + delay, execute: item)
            }
        }

        private func apply() {
            guard isSuppressed else {
                restore(animated: true)
                return
            }
            guard let window else { return }

            let windowButtons = [NSWindow.ButtonType.closeButton, .miniaturizeButton, .zoomButton]
                .compactMap { window.standardWindowButton($0) }
            let titlebar = windowButtons.first?.superview

            if let titlebar {
                observeTitlebarIfNeeded(titlebar: titlebar, mainWindow: window)
                for view in titlebar.subviews
                where !view.isHidden && view !== accessory && !windowButtons.contains(where: { $0 === view }) {
                    view.isHidden = true
                    hiddenViews.append(view)
                }
            }

            let visibleButtons = windowButtons.filter { !$0.isHidden && $0.alphaValue > 0.01 }
            let trafficLightsVisible =
                if let titlebar {
                    areTrafficLightsVisible(in: window, titlebar: titlebar, visibleButtons: visibleButtons)
                } else {
                    false
                }

            let transitionedFromPinned = (reportedTrafficLightsVisible == false && trafficLightsVisible)
            reportTrafficLightsVisible(trafficLightsVisible)

            if trafficLightsVisible, let titlebar {
                placeAccessory(
                    in: titlebar,
                    visibleButtons: visibleButtons,
                    slideFromPinned: transitionedFromPinned
                )
            } else {
                removeAccessoryImmediately()
            }
        }

        private func reportTrafficLightsVisible(_ isVisible: Bool) {
            guard reportedTrafficLightsVisible != isVisible else { return }
            reportedTrafficLightsVisible = isVisible
            let callback = onTrafficLightsVisibleChange
            DispatchQueue.main.async {
                callback?(isVisible)
            }
        }

        private func placeAccessory(
            in titlebar: NSView,
            visibleButtons: [NSButton],
            slideFromPinned: Bool
        ) {
            let isNewlyInserted: Bool
            let accessory: NSHostingView<AnyView>
            if let existing = self.accessory, existing.superview === titlebar {
                accessory = existing
                isNewlyInserted = false
            } else {
                self.accessory?.removeFromSuperview()
                accessory = NSHostingView(rootView: leading)
                accessory.safeAreaRegions = []
                accessory.alphaValue = slideFromPinned ? 1 : 0
                titlebar.addSubview(accessory)
                self.accessory = accessory
                isNewlyInserted = true
            }

            let size = accessory.fittingSize
            guard let first = visibleButtons.first else { return }
            let buttons = visibleButtons.dropFirst().reduce(first.frame) { $0.union($1.frame) }
            let targetFrame = CGRect(
                x: buttons.maxX + Self.leadingGap,
                y: (buttons.midY - size.height / 2).rounded(),
                width: size.width,
                height: size.height
            )

            if isNewlyInserted && slideFromPinned && !NSWorkspace.shared.accessibilityDisplayShouldReduceMotion {
                accessory.frame = CGRect(
                    x: Self.pinnedLeadingInset,
                    y: targetFrame.minY,
                    width: targetFrame.width,
                    height: targetFrame.height
                )
                NSAnimationContext.runAnimationGroup { context in
                    context.duration = 0.22
                    context.timingFunction = CAMediaTimingFunction(name: .easeInEaseOut)
                    accessory.animator().frame = targetFrame
                }
            } else {
                if accessory.frame != targetFrame {
                    accessory.frame = targetFrame
                }
                if isNewlyInserted {
                    NSAnimationContext.runAnimationGroup { context in
                        context.duration = 0.25
                        accessory.animator().alphaValue = 1
                    }
                }
            }
        }

        private func removeAccessoryImmediately() {
            guard let accessory else { return }
            self.accessory = nil
            accessory.removeFromSuperview()
        }

        private func areTrafficLightsVisible(
            in mainWindow: NSWindow,
            titlebar: NSView,
            visibleButtons: [NSButton]
        ) -> Bool {
            guard !visibleButtons.isEmpty,
                  let titlebarWindow = titlebar.window else {
                return false
            }

            // In normal windowed mode the titlebar is hosted inside the main window and the
            // traffic lights are always visible.
            if titlebarWindow === mainWindow {
                return true
            }

            // In full screen AppKit moves the titlebar into a detached overlay window that slides
            // down from above the top edge when hovered.
            guard titlebarWindow.isVisible,
                  titlebarWindow.alphaValue > 0.01,
                  !titlebar.isHiddenOrHasHiddenAncestor,
                  titlebar.alphaValue > 0.01 else {
                return false
            }

            let buttonsRectInTitlebar = visibleButtons.dropFirst().reduce(visibleButtons[0].frame) {
                $0.union($1.frame)
            }
            let buttonsRectInWindow = titlebar.convert(buttonsRectInTitlebar, to: nil)
            let buttonsRectOnScreen = titlebarWindow.convertToScreen(buttonsRectInWindow)
            let intersection = buttonsRectOnScreen.intersection(mainWindow.frame)
            return !intersection.isNull && intersection.width > 1 && intersection.height > 1
        }

        private func restore(animated: Bool) {
            hiddenViews.forEach { $0.isHidden = false }
            hiddenViews = []
            reportedTrafficLightsVisible = nil
            clearTitlebarObservers()
            removeMouseMonitor()
            cancelScheduledRechecks()

            guard let accessory else { return }
            self.accessory = nil
            guard animated else {
                accessory.removeFromSuperview()
                return
            }
            NSAnimationContext.runAnimationGroup { context in
                context.duration = 0.2
                accessory.animator().alphaValue = 0
            } completionHandler: {
                accessory.removeFromSuperview()
            }
        }

        private func clearWindowObservers() {
            let center = NotificationCenter.default
            windowObservers.forEach { center.removeObserver($0) }
            windowObservers = []
        }

        private func clearTitlebarObservers() {
            let center = NotificationCenter.default
            titlebarObservers.forEach { center.removeObserver($0) }
            titlebarObservers = []
            titlebarKVOObservations.forEach { $0.invalidate() }
            titlebarKVOObservations = []
            observedTitlebarWindow = nil
            observedTitlebarView = nil
        }

        private func removeMouseMonitor() {
            if let mouseMonitor {
                NSEvent.removeMonitor(mouseMonitor)
                self.mouseMonitor = nil
            }
        }

        private func cancelScheduledRechecks() {
            scheduledRechecks.forEach { $0.cancel() }
            scheduledRechecks = []
        }
    }
}
