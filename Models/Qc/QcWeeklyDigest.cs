using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.Models.Qc;

/// <summary>One unit's week in the digest: checks done and missed (one per check and working day, or per weekly check), and the values out of range.</summary>
public sealed record QcDigestUnit(int UnitId, string UnitLabel, int Done, int Missed, IReadOnlyList<string> OutOfRange);

/// <summary>
/// The weekly QC digest of a site (QC.12): last week's done, missed and out-of-range checks per unit, plus the open items (QC
/// follow-ups not yet resolved, open service calls). One page to print for the chief technologist; the bell lists each site's
/// digest once a week (through the notification builder). No email: sending waits on the practice's decision.
/// </summary>
public sealed record QcWeeklyDigest(int SiteId, string SiteName, DateTime WeekStart, IReadOnlyList<QcDigestUnit> Units, IReadOnlyList<string> OpenItems)
{
    public DateTime WeekEnd => WeekStart.AddDays(6);
    public int Done => Units.Sum(u => u.Done);
    public int Missed => Units.Sum(u => u.Missed);
    public int OutOfRange => Units.Sum(u => u.OutOfRange.Count);

    /// <summary>"Week of 2026-12-07: 48 done · 2 missed · 1 out of range · 1 open item".</summary>
    public string Summary =>
        $"Week of {WeekStart.ToIsoDay()}: {Done} done · {Missed} missed · {OutOfRange} out of range · {OpenItems.Count.Plural("open item")}";

    /// <summary>The Monday of the last full week before <paramref name="today"/>.</summary>
    public static DateTime LastWeek(DateTime today) => QualityControl.StartOfWeek(today).AddDays(-7);

    /// <summary>
    /// One unit's week (pure): each daily check is due on its working days of the week (from the day it was added, up to
    /// <paramref name="today"/> exclusive) and done when it has a record that day; each weekly check is due once and done when
    /// any record falls in the week. Out-of-range lists each failed value ("Water CT number 7.2 on 2026-12-08").
    /// </summary>
    public static QcDigestUnit BuildUnit(int unitId, string label, IEnumerable<QcCheck> checks, IEnumerable<QcRecord> records, DateTime weekStart, DateTime today,
        IReadOnlySet<DateTime>? closed = null)
    {
        var week = weekStart.Date;
        var inWeek = records.Where(r => r.Performed.Date >= week && r.Performed.Date < week.AddDays(7)).ToList();
        int done = 0, missed = 0;
        var names = new Dictionary<int, QcCheck>();
        foreach (var check in checks)
        {
            names[check.Id ?? 0] = check;
            var mine = inWeek.Where(r => r.CheckId == check.Id).Select(r => r.Performed.Date).ToHashSet();
            if (check.Frequency == QcCheck.Weekly)
            {
                if (QualityControl.StartOfWeek(check.CreatedDate) > week) continue;
                if (mine.Count > 0) done++;
                else if (week.AddDays(7) <= today.Date) missed++;
                continue;
            }

            for (var d = week; d < week.AddDays(7) && d < today.Date; d = d.AddDays(1))
            {
                if (d < check.CreatedDate.Date || !check.IsWorkingDay(d) || closed?.Contains(d) == true) continue;
                if (mine.Contains(d)) done++;
                else missed++;
            }
        }

        var failed = inWeek.Where(r => r.Status == QualityControl.Fail && names.ContainsKey(r.CheckId))
            .OrderBy(r => r.Performed).ThenBy(r => r.Id)
            .Select(r => $"{names[r.CheckId].Name} {QcDayGrid.ValueText(r.Value)}{(names[r.CheckId].Units is { Length: > 0 } u ? " " + u : "")} on {r.Performed.ToIsoDay()}")
            .ToList();
        return new QcDigestUnit(unitId, label, done, missed, failed);
    }

    /// <summary>The digest of every site with QC checks for the week starting <paramref name="weekStart"/> (a few queries).</summary>
    public static List<QcWeeklyDigest> Read(DateTime weekStart, DateTime today, int? siteId = null, IReadOnlySet<int>? siteIds = null)
    {
        var week = weekStart.Date;
        var snapshot = SitesAndUnits.Read();
        var units = snapshot.Sites.Where(s => s.SiteID is { } id && (siteId is null || id == siteId) && siteIds?.Contains(id) != false)
            .SelectMany(s => snapshot.UnitsOf(s.SiteID!.Value).Where(u => u.id is not null && u.RetiredDate is null).Select(u => (Site: s, Unit: u)))
            .ToList();
        if (units.Count == 0) return [];
        var ids = units.Select(u => u.Unit.id!.Value).ToList();
        var list = string.Join(",", ids.Select(i => i.ToString(CultureInfo.InvariantCulture)));
        var checks = QualityControl.StandingFor(ids, today, week).Items;
        var closedDays = QcUnitStatus.ClosedFor(ids, week);
        var records = Db.Query($"""
                                SELECT ID, CheckID, UnitID, PerformedDate, PerformedBy, ResultValue, Status, Notes FROM QcRecords
                                WHERE UnitID IN ({list}) AND PerformedDate >= $from AND PerformedDate < $to
                                """,
            r => new QcRecord(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Int(2) ?? 0, r.Date(3) ?? DateTime.MinValue, r.Str(4), r.Real(5),
                r.Str(6) ?? QualityControl.Recorded, r.Str(7)),
            ("$from", week.ToIsoDay()), ("$to", week.AddDays(7).ToIsoDay())).ToLookup(r => r.UnitId);
        var openFollowUps = Db.Query($"""
                                      SELECT q.UnitID, i.TestName, i.OpenedDate FROM TestIssues i JOIN QcRecords q ON q.ID = i.QcRecordID
                                      WHERE i.ResolvedDate IS NULL AND q.UnitID IN ({list})
                                      """, r => (Unit: r.Int(0) ?? 0, Name: r.Str(1) ?? "QC follow-up", Opened: r.Date(2)))
            .ToLookup(x => x.Unit);
        var openCalls = ServiceCalls.ForUnits(ids).Where(c => c.IsOpen).ToLookup(c => c.UnitId);

        var digests = new List<QcWeeklyDigest>();
        foreach (var site in units.GroupBy(u => u.Site.SiteID!.Value))
        {
            var rows = new List<QcDigestUnit>();
            var open = new List<string>();
            foreach (var (_, unit) in site)
            {
                var id = unit.id!.Value;
                var unitChecks = checks.GetValueOrDefault(id)?.Select(i => i.Check).ToList() ?? [];
                if (unitChecks.Count == 0) continue;
                var label = QcFleet.Label(unit, null);
                rows.Add(BuildUnit(id, label, unitChecks, records[id], week, today, QcUnitStatus.Days(closedDays[id], week, week.AddDays(6))));
                open.AddRange(openFollowUps[id].Select(f => $"{label}: {f.Name} (follow-up open since {f.Opened?.ToIsoDay()})"));
                open.AddRange(openCalls[id].Select(c => $"{label}: service call with {c.Vendor} open since {c.OpenedDate.ToIsoDay()}"));
            }

            if (rows.Count > 0)
                digests.Add(new QcWeeklyDigest(site.Key, site.First().Site.Name ?? "Site", week,
                    rows.OrderBy(r => r.UnitLabel, StringComparer.CurrentCultureIgnoreCase).ToList(), open));
        }

        return digests.OrderBy(d => d.SiteName, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
}
