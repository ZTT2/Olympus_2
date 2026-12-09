using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Library's search (RES-04, P6): typing applies after <see cref="FilterBarState.SearchDelay"/> (at once in tests, which have no
/// timer), each entry is searched through a prepared lower-case text (title, type, other names, report number, notes and every
/// specification value), and the matching runs off the UI thread. The last results stay on screen until the new ones arrive.
/// </summary>
public sealed partial class ResourceLibraryViewModel
{
    /// <summary>The debounce timer the running app supplies (<see cref="FilterBarState.TimerFactory"/>); null in tests.</summary>
    private IDraftTimer? _searchTimer;

    /// <summary>Each entry's searchable text, lower case, built the first time it is searched; cleared on <see cref="Refresh"/>.</summary>
    private readonly Dictionary<object, string> _searchIndex = new(ReferenceEqualityComparer.Instance);

    /// <summary>Counts searches, so an older search that finishes late leaves the newer results alone.</summary>
    private int _searchGeneration;

    /// <summary>Takes the debounce timer (the app's by default; a test passes its own).</summary>
    internal void StartSearchTimer(IDraftTimer? timer = null)
    {
        _searchTimer = timer ?? FilterBarState.TimerFactory?.Invoke();
        if (_searchTimer is null) return;
        var taken = _searchTimer;
        taken.Tick += () =>
        {
            taken.Stop();
            if (ReferenceEquals(taken, _searchTimer)) _ = RebuildResultsAsync();
        };
    }

    partial void OnSearchTextChanged(string value)
    {
        if (_searchTimer is null) RebuildResults();
        else _searchTimer.Start(FilterBarState.SearchDelay);
    }

    /// <summary>Searches now, on the UI thread (a load, a new scope or filter, and every search in tests).</summary>
    private void RebuildResults()
    {
        _searchTimer?.Stop();
        ++_searchGeneration;
        var text = SearchText.Trim();
        if (text.Length == 0)
        {
            ShowHits(text, Array.Empty<(ModalityResourcesViewModel, ResourceEntryKind, object)>());
            return;
        }
        var needle = text.ToLowerInvariant();
        ShowHits(text, Candidates().Where(c => c.Text.Contains(needle, StringComparison.Ordinal)).Select(c => (c.Tab, c.Kind, c.Item)).ToList());
    }

    /// <summary>The debounced search: matches on a pool thread, then shows the hits unless a newer search started meanwhile.</summary>
    internal async Task RebuildResultsAsync()
    {
        var generation = ++_searchGeneration;
        var text = SearchText.Trim();
        if (text.Length == 0)
        {
            ShowHits(text, Array.Empty<(ModalityResourcesViewModel, ResourceEntryKind, object)>());
            return;
        }
        var needle = text.ToLowerInvariant();
        var candidates = Candidates();
        var hits = await Task.Run(() => candidates.Where(c => c.Text.Contains(needle, StringComparison.Ordinal))
            .Select(c => (c.Tab, c.Kind, c.Item)).ToList()).ConfigureAwait(true);
        if (generation == _searchGeneration) ShowHits(text, hits);
    }

    /// <summary>Every entry in the scope and filters with its searchable text, read on the UI thread.</summary>
    private List<(ModalityResourcesViewModel Tab, ResourceEntryKind Kind, object Item, string Text)> Candidates() =>
        Categories.SelectMany(c => Entries(c.Tab).Select(e => (c.Tab, e.Kind, e.Item, IndexOf(e.Item)))).ToList();

    private void ShowHits(string text, IReadOnlyList<(ModalityResourcesViewModel Tab, ResourceEntryKind Kind, object Item)> hits)
    {
        if (text.Length == 0)
        {
            Results = Array.Empty<LibrarySearchResult>();
            ResultCountText = string.Empty;
            return;
        }
        Results = hits.Take(MaxResults).Select(h => new LibrarySearchResult(TitleOf(h.Item),
            $"{h.Tab.Name} › {(h.Kind == ResourceEntryKind.Component ? h.Tab.ComponentsHeading : ResourceArticleViewModel.GroupName(h.Kind))}",
            SnippetOf(h.Item), h.Kind, new RelayCommand(() => OpenEntry(h.Tab, h.Item)))).ToList();
        ResultCountText = (hits.Count > MaxResults
            ? $"The first {MaxResults} of {hits.Count} results for “{text}”"
            : $"{hits.Count.Plural("result")} for “{text}”") + (InScope(ResourceEntryKind.ReferenceModel) && Categories.Any(c => IsFiltered(c.Tab)) ? " · models filtered" : string.Empty);
    }

    private string IndexOf(object item)
    {
        if (_searchIndex.TryGetValue(item, out var text)) return text;
        text = SearchableText(item).ToLowerInvariant();
        _searchIndex[item] = text;
        return text;
    }

    /// <summary>What a search looks through, one field per line (so a match never spans two fields).</summary>
    internal static string SearchableText(object item) => string.Join('\n', SearchedFields(item).Where(s => !string.IsNullOrEmpty(s)));

    private static IEnumerable<string?> SearchedFields(object item) => item switch
    {
        ReferenceModel m => new[] { m.DisplayName, m.UnitType, m.Notes }.Concat(m.Values.Values),
        ReferenceComponent c => new[] { c.DisplayName, c.KindLabel, c.Notes }.Concat(c.Values.Values),
        ResourceItem r => new[] { r.Title, r.Publisher, r.Description, r.Year, r.SubType },
        _ => Array.Empty<string?>()
    };
}
