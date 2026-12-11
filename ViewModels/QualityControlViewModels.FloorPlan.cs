using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Qc;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

// The QC page's open site (D-QC floor plan): the overview panel (health rings, this week, the last four weeks), the floor
// plan of room tiles by modality and the Model families view. A tile opens its unit in the details bar, which is the
// single-unit view under the tile's row (SelectedUnitChoice set to the unit): the day grid over four weeks and the selected
// check, so Record, Edit, Retire, the history, the trend and the images work as before. Everything here is built from the
// site read (QcSiteData) the grid already uses; nothing is read on its own.
public partial class QualityControlViewModel
{
    /// <summary>Each unit's checks with their cells over the site read's four weeks, by unit id.</summary>
    private Dictionary<int, List<QcCheckCells>> _unitCells = new();

    /// <summary>The floor plan's groups (one per modality), each in rows of <see cref="TileColumns"/> tiles.</summary>
    public BulkObservableCollection<FloorPlanGroup<QcRoomTile>> FloorGroups { get; } = new();

    /// <summary>The Model families view: one row per make and model.</summary>
    public BulkObservableCollection<QcFamilyRow> Families { get; } = new();

    /// <summary>The overview's Health tab: the whole site, then each modality with a checklist.</summary>
    public BulkObservableCollection<QcHealthRing> HealthRings { get; } = new();

    /// <summary>The overview's Week tab: the seven days of the week shown.</summary>
    public BulkObservableCollection<QcCalendarDay> WeekDays { get; } = new();

    /// <summary>The overview's Month tab: the last four weeks, Monday first.</summary>
    public BulkObservableCollection<QcCalendarDay> MonthDays { get; } = new();

    /// <summary>The view of the open site: the floor plan or the model families.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsFloorPlanView), nameof(IsFamiliesView))]
    private QcSiteView _siteView = QcSiteView.FloorPlan;

    public bool IsFloorPlanView => SiteView == QcSiteView.FloorPlan;
    public bool IsFamiliesView => SiteView == QcSiteView.ModelFamilies;

    [RelayCommand]
    private void ShowFloorPlan() => SiteView = QcSiteView.FloorPlan;

    [RelayCommand]
    private void ShowFamilies() => SiteView = QcSiteView.ModelFamilies;

    /// <summary>Tiles per row of the floor plan; the view sets it from its width.</summary>
    [ObservableProperty] private int _tileColumns = 4;

    partial void OnTileColumnsChanged(int value) => RebuildFloorPlan();

    /// <summary>The overview panel shows its tab; folded, it is a one-line summary.</summary>
    [ObservableProperty] private bool _isOverviewOpen = true;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsHealthTab), nameof(IsWeekTab), nameof(IsMonthTab), nameof(OverviewTabIndex))]
    private QcOverviewTab _overviewTab = QcOverviewTab.Health;

    /// <summary>The Week and Month calendars have been opened once: until then they are not built (QC-09).</summary>
    private bool _calendarOpened;

    partial void OnOverviewTabChanged(QcOverviewTab value)
    {
        if (value == QcOverviewTab.Health || _calendarOpened) return;
        _calendarOpened = true;
        RebuildCalendar();
        OnPropertyChanged(nameof(WeekTitle));
    }

    /// <summary>The overview's tabs (S6, QC-07): Health, Week, Month. Picking one opens a folded overview.</summary>
    public int OverviewTabIndex
    {
        get => (int)OverviewTab;
        set
        {
            if (value is < 0 or > (int)QcOverviewTab.Month) return;
            OverviewTab = (QcOverviewTab)value;
            IsOverviewOpen = true;
        }
    }

    /// <summary>The view switch (QC-07, a Segmented control): the floor plan is shown.</summary>
    public bool IsFloorPlanChecked
    {
        get => IsFloorPlanView;
        set
        {
            if (value) SiteView = QcSiteView.FloorPlan;
        }
    }

    /// <summary>The view switch: the model families are shown.</summary>
    public bool IsFamiliesChecked
    {
        get => IsFamiliesView;
        set
        {
            if (value) SiteView = QcSiteView.ModelFamilies;
        }
    }

    partial void OnSiteViewChanged(QcSiteView value)
    {
        OnPropertyChanged(nameof(IsFloorPlanChecked));
        OnPropertyChanged(nameof(IsFamiliesChecked));
    }

    public bool IsHealthTab => OverviewTab == QcOverviewTab.Health;
    public bool IsWeekTab => OverviewTab == QcOverviewTab.Week;
    public bool IsMonthTab => OverviewTab == QcOverviewTab.Month;

    /// <summary>A tab of the overview: opens it; the tab already open folds the panel.</summary>
    [RelayCommand]
    private void ShowOverviewTab(QcOverviewTab tab)
    {
        if (IsOverviewOpen && OverviewTab == tab)
        {
            IsOverviewOpen = false;
            return;
        }

        OverviewTab = tab;
        IsOverviewOpen = true;
    }

    [RelayCommand]
    private void ToggleOverview() => IsOverviewOpen = !IsOverviewOpen;

    /// <summary>The week the Week tab shows: 0 is the first of the four weeks read, 3 this week.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(WeekTitle), nameof(CanShowEarlierWeek), nameof(CanShowLaterWeek))]
    private int _weekIndex = QcDayGrid.Weeks(QcDayGrid.FourWeeks) - 1;

    partial void OnWeekIndexChanged(int value) => RebuildCalendar();

    public bool CanShowEarlierWeek => WeekIndex > 0;
    public bool CanShowLaterWeek => WeekIndex < QcDayGrid.Weeks(QcDayGrid.FourWeeks) - 1;

    public string WeekTitle => _site is null ? string.Empty
        : QcDayGrid.WeekTitle(QcDayGrid.FirstDay(_site.Today, QcDayGrid.FourWeeks).AddDays(7 * WeekIndex), _site.Today);

    [RelayCommand]
    private void ShowEarlierWeek()
    {
        if (CanShowEarlierWeek) WeekIndex--;
    }

    [RelayCommand]
    private void ShowLaterWeek()
    {
        if (CanShowLaterWeek) WeekIndex++;
    }

    /// <summary>The day the floor plan shows; null for today. Picked in the week or month calendar.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsShowingPastDay), nameof(ShownDayText), nameof(ShownDayChip))]
    private DateTime? _focusDay;

    partial void OnFocusDayChanged(DateTime? value)
    {
        RebuildFloorPlan();
        foreach (var day in WeekDays.Concat(MonthDays)) day.IsFocused = day.Day == ShownDay;
    }

    /// <summary>The day the tiles show: the picked day, or today.</summary>
    public DateTime ShownDay => FocusDay ?? GridToday.Date;

    /// <summary>The floor plan shows an earlier day (the "Back to today" bar).</summary>
    public bool IsShowingPastDay => FocusDay is { } d && d.Date != GridToday.Date;

    public string ShownDayText => $"Showing the site as it was on {ShownDay:dddd d MMMM}";

    /// <summary>The removable chip for a past day (QC-07): "Showing Tue 1 Dec"; its × goes back to today.</summary>
    public string ShownDayChip => $"Showing {ShownDay:ddd d MMM}";

    [RelayCommand]
    private void BackToToday() => FocusDay = null;

    /// <summary>The overview's folded line: "Site 97% on time · 11 due · 2 out of limit · 26 without a checklist".</summary>
    [ObservableProperty] private string _overviewSummary = string.Empty;

    /// <summary>Units of the site with no checklist (the coverage card on the Health tab).</summary>
    [ObservableProperty] private int _unitsWithoutChecklist;

    /// <summary>The unit open in the details bar (the single-unit view's unit), or null.</summary>
    private int? OpenUnitId => SelectedUnitChoice?.Unit?.Unit.id;

    /// <summary>A tile or room chip: opens its unit in the details bar; the open unit's tile closes it.</summary>
    private void OpenTile(QcRoomTile tile)
    {
        if (OpenUnitId == tile.UnitId)
        {
            ShowAllUnits();
            return;
        }

        if (UnitChoices.FirstOrDefault(c => c.Unit?.Unit.id == tile.UnitId) is { } choice) SelectedUnitChoice = choice;
    }

    /// <summary>A day of the week or month calendar: the floor plan shows that day (today clears the pick).</summary>
    private void PickDay(QcCalendarDay day)
    {
        if (day.IsFuture) return;
        FocusDay = day.Day == GridToday.Date ? null : day.Day;
    }

    /// <summary>Builds the overview and both views from the site read (after <see cref="ApplyGridData"/> or <see cref="ClearGrid"/>).</summary>
    private void RebuildOverview()
    {
        _unitCells = new Dictionary<int, List<QcCheckCells>>();
        if (_site is { } site)
        {
            var first = QcDayGrid.FirstDay(site.Today, QcDayGrid.FourWeeks);
            foreach (var (unitId, items) in _unitItems)
                _unitCells[unitId] = items.Select(item => new QcCheckCells(item.Check,
                    QcDayGrid.Cells(item.Check, item.State, _siteRecords[item.Check.Id ?? 0], site.Today, QcDayGrid.FourWeeks, site.Closed[item.Check.UnitId]), first)).ToList();
        }

        if (FocusDay is { } focus && (_site is null || focus.Date >= GridToday.Date || focus.Date < QcDayGrid.FirstDay(GridToday, QcDayGrid.FourWeeks)))
            FocusDay = null;   // a day outside the read (another site, or a new day) is forgotten

        UnitsWithoutChecklist = Units.Count(u => !HasChecklist(u));
        RebuildHealth();
        RebuildCalendar();
        RebuildFloorPlan();
        OnPropertyChanged(nameof(WeekTitle));
        var site0 = HealthRings.FirstOrDefault();
        OverviewSummary = _site is null ? string.Empty
            : string.Join(" · ", new[]
            {
                site0?.Share is not null ? $"Site {site0.PercentText} on time" : null,
                $"{SiteDue} due",
                SiteMissed > 0 ? $"{SiteMissed} missed" : null,
                $"{SiteFailed} out of limit",
                UnitsWithoutChecklist > 0 ? $"{UnitsWithoutChecklist.Plural("unit")} without a checklist" : null
            }.Where(s => s is not null));
    }

    private bool HasChecklist(QcUnitRow unit) => unit.Unit.id is { } id && _unitItems.TryGetValue(id, out var items) && items.Count > 0;

    private List<QcCheckCells> CellsOf(QcUnitRow unit) =>
        unit.Unit.id is { } id && _unitCells.TryGetValue(id, out var cells) ? cells : new List<QcCheckCells>();

    private void RebuildHealth()
    {
        if (_site is null)
        {
            HealthRings.Clear();
            return;
        }

        var rings = new List<QcHealthRing>
        {
            new("Whole site", QcSiteOverview.OnTimeShare(_unitCells.Values.SelectMany(c => c), _site.Today), "recorded on time, last 7 days")
        };
        foreach (var modality in Units.GroupBy(u => u.Unit.Modality ?? "Other").OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
        {
            var covered = modality.Count(HasChecklist);
            if (covered == 0) continue;
            rings.Add(new QcHealthRing(modality.Key, QcSiteOverview.OnTimeShare(modality.SelectMany(CellsOf), _site.Today),
                $"{covered} of {modality.Count().Plural("unit")} covered"));
        }

        HealthRings.ReplaceAll(rings);
    }

    private void RebuildCalendar()
    {
        if (_site is not { } site || !_calendarOpened)
        {
            WeekDays.Clear();
            MonthDays.Clear();
            return;
        }

        var all = _unitCells.Values.SelectMany(c => c).ToList();
        var days = QcDayGrid.Days(site.Today, QcDayGrid.FourWeeks);
        var shown = ShownDay;
        var month = days.Select(d => new QcCalendarDay(QcSiteOverview.CountsOn(all, d, site.Today), site.Today, d == shown, PickDay)).ToList();
        MonthDays.ReplaceAll(month);
        WeekDays.ReplaceAll(month.Skip(7 * WeekIndex).Take(7).ToList());
    }

    /// <summary>What the floor plan's rows are made of: when it is unchanged a rebuild updates the tiles in place.</summary>
    private string? _floorLayout;

    /// <summary>
    /// The tiles and families for the day shown, with the details bar under the open unit. When the rows would come out the
    /// same (same units, rooms, checklists, columns and open unit) the tiles are updated in place instead, so the details
    /// bar under them is not rebuilt: after Record or a reload it keeps its focus and scroll.
    /// </summary>
    private void RebuildFloorPlan()
    {
        if (_site is null)
        {
            _floorLayout = null;
            FloorGroups.Clear();
            Families.Clear();
            return;
        }

        var day = ShownDay;
        var today = GridToday.Date;
        var open = OpenUnitId;
        var columns = Math.Max(1, TileColumns);
        var layout = $"{columns}|{open}|" + string.Join(";", Units.Select(u =>
            $"{u.Unit.id}:{u.Unit.Room}:{u.Unit.Modality}:{ExportService.UnitLabel(u.Unit)}:{HasChecklist(u)}"));
        if (layout == _floorLayout)
        {
            var units = Units.Where(u => u.Unit.id is not null).ToDictionary(u => u.Unit.id!.Value);
            var shown = FloorGroups.SelectMany(g => g.Rows).SelectMany(r => r.Tiles).Concat(Families.SelectMany(f => f.Rooms));
            foreach (var tile in shown)
                if (units.TryGetValue(tile.UnitId, out var unit))
                {
                    var (status, due, note) = TileState(unit, day, today);
                    tile.Update(unit, status, due, note, tile.UnitId == open);
                }

            return;
        }

        _floorLayout = layout;
        var tiles = Units.Select(u => BuildTile(u, day, today, open)).ToList();

        var groups = tiles.GroupBy(t => t.Unit.Unit.Modality ?? "Other").OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase).Select(g =>
        {
            var list = g.OrderBy(t => t.Room, StringComparer.CurrentCultureIgnoreCase).ToList();
            var setUp = list.Count(t => !t.HasNoChecklist);
            // The details bar of the open unit sits under the row that holds its tile.
            return FloorPlanGroup<QcRoomTile>.Of(g.Key, $"{setUp} of {list.Count} set up", list, columns,
                chunk => chunk.Any(t => t.UnitId == open) ? this : null);
        }).ToList();
        FloorGroups.ReplaceAll(groups);

        // A family's room chips are tiles of their own (a tile belongs to one parent at a time).
        var chips = Units.Select(u => BuildTile(u, day, today, open)).ToList();
        var families = chips.GroupBy(t => ExportService.UnitLabel(t.Unit.Unit), StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(g => g.First().Unit.Unit.Modality, StringComparer.CurrentCultureIgnoreCase).ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(g =>
            {
                var rooms = g.OrderBy(t => t.Room, StringComparer.CurrentCultureIgnoreCase).ToList();
                return new QcFamilyRow(g.Key, rooms[0].Unit.Unit.Modality ?? string.Empty, rooms, rooms.Count(t => !t.HasNoChecklist),
                    rooms.Any(t => t.UnitId == open) ? this : null);
            }).ToList();
        Families.ReplaceAll(families);
    }

    private QcRoomTile BuildTile(QcUnitRow unit, DateTime day, DateTime today, int? open)
    {
        var (status, due, note) = TileState(unit, day, today);
        return new QcRoomTile(unit, status, due, note, unit.Unit.id == open, OpenTile);
    }

    /// <summary>
    /// A unit's tile on <paramref name="day"/>: its status, its checks due and a note. On today's plan a missed check (the
    /// band's Missed, which may be last working day's) makes the tile Missed, and a problem earlier this week that today's
    /// status does not show stays as a note.
    /// </summary>
    private (QcDayStatus Status, int Due, string? Note) TileState(QcUnitRow unit, DateTime day, DateTime today)
    {
        var cells = CellsOf(unit);
        var status = QcSiteOverview.StatusOn(cells, day, today);
        string? note = null;
        if (day == today)
        {
            if (unit.Missed > 0 && status < QcDayStatus.Missed) status = QcDayStatus.Missed;
            if (status < QcDayStatus.OutOfLimit)
            {
                var weekStart = QualityControl.StartOfWeek(today);
                var earlier = Enumerable.Range(0, (today - weekStart).Days).Select(i => QcSiteOverview.StatusOn(cells, weekStart.AddDays(i), today)).ToList();
                if (earlier.Contains(QcDayStatus.OutOfLimit)) note = "Out of limit earlier this week";
                else if (status < QcDayStatus.Missed && earlier.Contains(QcDayStatus.Missed)) note = "Missed earlier this week";
            }
        }

        return (status, QcSiteOverview.DueOn(cells, day, today), note);
    }
}
