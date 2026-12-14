using System.Text.Json;
using System.Text.Json.Serialization;
using Cirrus.Application.Models;
using Cirrus.Application.Primitives;
using Cirrus.Application.Snapshots;
using Cirrus.Base.Services;
using Cirrus.Base.Services.Abstract;
using Cirrus.Network;

namespace Cirrus.Application.Sessions;

[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Default)]
[JsonSerializable(typeof(List<string>))]
internal partial class SearchHistoryJsonContext : JsonSerializerContext;

/// <summary>
/// Manages trending search keywords, persisted search history, and live keyword suggestions
/// for the Search page.
/// </summary>
public sealed class SearchSession : PageSession<SearchSnapshot>
{
    private const string HistoryPreferencePath = "Search/History";
    private const int MaxHistoryEntries = 30;

    private readonly List<TrendingSearchItem> _trendingKeywords = [];
    private readonly List<string> _searchHistory = [];
    private string[] _suggestions = [];
    private CancellationTokenSource? _suggestCts;

    private SearchSession() { }

    /// <summary>
    /// Creates a new search session.
    /// </summary>
    public static SearchSession Create() => new();

    protected override void OnCancelLoad()
    {
        CancellationTokenSource? suggestCts;
        lock (StateLock)
        {
            suggestCts = _suggestCts;
        }
        CancelSafely(suggestCts);
    }

    /// <summary>
    /// Loads local search history and remote trending keywords.
    /// </summary>
    protected override async Task LoadCoreAsync(CancellationToken cancellationToken)
    {
        var history = LoadHistoryFromPreferences();
        lock (StateLock)
        {
            _searchHistory.Clear();
            _searchHistory.AddRange(history);
        }
        PublishSnapshot();

        cancellationToken.ThrowIfCancellationRequested();

        var response = await Client.Search.GetTrendingKeywordsAsync().ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var trending = response.Entries
            .Where(static e => !string.IsNullOrWhiteSpace(e.Keyword))
            .Select(static e => new TrendingSearchItem(
                Keyword: e.Keyword.Trim(),
                ExtendedContent: string.IsNullOrWhiteSpace(e.ExtendedContent) ? null : e.ExtendedContent.Trim()
            ))
            .ToArray();

        lock (StateLock)
        {
            _trendingKeywords.Clear();
            _trendingKeywords.AddRange(trending);
        }
        PublishSnapshot();
    }

    /// <summary>
    /// Fetches keyword suggestions for <paramref name="keyword"/>, cancelling any earlier in-flight suggestion request.
    /// </summary>
    public async Task<string[]> SuggestKeywordsAsync(string keyword, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var trimmed = keyword?.Trim() ?? string.Empty;

        CancellationTokenSource? previousCts;
        if (trimmed.Length == 0)
        {
            lock (StateLock)
            {
                previousCts = _suggestCts;
                _suggestCts = null;
                _suggestions = [];
            }
            CancelSafely(previousCts);
            PublishSnapshot();
            return [];
        }

        var suggestCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        lock (StateLock)
        {
            previousCts = _suggestCts;
            _suggestCts = suggestCts;
        }
        CancelSafely(previousCts);

        var token = suggestCts.Token;
        try
        {
            var response = await Client.Search.SuggestKeywordsAsync(trimmed).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();

            var suggestions = response.Keywords
                .Where(static s => !string.IsNullOrWhiteSpace(s))
                .Select(static s => s.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            lock (StateLock)
            {
                if (!ReferenceEquals(_suggestCts, suggestCts))
                {
                    return _suggestions;
                }
                _suggestions = suggestions;
            }
            PublishSnapshot();
            return suggestions;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            return Snapshot.Suggestions;
        }
        catch
        {
            // Transient suggestion failures should not disrupt typing.
            return Snapshot.Suggestions;
        }
        finally
        {
            lock (StateLock)
            {
                if (ReferenceEquals(_suggestCts, suggestCts))
                {
                    _suggestCts = null;
                }
            }
            suggestCts.Dispose();
        }
    }

    /// <summary>
    /// Clears the current keyword suggestions without altering history or trending keywords.
    /// </summary>
    public void ClearSuggestions()
    {
        CancellationTokenSource? previousCts;
        bool changed;
        lock (StateLock)
        {
            previousCts = _suggestCts;
            _suggestCts = null;
            changed = _suggestions.Length > 0;
            _suggestions = [];
        }
        CancelSafely(previousCts);
        if (changed)
        {
            PublishSnapshot();
        }
    }

    /// <summary>
    /// Records a submitted search keyword at the front of the local search history and persists it.
    /// </summary>
    public void RecordSearchHistory(string keyword)
    {
        var trimmed = keyword?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return;
        }

        List<string> updated;
        lock (StateLock)
        {
            if (_searchHistory.Count == 0)
            {
                _searchHistory.AddRange(LoadHistoryFromPreferences());
            }

            _searchHistory.RemoveAll(existing => string.Equals(existing, trimmed, StringComparison.OrdinalIgnoreCase));
            _searchHistory.Insert(0, trimmed);
            if (_searchHistory.Count > MaxHistoryEntries)
            {
                _searchHistory.RemoveRange(MaxHistoryEntries, _searchHistory.Count - MaxHistoryEntries);
            }
            updated = [.. _searchHistory];
        }

        SaveHistoryToPreferences(updated);
        PublishSnapshot();
    }

    /// <summary>
    /// Removes a single entry from the local search history and persists the change.
    /// </summary>
    public void RemoveSearchHistoryItem(string keyword)
    {
        var trimmed = keyword?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return;
        }

        List<string>? updated = null;
        lock (StateLock)
        {
            if (_searchHistory.RemoveAll(existing => string.Equals(existing, trimmed, StringComparison.OrdinalIgnoreCase)) > 0)
            {
                updated = [.. _searchHistory];
            }
        }

        if (updated is null)
        {
            return;
        }

        if (updated.Count == 0)
        {
            ClearHistoryInPreferences();
        }
        else
        {
            SaveHistoryToPreferences(updated);
        }
        PublishSnapshot();
    }

    /// <summary>
    /// Clears all entries from the local search history.
    /// </summary>
    public void ClearSearchHistory()
    {
        bool hadItems;
        lock (StateLock)
        {
            hadItems = _searchHistory.Count > 0;
            _searchHistory.Clear();
        }

        ClearHistoryInPreferences();
        if (hadItems)
        {
            PublishSnapshot();
        }
    }

    private static List<string> LoadHistoryFromPreferences()
    {
        try
        {
            var prefService = ServicesProvider.GetService<IPreferenceAccessService>();
            if (prefService is null ||
                !prefService.TryGetValue(HistoryPreferencePath, out string? rawJson, isLarge: true) ||
                string.IsNullOrWhiteSpace(rawJson))
            {
                return [];
            }

            var items = JsonSerializer.Deserialize(rawJson, SearchHistoryJsonContext.Default.ListString);
            if (items is null)
            {
                return [];
            }

            return items
                .Where(static s => !string.IsNullOrWhiteSpace(s))
                .Select(static s => s.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(MaxHistoryEntries)
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    private static void SaveHistoryToPreferences(List<string> history)
    {
        try
        {
            var prefService = ServicesProvider.GetService<IPreferenceAccessService>();
            if (prefService is null)
            {
                return;
            }
            var rawJson = JsonSerializer.Serialize(history, SearchHistoryJsonContext.Default.ListString);
            prefService.SetValue(HistoryPreferencePath, rawJson, isLarge: true);
        }
        catch
        {
            // Ignore storage errors so search navigation still succeeds.
        }
    }

    private static void ClearHistoryInPreferences()
    {
        try
        {
            ServicesProvider.GetService<IPreferenceAccessService>()?.RemoveValue(HistoryPreferencePath, isLarge: true);
        }
        catch
        {
            // Ignored.
        }
    }

    protected override SearchSnapshot BuildSnapshotLocked() => new(
        IsLoading: IsLoading,
        TrendingKeywords: _trendingKeywords.ToArray(),
        SearchHistory: _searchHistory.ToArray(),
        Suggestions: _suggestions,
        ErrorMessage: ErrorMessage
    );

    private static void CancelSafely(CancellationTokenSource? cts)
    {
        if (cts is null) return;
        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Ignored.
        }
    }
}
