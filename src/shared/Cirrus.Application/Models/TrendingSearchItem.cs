namespace Cirrus.Application.Models;

/// <summary>
/// A trending search entry returned by NetEase Music.
/// </summary>
public sealed record TrendingSearchItem(
    string Keyword,
    string? ExtendedContent
);
