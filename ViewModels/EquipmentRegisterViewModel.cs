using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Models.TreeDataGrid;
using Avalonia.Layout;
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
/// standard filter bar, grouped by site as a view option, and changed many at a time with the bulk-action bar. A row opens in the
/// Site Workspace (EQM-03). The page (<see cref="IEquipmentRegisterHost"/>) reads the data and runs the dialogs.
/// </summary>
public sealed partial class EquipmentRegisterViewModel : ObservableObject, IDisposable
{
    public const string Lead = "Every unit at every site in one list. Open a unit to work on it in the Site Workspace.";

    public const string ListMode = "List", BySiteMode = "By site";
    public const string SortSite = "Site", SortNextDue = "Next due", SortUnit = "Unit";

    // Filter chip keys (saved views store them).
    public const string SiteKey = "Site", ModalityKey = "Modality", StatusKey = "Status", ServiceKey = "ServiceStatus",
        PhysicistKey = "Physicist", OverdueKey = "Overdue", FollowUpsKey = "FollowUps";

    private readonly IEquipmentRegisterHost _host;
    private List<EquipmentRegisterRow> _all = [];
    private Dictionary<string, int> _siteIds = new(StringComparer.CurrentCultureIgnoreCase);

    public EquipmentRegisterViewModel(IEquipmentRegisterHost host)
    {
        _host = host;
        Filters.SetViewModes(ListMode, BySiteMode);
        Filters.SetSortOptions(SortSite, SortNextDue, SortUnit);
        Filters.AddToggle(OverdueKey, "Overdue", FilterChip.Bad);
        Filters.AddToggle(FollowUpsKey, "Open follow-ups", FilterChip.Warn);
        Filters.Changed += (_, _) => _ = ApplyFilters();
        Filters.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FilterBarState.ViewMode)) _ = ApplyFilters();
        };

        // Readable at 1700 and 2133 wide: the unit, site, modality and physicist share the room and wrap (never split a word) rather than
        // being cut off; the short columns size to their content.
        Source = EquipmentManagerViewModel.StretchedGrouped(Rows, "Unit", TrimmedGridColumns.Share(4), minWidth: 170, wrapItems: true)
            .WithItemWrappedText<EquipmentRegisterRow>("Site", r => r.SiteName, TrimmedGridColumns.Share(3), minWidth: 130)
            .WithItemWrappedText<EquipmentRegisterRow>("Modality", r => r.Modality, TrimmedGridColumns.Share(2), minWidth: 135)
            .WithItemText<EquipmentRegisterRow, string>("Serial", r => r.Serial)
            .WithItemText<EquipmentRegisterRow, string>("Room", r => r.Room)
            .WithItemTemplate<EquipmentRegisterRow>("Last tested", r => TextCell(r.LastTestedText), r => EquipmentRegisterRow.DateKey(r.LastTested))
            .WithItemTemplate<EquipmentRegisterRow>("Next due", r => TextCell(r.NextDueText), r => EquipmentRegisterRow.DateKey(r.NextDue))
            .WithItemTemplate<EquipmentRegisterRow>("Status", r => StatusBadgeCell.Create(r.StatusWord, r.StatusTone, r.StatusTip), r => r.StatusSortKey)
            .WithItemText<EquipmentRegisterRow, string>("Follow-ups", r => r.FollowUpsText)
            .WithItemWrappedText<EquipmentRegisterRow>("Primary physicist", r => r.PrimaryPhysicist, TrimmedGridColumns.Share(2), minWidth: 110);
        Source.RowSelection!.SingleSelect = false;
        Source.RowSelection.SelectionChanged += (_, _) => OnSelectionChanged();
        Filters.ClearSelectionRequested += (_, _) => Source.RowSelection?.Clear();
    }

    /// <summary>The filter bar: search, chips, view switch (List, By site), sort, and the bulk-action bar.</summary>
    public FilterBarState Filters { get; } = new() { SearchKey = "Search" };

    /// <summary>The grid's rows: units, or site headings with their units (By site).</summary>
    public BulkObservableCollection<GroupRow<EquipmentRegisterRow>> Rows { get; } = new();

    public HierarchicalTreeDataGridSource<GroupRow<EquipmentRegisterRow>> Source { get; }

    /// <summary>Every unit read (retired ones too), before the filters.</summary>
    public IReadOnlyList<EquipmentRegisterRow> AllRows => _all;

    /// <summary>The units the filters keep, in display order.</summary>
    public IReadOnlyList<EquipmentRegisterRow> ShownRows => GroupedRows.Items(Rows).ToList();

    /// <summary>The first load has shown its rows (until then the grid shows a skeleton, never "no units").</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowsSkeleton), nameof(HasNoUnits), nameof(NoUnitsMatch))]
    private bool _isLoaded;

    public bool ShowsSkeleton => !IsLoaded;

    /// <summary>There are no units at all (the empty state: Add Unit or Import).</summary>
    public bool HasNoUnits => IsLoaded && _all.Count == 0;

    /// <summary>Units exist but the filters hide them all (the empty state: Clear all).</summary>
    public bool NoUnitsMatch => IsLoaded && _all.Count > 0 && Rows.Count == 0;

    /// <summary>The scope chip (S8): "All sites", or the site the Site chip picks.</summary>
    public string ScopeText => Filters.ValueOf(SiteKey) ?? "All sites";

    public bool CanEdit => _host.CanEdit;

    /// <summary>The header's primary: Add Unit, none on a read-only page.</summary>
    public string? AddUnitText => CanEdit ? "Add Unit" : null;

    /// <summary>The selected unit (the first, with several selected); null with none.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelection), nameof(SelectedIsRetired))]
    private EquipmentRegisterRow? _selectedRow;

    public bool HasSelection => SelectedRow is not null;

    public bool SelectedIsRetired => SelectedRow?.Unit.IsRetired == true;

    /// <summary>The selected units (rows, not site headings).</summary>
    public IReadOnlyList<EquipmentRegisterRow> SelectedRows =>
        Source.RowSelection?.SelectedItems.OfType<GroupRow<EquipmentRegisterRow>>().Select(r => r.Item).OfType<EquipmentRegisterRow>().ToList() ?? [];

    /// <summary>Set primary physicist's names (bulk bar).</summary>
    public ObservableCollection<RegisterChoice> PhysicistChoices { get; } = new();

    /// <summary>Set test interval's choices (bulk bar).</summary>
    public ObservableCollection<RegisterChoice> IntervalChoices { get; } = new();

    /// <summary>Set service status's choices (bulk bar): In service and Out of service.</summary>
    public ObservableCollection<RegisterChoice> ServiceChoices { get; } = new();

    private static TextBlock TextCell(string? text) => new() { Text = text ?? string.Empty, VerticalAlignment = VerticalAlignment.Center };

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
        _all = units.Where(u => u.id is not null && u.SiteID is { } id && siteNames.ContainsKey(id))
            .Select(u => new EquipmentRegisterRow(u, u.SiteID!.Value, siteNames[u.SiteID!.Value],
                intervals is null ? null : TestSchedule.Evaluate(u, intervals, today),
                followUps is null ? null : followUps.GetValueOrDefault(u.id!.Value)))
            .ToList();
        _siteIds = new Dictionary<string, int>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var (id, name) in siteNames.OrderBy(p => p.Key))
            _siteIds.TryAdd(name, id);

        UpdateChips(intervals is not null, followUps is not null);
        UpdateBulkChoices(physicists);
        OnPropertyChanged(nameof(AllRows));
        return ApplyFilters();
    }

    /// <summary>Rebuilds the choice chips when their values changed (a new site, modality or physicist), keeping what was picked.</summary>
    private void UpdateChips(bool knowsDue, bool knowsFollowUps)
    {
        var sites = _all.Select(r => r.SiteName).Where(n => n.Length > 0).Distinct().Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        var modalities = _all.Select(r => r.Modality).Where(m => m.Length > 0).Distinct()
            .OrderBy(m => Array.IndexOf(Modalities.All, m) is var i && i < 0 ? int.MaxValue : i).ThenBy(m => m, StringComparer.CurrentCultureIgnoreCase).ToList();
        var physicists = _all.Select(r => r.PrimaryPhysicist).Distinct().Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        var wanted = new (string Key, string Label, IReadOnlyList<string> Options)[]
        {
            (SiteKey, "Site", sites),
            (ModalityKey, "Modality", modalities),
            (StatusKey, "Status", UnitStatusWord.All),
            (ServiceKey, "Service status", UnitServiceStatus.All),
            (PhysicistKey, "Primary physicist", physicists)
        };

        var same = wanted.All(w => Filters.Chip(w.Key) is { } chip && chip.Options.SequenceEqual(w.Options));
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
    public static bool Keep(EquipmentRegisterRow r, FilterQuery q)
    {
        if (!q.Matches(r.SiteName, r.UnitText, r.Unit.Modality, r.Modality, r.Room, r.Serial, r.Unit.LocalID)) return false;
        var service = q.ValueOf(ServiceKey);
        var status = q.ValueOf(StatusKey);
        if (r.Unit.IsRetired && service != UnitServiceStatus.Retired && status != UnitStatusWord.Retired) return false;
        if (service is not null && r.ServiceStatus != service) return false;
        if (status is not null && r.StatusWord != status) return false;
        if (q.ValueOf(SiteKey) is { } site && !string.Equals(r.SiteName, site, StringComparison.CurrentCultureIgnoreCase)) return false;
        if (q.ValueOf(ModalityKey) is { } modality && r.Modality != modality) return false;
        if (q.ValueOf(PhysicistKey) is { } physicist && r.PrimaryPhysicist != physicist) return false;
        if (q.IsOn(OverdueKey) && !r.IsOverdue) return false;
        if (q.IsOn(FollowUpsKey) && r.OpenFollowUps is not > 0) return false;
        return true;
    }

    /// <summary>The kept rows in the chosen order (Site, Next due with never tested first, or Unit).</summary>
    public static IEnumerable<EquipmentRegisterRow> Sorted(IEnumerable<EquipmentRegisterRow> rows, string? sort) => sort switch
    {
        SortNextDue => rows.OrderBy(r => r.StatusWord == UnitStatusWord.NeverTested ? DateTime.MinValue : r.NextDue ?? DateTime.MaxValue)
            .ThenBy(r => r.SiteName, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.UnitText, StringComparer.CurrentCultureIgnoreCase),
        SortUnit => rows.OrderBy(r => r.UnitText, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.SiteName, StringComparer.CurrentCultureIgnoreCase),
        _ => rows.OrderBy(r => r.SiteName, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => Array.IndexOf(Modalities.All, r.Modality) is var i && i < 0 ? int.MaxValue : i)
            .ThenBy(r => r.UnitText, StringComparer.CurrentCultureIgnoreCase)
    };

    /// <summary>Filters off the UI thread (FND-04), then shows the rows, keeping the selected units that are still shown.</summary>
    public async Task ApplyFilters()
    {
        if (await Filters.FilterAsync(_all, Keep) is not { } kept) return;
        var sorted = Sorted(kept, Filters.Sort).ToList();
        var keep = SelectedRows.Select(r => r.UnitId).ToHashSet();
        var rows = Filters.ViewMode == BySiteMode
            ? GroupedRows.Build(sorted, r => r.UnitText, r => r.SiteName)
            : sorted.Select(r => new GroupRow<EquipmentRegisterRow>(r, r.UnitText)).ToList();
        Rows.ReplaceAll(rows);
        Source.ExpandAll();
        foreach (var id in keep)   // a bulk change keeps every selected unit selected
            if (GroupedRows.PathOf(Rows, r => r.UnitId == id) is { } path) Source.RowSelection!.Select(path);
        OnSelectionChanged();

        var total = _all.Count(r => !r.Unit.IsRetired);
        Filters.ResultText = IsLoaded || _all.Count > 0 ? $"{sorted.Count} of {total.Plural("unit")}" : null;
        IsLoaded = true;
        OnPropertyChanged(nameof(HasNoUnits));
        OnPropertyChanged(nameof(NoUnitsMatch));
        OnPropertyChanged(nameof(ScopeText));
    }

    private void OnSelectionChanged()
    {
        var selected = SelectedRows;
        SelectedRow = selected.FirstOrDefault();
        Filters.SelectedCount = selected.Count;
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
        if (CanEdit && SelectedRow is { Unit.IsRetired: false } row) _host.RetireUnit(row);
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

    /// <summary>Export: the selected units with two or more selected, otherwise the units the filters show.</summary>
    [RelayCommand]
    private Task Export(Control? anchor)
    {
        var selected = SelectedRows;
        var rows = selected.Count > 1 ? selected : ShownRows;
        return _host.ExportUnits(anchor, rows.Select(r => r.Unit).ToList());
    }

    [RelayCommand]
    private void Reload() => _host.Reload();

    [RelayCommand]
    private void ClearFilters() => Filters.ClearAll();

    // ------------------------------------------------------------------ bulk changes (EQM-05)

    private void UpdateBulkChoices(IReadOnlyList<string> physicists)
    {
        if (PhysicistChoices.Count == 0 || !PhysicistChoices.Skip(1).Select(c => c.Label).SequenceEqual(physicists))
        {
            PhysicistChoices.Clear();
            PhysicistChoices.Add(new RegisterChoice("No primary physicist", new RelayCommand(() => SetPhysicist(null))));
            foreach (var name in physicists)
                PhysicistChoices.Add(new RegisterChoice(name, new RelayCommand(() => SetPhysicist(name))));
        }

        if (IntervalChoices.Count == 0)
        {
            IntervalChoices.Add(new RegisterChoice("Modality's standard interval", new RelayCommand(() => SetInterval(null))));
            foreach (var months in TestSchedule.StandardIntervals)
                IntervalChoices.Add(new RegisterChoice(TestSchedule.IntervalText(months), new RelayCommand(() => SetInterval(months))));
        }

        if (ServiceChoices.Count == 0)
            foreach (var status in new[] { UnitServiceStatus.InService, UnitServiceStatus.OutOfService })
                ServiceChoices.Add(new RegisterChoice(status, new RelayCommand(() => SetServiceStatus(status))));
    }

    private IReadOnlyList<int> SelectedIds() => SelectedRows.Select(r => r.UnitId).Where(id => id > 0).ToList();

    /// <summary>Sets the selected units' Primary physicist (null clears it).</summary>
    public void SetPhysicist(string? name)
    {
        var ids = SelectedIds();
        if (!CanEdit || ids.Count == 0) return;
        _host.BulkChange("Set primary physicist", name is null ? "Cleared the primary physicist of {0}" : $"Set the primary physicist of {{0}} to {name}",
            () => EquipmentManager.SetUnitsPrimaryPhysicist(ids, name));
    }

    /// <summary>Sets the selected units' own test interval (null: the modality's standard interval).</summary>
    public void SetInterval(int? months)
    {
        var ids = SelectedIds();
        if (!CanEdit || ids.Count == 0) return;
        _host.BulkChange("Set test interval", $"Set the test interval of {{0}} to {(months is null ? "the modality's standard" : TestSchedule.IntervalText(months))}",
            () => EquipmentManager.SetUnitsTestInterval(ids, months));
    }

    /// <summary>Sets the selected units' service status (retired units are left alone).</summary>
    public void SetServiceStatus(string status)
    {
        var ids = SelectedIds();
        if (!CanEdit || ids.Count == 0) return;
        _host.BulkChange("Set service status", $"Set {{0}} to {status}", () => EquipmentManager.SetUnitsServiceStatus(ids, status));
    }

    public void Dispose() => Filters.Dispose();
}
