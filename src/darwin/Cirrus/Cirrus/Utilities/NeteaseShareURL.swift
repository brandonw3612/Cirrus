import Foundation

/// Builds canonical NetEase Music share URLs, preferring bridge-resolved strings with web fallbacks.
nonisolated enum NeteaseShareURL {
    static func track(_ id: UInt64, resolved: String? = nil) -> URL? {
        resolve(resolved, fallback: "https://music.163.com/song?id=\(id)")
    }

    static func album(_ id: UInt64, resolved: String? = nil) -> URL? {
        resolve(resolved, fallback: "https://music.163.com/album?id=\(id)")
    }

    static func artist(_ id: UInt64, resolved: String? = nil) -> URL? {
        resolve(resolved, fallback: "https://music.163.com/artist?id=\(id)")
    }

    static func playlist(_ id: UInt64, resolved: String? = nil) -> URL? {
        resolve(resolved, fallback: "https://music.163.com/playlist?id=\(id)")
    }

    static func user(_ id: UInt64, resolved: String? = nil) -> URL? {
        resolve(resolved, fallback: "https://music.163.com/user?id=\(id)")
    }

    private static func resolve(_ resolved: String?, fallback: String) -> URL? {
        if let resolved, let url = URL(string: resolved) {
            return url
        }
        return URL(string: fallback)
    }
}
