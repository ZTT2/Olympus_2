using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models;

/// <summary>Where a period out of service comes from (B3.06).</summary>
public enum DowntimeSource { Mark, ServiceCall, FollowUp, Manual }

/// <summary>
/// One time a unit was out of service: from the day it went down to the day it came back (<see cref="To"/> null: still down, counted to the day asked about).
/// </summary>
public sealed record DowntimePeriod(int UnitId, DateTime From, DateTime? To, DowntimeSource Source, string Label, int? SourceId = null)
{
    public string SourceText => Source switch
    {
        DowntimeSource.Mark => "Down mark",
        DowntimeSource.ServiceCall => "Service call",
        DowntimeSource.FollowUp => "Follow-up",
        _ => "Typed in"
    };

    /// <summary>"3 Mar to 9 Mar 2026", "since 3 Mar 2026".</summary>
    public string RangeText => To is { } to
        ? $"{From.ToString("d MMM", CultureInfo.CurrentCulture)} to {to.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}"
        : $"since {From.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}";
}

/// <summary>A unit and what its downtime came to in a span.</summary>
public sealed record UnitDowntimeSummary(int UnitId, string UnitLabel, int Days, IReadOnlyList<DowntimePeriod> Periods)
{
    public string DaysText => Days == 1 ? "1 day" : $"{Days} days";
}

/// <summary>A service call or follow-up of the unit that is marked as having taken it down, or a period typed by hand (table <c>UnitDowntime</c>).</summary>
public sealed record DowntimeRecord(int Id, int UnitId, string Kind, int? ServiceCallId, int? IssueId, DateTime? From, DateTime? To, string? Reason);

/// <summary>
/// The unit downtime record (B3.06): the calendar days a unit was out of service, per unit, site and year. Four sources, merged so a day counts once: the practice-confirmed
/// down marks of Q76 (from the day the site reported it down, or the day the practice confirmed it, to the day it returned, or the site's back-in-use report if that
/// came first), the service calls that took the unit down, the follow-ups that took it down, and periods typed in by hand. A day on which the unit was down for part of the day counts
/// as a whole day. Table <c>UnitDowntime</c> (synced, staff only) holds the three last kinds; nothing here changes a unit's service status or due date.
/// </summary>
public static class UnitDowntime
{
    public const string Table = "UnitDowntime", Entity = "UnitDowntime";

    public const string KindServiceCall = "ServiceCall", KindFollowUp = "FollowUp", KindManual = "Manual";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS UnitDowntime (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UnitID  INTEGER NOT NULL,
                                   Kind  TEXT NOT NULL,
                                   ServiceCallID  INTEGER,
                                   IssueID  INTEGER,
                                   FromDate  TEXT,
                                   ToDate  TEXT,
                                   Reason  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_UnitDowntime_Unit ON UnitDowntime(UnitID);
                               """);
    }

    // ---- pure rules

    /// <summary>The periods the practice-confirmed down marks of one unit give (see the class summary); a still-open confirmed period has no end.</summary>
    public static List<DowntimePeriod> FromMarks(int unitId, IEnumerable<UnitDownMark> marks)
    {
        var periods = new List<DowntimePeriod>();
        DateTime? reportedDown = null, reportedBack = null, open = null;
        foreach (var mark in marks.OrderBy(m => m.ReceivedDate).ThenBy(m => m.Id))
        {
            switch (mark.Kind)
            {
                case SiteReportWrites.Down:
                    reportedDown ??= mark.MarkedDate;
                    reportedBack = null;
                    break;
                case SiteReportWrites.Back:
                    reportedBack = mark.MarkedDate;
                    break;
                case SiteReportWrites.Confirmed:
                    open ??= (reportedDown is { } rd && rd <= mark.ReceivedDate ? rd : mark.ReceivedDate).Date;
                    break;
                case SiteReportWrites.Returned or SiteReportWrites.NotDown:
                    if (open is { } start)
                    {
                        var end = reportedBack is { } back && back < mark.ReceivedDate ? back : mark.ReceivedDate;
                        periods.Add(new DowntimePeriod(unitId, start, end.Date < start ? start : end.Date, DowntimeSource.Mark, "Down mark"));
                        open = null;
                    }

                    reportedDown = reportedBack = null;
                    break;
            }
        }

        if (open is { } still) periods.Add(new DowntimePeriod(unitId, still, null, DowntimeSource.Mark, "Down mark"));
        return periods;
    }

    /// <summary>The calendar days of <paramref name="periods"/> inside [<paramref name="from"/>, <paramref name="to"/>], each day counted once; a period with no end runs to <paramref name="today"/>.</summary>
    public static int DaysIn(IEnumerable<DowntimePeriod> periods, DateTime from, DateTime to, DateTime today)
    {
        var spans = new List<(DateTime Start, DateTime End)>();
        foreach (var p in periods)
        {
            var end = (p.To ?? today).Date;
            var start = p.From.Date;
            if (end < start) continue;
            start = start < from.Date ? from.Date : start;
            end = end > to.Date ? to.Date : end;
            if (end >= start) spans.Add((start, end));
        }

        var days = 0;
        DateTime? lastEnd = null;
        foreach (var (start, end) in spans.OrderBy(s => s.Start).ThenBy(s => s.End))
        {
            var begin = lastEnd is { } last && start <= last ? last.AddDays(1) : start;
            if (end >= begin) days += (end - begin).Days + 1;
            if (lastEnd is null || end > lastEnd) lastEnd = end;
        }

        return days;
    }

    /// <summary>The first and last day of a calendar year, the last cut at <paramref name="today"/> for the current year.</summary>
    public static (DateTime From, DateTime To) Year(int year, DateTime today) =>
        (new DateTime(year, 1, 1), year == today.Year ? today.Date : new DateTime(year, 12, 31));

    public static string? Problem(string? kind, DateTime? from, DateTime? to, string? reason) =>
        kind == KindManual && from is null ? "Enter the day the unit went down."
        : kind == KindManual && to is { } end && from is { } start && end.Date < start.Date ? "The unit can't come back before it went down."
        : reason?.Trim().Length > 300 ? "Keep the reason to 300 characters."
        : null;

    // ---- reads

    /// <summary>Every period of these units (all sources), read from the database.</summary>
    public static List<DowntimePeriod> PeriodsOf(IReadOnlyCollection<int> unitIds, DateTime today)
    {
        var periods = new List<DowntimePeriod>();
        if (unitIds.Count == 0) return periods;
        try
        {
            foreach (var unit in unitIds.Distinct())
            {
                periods.AddRange(FromMarks(unit, UnitDownMarks.For(unit)));
                var callIds = ServiceCallIds(unit);
                foreach (var call in ServiceCalls.Get(unit).Where(c => callIds.Contains(c.Id)))
                    periods.Add(new DowntimePeriod(unit, call.OpenedDate, call.ClosedDate, DowntimeSource.ServiceCall, $"{call.Vendor} service call", call.Id));
                var issueIds = IssueIds(unit);
                if (issueIds.Count > 0)
                    foreach (var issue in TestIssues.Get(unit, includeResolved: true).Where(i => issueIds.Contains(i.Id)))
                        periods.Add(new DowntimePeriod(unit, issue.OpenedDate, issue.ResolvedDate, DowntimeSource.FollowUp, issue.TestName, issue.Id));
                foreach (var m in Records(unit).Where(r => r.Kind == KindManual && r.From is not null))
                    periods.Add(new DowntimePeriod(unit, m.From!.Value, m.To, DowntimeSource.Manual, string.IsNullOrWhiteSpace(m.Reason) ? "Typed in" : m.Reason, m.Id));
            }
        }
        catch (SqliteException)
        {
            return periods;
        }

        return periods;
    }

    private static HashSet<int> ServiceCallIds(int unit) => Records(unit).Where(r => r.Kind == KindServiceCall && r.ServiceCallId is not null).Select(r => r.ServiceCallId!.Value).ToHashSet();

    private static HashSet<int> IssueIds(int unit) => Records(unit).Where(r => r.Kind == KindFollowUp && r.IssueId is not null).Select(r => r.IssueId!.Value).ToHashSet();

    /// <summary>The rows of <c>UnitDowntime</c> for a unit.</summary>
    public static List<DowntimeRecord> Records(int unitId) =>
        Db.Query("SELECT ID, UnitID, Kind, ServiceCallID, IssueID, FromDate, ToDate, Reason FROM UnitDowntime WHERE UnitID = $u ORDER BY ID",
            r => new DowntimeRecord(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) ?? KindManual, r.Int(3), r.Int(4), r.Date(5), r.Date(6), r.Str(7)), ("$u", unitId));

    /// <summary>The unit's days out of service in a year and the periods that touch it, newest first.</summary>
    public static UnitDowntimeSummary ForUnit(int unitId, string label, int year, DateTime today)
    {
        var (from, to) = Year(year, today);
        return ForUnit(unitId, label, from, to, today);
    }

    /// <summary>The unit's days out of service between two days (the annual summary's own period) and the periods that touch it, newest first.</summary>
    public static UnitDowntimeSummary ForUnit(int unitId, string label, DateTime from, DateTime to, DateTime today)
    {
        var all = PeriodsOf([unitId], today);
        var inSpan = all.Where(p => p.From.Date <= to.Date && (p.To ?? today).Date >= from.Date).OrderByDescending(p => p.From).ToList();
        return new UnitDowntimeSummary(unitId, label, DaysIn(all, from, to, today), inSpan);
    }

    /// <summary>Each of the site's units with downtime in the year, most days first; a unit with none is left out.</summary>
    public static List<UnitDowntimeSummary> ForSite(IEnumerable<Units> units, int year, DateTime today)
    {
        var (from, to) = Year(year, today);
        return ForSite(units, from, to, today);
    }

    public static List<UnitDowntimeSummary> ForSite(IEnumerable<Units> units, DateTime from, DateTime to, DateTime today) =>
        units.Where(u => u.id is not null).Select(u => ForUnit(u.id!.Value, Units.MakeModelLabel(u), from, to, today)).Where(s => s.Days > 0)
            .OrderByDescending(s => s.Days).ThenBy(s => s.UnitLabel, StringComparer.CurrentCultureIgnoreCase).ToList();

    // ---- writes (staff)

    /// <summary>Marks a service call or follow-up of the unit as having taken it down (<paramref name="took"/> true), or takes the mark away.</summary>
    public static void SetTookDown(int unitId, string kind, int sourceId, bool took)
    {
        ClientAccess.EnsureCanEdit();
        if (kind is not (KindServiceCall or KindFollowUp)) throw new ArgumentException("A service call or a follow-up.", nameof(kind));
        var column = kind == KindServiceCall ? "ServiceCallID" : "IssueID";
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var existing = Db.Query(transaction, $"SELECT ID FROM UnitDowntime WHERE UnitID = $u AND Kind = $k AND {column} = $s", r => r.GetInt32(0), ("$u", unitId), ("$k", kind), ("$s", sourceId));
        if (took && existing.Count == 0)
        {
            var id = (int)Db.Insert(transaction, $"INSERT INTO UnitDowntime (UnitID, Kind, {column}) VALUES ($u, $k, $s)", ("$u", unitId), ("$k", kind), ("$s", sourceId));
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, kind, null, $"{AuditTrail.UnitLabel(transaction, unitId)}: {kind} {sourceId} took the unit down");
        }
        else if (!took)
        {
            foreach (var id in existing)
            {
                Db.Execute(transaction, "DELETE FROM UnitDowntime WHERE ID = $id", ("$id", id));
                AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted, kind, $"{kind} {sourceId}", null);
            }
        }

        transaction.Commit();
    }

    /// <summary>Adds a period typed by hand.</summary>
    public static int AddManual(int unitId, DateTime? from, DateTime? to, string? reason)
    {
        ClientAccess.EnsureCanEdit();
        if (Problem(KindManual, from, to, reason) is { } problem) throw new ArgumentException(problem);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var id = (int)Db.Insert(transaction, "INSERT INTO UnitDowntime (UnitID, Kind, FromDate, ToDate, Reason) VALUES ($u, 'Manual', $f, $t, $r)",
            ("$u", unitId), ("$f", from!.Value.ToIsoDay()), ("$t", to?.ToIsoDay()), ("$r", reason.NullIfBlank()));
        AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, KindManual, null,
            $"{AuditTrail.UnitLabel(transaction, unitId)}: out of service from {from.Value.ToIsoDay()}");
        transaction.Commit();
        return id;
    }

    /// <summary>Removes a period typed by hand (or a marked service call or follow-up) by its row.</summary>
    public static void Delete(int id)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.Execute(transaction, "DELETE FROM UnitDowntime WHERE ID = $id", ("$id", id)) > 0)
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted, "Period", null, null);
        transaction.Commit();
    }

    /// <summary>Removes a deleted unit's rows inside the caller's transaction.</summary>
    internal static void DeleteForUnit(SqliteTransaction transaction, int unitId)
    {
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'UnitDowntime'") == 0) return;
        Db.Execute(transaction, "DELETE FROM UnitDowntime WHERE UnitID = $u", ("$u", unitId));
    }

    /// <summary>Removes the rows that flag a deleted service call as having taken its unit down (inside the caller's transaction).</summary>
    internal static void ForgetServiceCall(SqliteTransaction transaction, int serviceCallId)
    {
        if (HasTable(transaction)) Db.Execute(transaction, "DELETE FROM UnitDowntime WHERE ServiceCallID = $c", ("$c", serviceCallId));
    }

    /// <summary>Removes the rows that flag the follow-ups matching <paramref name="where"/> (a TestIssues condition) as having taken a unit down; call before they are deleted.</summary>
    internal static void ForgetFollowUps(SqliteTransaction transaction, string where, params (string Name, object? Value)[] parameters)
    {
        if (HasTable(transaction)) Db.Execute(transaction, $"DELETE FROM UnitDowntime WHERE IssueID IN (SELECT ID FROM TestIssues WHERE {where})", parameters);
    }

    private static bool HasTable(SqliteTransaction transaction) =>
        Db.ScalarLong(transaction, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'UnitDowntime'") > 0;
}
