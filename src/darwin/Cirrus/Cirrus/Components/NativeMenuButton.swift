import AppKit
import SwiftUI

enum NativeMenuEntry {
    case item(
        title: String,
        systemImage: String? = nil,
        isDisabled: Bool = false,
        action: () -> Void
    )
    case submenu(
        title: String,
        systemImage: String? = nil,
        isDisabled: Bool = false,
        entries: [NativeMenuEntry]
    )
    case info(String)
    case share(
        title: String = String(localized: "Share"),
        systemImage: String = "square.and.arrow.up",
        url: URL,
        subject: String? = nil
    )
    case divider
}

/// A genuine regular SwiftUI `Button` that presents a native macOS `NSMenu` when clicked.
/// Because the trigger is a standard `Button` (not `NSPopUpButton`), `.buttonStyle(.glass)`,
/// `.buttonBorderShape(.circle)`, custom `ButtonStyle`s, and toolbar styling match sibling buttons exactly.
struct NativeMenuButton<Label: View>: View {
    let entries: () -> [NativeMenuEntry]
    @ViewBuilder var label: () -> Label

    @State private var anchorBox = AnchorViewBox()

    var body: some View {
        Button {
            NativeMenuPresenter.shared.present(
                entries: entries(),
                relativeTo: anchorBox.view
            )
        } label: {
            label()
                .background(MenuAnchorRepresentable(box: anchorBox))
        }
    }
}

/// Presents a native macOS `NSMenu` on right-click or Control-click so context menus
/// share `[NativeMenuEntry]` definitions and preserve visible item icons on macOS 27+.
///
/// Pass `isActive` (typically the view's hover state) so the AppKit `NSView` bridge is only
/// mounted while the pointer is over the view, avoiding persistent `NSView` overlays on every
/// item in large scrollable grids and lists.
extension View {
    func nativeContextMenu(
        isActive: Bool = true,
        entries: @escaping () -> [NativeMenuEntry]
    ) -> some View {
        overlay {
            if isActive {
                NativeContextMenuRepresentable(entries: entries)
                    .transition(.identity)
            }
        }
    }
}

// MARK: - Anchor, Context Menu Overlay & Presenter

private final class AnchorViewBox {
    weak var view: NSView?
}

private struct MenuAnchorRepresentable: NSViewRepresentable {
    let box: AnchorViewBox

    func makeNSView(context: Context) -> NSView {
        let view = PassthroughAnchorView()
        box.view = view
        return view
    }

    func updateNSView(_ nsView: NSView, context: Context) {
        box.view = nsView
    }
}

private final class PassthroughAnchorView: NSView {
    override func hitTest(_ point: NSPoint) -> NSView? {
        nil
    }
}

private struct NativeContextMenuRepresentable: NSViewRepresentable {
    let entries: () -> [NativeMenuEntry]

    func makeNSView(context: Context) -> NativeContextMenuView {
        NativeContextMenuView(entriesProvider: entries)
    }

    func updateNSView(_ nsView: NativeContextMenuView, context: Context) {
        nsView.entriesProvider = entries
    }
}

private final class NativeContextMenuView: NSView {
    var entriesProvider: () -> [NativeMenuEntry]

    init(entriesProvider: @escaping () -> [NativeMenuEntry]) {
        self.entriesProvider = entriesProvider
        super.init(frame: .zero)
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) {
        fatalError("init(coder:) has not been implemented")
    }

    override func hitTest(_ point: NSPoint) -> NSView? {
        guard !isHidden, alphaValue > 0 else { return nil }
        let localPoint = convert(point, from: superview)
        guard bounds.contains(localPoint) else { return nil }
        guard let event = NSApp.currentEvent else { return nil }
        let isContextClick = event.type == .rightMouseDown
            || (event.type == .leftMouseDown && event.modifierFlags.contains(.control))
        guard isContextClick else { return nil }
        return self
    }

    override func menu(for event: NSEvent) -> NSMenu? {
        NativeMenuPresenter.shared.makeMenu(entries: entriesProvider())
    }

    override func mouseDown(with event: NSEvent) {
        if event.modifierFlags.contains(.control), let menu = menu(for: event) {
            NSMenu.popUpContextMenu(menu, with: event, for: self)
            return
        }
        super.mouseDown(with: event)
    }

    override func isAccessibilityElement() -> Bool {
        false
    }
}

private final class MenuActionTarget: NSObject {
    private let handler: () -> Void

    init(_ handler: @escaping () -> Void) {
        self.handler = handler
    }

    @objc func invoke(_ sender: Any?) {
        handler()
    }
}

final class NativeMenuPresenter {
    static let shared = NativeMenuPresenter()

    private var retainedSessionObjects: [AnyObject] = []

    private init() {}

    func makeMenu(entries: [NativeMenuEntry]) -> NSMenu? {
        guard !entries.isEmpty else { return nil }

        var sessionObjects: [AnyObject] = []
        let menu = buildMenu(title: "", entries: entries, sessionObjects: &sessionObjects)

        // Retain targets and sharing pickers across menu tracking and sharing handoff.
        retainedSessionObjects = sessionObjects
        return menu
    }

    private func buildMenu(
        title: String,
        entries: [NativeMenuEntry],
        sessionObjects: inout [AnyObject]
    ) -> NSMenu {
        let menu = NSMenu(title: title)
        menu.autoenablesItems = false

        for entry in entries {
            switch entry {
            case .item(let title, let systemImage, let isDisabled, let action):
                let target = MenuActionTarget(action)
                sessionObjects.append(target)

                let item = NSMenuItem(
                    title: title,
                    action: #selector(MenuActionTarget.invoke(_:)),
                    keyEquivalent: ""
                )
                item.target = target
                item.isEnabled = !isDisabled
                if let systemImage,
                   let image = NSImage(systemSymbolName: systemImage, accessibilityDescription: title) {
                    item.image = image
                    if #available(macOS 27.0, *) {
                        item.preferredImageVisibility = .visible
                    }
                }
                menu.addItem(item)

            case .submenu(let title, let systemImage, let isDisabled, let children):
                let item = NSMenuItem(title: title, action: nil, keyEquivalent: "")
                item.submenu = buildMenu(title: title, entries: children, sessionObjects: &sessionObjects)
                item.isEnabled = !isDisabled && !children.isEmpty
                if let systemImage,
                   let image = NSImage(systemSymbolName: systemImage, accessibilityDescription: title) {
                    item.image = image
                    if #available(macOS 27.0, *) {
                        item.preferredImageVisibility = .visible
                    }
                }
                menu.addItem(item)

            case .info(let title):
                let item = NSMenuItem(title: title, action: nil, keyEquivalent: "")
                item.isEnabled = false
                menu.addItem(item)

            case .share(let title, let systemImage, let url, _):
                let picker = NSSharingServicePicker(items: [url])
                sessionObjects.append(picker)
                let shareItem = picker.standardShareMenuItem
                shareItem.title = title
                if let image = NSImage(systemSymbolName: systemImage, accessibilityDescription: title) {
                    shareItem.image = image
                    if #available(macOS 27.0, *) {
                        shareItem.preferredImageVisibility = .visible
                    }
                }
                menu.addItem(shareItem)

            case .divider:
                menu.addItem(.separator())
            }
        }

        return menu
    }

    func present(entries: [NativeMenuEntry], relativeTo anchorView: NSView?) {
        guard let menu = makeMenu(entries: entries) else { return }

        if let anchorView, anchorView.window != nil {
            let point = NSPoint(
                x: 0,
                y: anchorView.isFlipped ? anchorView.bounds.maxY + 6 : -6
            )
            menu.popUp(positioning: nil, at: point, in: anchorView)
        } else if let window = NSApp.keyWindow, let contentView = window.contentView {
            let windowPoint = NSApp.currentEvent?.locationInWindow
                ?? window.convertPoint(fromScreen: NSEvent.mouseLocation)
            let viewPoint = contentView.convert(windowPoint, from: nil)
            menu.popUp(positioning: nil, at: viewPoint, in: contentView)
        }
    }
}
