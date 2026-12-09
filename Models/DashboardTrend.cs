using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models;

/// <summary>The Dashboard's tile counts on one day (All sites); <see cref="Calibration"/> is null until test equipment was read.</summary>
public sealed class DashboardDay
{
    public DateTime Day { get; set; }
    public DateTime Taken { get; set; }
    public int Scheduled { get; set; }
    public int UpToDate { get; set; }
    public int Overdue { get; set; }
    public int DueSoon { get; set; }
    public int FollowUps { get; set; }
    public int? Calibration { get; set; }

    /// <summary>The count a tile shows, by tile key ("Overdue", "DueSoon", "FollowUps", "Calibration").</summary>
    public int? Count(string tile) => tile switch
    {
        "Overdue" => Overdue,
        "DueSoon" => DueSoon,
        "FollowUps" => FollowUps,
        "Calibration" => Calibration,
        _ => null
    };
}

/// <summary>
/// A tile's direction over time (DSH-04), from the account's daily history of tile counts (pure; the history is kept in
/// <c>dashboard.json</c>): a 12-week sparkline and a "since last month" line worded so up or down is clear.
/// </summary>
public static class DashboardTrend
{
    /// <summary>Days of history kept.</summary>
    public const int HistoryDays = 120;

    /// <summary>Points of a sparkline, one per week, this week last.</summary>
    public const int Weeks = 12;

    /// <summary>"Last month" is the entry nearest this many days ago, between <see cref="MonthMinDays"/> and <see cref="MonthMaxDays"/>.</summary>
    public const int MonthDays = 30;
    public const int MonthMinDays = 21;
    public const int MonthMaxDays = 45;

    /// <summary>The history with <paramref name="day"/> in (replacing the same day's entry), oldest first, trimmed to <see cref="HistoryDays"/>.</summary>
    public static List<DashboardDay> Record(IEnumerable<DashboardDay> history, DashboardDay day)
    {
        var from = day.Day.Date.AddDays(-HistoryDays);
        return history.Where(d => d.Day.Date != day.Day.Date && d.Day.Date > from && d.Day.Date < day.Day.Date)
            .Append(day).OrderBy(d => d.Day).ToList();
    }

    /// <summary>
    /// The sparkline of a tile: the last count of each of the last <see cref="Weeks"/> weeks that has one, oldest first. Fewer
    /// than two points draw nothing.
    /// </summary>
    public static IReadOnlyList<double> Weekly(IReadOnlyList<DashboardDay> history, string tile, DateTime today)
    {
        var points = new List<double>();
        var first = DashboardOverview.WeekOf(today).AddDays(-7 * (Weeks - 1));
        for (var w = 0; w < Weeks; w++)
        {
            var start = first.AddDays(7 * w);
            var last = history.Where(d => d.Day.Date >= start && d.Day.Date < start.AddDays(7) && d.Count(tile) is not null)
                .MaxBy(d => d.Day);
            if (last?.Count(tile) is { } n) points.Add(n);
        }
        return points.Count >= 2 ? points : [];
    }

    /// <summary>"3 more than a month ago", "2 fewer than a month ago", "Same as a month ago"; empty with no entry about a month old.</summary>
    public static string Delta(IReadOnlyList<DashboardDay> history, string tile, int now, DateTime today)
    {
        var then = history.Where(d => d.Count(tile) is not null)
            .Select(d => (Entry: d, Age: (today.Date - d.Day.Date).Days))
            .Where(x => x.Age is >= MonthMinDays and <= MonthMaxDays)
            .OrderBy(x => Math.Abs(x.Age - MonthDays)).Select(x => x.Entry).FirstOrDefault();
        if (then?.Count(tile) is not { } before) return string.Empty;
        var change = now - before;
        return change switch
        {
            0 => "Same as a month ago",
            > 0 => $"{change} more than a month ago",
            _ => $"{-change} fewer than a month ago"
        };
    }
}
