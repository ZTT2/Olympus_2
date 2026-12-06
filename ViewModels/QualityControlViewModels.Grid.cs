using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Qc;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

// The QC page's day grid ("two weeks at a glance"), its single-unit view and the trend of the selected check. The grid is
// another view of the same state: selecting a row or a mark sets SelectedUnit and SelectedCheck as the old lists did, so
// Record, Edit, Retire, the history and the images work exactly as before.
public partial class QualityControlViewModel
{
    private const string AllUnitsLabel = "All units";

    /// <summary>The site last read (units, their checks' standing and the records in the grid's widest range).</summary>
    private QcSiteData? _site;

    private ILookup<int, QcRecord> _siteRecords = Array.Empty<QcRecord>().ToLookup(r => r.CheckId);
    private Dictionary<int, List<QcDueItem>> _unitItems = new();

    /// <summary>A check picked in the grid on another unit: the checklist load selects it.</summary>
    private int? _pendingCheckId;

    /// <summary>True while a pick in the grid sets the unit, check and day (the day is not reset meanwhile).</summary>
    private bool _pickingFromGrid;

    /// <summary>The check <see cref="SelectedDay"/> belongs to.</summary>
    private int? _selectedDayCheckId;

    /// <summary>True while the Unit drop-down's entries are replaced (its selection changes are not the user's).</summary>
    private bool _replacingChoices;

    /// <summary>The units shown in the grid: every unit of the site, or the one chosen in the Unit drop-down.</summary>
    public BulkObservableCollection<QcGridUnit> GridUnits { get; } = new();

    /// <summary>The Unit drop-down: "All units", then each unit of the site.</summary>
    public BulkObservableCollection<QcUnitChoice> UnitChoices { get; } = new();

    /// <summary>The grid's days: last week and this week, or the last four weeks in the single-unit view.</summary>
    [ObservableProperty] private IReadOnlyList<DateTime> _gridDays = Array.Empty<DateTime>();

    /// <summary>The day the grid was read for (its column is highlighted).</summary>
    [ObservableProperty] private DateTime _gridToday = DateTime.Today;

    /// <summary>Checks at the site due today or this week (the band's Due total).</summary>
    [ObservableProperty] private int _siteDue;

    /// <summary>Checks at the site missed in their last period (the band's Missed total).</summary>
    [ObservableProperty] private int _siteMissed;

    /// <summary>Checks at the site out of limit now (Q18; the band's Out of limit total).</summary>
    [ObservableProperty] private int _siteFailed;

    /// <summary>The Unit drop-down's choice. Remembered while the page is open; not saved.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsSingleUnit), nameof(IsAllUnits), nameof(GridDayCount))]
    private QcUnitChoice? _selectedUnitChoice;

    /// <summary>The unit of the single-unit view (null in the all-units view).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShownUnitHasNoChecks))]
    private QcGridUnit? _shownUnit;

    /// <summary>The day of the record picked in the grid: ringed in the grid, marked on the trend, highlighted in the history.</summary>
    [ObservableProperty] private DateTime? _selectedDay;

    /// <summary>The selected check's values the trend plots (the last 30 with a value, oldest first).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasNoTrend), nameof(TrendCaption))]
    private IReadOnlyList<QcRecord> _trendRecords = Array.Empty<QcRecord>();

    /// <summary>The page shows one unit, over four weeks, with the detail laid out wide.</summary>
    public bool IsSingleUnit => SelectedUnitChoice?.Unit is not null;

    /// <summary>The page shows every unit of the site over last week and this week.</summary>
    public bool IsAllUnits => !IsSingleUnit;

    /// <summary>Days in the grid: 14, or 28 in the single-unit view.</summary>
    public int GridDayCount => IsSingleUnit ? QcDayGrid.FourWeeks : QcDayGrid.TwoWeeks;

    /// <summary>The hint beside the grid's title.</summary>
    public string GridHint => $"{Units.Count.Plural("unit")} · select a mark to open that record";

    /// <summary>The single-unit view's unit has no checklist (its empty state offers the standard checks).</summary>
    public bool ShownUnitHasNoChecks => ShownUnit is { HasNoChecklist: true };

    /// <summary>A check is selected but has no values to plot.</summary>
    public bool HasNoTrend => HasCheck && TrendRecords.Count == 0;

    /// <summary>The hint beside the trend's title.</summary>
    public string TrendCaption =>
        $"Last {TrendRecords.Count.Plural("record")} · "
        + (SelectedCheck?.Check.HasLimits == true ? "dashed lines are the limits" : "not judged, shown for drift only");

    /// <summary>*All Units* (and Escape): back to every unit of the site. The selection is kept.</summary>
    [RelayCommand]
    private void ShowAllUnits()
    {
        if (UnitChoices.Count > 0) SelectedUnitChoice = UnitChoices[0];
    }

    partial void OnSelectedUnitChoiceChanged(QcUnitChoice? value)
    {
        if (_replacingChoices) return;
        RebuildGrid();
        if (value?.Unit is { } unit && !ReferenceEquals(SelectedUnit, unit)) SelectedUnit = unit;
        RebuildFloorPlan();   // the details bar moves under the open unit's tile (or closes)
    }

    partial void OnSelectedDayChanged(DateTime? value)
    {
        foreach (var row in History) row.IsHighlighted = value is { } day && row.Record.Performed.Date == day.Date;
        MarkGridSelection();
    }

    /// <summary>The selected check changed: a change that did not come from the grid forgets the picked day.</summary>
    private void OnGridCheckChanged(QcCheckRow? value)
    {
        if (!_pickingFromGrid && value?.Check.Id != _selectedDayCheckId) SelectedDay = null;
        OnPropertyChanged(nameof(HasNoTrend));
        OnPropertyChanged(nameof(TrendCaption));
        MarkGridSelection();
    }

    private void OnHistoryChanged() => TrendRecords = QcTrend.Points(History.Select(h => h.Record));

    /// <summary>Forgets the site's grid (another site, or none, is chosen).</summary>
    private void ClearGrid()
    {
        _site = null;
        _siteRecords = Array.Empty<QcRecord>().ToLookup(r => r.CheckId);
        _unitItems = new Dictionary<int, List<QcDueItem>>();
        SiteDue = SiteMissed = SiteFailed = 0;
        var single = SelectedUnitChoice?.Unit is not null;
        _replacingChoices = true;
        try
        {
            UnitChoices.Clear();
            SelectedUnitChoice = null;
        }
        finally
        {
            _replacingChoices = false;
        }

        if (single) OnPropertyChanged(nameof(IsSingleUnit));
        OnPropertyChanged(nameof(GridHint));
        RebuildGrid();
        RebuildOverview();
    }

    /// <summary>Keeps a site just read (before <see cref="QualityControlViewModel.Units"/> is replaced, so nothing sees the previous read).</summary>
    private void TakeSiteRead(QcSiteData loaded)
    {
        _site = loaded;
        _siteRecords = loaded.Records.ToLookup(r => r.CheckId);
        _unitItems = loaded.Units.Where(u => u.Unit.id is not null).ToDictionary(u => u.Unit.id!.Value, u => u.Items);
    }

    /// <summary>Shows the site taken in by <see cref="TakeSiteRead"/> (after <see cref="QualityControlViewModel.Units"/> is replaced) and rebuilds the grid.</summary>
    private void ApplyGridData(QcSiteData loaded)
    {
        GridToday = loaded.Today;
        SiteDue = Units.Sum(u => u.Due);
        SiteMissed = Units.Sum(u => u.Missed);
        SiteFailed = Units.Sum(u => u.Failed);

        var keep = SelectedUnitChoice?.Unit?.Unit.id;   // read here: Retry runs the load again later
        _replacingChoices = true;
        try
        {
            UnitChoices.ReplaceAll(new[] { new QcUnitChoice(AllUnitsLabel, null) }.Concat(Units.Select(u => new QcUnitChoice(u.Label, u))));
            SelectedUnitChoice = UnitChoices.FirstOrDefault(c => keep is not null && c.Unit?.Unit.id == keep) ?? UnitChoices[0];
        }
        finally
        {
            _replacingChoices = false;
        }

        OnPropertyChanged(nameof(GridHint));
        RebuildGrid();
        RebuildOverview();
    }

    private void RebuildGrid()
    {
        var single = SelectedUnitChoice?.Unit?.Unit.id;
        if (_site is not { } site)
        {
            GridUnits.Clear();
            GridDays = Array.Empty<DateTime>();
            ShownUnit = null;
            return;
        }

        var days = single is null ? QcDayGrid.TwoWeeks : QcDayGrid.FourWeeks;
        GridDays = QcDayGrid.Days(site.Today, days);
        GridUnits.ReplaceAll(Units.Where(u => single is null || u.Unit.id == single)
            .Select(u => BuildGridUnit(u, site.Today, days, showsBar: single is null)).ToList());
        ShownUnit = single is null ? null : GridUnits.FirstOrDefault();
        MarkGridSelection();
    }

    private QcGridUnit BuildGridUnit(QcUnitRow unit, DateTime today, int days, bool showsBar)
    {
        var items = unit.Unit.id is { } id && _unitItems.TryGetValue(id, out var list) ? list : new List<QcDueItem>();
        var rows = items.Select(item =>
        {
            var records = _siteRecords[item.Check.Id ?? 0].ToList();
            var outOfLimit = QcStanding.IsOutOfLimit(item, records, today);
            return new QcGridRow(item, outOfLimit, QcDayGrid.Cells(item.Check, item.State, records, today, days), today, SelectFromGrid);
        }).ToList();
        var canAddStandard = CanEdit && rows.Count == 0 && QualityControl.StandardChecks(unit.Unit.Modality).Count > 0;
        return new QcGridUnit(unit, rows, showsBar, CanEdit, canAddStandard, OpenUnit, AddCheckFor, AddStandardChecksFor);
    }

    /// <summary>Whether a checklist item's latest value of today (or this week) is out of limit, from the site last read.</summary>
    private bool IsOutOfLimitNow(QcDueItem item) => QcStanding.IsOutOfLimit(item, _siteRecords[item.Check.Id ?? 0], GridToday);

    /// <summary>Rings the selected check's row and its picked mark.</summary>
    private void MarkGridSelection()
    {
        var id = SelectedCheck?.Check.Id;
        foreach (var row in GridUnits.SelectMany(u => u.Rows))
        {
            var on = id is not null && row.CheckId == id;
            row.IsSelected = on;
            row.SelectedDay = on ? SelectedDay : null;
        }
    }

    /// <summary>
    /// A row or a mark of the grid was picked: selects its unit and check as the old lists did (so the detail shows it),
    /// and the record's day when the mark holds one.
    /// </summary>
    internal void SelectFromGrid(QcGridRow row, QcDayCell? cell)
    {
        if (Units.FirstOrDefault(u => u.Unit.id == row.UnitId) is not { } unit) return;
        _pickingFromGrid = true;
        try
        {
            _selectedDayCheckId = row.CheckId;
            SelectedDay = cell?.Record?.Performed.Date;
            if (!ReferenceEquals(SelectedUnit, unit))
            {
                _pendingCheckId = row.CheckId;
                SelectedUnit = unit;
            }

            if (Checks.FirstOrDefault(c => c.Check.Id == row.CheckId) is { } check && !ReferenceEquals(SelectedCheck, check))
                SelectedCheck = check;
        }
        finally
        {
            _pickingFromGrid = false;
        }

        MarkGridSelection();
    }

    /// <summary>*Open This Unit* on a unit's bar: the single-unit view of that unit.</summary>
    private void OpenUnit(QcGridUnit unit)
    {
        if (UnitChoices.FirstOrDefault(c => c.Unit?.Unit.id == unit.Unit.Unit.id) is { } choice) SelectedUnitChoice = choice;
    }

    /// <summary>*Add Check* on a unit's bar: the same dialog as Add Check (Ctrl+N), for that unit.</summary>
    private void AddCheckFor(QcGridUnit unit)
    {
        if (!CanEdit || unit.Unit.Unit.id is not { } unitId) return;
        OpenEditor(new QcCheck { UnitId = unitId });
    }

    /// <summary>*Add Standard Checks* on a unit's line: selects the unit, then the page's own command (same guards).</summary>
    private void AddStandardChecksFor(QcGridUnit unit)
    {
        if (!ReferenceEquals(SelectedUnit, unit.Unit)) SelectedUnit = unit.Unit;
        AddStandardChecksCommand.Execute(null);
    }
}
