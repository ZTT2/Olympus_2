using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Analytics;

namespace Olympus_2.Models.Testing;

/// <summary>A test session as the fleet insights count it: its unit, date, physicist and overall result.</summary>
public sealed record FleetSession(int UnitId, DateTime Date, string? Physicist, string? Result);

/// <summary>
/// The Equipment Manager's fleet insights (EQM.18), as cards of the shared analytics workspace: failure rate by make and model,
/// mean time between service calls, tests per physicist, compliance by site and the age of the fleet. Pure: the page reads the
/// sessions and service calls and passes the units the register shows. Retired units are left out.
/// </summary>
public static class FleetAnalytics
{
    private static CultureInfo C => CultureInfo.CurrentCulture;

    /// <summary>How far back the rates look (sessions and service calls).</summary>
    public const int YearsBack = 3;

    private static string ModelOf(Units u) => Units.MakeModelLabel(u);

    /// <summary>Failure rate by make and model: sessions with an overall Fail out of the sessions with a result, last 3 years.</summary>
    public static AnalyticsCard FailureRate(IReadOnlyList<Units> units, IReadOnlyList<FleetSession> sessions, DateTime today, int top = 8)
    {
        var byId = units.Where(u => u.id is not null && !u.IsRetired).ToDictionary(u => u.id!.Value);
        var since = today.AddYears(-YearsBack);
        var rows = sessions.Where(s => s.Date >= since && byId.ContainsKey(s.UnitId) && s.Result is TestStatus.Pass or TestStatus.Fail)
            .GroupBy(s => ModelOf(byId[s.UnitId]), StringComparer.CurrentCultureIgnoreCase)
            .Select(g => (Model: g.Key, Tests: g.Count(), Fails: g.Count(s => s.Result == TestStatus.Fail)))
            .Where(r => r.Tests > 0)
            .OrderByDescending(r => (double)r.Fails / r.Tests).ThenByDescending(r => r.Tests).Take(top)
            .Select(r =>
            {
                var rate = 100.0 * r.Fails / r.Tests;
                return new AnalyticsBar(r.Model, rate, $"{rate:0}% ({r.Fails} of {r.Tests})", rate >= 25 ? "Bad" : rate > 0 ? "Warn" : "Ok");
            }).ToList();
        var all = sessions.Where(s => s.Date >= since && byId.ContainsKey(s.UnitId) && s.Result is TestStatus.Pass or TestStatus.Fail).ToList();
        var overall = all.Count == 0 ? null : (100.0 * all.Count(s => s.Result == TestStatus.Fail) / all.Count).ToString("0", C) + "%";
        return new AnalyticsCard("Failure rate by make and model",
            $"Tests with an overall Fail, out of the tests with a result, in the last {YearsBack} years. Highest first.",
            rows, overall, overall is null ? null : "of tests failed", "No tests with a result yet.");
    }

    /// <summary>Mean time between service calls by make and model: unit-years watched (last 3 years, from install) per service call.</summary>
    public static AnalyticsCard TimeBetweenServiceCalls(IReadOnlyList<Units> units, IReadOnlyList<ServiceCall> calls, DateTime today, int top = 8)
    {
        var since = today.AddYears(-YearsBack);
        var live = units.Where(u => u.id is not null && !u.IsRetired).ToList();
        var callsByUnit = calls.Where(c => c.OpenedDate >= since).GroupBy(c => c.UnitId).ToDictionary(g => g.Key, g => g.Count());
        double WatchedDays(Units u) => (today - (u.InstallDate is { } i && i > since ? i : since)).TotalDays;
        var rows = live.GroupBy(ModelOf, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => (Model: g.Key, Days: g.Sum(WatchedDays), Calls: g.Sum(u => callsByUnit.GetValueOrDefault(u.id!.Value))))
            .Where(r => r.Calls > 0)
            .Select(r => (r.Model, Months: r.Days / r.Calls / 30.44, r.Calls))
            .OrderBy(r => r.Months).Take(top)
            .Select(r => new AnalyticsBar(r.Model, r.Months, $"{r.Months:0.#} months ({r.Calls.Plural("call")})", r.Months < 6 ? "Bad" : r.Months < 12 ? "Warn" : "Ok"))
            .ToList();
        return new AnalyticsCard("Mean time between service calls",
            $"Months a unit of each make and model runs per service call, over the last {YearsBack} years (from install when later). Shortest first.",
            rows, EmptyText: "No service calls logged in the Service Log yet.");
    }

    /// <summary>Tests per physicist in the last 12 months (the session's physicist).</summary>
    public static AnalyticsCard TestsPerPhysicist(IReadOnlyList<Units> units, IReadOnlyList<FleetSession> sessions, DateTime today)
    {
        var ids = units.Where(u => u.id is not null).Select(u => u.id!.Value).ToHashSet();
        var since = today.AddYears(-1);
        var rows = sessions.Where(s => s.Date >= since && ids.Contains(s.UnitId))
            .GroupBy(s => string.IsNullOrWhiteSpace(s.Physicist) ? "Not recorded" : s.Physicist.Trim(), StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new AnalyticsBar(g.Key, g.Count(), g.Count().Plural("test")))
            .OrderByDescending(b => b.Value).ToList();
        var total = rows.Sum(r => (int)r.Value);
        return new AnalyticsCard("Tests per physicist", "Test sessions in the last 12 months by the physicist who did them.",
            rows, total == 0 ? null : total.ToString(C), total == 0 ? null : "tests in 12 months", "No tests in the last 12 months.");
    }

    /// <summary>Compliance by site: in-service, scheduled units that are not overdue or never tested, today.</summary>
    public static AnalyticsCard ComplianceBySite(IReadOnlyList<(DueItem Due, string Site)> units)
    {
        var scheduled = units.Where(u => u.Due.State is not (DueState.Retired or DueState.NotScheduled) && u.Due.Unit.IsInService).ToList();
        var rows = scheduled.GroupBy(u => u.Site, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => (Site: g.Key, Units: g.Count(), Ok: g.Count(u => !u.Due.IsOverdue)))
            .Select(r =>
            {
                var rate = 100.0 * r.Ok / r.Units;
                return new AnalyticsBar(r.Site, rate, $"{rate:0}% ({r.Ok} of {r.Units})", rate >= 95 ? "Ok" : rate >= 80 ? "Warn" : "Bad");
            })
            .OrderBy(b => b.Value).ThenBy(b => b.Label, StringComparer.CurrentCultureIgnoreCase).ToList();
        var overall = scheduled.Count == 0 ? null : (100.0 * scheduled.Count(u => !u.Due.IsOverdue) / scheduled.Count).ToString("0", C) + "%";
        return new AnalyticsCard("Compliance by site",
            "Units in service and scheduled that are tested within their interval today (not overdue or never tested). Lowest first.",
            rows, overall, overall is null ? null : "of units in date", "No scheduled units.");
    }

    /// <summary>The fleet by age band (from the install date, else the manufacture date).</summary>
    public static AnalyticsCard FleetAge(IReadOnlyList<Units> units, DateTime today)
    {
        int? Age(Units u) => (u.InstallDate ?? u.ManufactureDate) is { } d && d <= today
            ? today.Year - d.Year - (d.Date.AddYears(today.Year - d.Year) > today.Date ? 1 : 0) : null;
        var live = units.Where(u => !u.IsRetired).ToList();
        var bands = new (string Label, Func<int, bool> In, string Tone)[]
        {
            ("Under 5 years", a => a < 5, "Ok"), ("5 to 9 years", a => a is >= 5 and < 10, "ChartSeries1"),
            ("10 to 14 years", a => a is >= 10 and < 15, "Warn"), ("15 years or more", a => a >= 15, "Bad")
        };
        var ages = live.Select(Age).ToList();
        var rows = bands.Select(b => (b, n: ages.Count(a => a is { } x && b.In(x)))).Where(x => x.n > 0)
            .Select(x => new AnalyticsBar(x.b.Label, x.n, x.n.Plural("unit"), x.b.Tone)).ToList();
        var unknown = ages.Count(a => a is null);
        if (unknown > 0) rows.Add(new AnalyticsBar("Age not known", unknown, unknown.Plural("unit"), "ChartSeries8", "Units with neither an install date nor a manufacture date"));
        var known = ages.OfType<int>().ToList();
        return new AnalyticsCard("Age of the fleet", "Units in use by years since install (else manufacture).", rows,
            known.Count == 0 ? null : known.Average().ToString("0.#", C), known.Count == 0 ? null : "years on average", "No units.");
    }

    /// <summary>Reads every test session's unit, date, physicist and overall result; imported tests were not done by this practice and are left out.</summary>
    public static IReadOnlyList<FleetSession> LoadSessions() =>
        Db.Query("SELECT UnitID, TestDate, Physicist, OverallResult FROM TestSessions WHERE UnitID IS NOT NULL AND Status <> 'Imported'",
                r => (Unit: r.GetInt32(0), Date: r.Date(1), Physicist: r.Str(2), Result: r.Str(3)))
            .Where(x => x.Date is not null)
            .Select(x => new FleetSession(x.Unit, x.Date!.Value, x.Physicist, x.Result)).ToList();
}
