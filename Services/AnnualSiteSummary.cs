using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.Services;

/// <summary>The days an annual summary covers, both included (glossary: annual summary).</summary>
public sealed record AnnualPeriod(DateTime From, DateTime To, string Label)
{
    /// <summary>How many calendar years the period list offers (this one and the four before it).</summary>
    public const int YearsListed = 5;

    public override string ToString() => Label;

    /// <summary>The year up to and including today.</summary>
    public static AnnualPeriod LastTwelveMonths(DateTime today) =>
        new(today.Date.AddYears(-1).AddDays(1), today.Date, "Last 12 months");

    /// <summary>1 January to 31 December; this year's ends today ("2026 (to date)").</summary>
    public static AnnualPeriod CalendarYear(int year, DateTime today)
    {
        var end = new DateTime(year, 12, 31);
        var year4 = year.ToString(CultureInfo.InvariantCulture);
        return end > today.Date
            ? new AnnualPeriod(new DateTime(year, 1, 1), today.Date, year4 + " (to date)")
            : new AnnualPeriod(new DateTime(year, 1, 1), end, year4);
    }

    /// <summary>The dialog's list: the last 12 months first (the default), then this calendar year and the ones before it.</summary>
    public static IReadOnlyList<AnnualPeriod> Choices(DateTime today) =>
        new[] { LastTwelveMonths(today) }.Concat(Enumerable.Range(0, YearsListed).Select(i => CalendarYear(today.Year - i, today))).ToList();

    public bool Contains(DateTime day) => day.Date >= From.Date && day.Date <= To.Date;

    /// <summary>"2025-12-09 to 2026-12-08".</summary>
    public string RangeText => $"{From.ToIsoDay()} to {To.ToIsoDay()}";

    /// <summary>For file names: "2025" or "2025-12-09 to 2026-12-08".</summary>
    public string FileLabel => From.Month == 1 && From.Day == 1 && From.Year == To.Year && To.Month == 12 && To.Day == 31
        ? From.Year.ToString(CultureInfo.InvariantCulture)
        : RangeText;
}

/// <summary>One unit of an annual summary: what it is, its latest test by the end of the period and its due state then.</summary>
public sealed record AnnualUnitRow(
    Units Unit,
    string Modality,
    string MakeModel,
    string? Room,
    string? SerialNumber,
    DateTime? LastTestDate,
    string LastResult,
    string SignedBy,
    int OpenFollowUps,
    DateTime? NextDue,
    string Status,
    bool TestedInPeriod,
    bool RetiredInPeriod);

/// <summary>One completed test session of the period.</summary>
public sealed record AnnualSessionRow(DateTime TestDate, string Unit, string TestType, string Result, string Physicist, string Signed);

/// <summary>The summary block of an annual summary. Open follow-ups are counted at the end of the period, by severity.</summary>
public sealed record AnnualSummaryCounts(int Units, int Tested, int DueSoon, int Overdue, int FailedTests, int SessionsWithFailures,
    IReadOnlyList<(string Severity, int Count)> OpenBySeverity)
{
    /// <summary>Units in service with a test interval at the end of the period: the base of "up to date" in a health system's summary (Q31).</summary>
    public int Scheduled { get; init; }

    public int OpenFollowUps => OpenBySeverity.Sum(s => s.Count);
}

/// <summary>Everything an annual summary prints (plain data; <see cref="AnnualSiteSummaryService"/> draws it).</summary>
public sealed record AnnualSiteSummary(
    Sites Site,
    AnnualPeriod Period,
    DateTime Generated,
    IReadOnlyList<AnnualUnitRow> Units,
    AnnualSummaryCounts Counts,
    IReadOnlyList<AnnualSessionRow> Sessions)
{
    public ReportLetterhead Letterhead { get; init; } = ReportLetterhead.None;

    /// <summary>The days each unit was out of service in the period's year (B3.06), units with none left out; empty for an account that is not staff.</summary>
    public IReadOnlyList<UnitDowntimeSummary> Downtime { get; init; } = [];
}

/// <summary>What <see cref="AnnualSiteSummaryData.Build"/> works from: the site's units, their completed test sessions and follow-ups.</summary>
public sealed record AnnualSummaryInput(
    Sites Site,
    AnnualPeriod Period,
    IReadOnlyList<Units> Units,
    IReadOnlyList<TestSession> Sessions,
    IReadOnlyDictionary<int, SessionResultCount> Counts,
    IReadOnlyList<TestIssue> FollowUps,
    IReadOnlyDictionary<string, int> Intervals,
    DateTime Generated);

/// <summary>
/// The data of an annual summary (glossary: annual summary). <see cref="Build"/> is pure; <see cref="Read"/> reads the database
/// (any thread) and calls it.
/// </summary>
public static class AnnualSiteSummaryData
{
    public const string NotSigned = "Not signed";
    public const string NotTested = "Not tested";

    /// <summary>The units that belong in the summary: every unit not retired, and those retired during the period.</summary>
    public static bool Includes(Units unit, AnnualPeriod period) =>
        !unit.IsRetired || (unit.RetiredDate is { } retired && retired.Date >= period.From.Date);

    public static AnnualSiteSummary Build(AnnualSummaryInput input)
    {
        var period = input.Period;
        var end = period.To.Date;
        var units = input.Units.Where(u => u.id is not null && Includes(u, period)).ToList();
        var unitIds = units.Select(u => u.id!.Value).ToHashSet();
        var completed = input.Sessions.Where(s => s.IsComplete && unitIds.Contains(s.UnitId) && s.TestDate.Date <= end)
            .OrderByDescending(s => s.TestDate).ThenByDescending(s => s.Id).ToList();
        var openAtEnd = input.FollowUps.Where(i => unitIds.Contains(i.UnitId) && i.OpenedDate.Date <= end
                                                   && (i.ResolvedDate is null || i.ResolvedDate.Value.Date > end)).ToList();

        var rows = new List<AnnualUnitRow>();
        var dueInService = new List<DueItem>();
        foreach (var unit in units)
        {
            var id = unit.id!.Value;
            var last = completed.FirstOrDefault(s => s.UnitId == id);
            var retiredBy = unit.IsRetired && unit.RetiredDate is { } r && r.Date <= end;
            var asAtEnd = unit.Clone();
            asAtEnd.LastTested = last?.TestDate;
            // A unit retired after the period was still in service at its end.
            if (unit.IsRetired && !retiredBy) asAtEnd.ServiceStatus = null;
            var due = TestSchedule.Evaluate(asAtEnd, input.Intervals, end);
            if (!retiredBy && asAtEnd.IsInService) dueInService.Add(due);
            var status = retiredBy ? $"Retired {unit.RetiredDate!.Value.ToIsoDay()}"
                : !asAtEnd.IsInService ? UnitServiceStatus.Normalize(asAtEnd.ServiceStatus)
                : due.StateText;
            rows.Add(new AnnualUnitRow(unit, Modalities.Normalize(unit.Modality) ?? unit.Modality ?? "—", Units.MakeModelLabel(unit),
                unit.Room.NullIfBlank(), unit.SerialNumber.NullIfBlank(), last?.TestDate, ResultText(last, input.Counts),
                last is null ? "—" : last.SignedBy.NullIfBlank() ?? NotSigned,
                openAtEnd.Count(i => i.UnitId == id), retiredBy ? null : due.NextDue, status,
                completed.Any(s => s.UnitId == id && period.Contains(s.TestDate)), retiredBy && period.Contains(unit.RetiredDate!.Value)));
        }

        rows = rows.OrderBy(r => r.Modality, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(r => r.MakeModel, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.Unit.id).ToList();

        var inPeriod = completed.Where(s => period.Contains(s.TestDate)).OrderBy(s => s.TestDate).ThenBy(s => s.Id).ToList();
        var byId = units.ToDictionary(u => u.id!.Value);
        var sessions = inPeriod.Select(s => new AnnualSessionRow(s.TestDate, Units.MakeModelLabel(byId[s.UnitId]), s.TestType,
            ResultText(s, input.Counts), s.Physicist.NullIfBlank() ?? "—",
            s.IsSigned ? $"{s.SignedBy.TextOr("Signed")} {s.SignedDate!.Value.ToIsoDay()}" : NotSigned)).ToList();

        int FailedIn(TestSession s) => s.Id is { } sid && input.Counts.TryGetValue(sid, out var c) ? c.Failed : 0;
        var counts = new AnnualSummaryCounts(
            rows.Count,
            rows.Count(r => r.TestedInPeriod),
            dueInService.Count(d => d.State == DueState.DueSoon),
            dueInService.Count(d => d.IsOverdue),
            inPeriod.Sum(FailedIn),
            inPeriod.Count(s => FailedIn(s) > 0),
            TestIssues.Severities.Reverse()
                .Select(sev => (sev, openAtEnd.Count(i => string.Equals(i.Severity, sev, StringComparison.OrdinalIgnoreCase)))).ToList()) { Scheduled = dueInService.Count(d => d.State is not (DueState.NotScheduled or DueState.Retired)) };
        return new AnnualSiteSummary(input.Site, period, input.Generated, rows, counts, sessions);
    }

    /// <summary>"Pass", "Fail · 2 of 16 failed", or <see cref="NotTested"/>.</summary>
    internal static string ResultText(TestSession? session, IReadOnlyDictionary<int, SessionResultCount> counts)
    {
        if (session is null) return NotTested;
        var overall = session.OverallResult.NullIfBlank() ?? "—";
        return session.Id is { } id && counts.TryGetValue(id, out var c) && c.Failed > 0
            ? $"{overall} · {c.Failed} of {c.Judged} failed"
            : overall;
    }

    /// <summary>Reads a site's units, test sessions and follow-ups and builds the summary. Any thread; null when the site is gone.</summary>
    public static AnnualSiteSummary? Read(int siteId, AnnualPeriod period, DateTime now)
    {
        if (EquipmentManager.GetSite(siteId) is not { } site) return null;
        return Read(site, site.IsArchived ? EquipmentManager.GetAllUnits() : EquipmentManager.GetUnits(), period, now);
    }

    /// <param name="allUnits">The units of every site, read once for a roll-up of many sites.</param>
    internal static AnnualSiteSummary Read(Sites site, IReadOnlyList<Units> allUnits, AnnualPeriod period, DateTime now)
    {
        var units = allUnits.Where(u => u.SiteID == site.SiteID && u.id is not null).ToList();
        var sessions = units.SelectMany(u => TestManager.GetSessions(u.id!.Value)).Where(s => s.IsComplete).ToList();
        var counts = SessionResultCounts.For(sessions.Where(s => s.Id is not null).Select(s => s.Id!.Value).ToList());
        var followUps = units.SelectMany(u => TestIssues.Get(u.id, includeResolved: true).Select(i => i with { UnitId = u.id!.Value })).ToList();
        var summary = Build(new AnnualSummaryInput(site, period, units, sessions, counts, followUps, TestSchedule.GetIntervals(), now));
        var downtime = ClientAccess.CanEdit(GlobalConfig.currentUser)
            ? UnitDowntime.ForSite(units, period.From.Date, period.To.Date, period.To.Date)
            : [];
        return summary with { Letterhead = PracticeBrandManager.LoadLetterhead(), Downtime = downtime };
    }
}
