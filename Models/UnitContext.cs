using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models;

/// <summary>One recent QC result of a unit: check, day, value and status (Pass, Fail …).</summary>
public sealed record UnitQcPoint(string Check, DateTime Performed, double? Value, string Status);

/// <summary>An earlier follow-up of the same test on the unit: when it opened, and how (and whether) it was resolved.</summary>
public sealed record UnitEarlierFailure(int IssueId, DateTime Opened, DateTime? Resolved, string? Resolution);

/// <summary>An open follow-up of the unit (name and day opened).</summary>
public sealed record UnitOpenFollowUp(int IssueId, string TestName, string Severity, DateTime Opened);

/// <summary>
/// What is going on with one unit, in one read (shared block 10): its recent QC results and how many were out of limit in the last
/// 30 days, its open follow-ups, its open service calls, the earlier failures of one test, its next planned visit and its last
/// signed test (the last report). For side panels beside a record: the Follow-ups sheet (FUP.16), Messages, the Site Workspace,
/// the Dashboard and the testing dialog.
/// </summary>
public sealed record UnitContextSummary(
    int UnitId,
    IReadOnlyList<UnitQcPoint> RecentQc,
    int QcOutOfLimit30Days,
    IReadOnlyList<UnitOpenFollowUp> OpenFollowUps,
    IReadOnlyList<ServiceCall> OpenServiceCalls,
    IReadOnlyList<UnitEarlierFailure> EarlierFailures,
    DateTime? NextVisit,
    DateTime? LastSignedTest)
{
    /// <summary>The QC results in one line, oldest first: "Pass Pass Fail Pass" as ✓ ✓ ✕ ✓ marks.</summary>
    public string QcTrendText => RecentQc.Count == 0 ? "No QC recorded"
        : string.Join(" ", RecentQc.OrderBy(q => q.Performed).Select(q => q.Status == TestStatus.Pass ? "✓" : q.Status == TestStatus.Fail ? "✕" : "·"));
}

/// <summary>Reads a <see cref="UnitContextSummary"/>. Call it off the UI thread.</summary>
public static class UnitContext
{
    /// <summary>How many recent QC results the summary holds.</summary>
    public const int QcPoints = 10;

    /// <summary>
    /// The unit's context. <paramref name="testId"/> picks the test whose earlier failures are listed (none when null);
    /// <paramref name="exceptIssueId"/> is left out of the follow-up lists (the record the panel stands beside).
    /// </summary>
    public static UnitContextSummary Read(int unitId, string? testId = null, int? exceptIssueId = null, DateTime? today = null)
    {
        var day = (today ?? DateTime.Today).Date;
        using var connection = Db.Open();
        var qc = Db.TableExists(connection, "QcRecords")
            ? Db.Query(connection, """
                SELECT c.Name, r.PerformedDate, r.ResultValue, r.Status
                FROM QcRecords r JOIN QcChecks c ON c.ID = r.CheckID
                WHERE r.UnitID = $u
                ORDER BY r.PerformedDate DESC, r.ID DESC
                LIMIT $n
                """, r => new UnitQcPoint(r.Str(0) ?? string.Empty, r.Date(1) ?? DateTime.MinValue, r.Real(2), r.Str(3) ?? string.Empty),
                ("$u", unitId), ("$n", QcPoints))
            : new List<UnitQcPoint>();
        var outOfLimit = Db.TableExists(connection, "QcRecords")
            ? (int)Db.ScalarLong(connection, "SELECT COUNT(*) FROM QcRecords WHERE UnitID = $u AND Status = $fail AND PerformedDate >= $since",
                ("$u", unitId), ("$fail", TestStatus.Fail), ("$since", day.AddDays(-30)))
            : 0;
        var issues = TestIssues.Get(unitId, includeResolved: true).Where(i => i.Id != exceptIssueId).ToList();
        var open = issues.Where(i => i.IsOpen).OrderBy(i => i.OpenedDate)
            .Select(i => new UnitOpenFollowUp(i.Id, i.TestName, i.Severity, i.OpenedDate)).ToList();
        var earlier = testId is null ? new List<UnitEarlierFailure>()
            : issues.Where(i => string.Equals(i.TestId, testId, StringComparison.OrdinalIgnoreCase)).OrderByDescending(i => i.OpenedDate)
                .Select(i => new UnitEarlierFailure(i.Id, i.OpenedDate, i.ResolvedDate, i.Resolution)).ToList();
        var calls = ServiceCalls.Get(unitId).Where(c => c.IsOpen).ToList();
        DateTime? nextVisit = null;
        if (Db.TableExists(connection, "CalendarTasks"))
        {
            var units = Db.TableExists(connection, "CalendarTaskUnits") ? " OR t.ID IN (SELECT TaskID FROM CalendarTaskUnits WHERE UnitID = $u)" : "";
            nextVisit = Db.Query(connection, $"""
                SELECT MIN(t.StartAt) FROM CalendarTasks t
                WHERE (t.UnitID = $u{units}) AND t.StartAt >= $day AND {CalendarTaskRepository.OnCalendarSql}
                """, r => r.Date(0), ("$u", unitId), ("$day", day)).FirstOrDefault();
        }

        var lastSigned = Db.Query(connection, "SELECT MAX(TestDate) FROM TestSessions WHERE UnitID = $u AND SignedDate IS NOT NULL",
            r => r.Date(0), ("$u", unitId)).FirstOrDefault();
        return new UnitContextSummary(unitId, qc, outOfLimit, open, calls, earlier, nextVisit, lastSigned);
    }
}
