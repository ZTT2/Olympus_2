using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Services;

namespace Olympus_2.ViewModels.Boards;

/// <summary>A day column of the timeline header: "Mon 14", weekends and today marked.</summary>
public sealed record TimelineDayCell(DateTime Day, double Left, double Width, string? Holiday = null)
{
    public bool IsHoliday => Holiday is not null;
    public string? Tip => Holiday is null ? null : $"Public holiday: {Holiday}";
    public string Text => Day.ToString("ddd d", CultureInfo.CurrentCulture);
    public bool IsWeekend => Day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
    public bool IsToday => Day.Date == DateTime.Today;
}

/// <summary>A shaded block of a lane (a day the person is away, or a public holiday).</summary>
public sealed record TimelineShade(double Left, double Width, double Height, string Tip);

/// <summary>A task bar on the timeline, placed in pixels; the view moves it live while it is dragged.</summary>
public sealed partial class TimelineBarRow : ObservableObject
{
    public TimelineBarRow(TimelineBar bar, double left, double width, double top, double height, bool canChange)
    {
        Bar = bar;
        _left = left;
        _width = width;
        Top = top;
        Height = height;
        CanChange = canChange;
    }

    public TimelineBar Bar { get; }
    public CalendarTask Task => Bar.Task;
    public string Name => Task.Name;
    public double Top { get; }
    public double Height { get; }

    /// <summary>The signed-in account may move this task (its own, or any for an administrator).</summary>
    public bool CanChange { get; }

    public bool IsDone => Task.IsCompleted;

    public string Tip => $"{Task.Name}\n{Task.ScheduleText}" + (Task.SiteName is { Length: > 0 } site ? $"\n{site}" : string.Empty)
                         + (CanChange ? "\nDrag to move; drag the right end to change the last day." : string.Empty);

    [ObservableProperty] private double _left;
    [ObservableProperty] private double _width;
}

/// <summary>One person's lane of the timeline.</summary>
public sealed record TimelineLaneRow(string Name, double Height, IReadOnlyList<TimelineBarRow> Bars, IReadOnlyList<TimelineShade> Shades, string AwayText);

/// <summary>
/// The Timeline tab (BRD.14): <see cref="TeamTimeline.DefaultWeeks"/> weeks of scheduled tasks, one lane per person, a bar per task;
/// days a person is away (Away tasks) are shaded. Dragging a bar moves the task, dragging its right end changes its last day
/// (<c>BoardTimelineView.axaml.cs</c>; the right-click menu does the same a day at a time). Each change has Undo.
/// </summary>
public partial class BoardsViewModel
{
    /// <summary>The width of one day column, in pixels (the view lays bars out on it).</summary>
    public const double TimelineDayWidth = 40;

    public const double TimelineRowHeight = 28;

    /// <summary>The first day shown (a Monday).</summary>
    [ObservableProperty] private DateTime _timelineStart = TeamTimeline.WeekStart(DateTime.Today);

    public BulkObservableCollection<TimelineLaneRow> TimelineLanes { get; } = new();
    public BulkObservableCollection<TimelineDayCell> TimelineDays { get; } = new();

    public double TimelineWidth => TeamTimeline.DefaultWeeks * 7 * TimelineDayWidth;

    public bool HasNoTimelineBars => TimelineLanes.Count == 0;

    /// <summary>"7 Dec – 3 Jan".</summary>
    public string TimelineRangeText =>
        $"{TimelineStart.ToString("d MMM", CultureInfo.CurrentCulture)} – {TimelineStart.AddDays(TeamTimeline.DefaultWeeks * 7 - 1).ToString("d MMM", CultureInfo.CurrentCulture)}";

    partial void OnTimelineStartChanged(DateTime value)
    {
        OnPropertyChanged(nameof(TimelineRangeText));
        if (IsTimeline) LoadTimeline();
    }

    [RelayCommand]
    private void TimelineEarlier() => TimelineStart = TimelineStart.AddDays(-7);

    [RelayCommand]
    private void TimelineLater() => TimelineStart = TimelineStart.AddDays(7);

    [RelayCommand]
    private void TimelineToday() => TimelineStart = TeamTimeline.WeekStart(DateTime.Today);

    private void LoadTimeline()
    {
        var first = TimelineStart;
        var days = TeamTimeline.DefaultWeeks * 7;
        var user = CurrentUser;
        _ = Loading.Run("the timeline", () => (Tasks: CalendarTaskRepository.GetTasksInRange(first, first.AddDays(days - 1), user),
            Days: Models.Planning.PlanningDays.Read(first, first.AddDays(days - 1))), read =>
        {
            if (!IsTimeline || first != TimelineStart) return;
            var holidays = Enumerable.Range(0, days).Where(i => read.Days.HolidayOn(first.AddDays(i)) is not null).ToList();
            TimelineDays.ReplaceAll(Enumerable.Range(0, days).Select(i =>
                new TimelineDayCell(first.AddDays(i), i * TimelineDayWidth, TimelineDayWidth, read.Days.HolidayOn(first.AddDays(i)))).ToList());
            TimelineLanes.ReplaceAll(TeamTimeline.Build(read.Tasks, first, days, read.Days.TimeOff).Select(l => LaneRow(l, holidays)).ToList());
            OnPropertyChanged(nameof(HasNoTimelineBars));
        });
    }

    private TimelineLaneRow LaneRow(TimelineLane lane, IReadOnlyList<int> holidays)
    {
        var height = lane.Rows * TimelineRowHeight;
        var user = CurrentUser;
        var bars = lane.Bars.Select(b => new TimelineBarRow(b, b.FirstDay * TimelineDayWidth, b.Days * TimelineDayWidth,
            b.Row * TimelineRowHeight, TimelineRowHeight, BoardRules.CanChange(user, b.Task.AssignedUserId) && !b.Task.IsCompleted)).ToList();
        var shades = lane.AwayDays.Select(d => new TimelineShade(d * TimelineDayWidth, TimelineDayWidth, height, "Away"))
            .Concat(holidays.Except(lane.AwayDays).Select(d => new TimelineShade(d * TimelineDayWidth, TimelineDayWidth, height, "Public holiday"))).ToList();
        var away = lane.AwayDays.Count == 0 ? string.Empty : $"Away {lane.AwayDays.Count} {(lane.AwayDays.Count == 1 ? "day" : "days")}";
        return new TimelineLaneRow(lane.Name, height, bars, shades, away);
    }

    /// <summary>
    /// A bar dragged (or moved from its menu): the task moves by <paramref name="moveDays"/> and its end by <paramref name="stretchDays"/>
    /// more. Saved at once with Undo; nothing happens for no change or a task the account may not change.
    /// </summary>
    public bool ShiftTimelineBar(TimelineBarRow bar, int moveDays, int stretchDays)
    {
        if (!bar.CanChange || (moveDays == 0 && stretchDays == 0)) return false;
        var task = bar.Task;
        var (oldStart, oldEnd) = (task.StartAt, task.EndAt);
        var (start, end) = TeamTimeline.Shift(task, moveDays, stretchDays);
        return BookTask(task, start, end, () => SaveTimelineShift(task, oldStart, oldEnd, start, end, stretchDays != 0 && moveDays == 0), LoadTimeline);
    }

    private bool SaveTimelineShift(CalendarTask task, DateTime oldStart, DateTime oldEnd, DateTime start, DateTime end, bool onlyEnd)
    {
        if (!Try("Boards", () => CalendarTaskRepository.SetSchedule(task.Id, start, end, CurrentUser), failure: "Could not change the task's dates."))
        {
            LoadTimeline();
            return false;
        }

        LoadTimeline();
        var done = onlyEnd
            ? $"{task.Name}: last day {TeamTimeline.LastDay(new CalendarTask { StartAt = start, EndAt = end }).ToString("ddd d MMM", CultureInfo.CurrentCulture)}"
            : $"{task.Name}: moved to {start.ToString("ddd d MMM", CultureInfo.CurrentCulture)}";
        UndoOffers.Offer(new ReversibleAction(done, () =>
        {
            Try("Boards", () => CalendarTaskRepository.SetSchedule(task.Id, oldStart, oldEnd, CurrentUser), failure: "Could not undo that.");
            LoadTimeline();
        }));
        return true;
    }

    [RelayCommand]
    private void TimelineBarEarlier(TimelineBarRow? bar) => _ = bar is not null && ShiftTimelineBar(bar, -1, 0);

    [RelayCommand]
    private void TimelineBarLater(TimelineBarRow? bar) => _ = bar is not null && ShiftTimelineBar(bar, 1, 0);

    [RelayCommand]
    private void TimelineBarLonger(TimelineBarRow? bar) => _ = bar is not null && ShiftTimelineBar(bar, 0, 1);

    [RelayCommand]
    private void TimelineBarShorter(TimelineBarRow? bar) => _ = bar is not null && ShiftTimelineBar(bar, 0, -1);

    /// <summary>Open on a bar: the task in its dialog.</summary>
    [RelayCommand]
    private void OpenTimelineBar(TimelineBarRow? bar)
    {
        if (bar is not null) OpenTimelineTask(bar.Task);
    }
}
