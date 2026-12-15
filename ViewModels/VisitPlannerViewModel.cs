using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Planning;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One unit of the visit planner with the day it is on (a choice of the plan's days).</summary>
public sealed partial class VisitPlanRow : ObservableObject
{
    private readonly Action _changed;

    public VisitPlanRow(PlanUnit unit, IReadOnlyList<string> dayChoices, int day, Action changed)
    {
        Unit = unit;
        DayChoices = dayChoices;
        _day = dayChoices[Math.Clamp(day, 0, dayChoices.Count - 1)];
        _changed = changed;
    }

    public PlanUnit Unit { get; }
    public IReadOnlyList<string> DayChoices { get; }
    public string Details => string.Join(" · ", new[] { Unit.Room, Unit.Window, VisitDayPlan.HoursText(Unit.Hours) }.Where(t => !string.IsNullOrWhiteSpace(t)));

    [ObservableProperty] private string _day;

    public int DayIndex => Math.Max(0, DayChoices.ToList().IndexOf(Day));

    partial void OnDayChanged(string value) => _changed();
}

/// <summary>A day of the visit planner: its date, units, hours (amber over the hours per day) and the kit to pack that day.</summary>
public sealed record VisitPlanDay(string DayText, string Summary, string Packing, bool IsOver, string Warning = "")
{
    /// <summary>A public holiday, time off, or a day or unit that is closed (Q14, Q35): shaded, and said in words.</summary>
    public bool IsShaded => Warning.Length > 0;
}

/// <summary>
/// Plan Visit Days… on a site (SWS.16): the due units split over up to five working days by hours per day, each with its room window
/// (site access); a unit moves to another day by its Day choice. A day shows the kit to pack and instruments booked by others that day
/// (visit packing list). Copy Plan copies it as text. Nothing is stored.
/// </summary>
public sealed partial class VisitPlannerViewModel : ViewModelBase
{
    private readonly DialogManager? _dialog;
    private readonly string _site;
    private readonly IReadOnlyList<PlanUnit> _units;
    private readonly Func<IReadOnlyList<string?>, DateTime, string> _packing;
    private readonly Func<IReadOnlyList<int>, DateTime, string>? _warnings;
    private bool _building;

    public VisitPlannerViewModel(DialogManager? dialog, string site, IReadOnlyList<PlanUnit> units, DateTime firstDay,
        Func<IReadOnlyList<string?>, DateTime, string> packing, Func<IReadOnlyList<int>, DateTime, string>? warnings = null)
    {
        _warnings = warnings;
        _dialog = dialog;
        _site = site;
        _units = units;
        _packing = packing;
        _firstDay = firstDay.Date;
        _dayCount = Math.Clamp((int)Math.Ceiling(units.Sum(u => u.Hours) / DefaultHoursPerDay), 1, VisitDayPlan.MaxDays);
        Lead = $"{site}: {units.Count} units due. Choose the days; move a unit by its Day.";
        Replan();
    }

    public const double DefaultHoursPerDay = 7.5;

    public string Lead { get; }
    public bool HasNoUnits => _units.Count == 0;
    public ObservableCollection<VisitPlanRow> Rows { get; } = new();
    public ObservableCollection<VisitPlanDay> Days { get; } = new();
    public IReadOnlyList<DateTime> Dates { get; private set; } = Array.Empty<DateTime>();
    public IReadOnlyList<int> DayCounts { get; } = Enumerable.Range(1, VisitDayPlan.MaxDays).ToList();
    public IReadOnlyList<double> HoursChoices { get; } = new[] { 4.0, 6.0, 7.5, 8.0, 10.0 };

    [ObservableProperty] private DateTime? _firstDay;
    [ObservableProperty] private int _dayCount;
    [ObservableProperty] private double _hoursPerDay = DefaultHoursPerDay;

    partial void OnFirstDayChanged(DateTime? value) => Replan();
    partial void OnDayCountChanged(int value) => Replan();
    partial void OnHoursPerDayChanged(double value) => Replan();

    /// <summary>A fresh split of the units over the days (each unit's Day choice is reset).</summary>
    [RelayCommand]
    private void Replan()
    {
        Dates = VisitDayPlan.Days(FirstDay ?? DateTime.Today, DayCount);
        var choices = Dates.Select(DayText).ToList();
        var assignment = VisitDayPlan.Assign(_units, Dates.Count, HoursPerDay > 0 ? HoursPerDay : DefaultHoursPerDay);
        _building = true;
        Rows.Clear();
        for (var i = 0; i < _units.Count; i++) Rows.Add(new VisitPlanRow(_units[i], choices, assignment[i], Summarise));
        _building = false;
        Summarise();
    }

    private static string DayText(DateTime d) => d.ToString("ddd d MMM", CultureInfo.CurrentCulture);

    private void Summarise()
    {
        if (_building) return;
        Days.Clear();
        for (var i = 0; i < Dates.Count; i++)
        {
            var mine = Rows.Where(r => r.DayIndex == i).Select(r => r.Unit).ToList();
            var hours = mine.Sum(u => u.Hours);
            var packing = mine.Count == 0 ? "Nothing to pack" : _packing(mine.Select(u => u.Modality).Distinct().ToList(), Dates[i]);
            Days.Add(new VisitPlanDay(DayText(Dates[i]), $"{mine.Count.Plural("unit", "units")} · {VisitDayPlan.HoursText(hours)}", packing, hours > HoursPerDay,
                _warnings?.Invoke(mine.Select(u => u.UnitId).ToList(), Dates[i]) ?? string.Empty));
        }
    }

    /// <summary>The plan as text (<see cref="VisitDayPlan.Text"/>), with each unit on its chosen day.</summary>
    public string PlanText() => VisitDayPlan.Text(_site, Dates, _units, Rows.Select(r => r.DayIndex).ToList());

    [RelayCommand]
    private async Task CopyPlan()
    {
        if (ImageSeriesPicker.MainTopLevel()?.Clipboard is { } clipboard)
            await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, PlanText());
    }

    [RelayCommand]
    private void Close() => _dialog?.Close(this);
}
