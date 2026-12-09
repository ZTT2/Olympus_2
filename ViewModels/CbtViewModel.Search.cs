using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Models.Cbt;

namespace Olympus_2.ViewModels;

/// <summary>
/// The CBT page's filter bar (CBT-02, CBT-04): the search with its "This section" scope chip and its Kind chip, then the Page/Cards
/// view switch. The search waits for typing to stop (the bar's own delay) and reads a plain-text index built once per read of the
/// library (on load and after a sync), so a key no longer turns every text's Markdown into plain text again.
/// </summary>
public sealed partial class CbtViewModel
{
    /// <summary>The filter bar's chip keys and view modes.</summary>
    public const string ThisSectionChip = "ThisSection", KindChip = "Kind", PageMode = "Page", CardsMode = "Cards";

    /// <summary>The Kind chip's choices, in the Add menu's order (sections are found by their title in any search).</summary>
    public static readonly IReadOnlyList<string> KindChoices =
        [CbtKinds.Text, CbtKinds.Video, CbtKinds.Audio, CbtKinds.Picture, CbtKinds.File, CbtKinds.Link, CbtKinds.Exercise];

    /// <summary>The search, the scope and kind chips and the view switch under the header.</summary>
    public FilterBarState Filters { get; } = new() { SearchKey = "Search" };

    /// <summary>Each item's searchable text (title, plain text, file name, web address), built once per read of the library.</summary>
    private IReadOnlyDictionary<int, string> _index = new Dictionary<int, string>();

    private void SetUpFilters()
    {
        Filters.AddToggle(ThisSectionChip, "This section");
        Filters.AddChoice(KindChip, "Kind", KindChoices.Select(CbtItemViewModel.KindLabelOf));
        Filters.SetViewModes(PageMode, CardsMode);
        Filters.ViewMode = IsCards ? CardsMode : PageMode;
        Filters.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FilterBarState.ViewMode)) IsCards = Filters.ViewMode == CardsMode;
        };
        Filters.Changed += (_, _) => RunSearch();
    }

    partial void OnIsCardsChanged(bool value)
    {
        CbtViewStore.SaveCards(value);
        Filters.ViewMode = value ? CardsMode : PageMode;
        if (value) InspectedRow?.LoadWhenSeen();
    }

    /// <summary>What is typed in the search box (the bar applies it once typing stops; at once in tests).</summary>
    public string? SearchText
    {
        get => Filters.SearchText;
        set => Filters.SearchText = value ?? string.Empty;
    }

    /// <summary>The kind the Kind chip keeps (a CbtKinds value), or null for every kind.</summary>
    private string? KindFilter => Filters.ValueOf(KindChip) is { } label ? KindChoices.FirstOrDefault(k => CbtItemViewModel.KindLabelOf(k) == label) : null;

    /// <summary>Results show in place of the page: words are searched, or a kind is chosen.</summary>
    public bool IsSearching => !string.IsNullOrWhiteSpace(Filters.Search) || KindFilter is not null;

    /// <summary>The start page's library cards and Recently viewed (hidden while results show).</summary>
    public bool ShowHome => IsHome && !IsSearching;

    [ObservableProperty] private string _searchSummary = string.Empty;

    /// <summary>Clears the search and the chips (the view switch stays).</summary>
    [RelayCommand]
    private void ClearSearch() => Filters.ClearAll();

    /// <summary>The plain-text index: one string per item, read once per load off the UI thread.</summary>
    internal static Dictionary<int, string> BuildIndex(IEnumerable<CbtNode> all) => all.ToDictionary(n => n.Id, n => string.Join(' ', n.Title,
        n.Kind == CbtKinds.Text && !n.IsTypst ? CbtMarkdown.PlainText(n.Body ?? string.Empty) : n.Body,
        n.FilePath is { } f ? Path.GetFileName(f) : null, n.Url));

    private void RunSearch()
    {
        foreach (var name in new[] { nameof(IsSearching), nameof(ShowPage), nameof(ShowCards), nameof(ShowAddBar), nameof(ShowEmptyState),
                     nameof(ShowEmptyReadOnly), nameof(ShowHome), nameof(ShowRecent) })
            OnPropertyChanged(name);
        var terms = Filters.Search.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var kind = KindFilter;
        if (!IsSearching)
        {
            SearchResults.ReplaceAll([]);
            SearchSummary = string.Empty;
            Filters.ResultText = null;
            return;
        }
        var byId = _all.ToDictionary(n => n.Id);
        var scope = Filters.IsOn(ThisSectionChip) && Library is not null ? ScopeIds() : null;
        var phrase = string.Join(' ', terms);
        var found = _all
            .Where(n => kind is null || n.Kind == kind)
            .Where(n => scope is null || scope.Contains(n.Id))
            .Where(n => terms.All(t => _index.TryGetValue(n.Id, out var text) && text.Contains(t, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(n => phrase.Length > 0 && n.Title.Contains(phrase, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(n => n.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        SearchResults.ReplaceAll(found.Take(MaxSearchResults).Select(n => ResultOf(n, byId)));
        SearchSummary = found.Count switch
        {
            0 => scope is null ? "Nothing matches. Try fewer or shorter words." : "Nothing matches in this section. Turn off This section to search both libraries.",
            > MaxSearchResults => $"The first {MaxSearchResults} of {found.Count} matches",
            _ => found.Count.Plural("match", "matches")
        };
        Filters.ResultText = found.Count.Plural("match", "matches");
    }

    /// <summary>The items under the page shown (the library's, at its top), for the "This section" chip.</summary>
    private HashSet<int> ScopeIds() => SectionId is { } id
        ? CbtLibrary.Subtree(_all, id).Select(n => n.Id).Where(n => n != id).ToHashSet()
        : _all.Where(n => n.Library == Library).Select(n => n.Id).ToHashSet();

    private CbtSearchResult ResultOf(CbtNode n, IReadOnlyDictionary<int, CbtNode> byId)
    {
        // The page that shows it: a section opens itself; an attachment shows on its text's page, an addendum on its block's page;
        // anything else on its section's page.
        var held = !n.IsSection && n.ParentId is { } holderId && byId.TryGetValue(holderId, out var h) && !h.IsSection ? h : null;
        var holder = held ?? n;
        int? page = n.IsSection ? n.Id : holder.ParentId;
        var where = new List<string> { n.Library };
        if (holder.ParentId is { } parent && byId.TryGetValue(parent, out var section)) where.AddRange(PathOf(section).Select(p => p.Title));
        if (held is not null) where.Add(held.Title);
        var kind = n.IsAttachment ? "Attached file" : held is not null ? $"Addendum · {CbtItemViewModel.KindLabelOf(n.Kind)}" : CbtItemViewModel.KindLabelOf(n.Kind);
        return new CbtSearchResult(n.Title, string.Join(" › ", where), kind, CbtItemViewModel.IconOf(n), n.Library, page);
    }

    [RelayCommand]
    private void OpenSearchResult(CbtSearchResult? result)
    {
        if (result is null) return;
        Filters.ClearAll();
        Navigate(result.Library, result.SectionId);
    }
}
