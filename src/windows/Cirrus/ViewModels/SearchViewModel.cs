using System.Collections.ObjectModel;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using Cirrus.Application.Models;
using Cirrus.Application.Sessions;
using Cirrus.Application.Snapshots;
using Cirrus.Extensions;
using Cirrus.Primitives;
using Cirrus.Views;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml.Controls;

namespace Cirrus.ViewModels;

/// <summary>
/// Search landing page (search box, trending keywords and search history), backed by <see cref="SearchSession"/>.
/// </summary>
/// <remarks>
/// The session keeps the search history in the preferences and fetches the suggestions; this page throttles the
/// typing that asks for them.
/// </remarks>
public sealed partial class SearchViewModel : SessionViewModel<SearchSession, SearchSnapshot>
{
    private Subject<string>? _suggestionQueryInput;
    private IDisposable? _suggestionQuerySubscription;

    public override string ViewIdentifier => "Search";

    /// <summary>
    /// The search box stays usable without trending keywords, so a failed load never leaves the page.
    /// </summary>
    public override bool HasContent => true;

    [ObservableProperty] public partial string SearchKeyword { get; set; } = string.Empty;

    [ObservableProperty] public partial string[] SearchSuggestions { get; private set; } = [];

    public ObservableCollection<TrendingSearchItem> TrendingKeywords { get; } = [];

    public ObservableCollection<string> SearchHistoryKeywords { get; } = [];

    [ObservableProperty] public partial bool HasTrendingKeywords { get; private set; }

    [ObservableProperty] public partial bool HasSearchHistory { get; private set; }

    protected override SearchSession CreateSession() => SearchSession.Create();

    protected override void ApplySnapshot(SearchSnapshot snapshot)
    {
        TrendingKeywords.SyncWith(snapshot.TrendingKeywords);
        SearchHistoryKeywords.SyncWith(snapshot.SearchHistory);
        HasTrendingKeywords = snapshot.TrendingKeywords.Length > 0;
        HasSearchHistory = snapshot.SearchHistory.Length > 0;
        SearchSuggestions = snapshot.Suggestions;
    }

    protected override void OnAllocated()
    {
        _suggestionQueryInput = new();
        _suggestionQuerySubscription = _suggestionQueryInput
            .Throttle(TimeSpan.FromMilliseconds(500))
            .ObserveOn(DispatcherQueue!)
            .Subscribe(keyword => _ = SuggestAsync(keyword));
    }

    protected override void OnRecycled()
    {
        _suggestionQuerySubscription?.Dispose();
        _suggestionQuerySubscription = null;
        _suggestionQueryInput?.Dispose();
        _suggestionQueryInput = null;
        Session.ClearSuggestions();
    }

    [RelayCommand]
    private void OnInputKeywordChanged(AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason is not AutoSuggestionBoxTextChangeReason.UserInput) return;
        _suggestionQueryInput?.OnNext(SearchKeyword.Trim());
    }

    [RelayCommand]
    private void OnSearchSuggestionChosen(AutoSuggestBoxSuggestionChosenEventArgs args) =>
        SearchKeyword = args.SelectedItem.ToString()?.Trim() ?? string.Empty;

    [RelayCommand]
    private void OnSearchQuerySubmitted() => NavigateToSearchResults(SearchKeyword);

    /// <summary>
    /// Records <paramref name="searchKeyword"/> in the search history and shows its results.
    /// </summary>
    [RelayCommand]
    private void NavigateToSearchResults(string searchKeyword)
    {
        if (searchKeyword.Trim() is not { Length: > 0 } keyword) return;
        Session.RecordSearchHistory(keyword);
        Session.ClearSuggestions();
        MainWindow.Current?.Navigate(typeof(SearchResultView), keyword);
    }

    [RelayCommand]
    private void RemoveSearchHistoryItem(string keyword) => Session.RemoveSearchHistoryItem(keyword);

    [RelayCommand]
    private void ClearSearchHistory() => Session.ClearSearchHistory();

    private async Task SuggestAsync(string keyword)
    {
        if (keyword.Length == 0)
        {
            Session.ClearSuggestions();
            return;
        }

        try
        {
            // The session drops an earlier request's result, and publishes the suggestions it keeps.
            await Session.SuggestKeywordsAsync(keyword);
        }
        catch
        {
            // Suggestions are optional: typing goes on without them.
        }
    }
}
