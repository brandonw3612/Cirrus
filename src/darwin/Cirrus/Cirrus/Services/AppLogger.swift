import Foundation
import OSLog

/// Centralized `OSLog` loggers partitioned by subsystem category.
nonisolated enum AppLogger {
    private static let subsystem = Bundle.main.bundleIdentifier ?? "com.brandonw3612.Cirrus"

    static let app = Logger(subsystem: subsystem, category: "App")
    static let account = Logger(subsystem: subsystem, category: "Account")
    static let playback = Logger(subsystem: subsystem, category: "Playback")
    static let library = Logger(subsystem: subsystem, category: "Library")
    static let media = Logger(subsystem: subsystem, category: "Media")
    static let network = Logger(subsystem: subsystem, category: "Network")
    static let imageCache = Logger(subsystem: subsystem, category: "ImageCache")
    static let updates = Logger(subsystem: subsystem, category: "Updates")
}
