using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Boards;

/// <summary>A task as a bar on the team timeline: its first day and length in days from the window's first day, and its row in the lane.</summary>
public sealed record TimelineBar(CalendarTask Task, int FirstDay, int Days, int Row);

/// <summary>One person's lane: the bars (Away tasks are shading, not bars) and the window days they are away.</summary>
public sealed record TimelineLane(int PersonId, string Name, IReadOnlyList<TimelineBar> Bars, IReadOnlyList<int> AwayDays)
{
    public int Rows => Bars.Count == 0 ? 1 : Bars.Max(b => b.Row) + 1;
}

/// <summary>
/// The team timeline (BRD.14, Boards › Timeline tab): several weeks of scheduled tasks, one lane per person, a bar per task from its
/// first to its last day, overlapping bars on rows of their own; the person's Away tasks shade their days. Dragging a bar moves it,
/// dragging its end stretches it (<see cref="Shift"/>). Pure.
/// </summary>
public static class TeamTimeline
{
    public const int DefaultWeeks = 4;

    /// <summary>The Monday on or before <paramref name="day"/> (the window starts on a Monday).</summary>
    public static DateTime WeekStart(DateTime day) => day.Date.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    /// <summary>The last day a task covers: an end at midnight belongs to the day before.</summary>
    public static DateTime LastDay(CalendarTask task) =>
        task.EndAt > task.StartAt && task.EndAt.TimeOfDay == TimeSpan.Zero ? task.EndAt.Date.AddDays(-1) : task.EndAt.Date;

    /// <summary>The lanes for <paramref name="days"/> days from <paramref name="first"/>: scheduled tasks that overlap it, by person name.</summary>
    /// <remarks><paramref name="timeOff"/> (Q14) shades days like an Away task, and gives a person without tasks a lane of their own.</remarks>
    public static List<TimelineLane> Build(IEnumerable<CalendarTask> tasks, DateTime first, int days, IReadOnlyList<Planning.TimeOffEntry>? timeOff = null)
    {
        var start = first.Date;
        var end = start.AddDays(days - 1);
        var inWindow = tasks.Where(t => t.IsScheduled && t.StartAt.Date <= end && LastDay(t) >= start).ToList();
        var lanes = new List<TimelineLane>();
        foreach (var person in inWindow.GroupBy(t => t.AssignedUserId)
                     .OrderBy(g => g.First().AssignedUserName, StringComparer.CurrentCultureIgnoreCase))
        {
            var away = new SortedSet<int>();
            foreach (var t in person.Where(t => t.Kind == TaskKind.Away))
                for (var d = Max(t.StartAt.Date, start); d <= Min(LastDay(t), end); d = d.AddDays(1))
                    away.Add((d - start).Days);
            AddTimeOff(away, person.Key);

            var bars = new List<TimelineBar>();
            var rowEnds = new List<int>();   // per row, the last day taken
            foreach (var t in person.Where(t => t.Kind != TaskKind.Away).OrderBy(t => t.StartAt).ThenBy(t => t.Id))
            {
                var firstDay = (t.StartAt.Date - start).Days;
                var lastDay = (LastDay(t) - start).Days;
                var shownFirst = Math.Max(0, firstDay);
                var shownLast = Math.Min(days - 1, lastDay);
                var row = rowEnds.FindIndex(e => e < shownFirst);
                if (row < 0)
                {
                    row = rowEnds.Count;
                    rowEnds.Add(shownLast);
                }
                else rowEnds[row] = shownLast;
                bars.Add(new TimelineBar(t, shownFirst, shownLast - shownFirst + 1, row));
            }

            var name = string.IsNullOrWhiteSpace(person.First().AssignedUserName) ? "Not assigned" : person.First().AssignedUserName;
            lanes.Add(new TimelineLane(person.Key, name, bars, away.ToList()));
        }

        foreach (var person in (timeOff ?? Array.Empty<Planning.TimeOffEntry>()).Where(t => lanes.All(l => l.PersonId != t.UserId)).GroupBy(t => t.UserId).ToList())
        {
            var away = new SortedSet<int>();
            AddTimeOff(away, person.Key);
            if (away.Count > 0) lanes.Add(new TimelineLane(person.Key, person.First().Person, Array.Empty<TimelineBar>(), away.ToList()));
        }

        return lanes.OrderBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

        void AddTimeOff(SortedSet<int> away, int personId)
        {
            foreach (var entry in (timeOff ?? Array.Empty<Planning.TimeOffEntry>()).Where(t => t.UserId == personId))
                for (var d = Max(entry.From.Date, start); d <= Min(entry.To.Date, end); d = d.AddDays(1))
                    away.Add((d - start).Days);
        }
    }

    /// <summary>
    /// A task's new start and end after a drag: moved by <paramref name="moveDays"/>, and its end moved by <paramref name="stretchDays"/>
    /// more (stretching). It keeps its times of day; it never ends before it starts (at least its first day).
    /// </summary>
    public static (DateTime Start, DateTime End) Shift(CalendarTask task, int moveDays, int stretchDays)
    {
        var start = task.StartAt.AddDays(moveDays);
        var end = task.EndAt.AddDays(moveDays + stretchDays);
        if (end <= start)
        {
            // Shrunk past the first day: keep one day (or the original length when the task is shorter than a day).
            var length = task.EndAt - task.StartAt;
            end = start + (length < TimeSpan.FromDays(1) ? length : TimeSpan.FromDays(1));
            if (end <= start) end = start.AddHours(1);
        }

        return (start, end);
    }

    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;
    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
}
