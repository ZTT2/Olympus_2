using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace Olympus_2.ViewModels;

/// <summary>
/// RES-02: the one filter bar (S2) under the header that both views share. It is a face on the filters the page already keeps, so
/// nothing filters twice: the search feeds the Library's indexed search and every tab's table filter; Kind is the Library's scope
/// (and, in Simple, picks the table); Manufacturer and Product line are the Library's per-tab choices (their menus follow the shown
/// tab); Needs specs is the Library's chip; Type is the Simple documents table's type. The Library/Simple switch is the bar's view
/// switch and the count sits at its end. A change on either side is copied to the other; <see cref="_syncingBar"/> stops the echo.
/// </summary>
public partial class ResourceViewModel
{
    public const string KindKey = "Kind", ManufacturerKey = "Manufacturer", ProductLineKey = "ProductLine", TypeKey = "Type",
        NeedsSpecsKey = "NeedsSpecs";

    public const string LibraryMode = "Library", SimpleMode = "Simple";

    private static readonly string[] KindOptions = { ModelsView, ComponentsView, ResourcesView };

    /// <summary>The bar's state (search, chips, count, Library/Simple switch).</summary>
    public FilterBarState Filters { get; } = new() { SearchKey = "Search" };

    /// <summary>True while the page's filters are copied into the bar (its events are not copied back).</summary>
    private bool _syncingBar;

    private ModalityResourcesViewModel? _watchedTab;

    /// <summary>Wires the bar to the page; called once the Library exists.</summary>
    private void InitFilterBar()
    {
        Filters.SetViewModes(LibraryMode, SimpleMode);
        Filters.Changed += (_, _) => ApplyBarToPage();
        Filters.PropertyChanged += OnBarPropertyChanged;
        Library.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ResourceLibraryViewModel.SearchText))
            {
                if (Filters.SearchText != Library.SearchText) Filters.SearchText = Library.SearchText;
                return;
            }
            if (e.PropertyName is nameof(ResourceLibraryViewModel.Scope) or nameof(ResourceLibraryViewModel.ManufacturerOptions)
                or nameof(ResourceLibraryViewModel.ProductLineOptions) or nameof(ResourceLibraryViewModel.SelectedManufacturer)
                or nameof(ResourceLibraryViewModel.SelectedProductLine) or nameof(ResourceLibraryViewModel.NeedsSpecs)
                or nameof(ResourceLibraryViewModel.NeedsSpecsCount) or nameof(ResourceLibraryViewModel.ShowModelFilters)
                or nameof(ResourceLibraryViewModel.ResultCountText))
                SyncBarFromPage();
        };
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(SelectedTab)) WatchTab(SelectedTab);
            if (e.PropertyName is nameof(IsLibraryView)) PushSearchToTables();
            if (e.PropertyName is nameof(SelectedTab) or nameof(IsLibraryView)) SyncBarFromPage();
        };
        WatchTab(SelectedTab);
        SyncBarFromPage();
    }

    /// <summary>
    /// The Simple view's tables take the bar's search; in the Library view they are left unfiltered, so a search there (which
    /// lists its results itself) does not filter away the entry the reading view shows.
    /// </summary>
    private void PushSearchToTables()
    {
        var text = IsSimpleView ? Filters.SearchText ?? string.Empty : string.Empty;
        foreach (var tab in Tabs)
            if (tab.FilterText != text) tab.FilterText = text;
    }

    private void WatchTab(ModalityResourcesViewModel? tab)
    {
        if (ReferenceEquals(tab, _watchedTab)) return;
        if (_watchedTab is not null) _watchedTab.PropertyChanged -= OnTabPropertyChanged;
        _watchedTab = tab;
        if (tab is not null) tab.PropertyChanged += OnTabPropertyChanged;
    }

    private void OnTabPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not ModalityResourcesViewModel tab) return;
        switch (e.PropertyName)
        {
            case nameof(ModalityResourcesViewModel.FilterText):
                // The table's own Clear Filter (its empty state) empties the one search.
                if (IsSimpleView && Filters.SearchText != tab.FilterText) Filters.SearchText = tab.FilterText;
                break;
            case nameof(ModalityResourcesViewModel.SelectedView):
                // A table picked in Simple while a Kind is chosen: the Kind follows (no Kind chosen: browsing tables narrows nothing).
                if (!_syncingBar && IsSimpleView && Filters.ValueOf(KindKey) is not null) Library.Scope = ScopeOf(tab);
                SyncBarFromPage();
                break;
            case nameof(ModalityResourcesViewModel.SubTypeFilter):
            case nameof(ModalityResourcesViewModel.Summary):
                SyncBarFromPage();
                break;
        }
    }

    private void OnBarPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FilterBarState.SearchText))
        {
            // Both searches debounce and index for themselves: hand them the text as typed.
            var text = Filters.SearchText ?? string.Empty;
            if (Library.SearchText != text) Library.SearchText = text;
            PushSearchToTables();
            return;
        }
        if (e.PropertyName == nameof(FilterBarState.ViewMode) && !_syncingBar && Filters.ViewMode is { } mode)
            IsLibraryView = mode == LibraryMode;
    }

    /// <summary>A chip, Clear all or the applied search changed on the bar: the page's filters take it.</summary>
    private void ApplyBarToPage()
    {
        if (_syncingBar) return;
        _syncingBar = true;
        try
        {
            var kind = Filters.ValueOf(KindKey);
            Library.Scope = kind switch
            {
                ModelsView => LibraryScope.ReferenceModels,
                ComponentsView => LibraryScope.Components,
                ResourcesView => LibraryScope.Documents,
                _ => LibraryScope.All
            };
            if (kind is not null && SelectedTab is { } shown) ShowKind(shown, kind);

            if (Filters.Chip(ManufacturerKey) is not null)
            {
                var manufacturer = Library.ManufacturerOptions.FirstOrDefault(o => !o.IsAll && o.Label == Filters.ValueOf(ManufacturerKey))
                                   ?? ResourceLibraryViewModel.AllManufacturers;
                if (!Equals(Library.SelectedManufacturer, manufacturer)) Library.SelectedManufacturer = manufacturer;
            }
            if (Filters.Chip(ProductLineKey) is not null)
            {
                var line = Library.ProductLineOptions.FirstOrDefault(o => !o.IsAll && o.Label == Filters.ValueOf(ProductLineKey))
                           ?? ResourceLibraryViewModel.AllProductLines;
                if (!Equals(Library.SelectedProductLine, line)) Library.SelectedProductLine = line;
            }
            if (Filters.Chip(NeedsSpecsKey) is not null) Library.NeedsSpecs = Filters.IsOn(NeedsSpecsKey);
            if (Filters.Chip(TypeKey) is not null && SelectedTab is { } tab)
                tab.SubTypeFilter = Filters.ValueOf(TypeKey) ?? ModalityResourcesViewModel.AllTypes;
        }
        finally
        {
            _syncingBar = false;
        }
        SyncBarFromPage();
    }

    /// <summary>Shows the table of <paramref name="kind"/> on <paramref name="tab"/> when the tab has one.</summary>
    private static void ShowKind(ModalityResourcesViewModel tab, string kind)
    {
        var view = kind switch
        {
            ModelsView when !tab.IsGeneral => ModelsView,
            ComponentsView when tab.HasComponents => tab.ComponentsViewLabel,
            ResourcesView => ResourcesView,
            _ => null
        };
        if (view is not null && tab.SelectedView != view) tab.SelectedView = view;
    }

    private static LibraryScope ScopeOf(ModalityResourcesViewModel tab) =>
        tab.IsModelsView ? LibraryScope.ReferenceModels : tab.IsComponentsView ? LibraryScope.Components : LibraryScope.Documents;

    /// <summary>Copies the page's filters into the bar: chips that apply now (a chosen one always stays), their values and the count.</summary>
    private void SyncBarFromPage()
    {
        if (_syncingBar) return;
        _syncingBar = true;
        try
        {
            Filters.ViewMode = IsLibraryView ? LibraryMode : SimpleMode;

            var kindChip = EnsureChoice(KindKey, "Kind", KindOptions, true);
            kindChip?.Choose(Library.Scope switch
            {
                LibraryScope.ReferenceModels => ModelsView,
                LibraryScope.Components => ComponentsView,
                LibraryScope.Documents => ResourcesView,
                _ => null
            });

            var modelFilters = Library.ShowModelFilters;
            var needs = EnsureToggle(NeedsSpecsKey, "Needs specs", modelFilters || Library.NeedsSpecs);
            if (needs is not null)
            {
                needs.Count = Library.NeedsSpecsCount;
                needs.IsActive = Library.NeedsSpecs;
            }

            SyncOptionChip(ManufacturerKey, "Manufacturer", Library.ManufacturerOptions, Library.SelectedManufacturer, modelFilters);
            SyncOptionChip(ProductLineKey, "Product line", Library.ProductLineOptions, Library.SelectedProductLine, modelFilters);

            var tab = SelectedTab;
            var showType = !IsLibraryView && tab is { IsResourcesView: true };
            var types = tab?.SubTypeFilterOptions.Where(t => t != ModalityResourcesViewModel.AllTypes).ToList() ?? new List<string>();
            var typeChip = EnsureChoice(TypeKey, "Type", types, showType && types.Count > 0);
            typeChip?.Choose(tab?.SubTypeFilter is { } type && type != ModalityResourcesViewModel.AllTypes ? type : null);

            Filters.ResultText = IsLibraryView
                ? Library.HasSearch ? Library.ResultCountText : tab?.CountsLine
                : tab?.Summary;
        }
        finally
        {
            _syncingBar = false;
        }
    }

    private void SyncOptionChip(string key, string label, IReadOnlyList<LibraryFilterOption> options, LibraryFilterOption? chosen, bool show)
    {
        var labels = options.Where(o => !o.IsAll).Select(o => o.Label).ToList();
        var picked = chosen is { IsAll: false } ? chosen.Label : null;
        var chip = EnsureChoice(key, label, labels, (show || picked is not null) && labels.Count > 0);
        chip?.Choose(picked);
    }

    /// <summary>The choice chip <paramref name="key"/> with exactly <paramref name="options"/>, added or replaced as needed; removed (null) when not shown.</summary>
    private FilterChip? EnsureChoice(string key, string label, IReadOnlyList<string> options, bool show)
    {
        var chip = Filters.Chip(key);
        if (!show || options.Count == 0)
        {
            if (chip is not null) Filters.Remove(chip);
            return null;
        }
        if (chip is not null && chip.Options.SequenceEqual(options)) return chip;
        // A new menu (another tab, or new counts): a new chip in the old one's place; the caller sets its value.
        var fresh = new FilterChip(key, label, options);
        var at = chip is null ? -1 : Filters.Chips.IndexOf(chip);
        Filters.Add(fresh);
        if (at >= 0 && Filters.Chips.IndexOf(fresh) is var now && now != at) Filters.Chips.Move(now, at);
        return fresh;
    }

    private FilterChip? EnsureToggle(string key, string label, bool show)
    {
        var chip = Filters.Chip(key);
        if (!show)
        {
            if (chip is not null) Filters.Remove(chip);
            return null;
        }
        return chip ?? Filters.AddToggle(key, label, FilterChip.Warn);
    }
}
