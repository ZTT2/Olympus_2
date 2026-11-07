using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Testing;

/// <summary>A failed result followed up to a fix: how serious it is, who is responsible, and when it was resolved.</summary>
public sealed record TestIssue(
    int Id,
    int SessionId,
    string TestId,
    string TestName,
    string Severity,
    DateTime? NotifiedDate,
    string? Responsible,
    DateTime OpenedDate,
    DateTime? ResolvedDate,
    string? Resolution,
    int? RetestSessionId,
    int UnitId = 0)
{
    public bool IsOpen => ResolvedDate is null;
}

/// <summary>
/// Failed results become issues automatically when a test is completed. An issue stays open until a fix is
/// recorded; a retest of only the failed items is linked back to it. Changes are written to the audit trail.
/// </summary>
public static class TestIssues
{
    public const string Minor = "Minor";
    public const string Major = "Major";
    public const string Critical = "Critical";

    public static readonly IReadOnlyList<string> Severities = new[] { Minor, Major, Critical };

    private const string Entity = "TestIssue";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS TestIssues (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   SessionID  INTEGER NOT NULL,
                                   TestID  TEXT NOT NULL,
                                   TestName  TEXT NOT NULL,
                                   Severity  TEXT NOT NULL DEFAULT 'Major',
                                   NotifiedDate  TEXT,
                                   Responsible  TEXT,
                                   OpenedDate  TEXT NOT NULL,
                                   ResolvedDate  TEXT,
                                   Resolution  TEXT,
                                   RetestSessionID  INTEGER,
                                   UNIQUE (SessionID, TestID));
                               """);
    }

    private const string Columns =
        "ID, SessionID, TestID, TestName, Severity, NotifiedDate, Responsible, OpenedDate, ResolvedDate, Resolution, RetestSessionID";

    private static TestIssue Read(SqliteDataReader r) => new(
        r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) ?? string.Empty, r.Str(3) ?? string.Empty, r.Str(4) ?? Major, r.Date(5),
        r.Str(6), r.Date(7) ?? DateTime.MinValue, r.Date(8), r.Str(9), r.Int(10), r.FieldCount > 11 ? r.Int(11) ?? 0 : 0);

    /// <summary>Open issues, or every issue when <paramref name="includeResolved"/> is true; for one unit or all units.</summary>
    public static List<TestIssue> Get(int? unitId = null, bool includeResolved = false)
    {
        var unit = unitId is null ? "" : " AND s.UnitID = $u";
        var open = includeResolved ? "" : " AND i.ResolvedDate IS NULL";
        return Db.Query($"""
                         SELECT i.ID, i.SessionID, i.TestID, i.TestName, i.Severity, i.NotifiedDate, i.Responsible, i.OpenedDate,
                                i.ResolvedDate, i.Resolution, i.RetestSessionID, s.UnitID
                         FROM TestIssues i JOIN TestSessions s ON s.ID = i.SessionID
                         WHERE 1 = 1{unit}{open}
                         ORDER BY i.OpenedDate, i.ID
                         """, Read, unitId is null ? Array.Empty<(string Name, object? Value)>() : new[] { ("$u", (object?)unitId) });
    }

    /// <summary>Opens an issue for each failed result of the session that doesn't have one yet. Returns how many were opened.</summary>
    public static int OpenForFailures(TestSession session, DateTime now)
    {
        if (session.Id is not { } sessionId) return 0;
        var opened = 0;
        using var connection = Db.Open();
        using var transaction = connection.BeginTransaction();
        foreach (var result in session.Results)
        {
            if (result.Status != TestStatus.Fail) continue;
            var existing = Db.ScalarLong(transaction,
                "SELECT COUNT(*) FROM TestIssues WHERE SessionID = $s AND TestID = $t",
                ("$s", sessionId), ("$t", result.TestId));
            if (existing > 0) continue;

            Db.Execute(transaction, """
                                    INSERT INTO TestIssues (SessionID, TestID, TestName, Severity, OpenedDate)
                                    VALUES ($s, $t, $n, $sev, $opened)
                                    """,
                ("$s", sessionId), ("$t", result.TestId), ("$n", result.TestName), ("$sev", Major), ("$opened", now));
            var issueId = Db.ScalarLong(transaction, "SELECT last_insert_rowid()");
            AuditTrail.Record(transaction, Entity, issueId.ToString(CultureInfo.InvariantCulture), AuditTrail.Created,
                "TestName", null, result.TestName, now);
            opened++;
        }

        transaction.Commit();
        return opened;
    }

    /// <summary>Records who is responsible, when the site was told, and the severity. Blank values clear the field.</summary>
    public static void Update(int issueId, string severity, string? responsible, DateTime? notifiedDate)
    {
        ClientAccess.EnsureCanEdit();
        if (!Severities.Contains(severity)) throw new ArgumentException($"Unknown severity '{severity}'.", nameof(severity));
        using var connection = Db.Open();
        var before = Db.Query(connection, $"SELECT {Columns} FROM TestIssues WHERE ID = $id", Read, ("$id", issueId));
        if (before.Count == 0) throw new InvalidOperationException("That issue no longer exists.");
        var old = before[0];
        var who = string.IsNullOrWhiteSpace(responsible) ? null : responsible.Trim();

        using var transaction = connection.BeginTransaction();
        Db.Execute(transaction, """
                                UPDATE TestIssues SET Severity = $sev, Responsible = $who, NotifiedDate = $notified WHERE ID = $id
                                """, ("$sev", severity), ("$who", who), ("$notified", notifiedDate), ("$id", issueId));
        AuditTrail.RecordChanges(transaction, Entity, issueId.ToString(CultureInfo.InvariantCulture), new (string, string?, string?)[]
        {
            ("Severity", old.Severity, severity),
            ("Responsible", old.Responsible, who),
            ("NotifiedDate", old.NotifiedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                notifiedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
        });
        transaction.Commit();
    }

    /// <summary>Closes an issue with a description of the fix. The resolution date is the time given.</summary>
    public static void Resolve(int issueId, string resolution, DateTime now)
    {
        ClientAccess.EnsureCanEdit();
        if (string.IsNullOrWhiteSpace(resolution)) throw new ArgumentException("Describe how the fault was fixed.", nameof(resolution));
        using var connection = Db.Open();
        using var transaction = connection.BeginTransaction();
        var open = Db.ScalarLong(transaction, "SELECT COUNT(*) FROM TestIssues WHERE ID = $id AND ResolvedDate IS NULL", ("$id", issueId));
        if (open == 0) throw new InvalidOperationException("That issue is already resolved or no longer exists.");
        Db.Execute(transaction, "UPDATE TestIssues SET ResolvedDate = $d, Resolution = $r WHERE ID = $id",
            ("$d", now), ("$r", resolution.Trim()), ("$id", issueId));
        AuditTrail.Record(transaction, Entity, issueId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed,
            "ResolvedDate", null, now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), now);
        transaction.Commit();
    }

    /// <summary>Links the open issues of a failed session to the retest that re-measured them.</summary>
    public static int LinkRetest(int originalSessionId, int retestSessionId)
    {
        using var connection = Db.Open();
        return Db.Execute(connection, """
                                      UPDATE TestIssues SET RetestSessionID = $r
                                      WHERE SessionID = $s AND RetestSessionID IS NULL
                                      """, ("$r", retestSessionId), ("$s", originalSessionId));
    }
}
