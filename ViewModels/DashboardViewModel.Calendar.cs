using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>The Dashboard's calendar zoom: Day, Week or Month.</summary>
public partial class DashboardViewModel
{
    /* ===== Calendar zoom: Day, Week or Month (the month grid) ===== */

    /// <summary>How much of the calendar the Today panel shows: Week (the strip) by default; Month is the six-week grid.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDayZoom))]
    [NotifyPropertyChangedFor(nameof(IsWeekZoom))]
    [NotifyPropertyChangedFor(nameof(IsMonthZoom))]
    [NotifyPropertyChangedFor(nameof(PeriodTitle))]
    [NotifyPropertyChangedFor(nameof(PeriodSummary))]
    [NotifyPropertyChangedFor(nameof(PreviousPeriodTip))]
    [NotifyPropertyChangedFor(nameof(NextPeriodTip))]
    private CalendarZoom _zoom = CalendarZoom.Week;

    partial void OnZoomChanged(CalendarZoom value)
    {
        if (value == CalendarZoom.Week) BuildWeek();
        else if (value == CalendarZoom.Month && DisplayMonth != new DateTime(SelectedDate.Year, SelectedDate.Month, 1))
            DisplayMonth = new DateTime(SelectedDate.Year, SelectedDate.Month, 1);   // back on the selected day's month
    }

    public bool IsDayZoom => Zoom == CalendarZoom.Day;
    public bool IsWeekZoom => Zoom == CalendarZoom.Week;
    public bool IsMonthZoom => Zoom == CalendarZoom.Month;

    [RelayCommand]
    private void SetZoom(CalendarZoom zoom) => Zoom = zoom;

    /// <summary>The Sunday that starts the selected day's week.</summary>
    public DateTime WeekStart => SelectedDate.Date.AddDays(-(int)SelectedDate.DayOfWeek);

    /// <summary>The seven days (Sunday first) of the selected day's week, with their task counts (Week zoom).</summary>
    public BulkObservableCollection<CalendarDayCell> WeekDays { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WeekSummary))]
    [NotifyPropertyChangedFor(nameof(PeriodSummary))]
    private int _weekTaskCount;

    public string WeekSummary => WeekTaskCount switch
    {
        0 => "No tasks this week",
        1 => "Tasks on 1 day this week",
        _ => $"Tasks on {WeekTaskCount} days this week",
    };

    /// <summary>The title over the calendar: the day, the week's dates or the month.</summary>
    public string PeriodTitle => Zoom switch
    {
        CalendarZoom.Day => SelectedDate.ToString("D", CultureInfo.CurrentCulture),
        CalendarZoom.Week => WeekStart.ToString("MMM d", CultureInfo.CurrentCulture) + " – "
                             + WeekStart.AddDays(6).ToString("MMM d, yyyy", CultureInfo.CurrentCulture),
        _ => MonthTitle
    };

    public string PeriodSummary => Zoom switch
    {
        CalendarZoom.Day => TaskSummary,
        CalendarZoom.Week => WeekSummary,
        _ => MonthSummary
    };

    public string PreviousPeriodTip => Zoom switch
    {
        CalendarZoom.Day => "Previous day",
        CalendarZoom.Week => "Previous week",
        _ => "Previous month"
    };

    public string NextPeriodTip => Zoom switch
    {
        CalendarZoom.Day => "Next day",
        CalendarZoom.Week => "Next week",
        _ => "Next month"
    };

    /// <summary>Steps back a day, a week or a month, by the zoom.</summary>
    [RelayCommand]
    private void PreviousPeriod()
    {
        switch (Zoom)
        {
            case CalendarZoom.Day: SelectedDate = SelectedDate.AddDays(-1); break;
            case CalendarZoom.Week: SelectedDate = SelectedDate.AddDays(-7); break;
            default: PreviousMonth(); break;
        }
    }

    /// <summary>Steps on a day, a week or a month, by the zoom.</summary>
    [RelayCommand]
    private void NextPeriod()
    {
        switch (Zoom)
        {
            case CalendarZoom.Day: SelectedDate = SelectedDate.AddDays(1); break;
            case CalendarZoom.Week: SelectedDate = SelectedDate.AddDays(7); break;
            default: NextMonth(); break;
        }
    }

    // The week the strip was last loaded for: cells of another week never stay on screen.
    private DateTime? _gridWeek;

    /// <summary>Reloads the week strip's task counts (only while the Week zoom is shown).</summary>
    private void BuildWeek()
    {
        if (Zoom != CalendarZoom.Week) return;
        var start = WeekStart;
        if (_gridWeek != start)
        {
            _gridWeek = start;
            WeekDays.Clear();
            WeekTaskCount = 0;
        }

        var end = start.AddDays(6);
        var user = CurrentUser;
        var board = BoardFilterId;
        _ = Loading.Run("the week", () => CalendarTaskRepository.GetTaskCountsByDay(start, end, user, board), counts =>
        {
            WeekDays.ReplaceAll(Enumerable.Range(0, 7).Select(i =>
            {
                var day = start.AddDays(i);
                return new CalendarDayCell(day, true)
                {
                    TaskCount = counts.GetValueOrDefault(day),
                    IsSelected = day == SelectedDate.Date,
                };
            }));
            WeekTaskCount = counts.Keys.Count(d => d >= start && d <= end);
        });
    }
}

/// <summary>How much of the calendar the Dashboard's Schedule shows.</summary>
public enum CalendarZoom
{
    Day,
    Week,
    Month
}
