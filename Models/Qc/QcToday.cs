using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.Models.Qc;

/// <summary>
/// One check of the Daily QC page's Today list (DQC-02): its standing today (<see cref="QualityControl.StandingFor"/>) and the
/// newest record of its current period (today for a daily check, this week for a weekly one), with the record's review state.
/// </summary>
public sealed record QcTodayCheck(QcCheck Check, QcDueState State, QcRecord? Latest, QcRecord? Previous = null);

/// <summary>A unit of the site and its active checks (none: the unit has no checks set up yet, DQC-09).</summary>
public sealed record QcTodayUnit(Units Unit, IReadOnlyList<QcTodayCheck> Checks, QcHold? Hold = null)
{
    /// <summary>"CT 1 · GE Revolution · Rm 112": the make and model and the room.</summary>
    public string Label => string.IsNullOrWhiteSpace(Unit.Room) ? Units.MakeModelLabel(Unit) : $"{Units.MakeModelLabel(Unit)} · Rm {Unit.Room.Trim()}";
}

/// <summary>A site technologist's record of the last days, with its check and unit (the My records tab, DQC-06).</summary>
public sealed record QcTodayRecord(QcRecord Record, QcCheck Check, string UnitLabel);

/// <summary>What the Daily QC page reads in one go: the sites the account sees, the open site's units, and its recent records.</summary>
public sealed record QcTodayData(IReadOnlyList<Sites> Sites, Sites? Site, IReadOnlyList<QcTodayUnit> Units, IReadOnlyList<QcTodayRecord> Recent)
{
    public static readonly QcTodayData Empty = new([], null, [], []);
}

/// <summary>
/// The read behind the Daily QC page (wave 7): today's checks of one site for its technologists, in four queries whatever the
/// number of units (the sites and units, the standing, the records with their reviews). Reads only; recording goes through
/// <see cref="QualityControl.Record"/>.
/// </summary>
public static class QcToday
{
    /// <summary>The My records tab lists technologists' records of this many days, today included.</summary>
    public const int RecentDays = 7;

    /// <summary>
    /// The sites <paramref name="visible"/> allows (every site when null), the open site (<paramref name="siteId"/>, else the
    /// first), its units in service with their checks for <paramref name="today"/>, and its technologists' records of the last
    /// <see cref="RecentDays"/> days, newest first.
    /// </summary>
    public static QcTodayData Load(IReadOnlySet<int>? visible, int? siteId, DateTime today, User? viewer = null)
    {
        viewer ??= GlobalConfig.currentUser;   // Q77: a limited client account, or the one a preview shows
        var day = today.Date;
        var snapshot = SitesAndUnits.Read();
        var sites = snapshot.Sites.Where(s => s.SiteID is { } id && (visible is null || visible.Contains(id)))
            .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        var site = sites.FirstOrDefault(s => s.SiteID == siteId) ?? sites.FirstOrDefault();
        if (site?.SiteID is not { } open) return new QcTodayData(sites, site, [], []);

        var units = snapshot.UnitsOf(open).Where(u => u.id is not null && u.RetiredDate is null && ClientAccess.InArea(viewer, u.Modality))
            .OrderBy(u => u.Modality, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(Units.MakeModelLabel, StringComparer.CurrentCultureIgnoreCase).ToList();
        var standing = QualityControl.StandingFor(units.Select(u => u.id!.Value).ToList(), day, day, withUnitRecords: false);
        // Last week too, so a weekly check has its last value for quick fill (QC.16).
        var from = new[] { QualityControl.StartOfWeek(day).AddDays(-7), day.AddDays(1 - RecentDays) }.Min();
        var records = RecordsForSite(open, from);
        var checks = standing.Items.Values.SelectMany(i => i).ToDictionary(i => i.Check.Id ?? 0, i => i.Check);
        var holds = QcUnitStatus.HoldsFor(units.Select(u => u.id!.Value).ToList());   // QC.14: shown read-only
        var labels = new Dictionary<int, string>();

        var rows = units.Select(unit =>
        {
            var row = new QcTodayUnit(unit, standing.Items[unit.id!.Value]
                .Select(item => new QcTodayCheck(item.Check, item.State, Latest(item.Check, records, day), Previous(item.Check, records, day))).ToList(),
                holds.GetValueOrDefault(unit.id.Value));
            labels[unit.id.Value] = row.Label;
            return row;
        }).ToList();
        var recent = records.Where(r => r.ReviewState is not null && r.Performed >= day.AddDays(1 - RecentDays) && checks.ContainsKey(r.CheckId))
            .OrderByDescending(r => r.Performed).ThenByDescending(r => r.Id)
            .Select(r => new QcTodayRecord(r, checks[r.CheckId], labels.GetValueOrDefault(r.UnitId, string.Empty))).ToList();
        return new QcTodayData(sites, site, rows, recent);
    }

    /// <summary>The first day of the check's current period: today for a daily check, Monday for a weekly one.</summary>
    public static DateTime PeriodStart(QcCheck check, DateTime today) =>
        check.Frequency == QcCheck.Weekly ? QualityControl.StartOfWeek(today) : today.Date;

    /// <summary>QC.16: the newest record of the check before its current period that is not rejected, or null.</summary>
    public static QcRecord? Previous(QcCheck check, IReadOnlyList<QcRecord> records, DateTime today)
    {
        var start = PeriodStart(check, today);
        return records.Where(r => r.CheckId == check.Id && r.Performed < start && !r.IsRejected).MaxBy(r => (r.Performed, r.Id));
    }

    /// <summary>The newest record of the check in its current period, or null.</summary>
    private static QcRecord? Latest(QcCheck check, IReadOnlyList<QcRecord> records, DateTime today)
    {
        var start = PeriodStart(check, today);
        return records.Where(r => r.CheckId == check.Id && r.Performed >= start).MaxBy(r => (r.Performed, r.Id));
    }

    /// <summary>
    /// Today's counts for a summary line (the Client Dashboard's hand-off, DQC-10): checks due and not recorded, missed, recorded
    /// outside their range, and done out of all checks due in their period.
    /// </summary>
    public static (int Due, int Missed, int Outside, int Done, int Total) Counts(IEnumerable<QcTodayCheck> checks)
    {
        int due = 0, missed = 0, outside = 0, done = 0, total = 0;
        foreach (var c in checks)
        {
            if (c.State == QcDueState.NotDue && c.Latest is null) continue;
            total++;
            if (c.Latest is { } latest)
            {
                done++;
                if (latest.Status == QualityControl.Fail) outside++;
            }
            else if (c.State == QcDueState.Missed) missed++;
            else due++;
        }

        return (due, missed, outside, done, total);
    }

    /// <summary>"QC today: 5 of 12 done · 1 outside range" (the Client Dashboard's Waiting on you row, DQC-10).</summary>
    public static string SummaryText(IEnumerable<QcTodayUnit> units)
    {
        var (_, missed, outside, done, total) = Counts(units.SelectMany(u => u.Checks));
        var text = $"QC today: {done} of {total} done";
        if (missed > 0) text += $" · {missed} missed";
        if (outside > 0) text += $" · {outside} outside range";
        return text;
    }

    /// <summary>The site's records since <paramref name="from"/>, oldest first, each with its newest review's decision and note.</summary>
    private static List<QcRecord> RecordsForSite(int siteId, DateTime from) =>
        Db.Query("""
                 SELECT q.ID, q.CheckID, q.UnitID, q.PerformedDate, q.PerformedBy, q.ResultValue, q.Status, q.Notes,
                        COALESCE(r.Decision, q.ReviewState), r.Note
                 FROM QcRecords q
                 LEFT JOIN QcRecordReviews r ON r.ID = (SELECT MAX(x.ID) FROM QcRecordReviews x WHERE x.RecordID = q.ID)
                 WHERE q.UnitID IN (SELECT ID FROM Units WHERE CAST(SiteID AS INTEGER) = $s) AND q.PerformedDate >= $from
                 ORDER BY q.PerformedDate, q.ID
                 """,
            r => new QcRecord(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Int(2) ?? 0, r.Date(3) ?? DateTime.MinValue, r.Str(4), r.Real(5),
                r.Str(6) ?? QualityControl.Recorded, r.Str(7), r.Str(8), r.Str(9)),
            ("$s", siteId), ("$from", from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
}
