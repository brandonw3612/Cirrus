import CirrusCore
import Foundation

extension Error {
    /// Returns a concise, user-facing description, unwrapping `DotSwiftError` messages when present.
    nonisolated var userFacingMessage: String {
        if let dotSwiftError = self as? DotSwiftError {
            return dotSwiftError.message
        }
        return localizedDescription
    }
}
