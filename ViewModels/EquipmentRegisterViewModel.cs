using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Models.TreeDataGrid;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Equipment Manager's unit register (EQM-01, EQM-02, EQM-05, EQM-09): every unit at every site in one list, filtered with the
/// standard filter bar, grouped by site, modality, make or primary physicist as a view option (EQM.09), and changed many at a time
/// with the bulk-action bar. A row opens in the Site Workspace (EQM-03). Map and Insights are the register's other views (EQM.17,
/// EQM.18). The page (<see cref="IEquipmentRegisterHost"/>) reads the data and runs the dialogs.
/// </summary>
public sealed partial class EquipmentRegisterViewModel : ObservableObject, IDisposable
{
    public const string Lead = "Every unit at every site in one list. Open a unit to work on it in the Site Workspace.";

    /// <summary>The views: the list, the list in groups (EQM.09), the map of sites and floors (EQM.17) and the fleet insights (EQM.18).</summary>
    public const string ListMode = "List", GroupedMode = "Grouped", MapMode = "Map", InsightsMode = "Insights";

    /// <summary>The grouped view as it was named before EQM.09 (saved views still say it); grouped by site.</summary>
    public const string BySiteMode = GroupedMode;

    /// <summary>The name older saved views give the grouped view.</summary>
    internal const string LegacyBySiteMode = "By site";

    public const string SortSite = "Site", SortNextDue = "Next due", SortUnit = "Unit", SortMostOverdue = "Most overdue";

    // Filter chip keys (saved views store them).
    public const string SiteKey = "Site", ModalityKey = "Modality", StatusKey = "Status", ServiceKey = "ServiceStatus",
        PhysicistKey = "Physicist", OverdueKey = "Overdue", FollowUpsKey = "FollowUps", SoftwareKey = "Software",
        InstalledKey = "Installed", AgeKey = "Age", CoverKey = "Cover";

    private readonly IEquipmentRegisterHost _host;
    private List<EquipmentRegisterRow> _all = [];
    private Dictionary<string, int> _siteIds = new(StringComparer.CurrentCultureIgnoreCase);
    private IReadOnlyList<Sites> _sites = [];
    private IReadOnlyDictionary<string, int>? _intervals;

    public EquipmentRegisterViewModel(IEquipmentRegisterHost host)
    {
        _host = host;
        Filters.SetViewModes(ListMode, GroupedMode, MapMode, InsightsMode);
        Filters.SetSortOptions(SortSite, SortNextDue, SortMostOverdue, SortUnit);
        Filters.AddToggle(OverdueKey, "Overdue", FilterChip.Bad);
        Filters.AddToggle(FollowUpsKey, "Open follow-ups", FilterChip.Warn);
        Filters.Changed += (_, _) => _ = ApplyFilters();
        Filters.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(FilterBarState.ViewMode)) return;
            OnPropertyChanged(nameof(IsListView));
            OnPropertyChanged(nameof(IsMapView));
            OnPropertyChanged(nameof(IsInsightsView));
            OnPropertyChanged(nameof(ShowsForecast));
            _ = ApplyFilters();
        };

        Columns = new ObservableCollection<RegisterColumnOption>(ColumnCatalogue.Select(c => new RegisterColumnOption(c.Key, c.Header, c.DefaultOn, RebuildColumns)));
        GroupChoices = new ObservableCollection<RegisterGroupChoice>(GroupOptions.Select(g => new RegisterGroupChoice(g, this)));
        Source = EquipmentManagerViewModel.StretchedGrouped(Rows, "Unit", TrimmedGridColumns.Share(4), minWidth: 170, wrapItems: true);
        RebuildColumns();
        Source.RowSelection!.SingleSelect = false;
        Source.RowSelection.SelectionChanged += (_, _) => OnSelectionChanged();
        Filters.ClearSelectionRequested += (_, _) => Source.RowSelection?.Clear();
    }

    /// <summary>The filter bar: search, chips, view switch (List, Grouped, Map, Insights), sort, and the bulk-action bar.</summary>
    public FilterBarState Filters { get; } = new() { SearchKey = "Search" };

    /// <summary>The grid's rows: units, or group headings with their units (Grouped).</summary>
    public BulkObservableCollection<GroupRow<EquipmentRegisterRow>> Rows { get; } = new();

    public HierarchicalTreeDataGridSource<GroupRow<EquipmentRegisterRow>> Source { get; }

    /// <summary>Every unit read (retired ones too), before the filters.</summary>
    public IReadOnlyList<EquipmentRegisterRow> AllRows => _all;

    /// <summary>The sites read with the units (the map view, the inventory export).</summary>
    public IReadOnlyList<Sites> Sites => _sites;

    /// <summary>The units the filters keep, in display order.</summary>
    public IReadOnlyList<EquipmentRegisterRow> ShownRows => _shown;

    private List<EquipmentRegisterRow> _shown = [];

    /// <summary>The list or the grouped list is on screen (not the map or the insights).</summary>
    public bool IsListView => Filters.ViewMode is not (MapMode or InsightsMode);

    public bool IsMapView => Filters.ViewMode == MapMode;

    public bool IsInsightsView => Filters.ViewMode == InsightsMode;

    /// <summary>The first load has shown its rows (until then the grid shows a skeleton, never "no units").</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowsSkeleton), nameof(HasNoUnits), nameof(NoUnitsMatch))]
    private bool _isLoaded;

    public bool ShowsSkeleton => !IsLoaded;

    /// <summary>There are no units at all (the empty state: Add Unit or Import).</summary>
    public bool HasNoUnits => IsLoaded && _all.Count == 0;

    /// <summary>Units exist but the filters hide them all (the empty state: Clear all).</summary>
    public bool NoUnitsMatch => IsLoaded && _all.Count > 0 && _shown.Count == 0;

    /// <summary>The scope chip (S8): "All sites", or the site the Site chip picks.</summary>
    public string ScopeText => Filters.ValueOf(SiteKey) ?? GroupChip.Chosen ?? "All sites";

    public bool CanEdit => _host.CanEdit;

    /// <summary>The header's primary: Add Unit, none on a read-only page.</summary>
    public string? AddUnitText => CanEdit ? "Add Unit" : null;

    /// <summary>The selected unit (the first, with several selected); null with none.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelection), nameof(SelectedIsRetired), nameof(CanCompare), nameof(CompareText))]
    private EquipmentRegisterRow? _selectedRow;

    public bool HasSelection => SelectedRow is not null;

    public bool SelectedIsRetired => SelectedRow?.Unit.IsRetired == true;

    /// <summary>The selected units (rows, not group headings).</summary>
    public IReadOnlyList<EquipmentRegisterRow> SelectedRows =>
        Source.RowSelection?.SelectedItems.OfType<GroupRow<EquipmentRegisterRow>>().Select(r => r.Item).OfType<EquipmentRegisterRow>().ToList() ?? [];

    // ------------------------------------------------------------------ loading

    /// <summary>
    /// Shows freshly read units: builds the rows, the chips' choices and counts, then filters. <paramref name="intervals"/> and
    /// <paramref name="followUps"/> are null until read (the Status and Follow-ups columns stay empty, never 0).
    /// </summary>
    public Task Show(IReadOnlyList<Sites> sites, IReadOnlyList<Units> units, IReadOnlyDictionary<string, int>? intervals,
        IReadOnlyDictionary<int, int>? followUps, IReadOnlyList<string> physicists)
    {
        var siteNames = sites.Where(s => s.SiteID is not null).ToDictionary(s => s.SiteID!.Value, s => s.Name?.Trim() ?? string.Empty);
        var today = DateTime.Today;
        _sites = sites;
        _intervals = intervals;
        var cover = Models.Planning.CoverSet.None;
        try
        {
            cover = Models.Planning.WorkCoverStore.For(GlobalConfig.currentUser, today);
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            Services.LogService.Warn("Could not read who the account covers for", e);   // the register shows without the marks
        }

        IReadOnlyDictionary<int, UnitDownStatus> down = new Dictionary<int, UnitDownStatus>();
        try
        {
            down = UnitDownMarks.Current();   // Q76
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            Services.LogService.Warn("Could not read the units that their sites marked down", e);
        }

        _all = units.Where(u => u.id is not null && u.SiteID is { } id && siteNames.ContainsKey(id))
            .Select(u => new EquipmentRegisterRow(u, u.SiteID!.Value, siteNames[u.SiteID!.Value],
                intervals is null ? null : TestSchedule.Evaluate(u, intervals, today),
                followUps is null ? null : followUps.GetValueOrDefault(u.id!.Value))
                { CoveredBy = cover.Covers(u.Owner) ? GlobalConfig.currentUser?.DisplayName : null, Down = down.GetValueOrDefault(u.id!.Value) })
            .ToList();
        _siteIds = new Dictionary<string, int>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var (id, name) in siteNames.OrderBy(p => p.Key))
            _siteIds.TryAdd(name, id);

        UpdateChips(intervals is not null, followUps is not null);
        ReadTagsAndSystems();
        UpdateBulkChoices(physicists);
        OnPropertyChanged(nameof(AllRows));
        OnPropertyChanged(nameof(Sites));
        UpdateHealth();
        if (ShowDataCheck) RunDataCheck();
        return ApplyFilters();
    }

    /// <summary>Rebuilds the choice chips when their values changed (a new site, modality or physicist), keeping what was picked.</summary>
    private void UpdateChips(bool knowsDue, bool knowsFollowUps)
    {
        var sites = _all.Select(r => r.SiteName).Where(n => n.Length > 0).Distinct().Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        var modalities = _all.Select(r => r.Modality).Where(m => m.Length > 0).Distinct()
            .OrderBy(m => Array.IndexOf(Modalities.All, m) is var i && i < 0 ? int.MaxValue : i).ThenBy(m => m, StringComparer.CurrentCultureIgnoreCase).ToList();
        var physicists = _all.Select(r => r.PrimaryPhysicist).Concat(_all.Select(r => r.CoveredBy).OfType<string>()).Distinct().Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        var software = _all.Select(r => r.SoftwareVersion?.Trim()).Where(v => !string.IsNullOrEmpty(v)).Select(v => v!)
            .Distinct(StringComparer.CurrentCultureIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        var years = _all.Select(r => r.InstalledYear).OfType<int>().Distinct().OrderDescending()
            .Select(y => y.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList();
        var ages = _all.Any(r => r.AgeYears is not null) ? RegisterFleetFilters.AgeOptions : [];
        var cover = _all.Any(r => r.Unit.WarrantyEndDate is not null || r.Unit.ServiceContractEndDate is not null) ? RegisterFleetFilters.CoverOptions : [];
        var wanted = new (string Key, string Label, IReadOnlyList<string> Options)[]
        {
            (SiteKey, "Site", sites),
            (ModalityKey, "Modality", modalities),
            (StatusKey, "Status", UnitStatusWord.All),
            (ServiceKey, "Service status", UnitServiceStatus.All),
            (PhysicistKey, "Primary physicist", physicists),
            (SoftwareKey, "Software version", software),
            (InstalledKey, "Installed", years),
            (AgeKey, "Age", ages),
            (CoverKey, "Warranty or contract", cover)
        };

        var same = wanted.All(w => w.Options.Count == 0 ? Filters.Chip(w.Key) is null : Filters.Chip(w.Key) is { } chip && chip.Options.SequenceEqual(w.Options));
        if (!same)
        {
            var kept = Filters.CaptureInto(new ListViewState());
            foreach (var (key, _, _) in wanted)
                if (Filters.Chip(key) is { } old) Filters.Remove(old);
            foreach (var (key, label, options) in wanted)
                if (options.Count > 0) Filters.AddChoice(key, label, options);
            Filters.ApplyFrom(kept);
        }

        var live = _all.Where(r => !r.Unit.IsRetired).ToList();
        if (Filters.Chip(OverdueKey) is { } overdue) overdue.Count = knowsDue ? live.Count(r => r.IsOverdue) : null;
        if (Filters.Chip(FollowUpsKey) is { } open) open.Count = knowsFollowUps ? live.Count(r => r.OpenFollowUps is > 0) : null;
    }

    // ------------------------------------------------------------------ filtering

    /// <summary>True when the row passes the filters: retired units only when Service status or Status asks for Retired.</summary>
    public static bool Keep(EquipmentRegisterRow r, FilterQuery q) => Keep(r, q, DateTime.Today);

    internal static bool Keep(EquipmentRegisterRow r, FilterQuery q, DateTime today)
    {
        if (!q.Matches(r.SiteName, r.UnitText, r.Unit.Modality, r.Modality, r.Room, r.Serial, r.Unit.LocalID, r.SoftwareVersion, r.Department))
            return false;
        var service = q.ValueOf(ServiceKey);
        var status = q.ValueOf(StatusKey);
        if (r.Unit.IsRetired && service != UnitServiceStatus.Retired && status != UnitStatusWord.Retired) return false;
        if (service is not null && r.ServiceStatus != service) return false;
        if (status is not null && r.StatusWord != status) return false;
        if (q.ValueOf(SiteKey) is { } site && !string.Equals(r.SiteName, site, StringComparison.CurrentCultureIgnoreCase)) return false;
        if (q.ValueOf(ModalityKey) is { } modality && r.Modality != modality) return false;
        if (q.ValueOf(PhysicistKey) is { } physicist && r.PrimaryPhysicist != physicist && r.CoveredBy != physicist) return false;
        if (q.ValueOf(SoftwareKey) is { } software && !string.Equals(r.SoftwareVersion?.Trim(), software, StringComparison.CurrentCultureIgnoreCase)) return false;
        if (q.ValueOf(InstalledKey) is { } year && r.InstalledYear?.ToString(System.Globalization.CultureInfo.InvariantCulture) != year) return false;
        if (q.ValueOf(AgeKey) is { } age && !RegisterFleetFilters.AgeMatches(r.AgeOn(today), age)) return false;
        if (q.ValueOf(CoverKey) is { } cover && !RegisterFleetFilters.CoverMatches(r.Unit, cover, today)) return false;
        if (q.IsOn(OverdueKey) && !r.IsOverdue) return false;
        if (q.IsOn(FollowUpsKey) && r.OpenFollowUps is not > 0) return false;
        return true;
    }

    /// <summary>The kept rows in the chosen order (Site, Next due with never tested first, Most overdue by days, or Unit).</summary>
    public static IEnumerable<EquipmentRegisterRow> Sorted(IEnumerable<EquipmentRegisterRow> rows, string? sort) => sort switch
    {
        SortNextDue => rows.OrderBy(r => r.StatusWord == UnitStatusWord.NeverTested ? DateTime.MinValue : r.NextDue ?? DateTime.MaxValue)
            .ThenBy(r => r.SiteName, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.UnitText, StringComparer.CurrentCultureIgnoreCase),
        SortMostOverdue => rows.OrderBy(r => r.DueInSortKey, StringComparer.Ordinal)
            .ThenBy(r => r.SiteName, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.UnitText, StringComparer.CurrentCultureIgnoreCase),
        SortUnit => rows.OrderBy(r => r.UnitText, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.SiteName, StringComparer.CurrentCultureIgnoreCase),
        _ => rows.OrderBy(r => r.SiteName, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => ModalityRank(r.Modality))
            .ThenBy(r => r.UnitText, StringComparer.CurrentCultureIgnoreCase)
    };

    private static int ModalityRank(string modality) => Array.IndexOf(Modalities.All, modality) is var i && i < 0 ? int.MaxValue : i;

    /// <summary>Filters off the UI thread (FND-04), then shows the rows, keeping the selected units that are still shown.</summary>
    public async Task ApplyFilters()
    {
        if (await Filters.FilterAsync(_all, (r, q) => Keep(r, q) && TagChip.Keep(q, r.SiteId, r.UnitId) && GroupChip.Keep(q, r.SiteId)) is not { } kept) return;
        var sorted = Sorted(kept, Filters.Sort).ToList();
        var pending = _pendingSelect;
        _pendingSelect = null;
        var keep = pending ?? SelectedRows.Select(r => r.UnitId).ToHashSet();
        if (pending is not null) Source.RowSelection?.Clear();
        var rows = Filters.ViewMode == GroupedMode
            ? BuildGroups(sorted)
            : sorted.Select(r => new GroupRow<EquipmentRegisterRow>(r, r.UnitText)).ToList();
        _shown = sorted;
        Rows.ReplaceAll(rows);
        Source.ExpandAll();
        foreach (var id in keep)   // a bulk change keeps every selected unit selected
            if (GroupedRows.PathOf(Rows, r => r.UnitId == id) is { } path) Source.RowSelection!.Select(path);
        OnSelectionChanged();

        var total = _all.Count(r => !r.Unit.IsRetired);
        Filters.ResultText = IsLoaded || _all.Count > 0 ? $"{sorted.Count} of {total.Plural("unit")}" : null;
        IsLoaded = true;
        OnPropertyChanged(nameof(ShownRows));
        OnPropertyChanged(nameof(HasNoUnits));
        OnPropertyChanged(nameof(NoUnitsMatch));
        OnPropertyChanged(nameof(ScopeText));
        OnPropertyChanged(nameof(SelectAllShownText));
        OnPropertyChanged(nameof(CanSelectAllShown));
        UpdateForecast();
        UpdateMap();
        UpdateInsights();
    }

    private void OnSelectionChanged()
    {
        var selected = SelectedRows;
        SelectedRow = selected.FirstOrDefault();
        Filters.SelectedCount = selected.Count;
        OnPropertyChanged(nameof(CanSelectAllShown));
        OnPropertyChanged(nameof(CanCompare));
        OnPropertyChanged(nameof(CompareText));
    }

    /// <summary>Selects the unit with this id when it is shown (tests and the hand-off back); true when selected.</summary>
    public bool Select(int unitId) => GroupedRows.Select(Source, Rows, r => r.UnitId == unitId);

    // ------------------------------------------------------------------ row actions (Enter, F2, Delete, the row menu)

    /// <summary>Enter or double-click: opens the unit in the Site Workspace (EQM-03).</summary>
    [RelayCommand]
    private void Open()
    {
        if (SelectedRow is { } row) _host.OpenInSiteWorkspace(row, siteOnly: false);
    }

    /// <summary>Opens the selected unit's site in the Site Workspace.</summary>
    [RelayCommand]
    private void OpenSite()
    {
        if (SelectedRow is { } row) _host.OpenInSiteWorkspace(row, siteOnly: true);
    }

    /// <summary>The row menu's Open (Enter): "Open in Site Workspace", or "Open Unit Tests" for a supervised trainee.</summary>
    public string OpenText => _host.OpensInSiteWorkspace ? "Open in Site Workspace" : "Open Unit Tests";

    /// <summary>Open Site in Site Workspace is shown only where the hub is open to the user.</summary>
    public bool OpensInSiteWorkspace => _host.OpensInSiteWorkspace;

    /// <summary>Add Unit (Ctrl+N): at the Site chip's site, else the selected unit's site.</summary>
    [RelayCommand]
    private void AddUnit()
    {
        if (!CanEdit) return;
        int? site = Filters.ValueOf(SiteKey) is { } name && _siteIds.TryGetValue(name, out var id) ? id : SelectedRow?.SiteId;
        _host.AddUnit(site);
    }

    [RelayCommand]
    private void Edit()
    {
        if (CanEdit && SelectedRow is { } row) _host.EditUnit(row);
    }

    [RelayCommand]
    private void Duplicate()
    {
        if (CanEdit && SelectedRow is { } row) _host.DuplicateUnit(row);
    }

    [RelayCommand]
    private void Retire()
    {
        if (CanEdit && SelectedRow is { Unit.IsRetired: false } row) _host.RetireUnit(row, addReplacement: false);
    }

    /// <summary>Remind Me… (Q8): a line of text on the selected unit that comes back in the bell.</summary>
    [RelayCommand]
    private void RemindMe()
    {
        if (SelectedRow is { } row) _host.RemindMe(row);
    }

    /// <summary>Contract Specifications… (B5.27): the contract's promises for the selected unit and the acceptance test comparison.</summary>
    [RelayCommand]
    private void ContractSpecs()
    {
        if (CanEdit && SelectedRow is { } row) _host.ContractSpecs(row);
    }

    /// <summary>Replace Unit… (EQM.11): Retire Unit with "Add replacement unit now…" ticked; the new unit takes the old one's place.</summary>
    [RelayCommand]
    private void Replace()
    {
        if (CanEdit && SelectedRow is { Unit.IsRetired: false } row) _host.RetireUnit(row, addReplacement: true);
    }

    /// <summary>Move to Site… (EQM.11): the unit editor with a site choice; its history goes with it.</summary>
    [RelayCommand]
    private void Move()
    {
        if (CanEdit && SelectedRow is { Unit.IsRetired: false } row) _host.MoveUnit(row);
    }

    /// <summary>Merge Duplicate Unit… (Q72).</summary>
    [RelayCommand]
    private void MergeDuplicate()
    {
        if (CanEdit && SelectedRow is { } row) _host.MergeUnit(row);
    }

    [RelayCommand]
    private void ReturnToService()
    {
        if (CanEdit && SelectedRow is { Unit.IsRetired: true } row) _host.ReturnToService(row);
    }

    [RelayCommand]
    private void Delete()
    {
        if (CanEdit && SelectedRow is { } row) _host.DeleteUnit(row);
    }

    [RelayCommand]
    private void AddSite()
    {
        if (CanEdit) _host.AddSite();
    }

    [RelayCommand]
    private Task Import(Control? anchor) => CanEdit ? _host.ImportSitesAndUnits(anchor) : Task.CompletedTask;

    /// <summary>Import Past Results… (Q37): results from before Olympus of many units, from one spreadsheet.</summary>
    [RelayCommand]
    private Task ImportPastResults(Control? anchor) => CanEdit ? _host.ImportPastResults(anchor) : Task.CompletedTask;

    [RelayCommand]
    private void ImportProviderReport()
    {
        if (CanEdit) _host.ImportProviderReport();
    }

    [RelayCommand]
    private void ShowPastResultImports()
    {
        if (CanEdit) _host.ShowPastResultImports();
    }

    /// <summary>Export: the selected units with two or more selected, otherwise the units the filters show.</summary>
    [RelayCommand]
    private Task Export(Control? anchor) => _host.ExportUnits(anchor, ExportRows().Select(r => r.Unit).ToList());

    /// <summary>The units an export takes: the selected units with two or more selected, otherwise the units the filters show.</summary>
    private IReadOnlyList<EquipmentRegisterRow> ExportRows()
    {
        var selected = SelectedRows;
        return selected.Count > 1 ? selected : ShownRows;
    }

    /// <summary>Export Inventory (EQM.12): a client inventory PDF per site of the units an export takes.</summary>
    [RelayCommand]
    private Task ExportInventory(Control? anchor) => _host.ExportInventory(anchor, ExportRows());

    [RelayCommand]
    private void Reload() => _host.Reload();

    [RelayCommand]
    private void ClearFilters() => Filters.ClearAll();

    public void Dispose() => Filters.Dispose();
}
