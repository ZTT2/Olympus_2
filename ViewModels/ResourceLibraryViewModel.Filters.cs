using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// A manufacturer or product line node of the Library's tree, with its count; a click opens or closes it. Built again when
/// the tree changes, so it holds no state of its own (the open nodes are the library's).
/// </summary>
public sealed class LibraryBranch
{
    public LibraryBranch(string label, int count, bool isExpanded, int depth, IRelayCommand toggle)
    {
        Label = label;
        Count = count;
        IsExpanded = isExpanded;
        Depth = depth;
        Toggle = toggle;
    }

    public string Label { get; }
    public int Count { get; }
    public bool IsExpanded { get; }
    public int Depth { get; }
    public bool IsDepth1 => Depth == 1;
    public IRelayCommand Toggle { get; }
    public string ToolTip => IsExpanded ? $"Close {Label}" : $"Show the {Count.Plural("reference model")} of {Label}";
}

/// <summary>One choice of the Library's Manufacturer or Product Line drop-down: "GE (40)"; no brand and no line is "All".</summary>
public sealed record LibraryFilterOption(string? Manufacturer, string? LineKey, string Label)
{
    public bool IsAll => Manufacturer is null && LineKey is null;
    public override string ToString() => Label;
}

/// <summary>A part of an overview group under its own heading: the models of one manufacturer ("GE 40").</summary>
public sealed record LibraryOverviewSection(string Heading, string CountText, IReadOnlyList<LibraryOverviewEntry> Entries)
{
    public bool HasHeading => Heading.Length > 0;

    /// <summary>The entries as shown: under a product line's heading (two or more models), or alone.</summary>
    public IReadOnlyList<LibraryOverviewLine> Lines { get; init; } = new[] { new LibraryOverviewLine(string.Empty, string.Empty, Entries) };

    /// <summary>Whether a headed section shows its entries; a section without a heading always shows them when its group is open.</summary>
    public LibraryFold Fold { get; init; } = new(true, _ => { });
}

/// <summary>A product line of a manufacturer's section in the overview ("Revolution 16") with its models, or a lone model without a heading.</summary>
public sealed record LibraryOverviewLine(string Heading, string CountText, IReadOnlyList<LibraryOverviewEntry> Entries)
{
    public bool HasHeading => Heading.Length > 0;
}

/// <summary>The Library's Manufacturer and Product Line filters and the reference models' branch of the tree.</summary>
public sealed partial class ResourceLibraryViewModel
{
    public static readonly LibraryFilterOption AllManufacturers = new(null, null, "All manufacturers");
    public static readonly LibraryFilterOption AllProductLines = new(null, null, "All product lines");

    /// <summary>The tree's open manufacturer and product line nodes, by tab, brand and line (this session only).</summary>
    private readonly HashSet<string> _openNodes = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Each tab's own Manufacturer and Product Line choice, by tab name: a filter narrows only the tab it was chosen on, and
    /// that tab gets it back when it shows again. The shown tab's choice is also in the two Selected properties.
    /// </summary>
    private readonly Dictionary<string, (LibraryFilterOption Manufacturer, LibraryFilterOption ProductLine)> _tabFilters =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>True while the drop-downs' lists are replaced, so the selections they push back are ignored.</summary>
    private bool _buildingFilters;

    [ObservableProperty] private IReadOnlyList<LibraryFilterOption> _manufacturerOptions = new[] { AllManufacturers };
    [ObservableProperty] private IReadOnlyList<LibraryFilterOption> _productLineOptions = new[] { AllProductLines };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasModelFilter))]
    private LibraryFilterOption? _selectedManufacturer = AllManufacturers;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasModelFilter))]
    private LibraryFilterOption? _selectedProductLine = AllProductLines;

    /// <summary>A manufacturer or a product line is chosen on the shown tab: its tree branch, its overview and its search hits show only those models.</summary>
    public bool HasModelFilter => SelectedManufacturer is { IsAll: false } || SelectedProductLine is { IsAll: false } || HasSiteFilter || NeedsSpecs || HealthFilter is not null;

    /// <summary>The drop-downs show: the tab lists reference models and the scope takes them.</summary>
    public bool ShowModelFilters => Tab is { IsGeneral: false } tab && InScope(ResourceEntryKind.ReferenceModel) && tab.Models.Count > 0;

    partial void OnSelectedManufacturerChanged(LibraryFilterOption? value)
    {
        if (_buildingFilters) return;
        RebuildFilterOptions();
        RefreshAfterFilter();
    }

    partial void OnSelectedProductLineChanged(LibraryFilterOption? value)
    {
        if (_buildingFilters) return;
        RememberFilter();
        RefreshAfterFilter();
    }

    /// <summary>Shows every model of the shown tab again (both drop-downs back to All).</summary>
    [RelayCommand]
    private void ClearFilters()
    {
        _buildingFilters = true;
        SelectedManufacturer = AllManufacturers;
        SelectedProductLine = AllProductLines;
        SelectedSite = AllSites;
        GroupChoice.Clear();
        NeedsSpecs = false;
        HealthFilter = null;
        _buildingFilters = false;
        RebuildFilterOptions();
        RefreshAfterFilter();
    }

    /// <summary>The tab's own Manufacturer and Product Line choice: the drop-downs' for the shown tab, the remembered one otherwise.</summary>
    private (LibraryFilterOption Manufacturer, LibraryFilterOption ProductLine) FilterOf(ModalityResourcesViewModel tab) =>
        tab == Tab ? (SelectedManufacturer ?? AllManufacturers, SelectedProductLine ?? AllProductLines)
        : _tabFilters.TryGetValue(tab.Name, out var chosen) ? chosen : (AllManufacturers, AllProductLines);

    /// <summary>True when the tab's models are narrowed: its own Manufacturer or Product Line choice, or the Site filter.</summary>
    private bool IsFiltered(ModalityResourcesViewModel tab)
    {
        var (manufacturer, line) = FilterOf(tab);
        return !manufacturer.IsAll || !line.IsAll || HasSiteFilter || NeedsSpecs || HealthFilter is not null;
    }

    /// <summary>True when the tab has a Manufacturer or Product Line choice of its own.</summary>
    private bool HasMakeFilter(ModalityResourcesViewModel tab)
    {
        var (manufacturer, line) = FilterOf(tab);
        return !manufacturer.IsAll || !line.IsAll;
    }

    /// <summary>Keeps the drop-downs' choice as the shown tab's own (All on both forgets it).</summary>
    private void RememberFilter()
    {
        if (Tab is not { } tab) return;
        var (manufacturer, line) = (SelectedManufacturer ?? AllManufacturers, SelectedProductLine ?? AllProductLines);
        if (manufacturer.IsAll && line.IsAll) _tabFilters.Remove(tab.Name);
        else _tabFilters[tab.Name] = (manufacturer, line);
    }

    /// <summary>Puts the shown tab's remembered choice (or All) in the drop-downs, before their lists are built for it.</summary>
    private void RecallFilter()
    {
        var (manufacturer, line) = Tab is { } tab && _tabFilters.TryGetValue(tab.Name, out var chosen) ? chosen : (AllManufacturers, AllProductLines);
        _buildingFilters = true;
        try
        {
            SelectedManufacturer = manufacturer;
            SelectedProductLine = line;
        }
        finally
        {
            _buildingFilters = false;
        }
    }

    /// <summary>
    /// Forgets a hidden tab's choice that no longer matches any of its models (a model was renamed or deleted), so no tab
    /// is emptied by a filter nobody can see. <see cref="RebuildFilterOptions"/> checks the shown tab's choice.
    /// </summary>
    private void ForgetStaleFilters()
    {
        foreach (var tab in Categories.Select(c => c.Tab).Where(t => t != Tab && HasMakeFilter(t)).ToList())
            if (!tab.Models.Any(m => PassesMakeFilter(tab, m))) _tabFilters.Remove(tab.Name);
    }

    /// <summary>True when the model passes the Site filter and its tab's own Manufacturer and Product Line choice.</summary>
    internal bool PassesModelFilter(ModalityResourcesViewModel tab, ReferenceModel model) =>
        PassesSiteFilter(model) && PassesMakeFilter(tab, model) && PassesNeedsSpecs(model) && PassesHealth(model);

    /// <summary>True when the model passes its tab's own Manufacturer and Product Line choice.</summary>
    private bool PassesMakeFilter(ModalityResourcesViewModel tab, ReferenceModel model)
    {
        var (manufacturerChoice, lineChoice) = FilterOf(tab);
        var brand = ProductLines.Manufacturer(model.Make);
        if (manufacturerChoice is { Manufacturer: { } b } && !string.Equals(b, brand, StringComparison.OrdinalIgnoreCase)) return false;
        if (lineChoice is { Manufacturer: { } lb, LineKey: { } line } &&
            !(string.Equals(lb, brand, StringComparison.OrdinalIgnoreCase) && LineKeyOf(model) == line)) return false;
        return true;
    }

    private static string LineKeyOf(ReferenceModel model) => ProductLines.Of(model.Make, model.Model).ToUpperInvariant();

    private void RefreshAfterFilter()
    {
        foreach (var category in Categories.Where(c => c.IsExpanded)) category.Groups = GroupsOf(category.Tab);
        foreach (var category in Categories)
        {
            Count(category);
            category.Tab.ApplyFilters();   // the Simple view's table takes the same filters
        }
        RebuildResults();
        RebuildOverview();
        OnSelectionChanged();
    }

    /// <summary>
    /// The drop-downs' choices for the shown tab, with counts: its manufacturers, and the product lines (two or more models)
    /// of the chosen manufacturer, or of all of them. A choice the tab doesn't have goes back to All (then true).
    /// </summary>
    private bool RebuildFilterOptions()
    {
        var (oldManufacturer, oldLine) = (SelectedManufacturer ?? AllManufacturers, SelectedProductLine ?? AllProductLines);
        RebuildSiteOptions();
        var models = Tab is { IsGeneral: false } tab ? tab.Models.Where(PassesSiteFilter).ToList() : new List<ReferenceModel>();
        var brands = models.GroupBy(m => ProductLines.Manufacturer(m.Make), StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key == ProductLines.NoManufacturer).ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new LibraryFilterOption(g.Key, null, $"{g.Key} ({g.Count()})")).ToList();

        var manufacturer = SelectedManufacturer is { Manufacturer: { } chosen }
            ? brands.FirstOrDefault(o => string.Equals(o.Manufacturer, chosen, StringComparison.OrdinalIgnoreCase)) ?? AllManufacturers
            : AllManufacturers;

        var inBrand = manufacturer.Manufacturer is { } brand
            ? models.Where(m => string.Equals(ProductLines.Manufacturer(m.Make), brand, StringComparison.OrdinalIgnoreCase)).ToList()
            : models;
        var lines = inBrand
            .GroupBy(m => (Manufacturer: ProductLines.Manufacturer(m.Make).ToUpperInvariant(), Line: LineKeyOf(m)))
            .Where(g => g.Key.Line.Length > 0 && g.Count() > 1)
            .Select(g =>
            {
                var brandName = ProductLines.Manufacturer(g.First().Make);
                var line = ProductLines.Spelling(g.Select(m => ProductLines.Of(m.Make, m.Model)));
                var label = manufacturer.IsAll ? $"{brandName} {line}" : line;
                return new LibraryFilterOption(brandName, g.Key.Line, $"{label} ({g.Count()})");
            })
            .OrderBy(o => o.Label, StringComparer.CurrentCultureIgnoreCase).ToList();

        var productLine = SelectedProductLine is { Manufacturer: { } lb, LineKey: { } lk }
            ? lines.FirstOrDefault(o => string.Equals(o.Manufacturer, lb, StringComparison.OrdinalIgnoreCase) && o.LineKey == lk) ?? AllProductLines
            : AllProductLines;

        _buildingFilters = true;
        try
        {
            ManufacturerOptions = new[] { AllManufacturers }.Concat(brands).ToList();
            ProductLineOptions = new[] { AllProductLines }.Concat(lines).ToList();
            SelectedManufacturer = manufacturer;
            SelectedProductLine = productLine;
        }
        finally
        {
            _buildingFilters = false;
        }
        RememberFilter();
        OnPropertyChanged(nameof(ShowModelFilters));
        OnPropertyChanged(nameof(HasModelFilter));
        return !SameChoice(oldManufacturer, manufacturer) || !SameChoice(oldLine, productLine);
    }

    private static bool SameChoice(LibraryFilterOption a, LibraryFilterOption b) =>
        string.Equals(a.Manufacturer, b.Manufacturer, StringComparison.OrdinalIgnoreCase) && a.LineKey == b.LineKey;

    private static string NodeKey(ModalityResourcesViewModel tab, string brand, string? line = null) =>
        line is null ? $"{tab.Name}\u001f{brand}" : $"{tab.Name}\u001f{brand}\u001f{line}";

    /// <summary>Opens or closes a manufacturer or product line node of a tab's tree.</summary>
    private void ToggleNode(ModalityResourcesViewModel tab, string key)
    {
        if (!_openNodes.Remove(key)) _openNodes.Add(key);
        if (Categories.FirstOrDefault(c => c.Tab == tab) is { IsExpanded: true } category) category.Groups = GroupsOf(tab);
        OnSelectionChanged();
    }

    /// <summary>Opens the manufacturer and product line nodes above a model, so its row shows; true when one was closed.</summary>
    private bool RevealModel(ModalityResourcesViewModel tab, ReferenceModel model)
    {
        var brand = ProductLines.Manufacturer(model.Make);
        var opened = _openNodes.Add(NodeKey(tab, brand));
        opened |= _openNodes.Add(NodeKey(tab, brand, LineKeyOf(model)));
        return opened;
    }

    /// <summary>
    /// The reference models of a tab as tree rows: manufacturer nodes (with counts), under an open one its product lines
    /// of two or more models as nodes and lone models as rows, under an open line its models without the line's name. A
    /// level with a single node is open. Every model's leaf is in <paramref name="leaves"/>, shown or not.
    /// </summary>
    private List<object> ModelRows(ModalityResourcesViewModel tab, IEnumerable<ReferenceModel> models,
        Func<object, string, LibraryLeaf> leaf, List<LibraryLeaf> leaves)
    {
        var rows = new List<object>();
        var byBrand = models.GroupBy(m => ProductLines.Manufacturer(m.Make), StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key == ProductLines.NoManufacturer).ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase).ToList();
        foreach (var brandGroup in byBrand)
        {
            var brandKey = NodeKey(tab, brandGroup.Key);
            var brandOpen = byBrand.Count == 1 || _openNodes.Contains(brandKey);
            rows.Add(new LibraryBranch(brandGroup.Key, brandGroup.Count(), brandOpen, 0, new RelayCommand(() => ToggleNode(tab, brandKey))));

            var lines = brandGroup.GroupBy(LineKeyOf)
                .Select(g => (Key: g.Key, Name: ProductLines.Spelling(g.Select(m => ProductLines.Of(m.Make, m.Model))),
                              Models: g.OrderBy(m => m.Model, StringComparer.CurrentCultureIgnoreCase).ToList()))
                .OrderBy(l => l.Name.Length == 0 ? l.Models[0].DisplayName : l.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            foreach (var line in lines)
            {
                if (line.Models.Count == 1 || line.Key.Length == 0)
                {
                    foreach (var model in line.Models)
                    {
                        var lone = leaf(model, NameOrTitle(ProductLines.WithoutMake(model.Make, model.Model), model));
                        lone.Depth = 1;
                        leaves.Add(lone);
                        if (brandOpen) rows.Add(lone);
                    }
                    continue;
                }

                var lineKey = NodeKey(tab, brandGroup.Key, line.Key);
                var lineOpen = lines.Count == 1 || _openNodes.Contains(lineKey);
                if (brandOpen)
                    rows.Add(new LibraryBranch(line.Name, line.Models.Count, lineOpen, 1, new RelayCommand(() => ToggleNode(tab, lineKey))));
                foreach (var model in line.Models)
                {
                    var row = leaf(model, NameOrTitle(ProductLines.ShortName(model.Make, model.Model, line.Name), model));
                    row.Depth = 2;
                    leaves.Add(row);
                    if (brandOpen && lineOpen) rows.Add(row);
                }
            }
        }
        return rows;
    }

    private static string NameOrTitle(string name, ReferenceModel model) => name.Length > 0 ? name : TitleOf(model);
}
