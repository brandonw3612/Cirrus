using Cirrus.Application.Models;
using Cirrus.Application.Primitives;

namespace Cirrus.Application.Snapshots;

/// <summary>
/// Immutable snapshot representing the Search landing page (trending keywords, local search history, and live suggestions).
/// </summary>
public sealed record SearchSnapshot(
    bool IsLoading,
    TrendingSearchItem[] TrendingKeywords,
    string[] SearchHistory,
    string[] Suggestions,
    string? ErrorMessage
) : IPageSnapshot;
