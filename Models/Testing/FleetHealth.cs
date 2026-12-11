using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing;

/// <summary>One measure of the register health strip: its count now and its value at the end of each of the last months, oldest first.</summary>
public sealed record FleetHealthMeasure(string Name, int Now, IReadOnlyList<int> Trend);

/// <summary>
/// The register health strip's measures (EQM.15): units overdue, due in 30 days, never tested, out of service, and open follow-ups,
/// now and at each of the last month ends. The past is rebuilt from the test dates and the follow-ups' opened and resolved dates;
/// a unit counts from its install date (always, when none is known); today's service status and interval are used for every
/// month (no history of them is kept), so Out of service has no trend of its own. Retired units are left out. Pure.
/// </summary>
public static class FleetHealth
{
    public const string Overdue = "Overdue", DueSoon = "Due in 30 days", NeverTested = "Never tested", OutOfService = "Out of service",
        OpenFollowUps = "Open follow-ups";

    /// <summary>The measures for <paramref name="months"/> points: the month ends before today and today itself.</summary>
    public static IReadOnlyList<FleetHealthMeasure> Build(IReadOnlyList<Units> units, IReadOnlyDictionary<string, int> intervals,
        IReadOnlyDictionary<int, IReadOnlyList<DateTime>> testDates, IReadOnlyList<(DateTime Opened, DateTime? Resolved)> followUps,
        DateTime today, int months = 6)
    {
        var live = units.Where(u => !u.IsRetired && u.id is not null).ToList();
        // The last point is today; the others are the last day of each earlier month, oldest first.
        var points = Enumerable.Range(0, months).Select(i => i == months - 1
            ? today.Date
            : new DateTime(today.Year, today.Month, 1).AddMonths(i - months + 2).AddDays(-1)).ToList();

        int Count(DateTime at, Func<DueState, int?, bool> match) => live.Count(u =>
        {
            if (!u.IsInService) return false;
            if (u.InstallDate is { } installed && installed.Date > at) return false;
            var last = testDates.TryGetValue(u.id!.Value, out var dates) ? dates.Where(d => d.Date <= at).DefaultIfEmpty().Max() : default;
            DateTime? lastTested = last == default ? (u.LastTested is { } lt && lt.Date <= at && (dates is null || dates.Count == 0) ? lt : null) : last;
            var (interval, _) = TestSchedule.IntervalFor(u, intervals);
            var state = TestSchedule.StateOf(lastTested, interval, at);
            var next = TestSchedule.NextDue(lastTested, interval);
            return match(state, next is { } n ? (int)(n.Date - at.Date).TotalDays : null);
        });

        IReadOnlyList<int> Series(Func<DueState, int?, bool> match) => points.Select(p => Count(p, match)).ToList();

        var overdue = Series((s, _) => s is DueState.Overdue or DueState.NeverTested);
        var soon = Series((s, d) => s is DueState.DueSoon or DueState.UpToDate && d is >= 0 and <= 30);
        var never = Series((s, _) => s == DueState.NeverTested);
        var open = points.Select(p => followUps.Count(f => f.Opened.Date <= p && (f.Resolved is null || f.Resolved.Value.Date > p))).ToList();
        var outNow = live.Count(u => !u.IsInService);
        return
        [
            new(Overdue, overdue[^1], overdue),
            new(DueSoon, soon[^1], soon),
            new(NeverTested, never[^1], never),
            new(OutOfService, outNow, []),
            new(OpenFollowUps, open[^1], open)
        ];
    }

    /// <summary>Reads every unit's test dates (sessions of any status), by unit ID.</summary>
    public static IReadOnlyDictionary<int, IReadOnlyList<DateTime>> LoadTestDates() =>
        Db.Query("SELECT UnitID, TestDate FROM TestSessions WHERE UnitID IS NOT NULL", r => (Unit: r.GetInt32(0), Date: r.Date(1)))
            .Where(x => x.Date is not null)
            .GroupBy(x => x.Unit)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<DateTime>)g.Select(x => x.Date!.Value).ToList());
}
