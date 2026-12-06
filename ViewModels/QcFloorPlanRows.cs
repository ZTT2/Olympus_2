using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.Qc;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>The QC page's views of an open site: the floor plan (room tiles by modality) or the model families.</summary>
public enum QcSiteView
{
    FloorPlan,
    ModelFamilies
}

/// <summary>The tabs of the QC page's overview panel.</summary>
public enum QcOverviewTab
{
    Health,
    Week,
    Month
}

/// <summary>
/// One unit as a room tile of the QC page's floor plan (and a room chip of a model family): the room, the model, its
/// status on the day shown and a note when it had a problem earlier this week. Opening it goes through the delegate the
/// page passes in (D52).
/// </summary>
public sealed partial class QcRoomTile : ObservableObject
{
    private readonly Action<QcRoomTile> _open;

    public QcRoomTile(QcUnitRow unit, QcDayStatus status, int due, string? note, bool isSelected, Action<QcRoomTile> open)
    {
        _open = open;
        Unit = unit;
        Status = status;
        StatusText = QcSiteOverview.StatusText(status, due);
        Note = note;
        _isSelected = isSelected;
    }

    public QcUnitRow Unit { get; private set; }
    public int UnitId => Unit.Unit.id ?? 0;
    public QcDayStatus Status { get; private set; }

    /// <summary>The tile's big label: the room, or the unit's name when it has no room.</summary>
    public string Room => Unit.Unit.Room is { Length: > 0 } r ? r : ExportService.UnitLabel(Unit.Unit);

    /// <summary>The line under the room: make and model (empty when the room label is already the name).</summary>
    public string Model => Unit.Unit.Room is { Length: > 0 } ? ExportService.UnitLabel(Unit.Unit) : Unit.Unit.Modality ?? string.Empty;

    /// <summary>"Out of limit", "2 due", "Done", "No checklist"…</summary>
    public string StatusText { get; private set; }

    /// <summary>A problem earlier this week that the day shown does not show ("Out of limit earlier this week").</summary>
    public string? Note { get; private set; }

    public bool HasNote => !string.IsNullOrEmpty(Note);

    /// <summary>The tile's tooltip: the unit in one line, then its status.</summary>
    public string ToolTip => $"{Unit.Line}\n{StatusText}";

    public bool IsOutOfLimit => Status == QcDayStatus.OutOfLimit;
    public bool IsMissed => Status is QcDayStatus.Missed or QcDayStatus.NotRecorded;
    public bool IsDue => Status == QcDayStatus.Due;
    public bool IsDone => Status == QcDayStatus.Done;
    public bool HasNoChecklist => Status == QcDayStatus.NoChecklist;
    public bool IsQuiet => Status is QcDayStatus.NoChecklist or QcDayStatus.NothingScheduled;

    /// <summary>This tile's unit is open in the details bar.</summary>
    [ObservableProperty] private bool _isSelected;

    private static readonly string[] Shown =
    [
        nameof(Unit), nameof(UnitId), nameof(Status), nameof(Room), nameof(Model), nameof(StatusText), nameof(Note), nameof(HasNote),
        nameof(ToolTip), nameof(IsOutOfLimit), nameof(IsMissed), nameof(IsDue), nameof(IsDone), nameof(HasNoChecklist), nameof(IsQuiet)
    ];

    /// <summary>
    /// Shows a newer read of the same unit in place (after Record, a reload or another day picked), so the rows and the
    /// details bar under them stay as they are: the bar keeps its focus and scroll.
    /// </summary>
    internal void Update(QcUnitRow unit, QcDayStatus status, int due, string? note, bool isSelected)
    {
        Unit = unit;
        Status = status;
        StatusText = QcSiteOverview.StatusText(status, due);
        Note = note;
        foreach (var name in Shown) OnPropertyChanged(name);
        IsSelected = isSelected;
    }

    /// <summary>Opens the unit in the details bar (or closes it when it is already open).</summary>
    [RelayCommand]
    private void Open() => _open(this);
}

/// <summary>
/// One row of room tiles in a floor plan group. The details bar of the open unit sits under the row that holds its tile:
/// <see cref="DetailHost"/> is the page then, null otherwise.
/// </summary>
public sealed record QcTileRow(IReadOnlyList<QcRoomTile> Tiles, object? DetailHost)
{
    public bool HasDetail => DetailHost is not null;
}

/// <summary>A group of the floor plan: one modality's rooms, with how many of them have a checklist.</summary>
public sealed record QcFloorGroup(string Title, string SetUpText, IReadOnlyList<QcTileRow> Rows);

/// <summary>
/// One model family of the QC page's Model families view: every unit of one make and model at the site, as room chips,
/// with how many have a checklist. The details bar of the open unit sits under its family.
/// </summary>
public sealed record QcFamilyRow(string Name, string Modality, IReadOnlyList<QcRoomTile> Rooms, int SetUp, object? DetailHost)
{
    /// <summary>"× 6" for a family of several units; empty for one.</summary>
    public string CountText => Rooms.Count > 1 ? $"× {Rooms.Count}" : string.Empty;

    public bool HasCount => Rooms.Count > 1;
    public string SetUpText => SetUp == Rooms.Count ? "All set up" : SetUp == 0 ? "No checklist" : $"{SetUp} of {Rooms.Count} set up";
    public bool IsAllSetUp => SetUp == Rooms.Count;
    public bool IsPartSetUp => SetUp > 0 && SetUp < Rooms.Count;
    public bool IsNoneSetUp => SetUp == 0;
    public bool HasDetail => DetailHost is not null;
}

/// <summary>A health ring of the overview: the share of checks recorded on time over the last seven days, for the site or a modality.</summary>
public sealed record QcHealthRing(string Title, double? Share, string Caption)
{
    public string PercentText => Share is { } s ? Math.Round(s * 100).ToString(CultureInfo.CurrentCulture) + "%" : "—";
    public bool IsGood => Share >= 0.95;
    public bool IsFair => Share is >= 0.85 and < 0.95;
    public bool IsPoor => Share < 0.85;
    public string ToolTip => Share is null ? $"{Title}: nothing was scheduled in the last seven days" : $"{Title}: {PercentText} of scheduled checks recorded in the last seven days";
}

/// <summary>
/// One day of the overview's week or month calendar: how the site's checks went that day. Picking it shows the floor plan
/// as it was that day (through the delegate the page passes in).
/// </summary>
public sealed partial class QcCalendarDay : ObservableObject
{
    private readonly Action<QcCalendarDay> _pick;

    public QcCalendarDay(QcDayCounts counts, DateTime today, bool isFocused, Action<QcCalendarDay> pick)
    {
        Counts = counts;
        IsToday = counts.Day == today.Date;
        IsFuture = counts.Day > today.Date;
        _isFocused = isFocused;
        _pick = pick;
    }

    public QcDayCounts Counts { get; }
    public DateTime Day => Counts.Day;
    public string DayNumber => Day.Day.ToString(CultureInfo.CurrentCulture);
    public string DayName => Day.ToString("ddd", CultureInfo.CurrentCulture);

    /// <summary>The week calendar's heading: "Mon 30 Nov".</summary>
    public string LongName => Day.ToString("ddd d MMM", CultureInfo.CurrentCulture);

    public bool IsToday { get; }
    public bool IsFuture { get; }
    public bool CanPick => !IsFuture;

    public string RecordedText => Counts.Scheduled == 0 ? (IsFuture ? string.Empty : "Nothing scheduled") : $"{Counts.Recorded} of {Counts.Scheduled} recorded";
    public string OutOfLimitText => $"{Counts.OutOfLimit} out of limit";
    public string MissedText => $"{Counts.Missed + Counts.NotRecorded} not recorded";
    public string DueText => $"{Counts.Due} due";
    public bool HasOutOfLimit => Counts.OutOfLimit > 0;
    public bool HasMissed => Counts.Missed + Counts.NotRecorded > 0;
    public bool HasDue => Counts.Due > 0;

    /// <summary>The share of the day's checks in each state, for the day's bar (0 to 1 each).</summary>
    public double DoneShare => Share(Counts.Done);
    public double OutOfLimitShare => Share(Counts.OutOfLimit);
    public double MissedShare => Share(Counts.Missed + Counts.NotRecorded);
    public double DueShare => Share(Counts.Due);

    private double Share(int n) => Counts.Scheduled == 0 ? 0 : (double)n / Counts.Scheduled;

    public string ToolTip => IsFuture ? Day.ToIsoDay() : $"{Day.ToIsoDay()} · {RecordedText}. Show the floor plan as it was this day.";

    /// <summary>The floor plan shows this day.</summary>
    [ObservableProperty] private bool _isFocused;

    [RelayCommand]
    private void Pick() => _pick(this);
}
