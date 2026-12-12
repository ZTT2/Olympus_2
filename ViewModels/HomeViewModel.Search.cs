using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Assistant;

namespace Olympus_2.ViewModels;

/// <summary>
/// The search box's timing (SHL-04): typing waits <see cref="SearchDelay"/> and the search runs off the UI thread, sites, units
/// and actions first and the Documents group when its read ends ("Searching documents…" until then). The index is built in the
/// background after sign-in and when the box gets focus. An empty box shows the Recent group: the last sites, units and tests
/// opened (<see cref="Places"/>). The shell's view switches this on (<see cref="UseSearchTimer"/>); without it (tests) the search
/// runs at once, as before.
/// </summary>
public partial class HomeViewModel
{
    /// <summary>How long the search waits after the last keystroke.</summary>
    public static readonly TimeSpan SearchDelay = TimeSpan.FromMilliseconds(150);

    private IDraftTimer? _searchTimer;
    private string? _waitingSearch;
    private int _searchRun;
    private bool _indexBuilding;

    /// <summary>The Documents group is still being read for the text typed (a "Searching documents…" line shows).</summary>
    [ObservableProperty] private bool _isSearchingDocuments;

    partial void OnIsSearchingDocumentsChanged(bool value) => OnPropertyChanged(nameof(HasNoSearchResults));

    /// <summary>The view's UI timer: from now on typing waits and searches in the background. A second timer is ignored.</summary>
    public void UseSearchTimer(IDraftTimer timer)
    {
        ArgumentNullException.ThrowIfNull(timer);
        if (_searchTimer is not null) return;
        _searchTimer = timer;
        timer.Tick += () =>
        {
            timer.Stop();
            _ = SearchInBackgroundAsync(_waitingSearch);
        };
    }

    /// <summary>
    /// Called first by <see cref="OnSearchTextChanged"/>: with the timer on, plain text waits for the pause (the results shown stay
    /// until the new ones arrive) and true is returned. A scanned label, an empty box or no timer search at once.
    /// </summary>
    private bool DeferSearch(string? value)
    {
        if (_searchTimer is null || string.IsNullOrWhiteSpace(value) || RecordLinks.Parse(value) is not null)
        {
            _searchRun++;
            IsSearchingDocuments = false;
            return false;
        }
        _waitingSearch = value;
        _searchRun++;
        _searchTimer.Start(SearchDelay);
        return true;
    }

    /// <summary>Searches the index, the actions and then the documents off the UI thread; a search overtaken by typing is dropped.</summary>
    private async Task SearchInBackgroundAsync(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text != SearchText) return;
        var run = ++_searchRun;
        var user = GlobalConfig.currentUser;
        var index = _searchIndex;
        if (index is null) BuildSearchIndexInBackground();
        IsSearchingDocuments = true;
        var found = await Loader.Heavy(() =>
        {
            var hits = index is null ? new List<SearchHit>() : GlobalSearch.Find(index, text, 12);
            return (Hits: hits, Actions: GlobalSearch.ScopedActions(index, text, user));
        });
        if (run != _searchRun) return;
        SearchResults.Clear();
        var asked = AddAskRow(text);
        foreach (var hit in found.Hits.Concat(found.Actions)) SearchResults.Add(hit);
        SelectedHit = SearchResults.FirstOrDefault();
        IsSearchOpen = true;
        OnPropertyChanged(nameof(HasNoSearchResults));

        var documents = await Loader.Heavy(() => GlobalSearch.ScopedDocuments(index, text, t => DocumentIndex.Hits(t, user)));
        if (run != _searchRun) return;
        // The Documents group sits between the records and the Actions group, as before.
        var at = asked + found.Hits.Count;
        foreach (var hit in documents) SearchResults.Insert(at++, hit);
        SelectedHit ??= SearchResults.FirstOrDefault();
        IsSearchingDocuments = false;
        OnPropertyChanged(nameof(HasNoSearchResults));
    }

    /// <summary>
    /// Builds the search index off the UI thread (after sign-in, on focus, when a search finds none yet). A text typed meanwhile is
    /// searched again in the new index. A build for an account that has since signed out is dropped.
    /// </summary>
    private void BuildSearchIndexInBackground()
    {
        if (_indexBuilding || GlobalConfig.currentUser is null or { IsTrainee: true }) return;
        _indexBuilding = true;
        var generation = _searchGeneration;
        _ = DocumentIndex.RefreshInBackground();
        _ = Loader.Heavy(GlobalSearch.BuildIndex).ContinueWith(task =>
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                _indexBuilding = false;
                if (generation != _searchGeneration) return;
                if (task.IsCompletedSuccessfully) _searchIndex = task.Result;
                else LogService.Warn("Search: the index could not be built", task.Exception);
                if (!string.IsNullOrWhiteSpace(SearchText)) _ = SearchInBackgroundAsync(SearchText);
            });
        }, TaskScheduler.Default);
    }

    /// <summary>After sign-in (the shell's start page is on screen): the index is built in the background when the timer is on.</summary>
    private void PrepareSearch()
    {
        if (_searchTimer is not null) BuildSearchIndexInBackground();
    }

    /// <summary>
    /// The box got focus: the index is read again (in the background with the timer, else at once as before), and an empty box shows
    /// the Recent group.
    /// </summary>
    public void OnSearchFocused()
    {
        if (_searchTimer is null) RefreshSearchIndex();
        else BuildSearchIndexInBackground();
        ShowRecent();
    }

    /// <summary>An empty box lists the Recent group: the last sites, units and tests opened by this account here.</summary>
    public void ShowRecent()
    {
        if (!string.IsNullOrWhiteSpace(SearchText) || GlobalConfig.currentUser is null or { IsTrainee: true }) return;
        var recent = Places.RecentHits();
        SearchResults.Clear();
        foreach (var hit in recent) SearchResults.Add(hit);
        SelectedHit = SearchResults.FirstOrDefault();
        IsSearchOpen = SearchResults.Count > 0;
    }
}

/// <summary>
/// Ask Olympus in the search box (SHL.20): a typed question gets an Ask row first in the results; opening it reads the question into
/// unit filters (the Claude API with a key on this computer, else the rules: <see cref="AskOlympusReader"/>) and lists the units from
/// the search index, with the filters read in the caption so the user can check them. Nothing is saved.
/// </summary>
public partial class HomeViewModel
{
    /// <summary>A question is being read (an "Asking Olympus…" line shows).</summary>
    [ObservableProperty] private bool _isAsking;

    partial void OnIsAskingChanged(bool value) => OnPropertyChanged(nameof(HasNoSearchResults));

    /// <summary>Adds the Ask row when the text reads like a question; returns how many rows were added (0 or 1).</summary>
    private int AddAskRow(string? text)
    {
        if (GlobalConfig.currentUser is { IsTrainee: true } || !AskOlympus.LooksLikeQuestion(text)) return 0;
        SearchResults.Add(AskOlympus.AskRow(text!, ClaudeClient.HasKey));
        return 1;
    }

    /// <summary>
    /// An Ask row was opened: its question is read and the units listed in the results (an Ask row that only tells opens nothing).
    /// False for any other result.
    /// </summary>
    private bool OpenAskRow(SearchHit hit)
    {
        if (hit.Kind != SearchHit.Ask) return false;
        if (hit.AskQuestion is { } question && !IsAsking) _ = AskAsync(question);
        return true;
    }

    /// <summary>Reads the question and shows its answer in the results (the search stays open).</summary>
    internal async Task AskAsync(string question)
    {
        if (_searchIndex is null) RefreshSearchIndex();
        if (_searchIndex is not { } index) return;
        var run = ++_searchRun;
        IsAsking = true;
        try
        {
            var (filter, note) = await AskOlympusReader.ReadAsync(question, index);
            if (run != _searchRun) return;
            SearchResults.Clear();
            foreach (var hit in AskOlympus.Answer(index, filter, note)) SearchResults.Add(hit);
            SelectedHit = SearchResults.FirstOrDefault(h => h.Kind != SearchHit.Ask) ?? SearchResults.FirstOrDefault();
            IsSearchOpen = true;
        }
        finally
        {
            IsAsking = false;
        }
    }
}
