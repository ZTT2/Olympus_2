using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models;

/// <summary>How a dashboard chart is drawn: shares of a whole, or counts over time.</summary>
public enum DashboardChartKind { Pie, Columns }

/// <summary>One named count of a dashboard chart (a pie slice or a column).</summary>
public sealed record ChartValue(string Name, int Count);

/// <summary>One of the charts the Dashboard steps through, as data.</summary>
/// <param name="EmptyText">Shown instead of the chart when every count is zero.</param>
public sealed record DashboardChart(string Title, DashboardChartKind Kind, IReadOnlyList<ChartValue> Values, string EmptyText)
{
    public bool HasData => Values.Any(v => v.Count > 0);
}

/// <summary>Builds the Dashboard's charts from the units, their schedule, the test sessions and the follow-ups.</summary>
public static class DashboardCharts
{
    public const string ByModality = "Equipment by Modality";
    public const string ByWorkState = "Units by Work State";
    public const string TestsPerMonth = "Tests Completed per Month";
    public const string OverdueBySite = "Overdue Units by Site";
    public const string FollowUpsBySeverity = "Open Follow-ups by Severity";

    /// <summary>A pie keeps at most this many slices; the smallest are folded into "Other".</summary>
    public const int MaxSlices = 8;

    /// <summary>Every chart, in the order the Dashboard shows them (reads the database).</summary>
    public static IReadOnlyList<DashboardChart> Load(IReadOnlyList<Units> units, IReadOnlyList<Sites> sites, DateTime today)
    {
        var schedule = TestSchedule.GetSchedule(units, sites, today);
        return new[]
        {
            Modality(units),
            WorkStates(UnitWork.For(schedule).Values),
            CompletedPerMonth(CompletedTestMonths(today), today),
            Overdue(schedule),
            FollowUps(TestIssues.Get().Where(i => i.IsOpen).Select(i => i.Severity)),
        };
    }

    public static DashboardChart Modality(IEnumerable<Units> units) =>
        new(ByModality, DashboardChartKind.Pie,
            Largest(units.GroupBy(u => Modalities.Normalize(u.Modality) ?? "Unspecified").Select(g => new ChartValue(g.Key, g.Count()))),
            "No units recorded yet");

    /// <summary>One slice per work state that has units, in <see cref="UnitWork.Order"/>.</summary>
    public static DashboardChart WorkStates(IEnumerable<WorkState> states)
    {
        var counts = states.GroupBy(s => s).ToDictionary(g => g.Key, g => g.Count());
        return new(ByWorkState, DashboardChartKind.Pie,
            UnitWork.Order.Where(counts.ContainsKey).Select(s => new ChartValue(UnitWork.Text(s), counts[s])).ToList(),
            "No units recorded yet");
    }

    /// <summary>The twelve months up to <paramref name="today"/>'s, oldest first, each with its count (zero when none).</summary>
    public static DashboardChart CompletedPerMonth(IReadOnlyDictionary<string, int> countByMonth, DateTime today)
    {
        var first = new DateTime(today.Year, today.Month, 1).AddMonths(-11);
        var values = Enumerable.Range(0, 12).Select(i => first.AddMonths(i)).Select(month =>
            new ChartValue(month.ToString("MMM yy", CultureInfo.CurrentCulture),
                countByMonth.TryGetValue(MonthKey(month), out var n) ? n : 0)).ToList();
        return new(TestsPerMonth, DashboardChartKind.Columns, values, "No tests completed in the last 12 months");
    }

    public static DashboardChart Overdue(IEnumerable<DueItem> schedule) =>
        new(OverdueBySite, DashboardChartKind.Pie,
            Largest(schedule.Where(i => i.IsOverdue)
                .GroupBy(i => string.IsNullOrWhiteSpace(i.SiteName) ? "No site" : i.SiteName!)
                .Select(g => new ChartValue(g.Key, g.Count()))),
            "No overdue units");

    /// <summary>Critical, Major, Minor (the most severe first); any other severity after them.</summary>
    public static DashboardChart FollowUps(IEnumerable<string> openSeverities)
    {
        var order = new[] { TestIssues.Critical, TestIssues.Major, TestIssues.Minor };
        var values = openSeverities.GroupBy(s => string.IsNullOrWhiteSpace(s) ? "Unspecified" : s)
            .OrderBy(g => Array.IndexOf(order, g.Key) is var i && i >= 0 ? i : order.Length)
            .ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new ChartValue(g.Key, g.Count())).ToList();
        return new(FollowUpsBySeverity, DashboardChartKind.Pie, values, "No open follow-ups");
    }

    /// <summary>"yyyy-MM" of a month, as the completed sessions are counted.</summary>
    public static string MonthKey(DateTime month) => month.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    /// <summary>Complete test sessions per month ("yyyy-MM") over the twelve months up to <paramref name="today"/>'s.</summary>
    public static Dictionary<string, int> CompletedTestMonths(DateTime today)
    {
        var from = new DateTime(today.Year, today.Month, 1).AddMonths(-11);
        return Db.Query(
                "SELECT substr(TestDate, 1, 7), COUNT(*) FROM TestSessions WHERE Status = $s AND TestDate >= $from GROUP BY substr(TestDate, 1, 7)",
                r => (Month: r.Str(0) ?? string.Empty, Count: r.Int(1) ?? 0),
                ("$s", TestSession.Complete), ("$from", from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)))
            .ToDictionary(r => r.Month, r => r.Count);
    }

    /// <summary>The largest groups first; beyond <see cref="MaxSlices"/> the rest become "Other".</summary>
    private static List<ChartValue> Largest(IEnumerable<ChartValue> values)
    {
        var sorted = values.OrderByDescending(v => v.Count).ThenBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (sorted.Count <= MaxSlices) return sorted;
        var head = sorted.Take(MaxSlices - 1).ToList();
        head.Add(new ChartValue("Other", sorted.Skip(MaxSlices - 1).Sum(v => v.Count)));
        return head;
    }
}
