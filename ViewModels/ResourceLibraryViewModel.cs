using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>Which categories the Library's tree and search show.</summary>
public enum LibraryScope
{
    All,
    ReferenceModels,
    Components,
    Documents
}

/// <summary>One scope chip of the Library (All, Reference Models, Components, Documents); checking it sets the scope.</summary>
public sealed partial class LibraryScopeOption : ObservableObject
{
    private readonly ResourceLibraryViewModel _library;

    public LibraryScopeOption(ResourceLibraryViewModel library, LibraryScope scope, string label)
    {
        _library = library;
        Scope = scope;
        Label = label;
    }

    public LibraryScope Scope { get; }
    public string Label { get; }

    public bool IsChecked
    {
        get => _library.Scope == Scope;
        set
        {
            if (value) _library.Scope = Scope;
            else OnPropertyChanged();   // clicking the checked chip keeps it checked
        }
    }

    internal void Refresh() => OnPropertyChanged(nameof(IsChecked));
}

/// <summary>An entry under a category of the Library's tree; the current one is marked.</summary>
public sealed partial class LibraryLeaf : ObservableObject
{
    public LibraryLeaf(object item, string title, IRelayCommand open)
    {
        Item = item;
        Title = title;
        Open = open;
    }

    public object Item { get; }

    /// <summary>The name in the row: a model's without its manufacturer and product line (the nodes above say them).</summary>
    public string Title { get; }

    /// <summary>The full name, for the row's tooltip.</summary>
    public string FullName { get; init; } = string.Empty;

    public IRelayCommand Open { get; }

    /// <summary>How deep the row sits under its category: 1 under a manufacturer, 2 under a product line.</summary>
    public int Depth { get; set; }

    public bool IsDepth1 => Depth == 1;
    public bool IsDepth2 => Depth == 2;
    [ObservableProperty] private bool _isCurrent;
}

/// <summary>
/// A category under a resource tab in the tree: "Reference models", "X-ray detectors", "Documents". <see cref="Leaves"/> holds
/// every entry; <see cref="Rows"/> what the tree shows (for models: manufacturer and product line nodes and the open ones' models).
/// </summary>
public sealed record LibraryGroup(string Label, IReadOnlyList<LibraryLeaf> Leaves)
{
    public IReadOnlyList<object> Rows { get; init; } = Leaves;
}

/// <summary>A resource tab (modality group or General) in the Library's tree, with its count; its entries are built when it opens.</summary>
public sealed partial class LibraryCategory : ObservableObject
{
    public LibraryCategory(ModalityResourcesViewModel tab, IRelayCommand pick)
    {
        Tab = tab;
        Pick = pick;
    }

    public ModalityResourcesViewModel Tab { get; }
    public string Name => Tab.Name;
    public IRelayCommand Pick { get; }

    /// <summary>Its entries in the scope, after the reference model filters: models, components and documents together.</summary>
    [ObservableProperty] private int _count;

    /// <summary>What the count is made of: "X-Ray: 12 of 91 reference models, 3 X-ray detectors, 50 documents".</summary>
    [ObservableProperty] private string _countTip = string.Empty;

    [ObservableProperty] private bool _isExpanded;

    /// <summary>The tab is the one shown and no entry of it is open: its overview is on the right.</summary>
    [ObservableProperty] private bool _isCurrent;

    [ObservableProperty] private IReadOnlyList<LibraryGroup> _groups = Array.Empty<LibraryGroup>();
}

/// <summary>One search hit: what it is, where it is filed and a line of its text.</summary>
public sealed record LibrarySearchResult(string Title, string Path, string Snippet, ResourceEntryKind Kind, IRelayCommand Open)
{
    public bool IsModel => Kind == ResourceEntryKind.ReferenceModel;
    public bool IsComponent => Kind == ResourceEntryKind.Component;
    public bool IsResource => Kind == ResourceEntryKind.Resource;
}

/// <summary>An entry in a tab's overview: title, a line under it and, for a model or catalogue entry, how complete it is.</summary>
public sealed record LibraryOverviewEntry(string Title, string Subtitle, bool HasMeter, double Percent, IRelayCommand Open)
{
    /// <summary>The entry's completeness as an S5 pill (RES-06); null for a document.</summary>
    public EntryChip? Pill { get; init; }
}

/// <summary>
/// A heading of a tab's overview with its entries: "Reference models 87" ("17 of 87" when filtered). Its entries are in
/// <see cref="Sections"/>: one per manufacturer for models, one without a heading otherwise.
/// </summary>
public sealed record LibraryOverviewGroup(string Heading, int Count, IReadOnlyList<LibraryOverviewEntry> Entries)
{
    public string CountText { get; init; } = Count.ToString(System.Globalization.CultureInfo.CurrentCulture);
    public IReadOnlyList<LibraryOverviewSection> Sections { get; init; } = new[] { new LibraryOverviewSection(string.Empty, string.Empty, Entries) };

    /// <summary>Said when the filters hide every entry of the group.</summary>
    public string EmptyText { get; init; } = string.Empty;

    public bool HasEmptyText => EmptyText.Length > 0;

    /// <summary>Whether the group shows its entries (the overview starts folded; see <see cref="LibraryFold"/>).</summary>
    public LibraryFold Fold { get; init; } = new(true, _ => { });
}

/// <summary>
/// The Resources page's Library view (the detail-pane rule): a search box over every resource tab, scope chips, a tree of resource tabs and
/// their categories, and on the right the search results, the selected tab's overview or the reading view of the selected
/// entry. It keeps no selection of its own: the selected tab and its list's selection are the page's, shared with the
/// Simple view, so an entry stays selected when the view changes.
/// </summary>
public sealed partial class ResourceLibraryViewModel : ObservableObject
{
    /// <summary>The most search results listed; the count line says when there are more.</summary>
    public const int MaxResults = 100;

    private readonly ResourceViewModel _page;

    public ResourceLibraryViewModel(ResourceViewModel page)
    {
        _page = page;
        GroupChoice.Changed += OnGroupChanged;
        StartSearchTimer();
        Scopes = new[]
        {
            new LibraryScopeOption(this, LibraryScope.All, "All"),
            new LibraryScopeOption(this, LibraryScope.ReferenceModels, "Reference Models"),
            new LibraryScopeOption(this, LibraryScope.Components, "Components"),
            new LibraryScopeOption(this, LibraryScope.Documents, "Documents")
        };
        foreach (var tab in page.Tabs)
        {
            var category = new LibraryCategory(tab, new RelayCommand(() => PickCategory(tab)));
            Categories.Add(category);
            tab.LibraryModelFilter = m => PassesModelFilter(tab, m);
            tab.ClearLibraryFilters = () => ClearFiltersCommand.Execute(null);
            // A save or a delete in either view changes the lists; a reload replaces them and then calls Refresh.
            NotifyCollectionChangedEventHandler changed = (_, e) =>
            {
                if (e.Action != NotifyCollectionChangedAction.Reset) Refresh();
            };
            tab.Models.CollectionChanged += changed;
            tab.Components.CollectionChanged += changed;
            tab.Resources.CollectionChanged += changed;
        }
        WatchTree();
    }

    public IReadOnlyList<LibraryScopeOption> Scopes { get; }

    public List<LibraryCategory> Categories { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSearch), nameof(ShowResults), nameof(ShowArticle), nameof(ShowOverview))]
    private string _searchText = string.Empty;

    [ObservableProperty] private LibraryScope _scope = LibraryScope.All;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NoResults))]
    private IReadOnlyList<LibrarySearchResult> _results = Array.Empty<LibrarySearchResult>();

    [ObservableProperty] private string _resultCountText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OverviewIsEmpty))]
    private IReadOnlyList<LibraryOverviewGroup> _overview = Array.Empty<LibraryOverviewGroup>();

    public bool HasSearch => SearchText.Trim().Length > 0;
    public bool ShowResults => HasSearch;
    public bool NoResults => HasSearch && Results.Count == 0;
    public bool ShowArticle => !HasSearch && Article is not null;
    public bool ShowOverview => !HasSearch && Article is null;

    /// <summary>The tab shown on the right (its overview, or its selected entry).</summary>
    public ModalityResourcesViewModel? Tab => _page.SelectedTab;

    public ResourceArticleViewModel? Article => _page.SelectedTab?.Article;

    public string OverviewTitle => Tab?.Name ?? string.Empty;

    public string OverviewLede => Tab is null
        ? string.Empty
        : OverviewIsEmpty
            ? Scope == LibraryScope.All
                ? $"Nothing is filed under {Tab.Name} yet."
                : $"No {ScopeNoun} are filed under {Tab.Name} yet."
            : Tab.IsGeneral
                ? "Documents that are not about one modality. Pick one to read it, or search above."
                : $"Reference models, components and documents for {Tab.Name}. Pick one to read its spec sheet, or search above.";

    /// <summary>The tab has nothing in scope (not: the overview's filter box hides everything, which is <see cref="OverviewNoMatch"/>).</summary>
    public bool OverviewIsEmpty => Overview.Count == 0 && !HasOverviewFilter;

    /// <summary>The category the empty overview offers to create into: the scope's, else the tab's first list.</summary>
    private string? CreateView => Tab is not { } tab
        ? null
        : Scope switch
        {
            LibraryScope.ReferenceModels => tab.IsGeneral ? null : ResourceViewModel.ModelsView,
            LibraryScope.Components => tab.HasComponents ? tab.ComponentsViewLabel : null,
            LibraryScope.Documents => ResourceViewModel.ResourcesView,
            _ => tab.ViewOptions[0]
        };

    /// <summary>The empty overview's create button is offered (the scope names a list the tab has).</summary>
    public bool CanCreateFirst => CreateView is not null;

    public string OverviewCreateText => CreateView switch
    {
        ResourceViewModel.ModelsView => "Add Reference Model",
        ResourceViewModel.ResourcesView => "Add Document",
        null => string.Empty,
        _ => "Add Component"
    };

    private string ScopeNoun => Scope switch
    {
        LibraryScope.ReferenceModels => "reference models",
        LibraryScope.Components => "components",
        _ => "documents"
    };

    /// <summary>The reading view's trail: Library › X-Ray › Reference models.</summary>
    public string CrumbCategory => Article is { } a ? a.IsComponent ? Tab?.ComponentsHeading ?? a.GroupLabel : a.GroupLabel : string.Empty;

    /// <summary>The line under the search box: "X-Ray · 87 reference models · 2 X-ray detectors · 3 documents".</summary>
    public string CountsLine => Tab?.CountsLine ?? string.Empty;

    partial void OnScopeChanged(LibraryScope value)
    {
        foreach (var option in Scopes) option.Refresh();
        Refresh();
        OnPropertyChanged(nameof(ShowModelFilters));
    }

    /// <summary>Empties the search box: the overview or the reading view shows again.</summary>
    [RelayCommand]
    private void ClearSearch() => SearchText = string.Empty;

    /// <summary>The trail's "Library" and tab names: back to the tab's overview (clears the list's selection).</summary>
    [RelayCommand]
    private void ShowTabOverview()
    {
        SearchText = string.Empty;
        _page.SelectedTab?.ClearSelectionCommand.Execute(null);
    }

    /// <summary>The empty overview's button: the tab's create dialog for its first list (models, or documents on General).</summary>
    [RelayCommand]
    private void CreateFirst()
    {
        if (Tab is not { } tab || CreateView is not { } view) return;
        tab.SelectedView = view;
        tab.CreateCommand.Execute(null);
    }

    /// <summary>Builds the tree, the results and the overview again (after a load, a save, a delete or a new scope).</summary>
    public void Refresh()
    {
        _searchIndex.Clear();   // a load, save or delete replaces entries: index them again when searched
        ForgetStaleFilters();
        RebuildFilterOptions();
        foreach (var category in Categories)
        {
            Count(category);
            category.Groups = category.IsExpanded ? GroupsOf(category.Tab) : Array.Empty<LibraryGroup>();
        }
        RebuildResults();
        RebuildOverview();
        OnSelectionChanged();
    }

    /// <summary>The page's selected tab changed: open its node and show its overview or entry.</summary>
    internal void OnSelectedTabChanged()
    {
        RecallFilter();   // the new tab's own choice; the tab left keeps its own
        if (RebuildFilterOptions())
        {
            RefreshAfterFilter();   // a filter the new tab doesn't have went back to All
            return;
        }
        // The tree starts folded: a tab's node opens by itself only to show an open entry (OnSelectionChanged), or on a click.
        if (HasOverviewFilter) OverviewFilter = string.Empty;   // the filter box is for the tab it was typed on
        RebuildOverview();
        OnSelectionChanged();
    }

    /// <summary>The selected entry changed (in either view): mark it in the tree and show it.</summary>
    internal void OnSelectionChanged()
    {
        OnPropertyChanged(nameof(IsArticlePinned));
        OnPropertyChanged(nameof(PinText));
        OnPropertyChanged(nameof(IsDocumentArticle));
        RebuildUsedBy();
        RebuildArticleCollections();
        var current = Tab?.Article?.Item;
        // The tree starts folded; an open entry's tab node opens to show it.
        if (Tab is { } withEntry && current is not null && Categories.FirstOrDefault(c => c.Tab == withEntry) is { IsExpanded: false } closed)
        {
            closed.IsExpanded = true;
            closed.Groups = GroupsOf(withEntry);
        }
        if (Tab is { } shown && current is ReferenceModel model && RevealModel(shown, model) &&
            Categories.FirstOrDefault(c => c.Tab == shown) is { IsExpanded: true } open)
            open.Groups = GroupsOf(shown);
        foreach (var category in Categories)
        {
            category.IsCurrent = category.Tab == Tab && current is null;
            foreach (var leaf in category.Groups.SelectMany(g => g.Leaves))
                leaf.IsCurrent = ReferenceEquals(leaf.Item, current);
        }
        OnPropertyChanged(nameof(Tab));
        OnPropertyChanged(nameof(Article));
        OnPropertyChanged(nameof(ShowArticle));
        OnPropertyChanged(nameof(ShowOverview));
        OnPropertyChanged(nameof(CrumbCategory));
        OnPropertyChanged(nameof(CountsLine));
    }

    /// <summary>A tab in the tree: show its overview, or open and close it when its overview is already shown.</summary>
    private void PickCategory(ModalityResourcesViewModel tab)
    {
        var category = Categories.First(c => c.Tab == tab);
        if (tab == _page.SelectedTab && tab.Article is null && !HasSearch)
        {
            category.IsExpanded = !category.IsExpanded;
            category.Groups = category.IsExpanded ? GroupsOf(tab) : Array.Empty<LibraryGroup>();
            OnSelectionChanged();
            return;
        }

        SearchText = string.Empty;
        _page.SelectedTab = tab;
        tab.ClearSelectionCommand.Execute(null);
        category.IsExpanded = true;
        category.Groups = GroupsOf(tab);
        OnSelectionChanged();
    }

    /// <summary>Opens an entry: its tab, its list and its row (the reading view shows it); the search is closed.</summary>
    private void OpenEntry(ModalityResourcesViewModel tab, object item)
    {
        SearchText = string.Empty;
        _page.Open(tab, item);
        OnSelectionChanged();
    }

    /// <summary>Sets a tree node's count and the tooltip that says what it counts.</summary>
    private void Count(LibraryCategory category)
    {
        var tab = category.Tab;
        category.Count = Entries(tab).Count();
        var parts = new List<string>();
        if (InScope(ResourceEntryKind.ReferenceModel) && !tab.IsGeneral)
        {
            var shown = tab.Models.Count(m => PassesModelFilter(tab, m));
            parts.Add(shown == tab.Models.Count ? tab.Models.Count.Plural("reference model") : $"{shown} of {tab.Models.Count.Plural("reference model")}");
        }
        if (InScope(ResourceEntryKind.Component) && tab.HasComponents) parts.Add($"{tab.Components.Count} {tab.ComponentsHeading}");
        if (InScope(ResourceEntryKind.Resource)) parts.Add(tab.Resources.Count.Plural("document"));
        category.CountTip = $"{tab.Name}: {string.Join(", ", parts)}";
    }

    // ------------------------------------------------------------- building

    private bool InScope(ResourceEntryKind kind) => Scope switch
    {
        LibraryScope.ReferenceModels => kind == ResourceEntryKind.ReferenceModel,
        LibraryScope.Components => kind == ResourceEntryKind.Component,
        LibraryScope.Documents => kind == ResourceEntryKind.Resource,
        _ => true
    };

    /// <summary>The tab's entries in the current scope, models first, then components, then documents.</summary>
    private IEnumerable<(ResourceEntryKind Kind, object Item)> Entries(ModalityResourcesViewModel tab)
    {
        if (InScope(ResourceEntryKind.ReferenceModel))
            foreach (var m in tab.Models.Where(m => PassesModelFilter(tab, m))) yield return (ResourceEntryKind.ReferenceModel, m);
        if (InScope(ResourceEntryKind.Component))
            foreach (var c in tab.Components) yield return (ResourceEntryKind.Component, c);
        if (InScope(ResourceEntryKind.Resource))
            foreach (var r in tab.Resources) yield return (ResourceEntryKind.Resource, r);
    }

    private IReadOnlyList<LibraryGroup> GroupsOf(ModalityResourcesViewModel tab)
    {
        var current = tab.Article?.Item;
        LibraryLeaf Leaf(object item, string title) =>
            new(item, title, new RelayCommand(() => OpenEntry(tab, item))) { IsCurrent = ReferenceEquals(item, current), FullName = TitleOf(item) };

        var groups = new List<LibraryGroup>();
        if (InScope(ResourceEntryKind.ReferenceModel) && tab.Models.Count > 0)
        {
            var leaves = new List<LibraryLeaf>();
            var rows = ModelRows(tab, tab.Models.Where(m => PassesModelFilter(tab, m)), Leaf, leaves);
            if (leaves.Count > 0) groups.Add(new LibraryGroup("Reference models", leaves) { Rows = rows });
        }
        if (InScope(ResourceEntryKind.Component) && tab.Components.Count > 0)
            groups.Add(new LibraryGroup(tab.ComponentsHeading, tab.Components.OrderBy(c => c.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .Select(c => Leaf(c, TitleOf(c))).ToList()));
        if (InScope(ResourceEntryKind.Resource) && tab.Resources.Count > 0)
            groups.Add(new LibraryGroup("Documents", tab.Resources.OrderBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase)
                .Select(r => Leaf(r, TitleOf(r))).ToList()));
        return groups;
    }

    private void RebuildOverview()
    {
        OnPropertyChanged(nameof(OverviewTitle));
        RebuildTagsAndCollections();   // RES.03: the tag chips filter the documents below
        if (Tab is not { } tab)
        {
            Overview = Array.Empty<LibraryOverviewGroup>();
            OnPropertyChanged(nameof(NeedsSpecsCount));
            OnPropertyChanged(nameof(OverviewLede));
            return;
        }

        LibraryOverviewEntry Entry(object item, string subtitle, int filled, int total) => new(TitleOf(item), subtitle, total > 0,
            total == 0 ? 0 : Math.Round(100.0 * filled / total), new RelayCommand(() => OpenEntry(tab, item)))
        {
            Pill = item is ReferenceModel model ? ModelSpecStatus.TablePill(model) : ResourceArticleViewModel.FillChip(filled, total)
        };

        // A group's count says "n of m" while the filter box hides some of its entries; a group the filter box empties is left out.
        LibraryOverviewGroup? Group(string heading, int all, IReadOnlyList<LibraryOverviewEntry> entries) => entries.Count == 0 && HasOverviewFilter
            ? null
            : new LibraryOverviewGroup(heading, entries.Count, entries)
            {
                CountText = entries.Count == all ? entries.Count.ToString(System.Globalization.CultureInfo.CurrentCulture) : $"{entries.Count} of {all}",
                Fold = FoldFor(tab.Name, heading)
            };

        var groups = new List<LibraryOverviewGroup?>();
        if (InScope(ResourceEntryKind.ReferenceModel) && tab.Models.Count > 0)
            groups.Add(ModelOverview(tab, Entry));
        if (InScope(ResourceEntryKind.Component) && tab.Components.Count > 0)
            groups.Add(Group(tab.ComponentsHeading, tab.Components.Count, tab.Components
                .Where(PassesOverviewFilter)
                .OrderBy(c => c.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .Select(c =>
                {
                    var (filled, total) = ResourceArticleViewModel.CoreCounts(c);
                    return Entry(c, $"{c.KindLabel} · {filled} of {total} filled", filled, total);
                }).ToList()));
        if (InScope(ResourceEntryKind.Resource) && tab.Resources.Count > 0)
            groups.Add(Group("Documents", tab.Resources.Count, tab.Resources
                .Where(r => PassesOverviewFilter(r) && PassesHealth(r) && PassesTag(r))
                .OrderBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase)
                .Select(r => Entry(r, string.Join(" · ", new[] { r.SubType, r.Year, r.FileType }.Where(s => !string.IsNullOrWhiteSpace(s) && s != "—")), 0, 0))
                .ToList()));
        Overview = groups.OfType<LibraryOverviewGroup>().ToList();
        RebuildShelfAndHealth();
        OnPropertyChanged(nameof(IsArticlePinned));
        OnPropertyChanged(nameof(PinText));
        OnPropertyChanged(nameof(OverviewNoMatch));
        OnPropertyChanged(nameof(CanFoldOverview));
        OnPropertyChanged(nameof(NeedsSpecsCount));
        OnPropertyChanged(nameof(OverviewLede));
        OnPropertyChanged(nameof(OverviewCreateText));
        OnPropertyChanged(nameof(CanCreateFirst));
    }

    private static string TitleOf(object item) => item switch
    {
        ReferenceModel m => string.IsNullOrWhiteSpace(m.DisplayName) ? "(no make or model)" : m.DisplayName,
        ReferenceComponent c => string.IsNullOrWhiteSpace(c.DisplayName) ? "(no make or model)" : c.DisplayName,
        ResourceItem r => string.IsNullOrWhiteSpace(r.Title) ? r.FileName : r.Title.Trim(),
        _ => string.Empty
    };

    private string SnippetOf(object item) => item switch
    {
        ReferenceModel m => $"{(string.IsNullOrWhiteSpace(m.UnitType) ? m.Modality : m.UnitType)} · {m.Completeness} filled · " +
                            _page.Usage.CountOf(m) switch { 1 => "1 unit uses this model", var n => $"{n} units use this model" },
        ReferenceComponent c => $"{c.KindLabel} · {c.Completeness} filled",
        ResourceItem r => r.Description?.Trim() is { Length: > 0 } d ? d.Length > 160 ? d[..160].TrimEnd() + " …" : d : r.SourceLine,
        _ => string.Empty
    };
}
