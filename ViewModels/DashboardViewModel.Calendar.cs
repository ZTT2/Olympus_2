using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// A task listed under the calendar for the chosen day: a click opens it in the Boards side sheet; its right-click menu has Open on
/// Boards, Edit, Mark Done (<see cref="CanMarkDone"/>) and Delete (administrators).
/// </summary>
public sealed record AgendaTask(int Id, string Name, string When, bool CanMarkDone = false, bool CanDelete = false)
{
    public string AccessibleName => $"{Name}, {When}. Opens the task on Boards; right-click for more.";
}

/// <summary>
/// The Dashboard's calendar (the Schedule): a month of calendar tasks as a Monday-first grid with each day's count, and the
/// chosen day's tasks below it. A day is chosen here, its week opens on Boards, a task opens in the Boards side sheet; Add Task
/// and the right-click menus add and change tasks through the Boards task editor (DashboardViewModel.CalendarEdit). The viewer's
/// own tasks, or the team's for an administrator.
/// </summary>
public partial class DashboardViewModel
{
    /// <summary>The first day of the month the calendar shows.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CalendarTitle), nameof(IsThisMonth))]
    private DateTime _calendarMonth = MonthGrid.FirstOf(DateTime.Today);

    partial void OnCalendarMonthChanged(DateTime value) => LoadCalendar();

    /// <summary>The day whose tasks are listed under the grid (today at first).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedDayTitle))]
    private DateTime _calendarDay = DateTime.Today;

    partial void OnCalendarDayChanged(DateTime value) => ShowCalendarDay();

    /// <summary>The grid's days: whole weeks, Monday first (<see cref="MonthGrid"/>).</summary>
    [ObservableProperty] private IReadOnlyList<CalendarDayCell> _calendarDays = [];

    /// <summary>The chosen day's tasks.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedDaySummary), nameof(HasSelectedDayTasks))]
    private IReadOnlyList<AgendaTask> _selectedDayTasks = [];

    /// <summary>The weekday names over the grid's columns.</summary>
    public IReadOnlyList<string> CalendarWeekdays { get; } = MonthGrid.WeekdayNames();

    /// <summary>"December 2026".</summary>
    public string CalendarTitle => CalendarMonth.ToString("MMMM yyyy", CultureInfo.CurrentCulture);

    public bool IsThisMonth => CalendarMonth == MonthGrid.FirstOf(DateTime.Today);

    /// <summary>"Today · Friday 11 December", or the chosen day.</summary>
    public string SelectedDayTitle => (CalendarDay == DateTime.Today ? "Today · " : string.Empty)
                                      + CalendarDay.ToString("dddd d MMMM", CultureInfo.CurrentCulture);

    public string SelectedDaySummary => SelectedDayTasks.Count == 0 ? "Nothing planned" : SelectedDayTasks.Count.Plural("task");

    public bool HasSelectedDayTasks => SelectedDayTasks.Count > 0;

    // The tasks read for the grid's days; choosing a day reads nothing again.
    private IReadOnlyList<CalendarTask> _calendarTasks = [];

    [RelayCommand]
    private void PreviousMonth() => CalendarMonth = CalendarMonth.AddMonths(-1);

    [RelayCommand]
    private void NextMonth() => CalendarMonth = CalendarMonth.AddMonths(1);

    /// <summary>Back to this month, with today chosen.</summary>
    [RelayCommand]
    private void ThisMonth()
    {
        CalendarDay = DateTime.Today;
        CalendarMonth = MonthGrid.FirstOf(DateTime.Today);
    }

    /// <summary>A day of the grid: its tasks are listed under it (a day of another month shows that month).</summary>
    [RelayCommand]
    private void ChooseCalendarDay(CalendarDayCell? cell)
    {
        if (cell is null) return;
        CalendarDay = cell.Date;
        if (!cell.IsCurrentMonth) CalendarMonth = MonthGrid.FirstOf(cell.Date);
    }

    /// <summary>Open on Boards: the chosen day's week, to plan or edit its tasks.</summary>
    [RelayCommand]
    private void OpenCalendarDay()
    {
        if (BoardsNavigator.IsAvailable) BoardsNavigator.OpenWeek(CalendarDay);
    }

    /// <summary>A task under the grid: the task in the Boards side sheet, on its board.</summary>
    [RelayCommand]
    private void OpenAgendaTask(AgendaTask? task)
    {
        if (task is not null && BoardsNavigator.IsAvailable) BoardsNavigator.OpenTask(task.Id);
    }

    /// <summary>True when <paramref name="task"/> is on <paramref name="day"/> (a task over several days is on each of them).</summary>
    public static bool IsOn(CalendarTask task, DateTime day) =>
        task.StartAt.Date <= day && (task.EndAt > day || task.StartAt.Date == day);

    /// <summary>Reads the month's tasks (off the UI thread) and fills the grid.</summary>
    private void LoadCalendar()
    {
        var month = CalendarMonth;
        var days = MonthGrid.Days(month);
        var user = CurrentUser;
        _ = Loading.RunHeavy(CalendarLoad, () => CalendarTaskRepository.GetTasksInRange(days[0], days[^1], user), tasks =>
        {
            if (month != CalendarMonth) return;   // the user moved on while this was read
            _allCalendarTasks = tasks;
            ShowCalendarMonth();
        });
    }

    private IReadOnlyList<CalendarTask>? _allCalendarTasks;

    /// <summary>The month's grid with the tasks of the chosen site group (a task's own site, else its unit's, as on Boards).</summary>
    private void ShowCalendarMonth()
    {
        if (_allCalendarTasks is not { } all) return;
        _calendarTasks = all.Where(t => GroupChoice.Keep(t.WorkSiteId)).ToList();
        CalendarDays = MonthGrid.Days(CalendarMonth).Select(day => new CalendarDayCell(day, day.Month == CalendarMonth.Month)
        {
            TaskCount = _calendarTasks.Count(t => IsOn(t, day)),
            IsSelected = day == CalendarDay,
        }).ToList();
        ShowCalendarDay();
    }

    private void ShowCalendarDay()
    {
        foreach (var cell in CalendarDays) cell.IsSelected = cell.Date == CalendarDay;
        var me = CurrentUser.UserId;
        var admin = IsAdmin;
        SelectedDayTasks = _calendarTasks.Where(t => IsOn(t, CalendarDay)).OrderBy(t => t.StartAt)
            .Select(t => new AgendaTask(t.Id, t.Name, t.ScheduleText, !t.IsCompleted && me is not null && t.AssignedUserId == me, admin)).ToList();
    }
}
