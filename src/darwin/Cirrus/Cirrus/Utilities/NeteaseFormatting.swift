import Foundation

nonisolated enum NeteaseImageURL {
    /// Normalizes a NetEase image URL (upgrading HTTP to HTTPS for macOS ATS)
    /// and applies the square resize `param` query parameter.
    static func resized(_ rawURL: String?, size: Int) -> URL? {
        guard let rawURL else { return nil }
        let trimmed = rawURL.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return nil }

        let normalizedString = trimmed.hasPrefix("//") ? "https:\(trimmed)" : trimmed
        guard var components = URLComponents(string: normalizedString) else {
            return nil
        }

        if components.scheme?.lowercased() == "http" {
            components.scheme = "https"
        }

        var queryItems = components.queryItems ?? []
        queryItems.removeAll { $0.name == "param" }
        queryItems.append(URLQueryItem(name: "param", value: "\(size)y\(size)"))
        components.queryItems = queryItems
        return components.url
    }
}

enum CompactNumberFormatter {
    private static let units = ["", "K", "M", "B", "T"]

    /// Mirrors Windows `LargeNumberUnitConverter` (3 significant digits + K/M/B/T suffix).
    static func format(_ value: Int64) -> String {
        guard value >= 0 else { return "0" }
        var scaled = Double(value)
        var unitIndex = 0
        while scaled > 1000 {
            unitIndex += 1
            if unitIndex >= units.count {
                return "∞"
            }
            scaled /= 1000
        }
        if unitIndex == 0 {
            return "\(value)"
        }
        let formatted = String(format: "%.3g", scaled)
        return "\(formatted)\(units[unitIndex])"
    }
}

extension String {
    /// Collapses line breaks into single spaces, matching Windows `LineBreakRemovalConverter`.
    var collapsingLineBreaks: String {
        components(separatedBy: .newlines)
            .map { $0.trimmingCharacters(in: .whitespaces) }
            .filter { !$0.isEmpty }
            .joined(separator: " ")
    }
}

enum DurationFormatter {
    /// Formats a track duration in milliseconds as `M:SS` or `H:MM:SS`.
    static func trackDuration(milliseconds: Double) -> String {
        let totalSeconds = max(0, Int((milliseconds / 1000).rounded(.down)))
        let hours = totalSeconds / 3600
        let minutes = (totalSeconds % 3600) / 60
        let seconds = totalSeconds % 60
        if hours > 0 {
            return String(format: "%d:%02d:%02d", hours, minutes, seconds)
        }
        return String(format: "%d:%02d", minutes, seconds)
    }

    /// Formats a playlist's total duration in milliseconds in a localized macOS summary form.
    static func playlistSummary(milliseconds: Double) -> String {
        let totalSeconds = max(0, Int((milliseconds / 1000).rounded(.down)))
        let duration = Duration.seconds(totalSeconds)
        if totalSeconds >= 3600 {
            return duration.formatted(.units(allowed: [.hours, .minutes], width: .abbreviated))
        }
        if totalSeconds >= 60 {
            return duration.formatted(.units(allowed: [.minutes, .seconds], width: .abbreviated))
        }
        return duration.formatted(.units(allowed: [.seconds], width: .abbreviated))
    }
}

enum UnixDateFormatter {
    static func shortDate(milliseconds: Int64) -> String? {
        guard milliseconds > 0 else { return nil }
        let date = Date(timeIntervalSince1970: Double(milliseconds) / 1000.0)
        return date.formatted(date: .abbreviated, time: .omitted)
    }
}
