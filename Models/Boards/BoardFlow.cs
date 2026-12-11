using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Boards;

/// <summary>One week of a board's throughput: the Monday it starts and the tasks completed in it.</summary>
public sealed record FlowWeek(DateTime Monday, int Completed)
{
    public string Label => Monday.ToString("d MMM", CultureInfo.CurrentCulture);
}

/// <summary>A column and the open cards in it now (oldest card's days in the column).</summary>
public sealed record FlowColumn(string Name, int Cards, int OldestDays);

/// <summary>A card open for long: its name, column, person and days since it was added.</summary>
public sealed record FlowCard(int TaskId, string Name, string ColumnName, string Person, int DaysOpen);

/// <summary>
/// Board flow (BRD.16), derived from the tasks (nothing stored): cycle time (added to completed, median and 85th percentile
/// days), throughput per week, cards per column now, and the longest-open cards.
/// </summary>
public sealed record BoardFlow(double? MedianCycleDays, double? Cycle85Days, int CompletedCount, IReadOnlyList<FlowWeek> Weeks,
    IReadOnlyList<FlowColumn> Columns, IReadOnlyList<FlowCard> LongestOpen)
{
    /// <summary>Weeks of throughput shown.</summary>
    public const int WeekCount = 8;

    /// <summary>Longest-open cards listed.</summary>
    public const int LongestCount = 5;

    /// <summary>"Median 6 days · 85% within 14 days (23 tasks)"; a sentence when nothing was completed in the period.</summary>
    public string CycleText => MedianCycleDays is null
        ? $"No task was completed in the last {WeekCount} weeks."
        : $"Median {Days(MedianCycleDays.Value)} · 85% within {Days(Cycle85Days!.Value)} ({CompletedCount.Plural("task")})";

    public int MaxWeek => Math.Max(1, Weeks.Count == 0 ? 1 : Weeks.Max(w => w.Completed));

    private static string Days(double days) => days < 1 ? "less than a day" : $"{Math.Round(days).ToString("0", CultureInfo.CurrentCulture)} days";

    /// <summary>
    /// The flow of a board from its open tasks (<paramref name="open"/>) and the tasks completed since <see cref="WeekCount"/>
    /// weeks before <paramref name="now"/> (<paramref name="finished"/>); <paramref name="columns"/> in board order.
    /// </summary>
    public static BoardFlow Build(IEnumerable<CalendarTask> open, IEnumerable<CalendarTask> finished, IEnumerable<TaskBoardColumn> columns, DateTime now)
    {
        var firstMonday = Monday(now).AddDays(-7 * (WeekCount - 1));
        var done = finished.Where(t => t is { IsCompleted: true, CompletedAt: { } c } && c >= firstMonday).ToList();
        var cycles = done.Where(t => t.CreatedAt > DateTime.MinValue)
            .Select(t => Math.Max(0, (t.CompletedAt!.Value - t.CreatedAt).TotalDays)).OrderBy(d => d).ToList();
        var weeks = Enumerable.Range(0, WeekCount).Select(i => firstMonday.AddDays(7 * i))
            .Select(m => new FlowWeek(m, done.Count(t => t.CompletedAt >= m && t.CompletedAt < m.AddDays(7)))).ToList();
        var openList = open.Where(t => !t.IsCompleted).ToList();
        var perColumn = columns.Where(c => c.Type != BoardColumnType.Done).Select(c =>
        {
            var cards = openList.Where(t => t.ColumnId == c.Id).ToList();
            return new FlowColumn(c.Name, cards.Count, cards.Count == 0 ? 0 : cards.Max(t => t.DaysInColumn(now)));
        }).ToList();
        var longest = openList.Where(t => t.CreatedAt > DateTime.MinValue)
            .OrderBy(t => t.CreatedAt).Take(LongestCount)
            .Select(t => new FlowCard(t.Id, t.Name, t.ColumnName, t.AssignedUserName, (int)(now.Date - t.CreatedAt.Date).TotalDays))
            .ToList();
        return new BoardFlow(Percentile(cycles, 0.5), Percentile(cycles, 0.85), done.Count, weeks, perColumn, longest);
    }

    /// <summary>The value at <paramref name="p"/> of sorted <paramref name="sorted"/> (nearest rank); null when empty.</summary>
    public static double? Percentile(IReadOnlyList<double> sorted, double p) =>
        sorted.Count == 0 ? null : sorted[Math.Clamp((int)Math.Ceiling(p * sorted.Count) - 1, 0, sorted.Count - 1)];

    private static DateTime Monday(DateTime day) => day.Date.AddDays(-(((int)day.DayOfWeek + 6) % 7));
}
