import AppKit
import Foundation

/// Centralized macOS pasteboard, browser handoff, and system share picker helpers.
enum PasteboardService {
    static func copy(_ string: String) {
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(string, forType: .string)
    }

    static func copy(_ url: URL) {
        copy(url.absoluteString)
    }

    static func openInBrowser(_ url: URL) {
        NSWorkspace.shared.open(url)
    }

    static func presentSharePicker(for url: URL) {
        guard let window = NSApp.keyWindow,
              let contentView = window.contentView else {
            return
        }
        let picker = NSSharingServicePicker(items: [url])
        let mouseLocation = NSEvent.mouseLocation
        let windowPoint = window.convertPoint(fromScreen: mouseLocation)
        let viewPoint = contentView.convert(windowPoint, from: nil)
        let anchorRect = NSRect(x: viewPoint.x, y: viewPoint.y, width: 1, height: 1)
        picker.show(relativeTo: anchorRect, of: contentView, preferredEdge: .minY)
    }
}
