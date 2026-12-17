import CirrusCore
import Foundation

enum LocalizationError: Error, LocalizedError, Sendable, Equatable {
    case emptyKey
    case missingKey(key: String, table: String?)

    var errorDescription: String? {
        switch self {
        case .emptyKey:
            return "Localization key cannot be empty."
        case let .missingKey(key, table):
            return "Missing localization key '\(key)' in table '\(table ?? "Localizable")'."
        }
    }
}

struct DarwinLocalizationService: LocalizationService {
    private static let missingSentinel = "__MISSING_LOCALIZATION_KEY_SENTINEL__"

    private let bundle: Bundle
    private let tableName: String?
    private let locale: Locale?

    init(
        bundle: Bundle = .main,
        tableName: String? = nil,
        locale: Locale? = nil
    ) {
        self.bundle = bundle
        self.tableName = tableName
        self.locale = locale
    }

    func localize(key: String) throws -> String {
        guard !key.isEmpty else {
            throw LocalizationError.emptyKey
        }

        let resolved = bundle.localizedString(
            forKey: key,
            value: Self.missingSentinel,
            table: tableName
        )

        guard resolved != Self.missingSentinel else {
            throw LocalizationError.missingKey(key: key, table: tableName)
        }

        if let locale {
            return String(
                localized: String.LocalizationValue(key),
                table: tableName,
                bundle: bundle,
                locale: locale
            )
        }

        return resolved
    }
}
