using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>One unit as read for the QC page: its checks' standing today and its due, missed and out-of-limit counts.</summary>
internal sealed record QcUnitData(Units Unit, List<QcDueItem> Items, int Due, int Missed, int Failed);

/// <summary>A site as read for the QC page: its units, and every record of the site in the day grid's widest range.</summary>
internal sealed record QcSiteData(DateTime Today, List<QcUnitData> Units, List<QcRecord> Records)
{
    /// <summary>Each unit's closed days in the grid's weeks (QC.08).</summary>
    public ILookup<int, QcClosedRange> Closed { get; init; } = Array.Empty<QcClosedRange>().ToLookup(r => r.UnitId);

    /// <summary>Each unit's open QC hold (QC.14).</summary>
    public IReadOnlyDictionary<int, QcHold> Holds { get; init; } = new Dictionary<int, QcHold>();
}

/// <summary>An entry of the QC page's Unit drop-down: "All units" (<see cref="Unit"/> null) or one unit of the site.</summary>
public sealed record QcUnitChoice(string Label, QcUnitRow? Unit);

/// <summary>
/// One check's row in the QC page's day grid: its name, frequency and limits, a cell per day (or per week), and its
/// status. Selecting the row or one of its marks goes through the delegate the page passes in (D52).
/// </summary>
public sealed partial class QcGridRow : ObservableObject
{
    private readonly Action<QcGridRow, QcDayCell?> _select;

    public QcGridRow(QcDueItem item, bool outOfLimit, IReadOnlyList<QcDayCell> cells, DateTime today, Action<QcGridRow, QcDayCell?> select)
    {
        Item = item;
        IsOutOfLimit = outOfLimit;
        Cells = cells;
        Today = today;
        _select = select;
    }

    public QcDueItem Item { get; }
    public QcCheck Check => Item.Check;
    public int CheckId => Check.Id ?? 0;
    public int UnitId => Check.UnitId;
    public string Name => Check.Name;

    /// <summary>The line under the name: "Daily · -7 to 7 HU".</summary>
    public string Detail => $"{Check.Frequency} · {Check.LimitText}";

    /// <summary>The row's cells (<see cref="QcDayGrid.Cells"/>).</summary>
    public IReadOnlyList<QcDayCell> Cells { get; }

    /// <summary>The day the grid was read for: its column is outlined.</summary>
    public DateTime Today { get; }

    /// <summary>Done, but the latest value of the current period failed its limits.</summary>
    public bool IsOutOfLimit { get; }

    public string StateText => QcDayGrid.StateText(Check, Item.State, IsOutOfLimit);
    public bool IsDoneInLimit => Item.State == QcDueState.Done && !IsOutOfLimit;
    public bool IsDoneOutOfLimit => Item.State == QcDueState.Done && IsOutOfLimit;
    public bool IsMissed => Item.State == QcDueState.Missed;
    public bool IsDue => Item.State == QcDueState.Due;

    /// <summary>Today is not one of the daily check's working days (the neutral "Not due today" chip).</summary>
    public bool IsNotDue => Item.State == QcDueState.NotDue;

    /// <summary>The row's pill tone (S5, DQC-08): Due info, Missed warn, out of limit bad, done ok, not due neutral.</summary>
    public string StatusTone => Item.State switch
    {
        QcDueState.Done => IsOutOfLimit ? Olympus_2.Controls.StatusBadgeCell.Bad : Olympus_2.Controls.StatusBadgeCell.Ok,
        QcDueState.Missed => Olympus_2.Controls.StatusBadgeCell.Warn,
        QcDueState.Due => Olympus_2.Controls.StatusBadgeCell.Info,
        _ => Olympus_2.Controls.StatusBadgeCell.Neutral
    };

    /// <summary>This row's check is the page's selected check.</summary>
    [ObservableProperty] private bool _isSelected;

    /// <summary>The day of the selected record when this row is selected (its mark is ringed); null otherwise.</summary>
    [ObservableProperty] private DateTime? _selectedDay;

    /// <summary>Selects the row's check.</summary>
    [RelayCommand]
    private void Select() => _select(this, null);

    /// <summary>Selects the row's check and, when the cell holds a record, that record's day.</summary>
    [RelayCommand]
    private void SelectCell(QcDayCell? cell) => _select(this, cell);
}

/// <summary>
/// One unit in the QC page's day grid: the full-width bar (name, modality · room · S/N, status, Add Check, Open This
/// Unit) and its check rows. Its commands go through the delegates the page passes in (D52).
/// </summary>
public sealed partial class QcGridUnit
{
    private readonly Action<QcGridUnit> _open;
    private readonly Action<QcGridUnit> _addCheck;
    private readonly Action<QcGridUnit> _addStandard;

    public QcGridUnit(QcUnitRow unit, IReadOnlyList<QcGridRow> rows, bool showsBar, bool canEdit, bool canAddStandard,
        Action<QcGridUnit> open, Action<QcGridUnit> addCheck, Action<QcGridUnit> addStandard)
    {
        Unit = unit;
        Rows = rows;
        ShowsBar = showsBar;
        CanEdit = canEdit;
        CanAddStandard = canAddStandard;
        _open = open;
        _addCheck = addCheck;
        _addStandard = addStandard;
    }

    public QcUnitRow Unit { get; }
    public IReadOnlyList<QcGridRow> Rows { get; }

    /// <summary>False in the single-unit view, whose header shows the unit instead.</summary>
    public bool ShowsBar { get; }

    public bool CanEdit { get; }

    /// <summary>The unit has no checklist and standard checks exist for its modality.</summary>
    public bool CanAddStandard { get; }

    public string Name => ExportService.UnitLabel(Unit.Unit);

    /// <summary>"CT · Room 5 · S/N DEMO-CT-904".</summary>
    public string Detail => string.Join(" · ", new[] { Unit.Unit.Modality, Unit.Detail }.Where(s => !string.IsNullOrEmpty(s)));

    public bool HasNoChecklist => Rows.Count == 0;

    /// <summary>The "no checklist yet" line under the bar (all-units view only).</summary>
    public bool ShowsNoChecklistLine => ShowsBar && HasNoChecklist;

    /// <summary>The page's words (DQC-05): "No checklist" for staff, "No checks set up yet" for a technologist.</summary>
    public QcWords Words { get; init; } = QcWords.Staff;

    public string StatusText => HasNoChecklist && !Unit.NeedsAttention ? Words.NoChecklist : Unit.StatusText;

    /// <summary>The bar's pill tone (DQC-08): the unit's tone, neutral without a checklist.</summary>
    public string StatusTone => HasNoChecklist && !Unit.NeedsAttention ? Olympus_2.Controls.StatusBadgeCell.Neutral : Unit.StatusTone;
    public bool IsUpToDate => !HasNoChecklist && Unit.IsUpToDate;
    public bool NeedsAttention => Unit.NeedsAttention;
    public bool IsDueOnly => Unit.IsDueOnly;
    public bool IsNoChecklist => HasNoChecklist && !Unit.NeedsAttention;

    /// <summary>*Open This Unit*: shows this unit on its own (the single-unit view).</summary>
    [RelayCommand]
    private void Open() => _open(this);

    /// <summary>*Add Check* on the unit's bar: the Add QC Check dialog for this unit.</summary>
    [RelayCommand]
    private void AddCheck() => _addCheck(this);

    /// <summary>*Add Standard Checks* for a unit with no checklist.</summary>
    [RelayCommand]
    private void AddStandardChecks() => _addStandard(this);
}
