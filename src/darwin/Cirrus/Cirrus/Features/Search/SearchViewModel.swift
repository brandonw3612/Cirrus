import CirrusCore
import Foundation
import Observation

@Observable
final class SearchViewModel {
    private(set) var snapshot: SearchSnapshot

    let isPreview: Bool

    @ObservationIgnored private let toast = ToastController()
    @ObservationIgnored private var session: SearchSession?
    @ObservationIgnored private var observationTask: Task<Void, Never>?
    @ObservationIgnored private var suggestTask: Task<Void, Never>?
    @ObservationIgnored private var hasLoadedOnce = false

    var toastMessage: String? {
        toast.message
    }

    init() {
        self.isPreview = false
        self.snapshot = SearchSnapshot(
            isLoading: false,
            trendingKeywords: [],
            searchHistory: [],
            suggestions: [],
            errorMessage: nil
        )
    }

    init(previewSnapshot: SearchSnapshot) {
        self.isPreview = true
        self.snapshot = previewSnapshot
    }

    isolated deinit {
        observationTask?.cancel()
        suggestTask?.cancel()
        try? session?.cancelLoad()
    }

    func loadIfNeeded() async {
        guard !isPreview, !hasLoadedOnce else { return }
        hasLoadedOnce = true
        await load()
    }

    func refresh() async {
        guard !isPreview else { return }
        await load()
    }

    func updateSuggestions(for query: String) {
        guard !isPreview else { return }
        suggestTask?.cancel()
        let trimmed = query.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else {
            try? session?.clearSuggestions()
            return
        }

        suggestTask = Task { [weak self] in
            try? await Task.sleep(for: .milliseconds(300))
            guard !Task.isCancelled, let self else { return }
            do {
                let activeSession = try self.ensureSession()
                _ = try await activeSession.suggestKeywords(keyword: trimmed)
            } catch is CancellationError {
                // Ignored.
            } catch {
                // Suggestion errors are non-fatal.
            }
        }
    }

    func recordSearch(_ keyword: String) {
        guard !isPreview else { return }
        let trimmed = keyword.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return }
        do {
            let activeSession = try ensureSession()
            try activeSession.recordSearchHistory(keyword: trimmed)
        } catch {
            // Ignored.
        }
    }

    func removeHistoryItem(_ keyword: String) {
        guard !isPreview else { return }
        do {
            let activeSession = try ensureSession()
            try activeSession.removeSearchHistoryItem(keyword: keyword)
        } catch {
            toast.show(error.userFacingMessage)
        }
    }

    func clearHistory() {
        guard !isPreview else { return }
        do {
            let activeSession = try ensureSession()
            try activeSession.clearSearchHistory()
        } catch {
            toast.show(error.userFacingMessage)
        }
    }

    private func load() async {
        do {
            let activeSession = try ensureSession()
            let updated = try await activeSession.load()
            snapshot = updated
        } catch is CancellationError {
            // Ignored.
        } catch {
            let message = error.userFacingMessage
            if snapshot.trendingKeywords.isEmpty && snapshot.searchHistory.isEmpty {
                snapshot = SearchSnapshot(
                    isLoading: false,
                    trendingKeywords: snapshot.trendingKeywords,
                    searchHistory: snapshot.searchHistory,
                    suggestions: snapshot.suggestions,
                    errorMessage: message
                )
            } else {
                toast.show(message)
            }
        }
    }

    private func ensureSession() throws -> SearchSession {
        if let session {
            return session
        }
        let created = try SearchSession.create()
        session = created
        startObserving(created)
        return created
    }

    private func startObserving(_ session: SearchSession) {
        observationTask?.cancel()
        let stream = session.snapshotChanged(bufferingPolicy: .bufferingNewest(1))
        observationTask = Task { [weak self] in
            do {
                for try await updated in stream {
                    guard !Task.isCancelled else { break }
                    self?.snapshot = updated
                }
            } catch {
                // Ignore stream cancellation / termination.
            }
        }
    }
}
