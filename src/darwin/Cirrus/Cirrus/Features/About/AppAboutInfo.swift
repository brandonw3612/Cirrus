import Foundation

struct OpenSourceReference: Identifiable, Hashable, Sendable {
    let name: String
    let url: URL

    var id: String { name }
}

enum AppAboutInfo {
    static let appName = "Cirrus"
    static var summary: String {
        String(localized: "A third-party client for NetEase Cloud Music.")
    }
    static var authorCreditMarkdown: String {
        String(localized: "A project by [@brandonw3612](https://github.com/brandonw3612). Made with love in the Netherlands.")
    }
    static let licenseName = "Apache-2.0"
    static var licenseNote: String {
        String(localized: "Licensed under the Apache License 2.0. Please obtain permission before commercial use.")
    }

    static let authorURL = URL(string: "https://github.com/brandonw3612")!
    static let repositoryURL = URL(string: "https://github.com/brandonw3612/Cirrus")!
    static let licenseURL = URL(string: "https://github.com/brandonw3612/Cirrus/blob/main/LICENSE")!

    static var shortVersion: String {
        Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? String(localized: "Unknown Version")
    }

    static var buildNumber: String {
        Bundle.main.object(forInfoDictionaryKey: "CFBundleVersion") as? String ?? String(localized: "Unknown Build")
    }

    static var versionDisplay: String {
        "\(shortVersion) (\(buildNumber))"
    }

    static let openSourceReferences: [OpenSourceReference] = [
        OpenSourceReference(
            name: "Binaryify/NeteaseCloudMusicApi",
            url: URL(string: "https://github.com/Binaryify/NeteaseCloudMusicApi")!
        ),
        OpenSourceReference(
            name: "brandonw3612/Copycat",
            url: URL(string: "https://github.com/brandonw3612/Copycat")!
        ),
        OpenSourceReference(
            name: "brandonw3612/DotSwift",
            url: URL(string: "https://github.com/brandonw3612/DotSwift")!
        ),
        OpenSourceReference(
            name: "dotnet/efcore",
            url: URL(string: "https://github.com/dotnet/efcore")!
        ),
        OpenSourceReference(
            name: "dotnet/roslyn",
            url: URL(string: "https://github.com/dotnet/roslyn")!
        ),
        OpenSourceReference(
            name: "dotnet/runtime",
            url: URL(string: "https://github.com/dotnet/runtime")!
        ),
        OpenSourceReference(
            name: "loresoft/Injectio",
            url: URL(string: "https://github.com/loresoft/Injectio")!
        ),
        OpenSourceReference(
            name: "LSXPrime/SoundFlow",
            url: URL(string: "https://github.com/LSXPrime/SoundFlow")!
        ),
        OpenSourceReference(
            name: "sparkle-project/Sparkle",
            url: URL(string: "https://github.com/sparkle-project/Sparkle")!
        ),
        OpenSourceReference(
            name: "Storyteller-Studios/LiteFM",
            url: URL(string: "https://github.com/Storyteller-Studios/LiteFM")!
        ),
    ]
}
