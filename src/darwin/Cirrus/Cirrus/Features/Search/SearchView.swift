import CirrusCore
import Foundation
import SwiftUI

struct SearchView: View {
    private static let horizontalInset: CGFloat = 32

    @Environment(AccountStore.self) private var accountStore

    @State private var viewModel: SearchViewModel
    @State private var searchText = ""

    var onSubmitSearch: ((String) -> Void)? = nil

    init(onSubmitSearch: ((String) -> Void)? = nil) {
        _viewModel = State(initialValue: SearchViewModel())
        self.onSubmitSearch = onSubmitSearch
    }

    #if DEBUG
    init(
        previewViewModel: SearchViewModel,
        onSubmitSearch: ((String) -> Void)? = nil
    ) {
        _viewModel = State(initialValue: previewViewModel)
        self.onSubmitSearch = onSubmitSearch
    }
    #endif

    var body: some View {
        Group {
            if !viewModel.snapshot.searchHistory.isEmpty || !viewModel.snapshot.trendingKeywords.isEmpty {
                contentScrollView
            } else if viewModel.snapshot.isLoading {
                loadingStateView
            } else if viewModel.snapshot.errorMessage != nil {
                errorStateView
            } else {
                emptyStateView
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .navigationTitle("Search")
        .searchable(
            text: $searchText,
            placement: .toolbarPrincipal,
            prompt: "Artists, albums, tracks, playlists…"
        )
        .searchSuggestions {
            ForEach(viewModel.snapshot.suggestions, id: \.self) { suggestion in
                Button {
                    submitKeyword(suggestion)
                } label: {
                    Label(suggestion, systemImage: "magnifyingglass")
                }
                .searchCompletion(suggestion)
            }
        }
        .onSubmit(of: .search) {
            submitKeyword(searchText)
        }
        .onChange(of: searchText) { _, newValue in
            viewModel.updateSuggestions(for: newValue)
        }
        .toolbar {
            if viewModel.snapshot.isLoading && (!viewModel.snapshot.trendingKeywords.isEmpty || !viewModel.snapshot.searchHistory.isEmpty) {
                ToolbarItem(placement: .primaryAction) {
                    ProgressView()
                        .controlSize(.small)
                        .frame(width: 24, height: 24)
                        .help("Refreshing trending searches…")
                }
                .sharedBackgroundVisibility(.hidden)
            }

            ToolbarItemGroup(placement: .primaryAction) {
                Button {
                    Task { await viewModel.refresh() }
                } label: {
                    Label("Refresh", systemImage: "arrow.clockwise")
                }
                .disabled(viewModel.snapshot.isLoading)
                .help("Refresh")
            }
        }
        .toastOverlay(message: viewModel.toastMessage)
        .task(id: accountStore.isCoreReady) {
            guard accountStore.isCoreReady,
                  ProcessInfo.processInfo.environment["XCODE_RUNNING_FOR_PREVIEWS"] != "1" else {
                return
            }
            await viewModel.loadIfNeeded()
        }
    }

    // MARK: - Content

    private var contentScrollView: some View {
        ScrollView(.vertical) {
            VStack(alignment: .leading, spacing: 32) {
                if !viewModel.snapshot.searchHistory.isEmpty {
                    recentSearchesSection
                }

                if !viewModel.snapshot.trendingKeywords.isEmpty {
                    trendingSection
                }
            }
            .padding(Self.horizontalInset)
            .padding(.bottom, 60)
        }
    }

    private var recentSearchesSection: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack(alignment: .firstTextBaseline) {
                Text("Recent Searches")
                    .font(.title2.weight(.semibold))
                    .foregroundStyle(.primary)

                Spacer()

                Button("Clear") {
                    withAnimation(.easeOut(duration: 0.18)) {
                        viewModel.clearHistory()
                    }
                }
                .buttonStyle(.plain)
                .font(.subheadline.weight(.medium))
                .foregroundStyle(.secondary)
            }

            WrappingChipLayout(horizontalSpacing: 8, verticalSpacing: 8) {
                ForEach(viewModel.snapshot.searchHistory, id: \.self) { keyword in
                    SearchHistoryChip(
                        keyword: keyword,
                        onSelect: { submitKeyword(keyword) },
                        onRemove: {
                            withAnimation(.easeOut(duration: 0.16)) {
                                viewModel.removeHistoryItem(keyword)
                            }
                        }
                    )
                }
            }
        }
    }

    private var trendingSection: some View {
        VStack(alignment: .leading, spacing: 14) {
            Text("Trending")
                .font(.title2.weight(.semibold))
                .foregroundStyle(.primary)

            WrappingChipLayout(horizontalSpacing: 8, verticalSpacing: 8) {
                ForEach(viewModel.snapshot.trendingKeywords, id: \.keyword) { item in
                    TrendingSearchChip(
                        item: item,
                        onSelect: { submitKeyword(item.keyword) }
                    )
                }
            }
        }
    }

    private func submitKeyword(_ raw: String) {
        let trimmed = raw.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return }
        searchText = trimmed
        viewModel.recordSearch(trimmed)
        onSubmitSearch?(trimmed)
    }

    // MARK: - States

    private var loadingStateView: some View {
        VStack(spacing: 12) {
            ProgressView()
                .controlSize(.regular)
            Text("Loading search…")
                .font(.subheadline)
                .foregroundStyle(.secondary)
        }
    }

    private var emptyStateView: some View {
        ContentUnavailableView(
            "Search Cirrus",
            systemImage: "magnifyingglass",
            description: Text("Use the search field in the toolbar to find artists, albums, tracks, and playlists.")
        )
    }

    private var errorStateView: some View {
        ContentUnavailableView {
            Label("Unable to Load Trending Searches", systemImage: "magnifyingglass")
        } description: {
            Text(viewModel.snapshot.errorMessage ?? String(localized: "Please check your network connection and try again."))
        } actions: {
            Button {
                Task { await viewModel.refresh() }
            } label: {
                Label("Try Again", systemImage: "arrow.clockwise")
                    .labelIconToTitleSpacing(4)
                    .font(.body)
                    .padding(4)
            }
            .buttonBorderShape(.capsule)
            .buttonStyle(.glassProminent)
        }
    }
}

// MARK: - Supporting Views

private struct SearchHistoryChip: View {
    let keyword: String
    let onSelect: () -> Void
    let onRemove: () -> Void

    @State private var isHovered = false

    var body: some View {
        HStack(spacing: 6) {
            Button(action: onSelect) {
                Text(keyword)
                    .font(.system(size: 13, weight: .medium))
                    .foregroundStyle(.primary)
                    .lineLimit(1)
            }
            .buttonStyle(.plain)

            if isHovered {
                Button(action: onRemove) {
                    Image(systemName: "xmark.circle.fill")
                        .font(.system(size: 12))
                        .foregroundStyle(.secondary)
                }
                .buttonStyle(.plain)
                .help("Remove from history")
                .transition(.scale(scale: 0.8).combined(with: .opacity))
            }
        }
        .padding(.horizontal, 12)
        .padding(.vertical, 6)
        .background(
            Capsule(style: .continuous)
                .fill(.primary.opacity(isHovered ? 0.09 : 0.055))
        )
        .overlay {
            Capsule(style: .continuous)
                .strokeBorder(.primary.opacity(isHovered ? 0.14 : 0.08), lineWidth: 0.75)
        }
        .onHover { hovering in
            withAnimation(.easeOut(duration: 0.14)) {
                isHovered = hovering
            }
        }
    }
}

private struct TrendingSearchChip: View {
    let item: TrendingSearchItem
    let onSelect: () -> Void

    @State private var isHovered = false

    var body: some View {
        Button(action: onSelect) {
            Text(item.keyword)
                .font(.system(size: 13, weight: .medium))
                .foregroundStyle(.primary)
                .lineLimit(1)
                .padding(.horizontal, 12)
                .padding(.vertical, 6)
                .background(
                    Capsule(style: .continuous)
                        .fill(.primary.opacity(isHovered ? 0.09 : 0.055))
                )
                .overlay {
                    Capsule(style: .continuous)
                        .strokeBorder(.primary.opacity(isHovered ? 0.14 : 0.08), lineWidth: 0.75)
                }
                .contentShape(Capsule(style: .continuous))
        }
        .buttonStyle(.plain)
        .help(item.extendedContent ?? item.keyword)
        .onHover { hovering in
            withAnimation(.easeOut(duration: 0.14)) {
                isHovered = hovering
            }
        }
    }
}

#if DEBUG
extension SearchSnapshot {
    static var previewSample: SearchSnapshot {
        SearchSnapshot(
            isLoading: false,
            trendingKeywords: [
                TrendingSearchItem(keyword: "Noah Kahan", extendedContent: "Stick Season deluxe edition"),
                TrendingSearchItem(keyword: "Bon Iver", extendedContent: "New single trending now"),
                TrendingSearchItem(keyword: "Jay Chou", extendedContent: "Classic live recordings"),
                TrendingSearchItem(keyword: "Phoebe Bridgers", extendedContent: nil),
                TrendingSearchItem(keyword: "Radiohead", extendedContent: "OK Computer anniversary"),
                TrendingSearchItem(keyword: "Yorushika", extendedContent: nil)
            ],
            searchHistory: ["Stick Season", "Bon Iver", "Late Night Drive", "Acoustic"],
            suggestions: [],
            errorMessage: nil
        )
    }
}

#Preview("Search") {
    NavigationStack {
        SearchView(previewViewModel: SearchViewModel(previewSnapshot: .previewSample))
    }
    .environment(AccountStore.preview(signedIn: true))
    .frame(width: 960, height: 680)
}
#endif
