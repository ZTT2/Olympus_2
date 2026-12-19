using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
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
    int UnitId = 0,
    int? ServiceCallId = null,
    FollowUpResponse? Response = null,
    FollowUpTracking? Tracking = null)
{
    public bool IsOpen => ResolvedDate is null;

    /// <summary>Shared by the follow-ups raised for the same finding on several units (Q21), or null.</summary>
    public string? FindingKey { get; init; }

    /// <summary>The due date, waiting reason, clinical impact and root cause (<see cref="FollowUpTracking.None"/> when not read).</summary>
    public FollowUpTracking Track => Tracking ?? FollowUpTracking.None;

    /// <summary>Resolved by a retest that passed the failed test (<see cref="TestIssues.RetestPassedPrefix"/>).</summary>
    public bool IsResolvedByRetest => Resolution?.StartsWith(TestIssues.RetestPassedPrefix, StringComparison.Ordinal) == true;
}

/// <summary>
/// The site's answer to a follow-up it was told about (#40, D305): Service booked or Fixed, with a date, an optional note and the
/// client account that gave it. A client never resolves a follow-up; the physicist reads this and resolves it.
/// </summary>
public sealed record FollowUpResponse(string Kind, DateTime Date, string? Note, string? By)
{
    /// <summary>"Service booked on 2026-12-10", "Fixed on 2026-12-12".</summary>
    public string Text => $"{Kind} on {Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";

    /// <summary>The whole answer in one line: kind and date, who, and the note.</summary>
    public string Summary => string.Join(" · ", new[] { Text, By is null ? null : $"by {By}", Note }.Where(s => !string.IsNullOrWhiteSpace(s)));
}

/// <summary>
/// Failed results become issues automatically when a test is completed. An issue stays open until a fix is
/// recorded; a retest of only the failed items is linked back to it. Changes are written to the audit trail.
/// </summary>
public static partial class TestIssues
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
        // Follow-ups of failed shielding verification barriers: SessionID 0, TestID "verification:{id}:{barrier key}".
        Db.EnsureColumns(connection, "TestIssues", ("VerificationID", "INTEGER"));
        // The service call that fixes the follow-up (the corrective action loop): set from the service call editor.
        Db.EnsureColumns(connection, "TestIssues", ("ServiceCallID", "INTEGER"));
        // The site's answer (D305): written by a client account, read by the physicist.
        Db.EnsureColumns(connection, "TestIssues", ("ClientResponse", "TEXT"), ("ClientResponseDate", "TEXT"), ("ClientResponseNote", "TEXT"),
            ("ClientResponseBy", "INTEGER"));
        // Follow-ups of an out-of-range QC value (QC-05): SessionID 0, TestID "qc:{record Uid}", the record it came from.
        Db.EnsureColumns(connection, "TestIssues", ("QcRecordID", "INTEGER"));
        EnsureTrackingColumns(connection);
        EnsureSharedFindingColumns(connection);   // Q21
    }

    /// <summary>The answers a client account may give (<c>ClientWrites</c>).</summary>
    public static readonly IReadOnlyList<string> ClientResponses = new[] { ClientWrites.ServiceBooked, ClientWrites.Fixed };

    /// <summary>The columns a follow-up's client answer is read from (after <c>i.ServiceCallID</c>).</summary>
    internal const string ResponseColumns =
        "i.ClientResponse, i.ClientResponseDate, i.ClientResponseNote, " +
        "(SELECT COALESCE(NULLIF(TRIM(COALESCE(u.FirstName, '') || ' ' || COALESCE(u.LastName, '')), ''), u.Username) FROM Users u WHERE u.ID = i.ClientResponseBy)";

    /// <summary>The client answer read from <paramref name="first"/> on (the four <see cref="ResponseColumns"/>), or null.</summary>
    internal static FollowUpResponse? ReadResponse(SqliteDataReader r, int first) =>
        r.FieldCount > first + 3 && r.Str(first) is { } kind && r.Date(first + 1) is { } date
            ? new FollowUpResponse(kind, date, r.Str(first + 2), r.Str(first + 3))
            : null;

    /// <summary>
    /// A client account answers an open follow-up its site was told about (#40, D305): Service booked or Fixed, with the date and
    /// an optional note. Only the four answer columns change; the follow-up stays open until the physicist resolves it.
    /// </summary>
    public static void RespondAsClient(int issueId, string response, DateTime date, string? note)
    {
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var issue = Db.Query(transaction, """
                                          SELECT CAST(u.SiteID AS INTEGER), i.NotifiedDate IS NOT NULL AND i.ResolvedDate IS NULL AND s.Status = 'Complete',
                                                 i.ClientResponse, i.ClientResponseDate, i.ClientResponseNote, i.NotifiedDate, s.UnitID
                                          FROM TestIssues i JOIN TestSessions s ON s.ID = i.SessionID JOIN Units u ON u.ID = s.UnitID
                                          WHERE i.ID = $id AND i.VerificationID IS NULL
                                          """, r => (Site: r.Int(0), Open: r.Bool(1) == true, Kind: r.Str(2), Date: r.Str(3), Note: r.Str(4), Notified: r.Date(5), Unit: r.Int(6)),
            ("$id", issueId)).FirstOrDefault();
        var user = ClientAccess.EnsureClientOfSite(transaction, issue.Site);
        ClientAccess.EnsureInArea(transaction, user, issue.Unit);   // Q77
        if (!issue.Open) throw new InvalidOperationException("Only an open follow-up your site was told about can be answered.");
        if (!ClientResponses.Contains(response)) throw new ArgumentException("Choose Service booked or Fixed.", nameof(response));
        if (date.Date > DateTime.Today) throw new ArgumentException("The date can't be in the future.", nameof(date));
        if (issue.Notified is { } told && date.Date < told.Date)
            throw new ArgumentException("The date can't be before your site was told about the follow-up.", nameof(date));
        var day = date.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var trimmed = note.NullIfBlank();
        Db.Execute(transaction, """
                                UPDATE TestIssues SET ClientResponse = $r, ClientResponseDate = $d, ClientResponseNote = $n, ClientResponseBy = $u
                                WHERE ID = $id
                                """, ("$r", response), ("$d", day), ("$n", trimmed), ("$u", user.UserId), ("$id", issueId));
        AuditTrail.RecordChanges(transaction, Entity, issueId.ToString(CultureInfo.InvariantCulture), new (string, string?, string?)[]
        {
            ("ClientResponse", issue.Kind, response),
            ("ClientResponseDate", issue.Date is { } d ? d[..Math.Min(10, d.Length)] : null, day),
            ("ClientResponseNote", issue.Note, trimmed),
        });
        transaction.Commit();
    }

    /// <summary>How the resolution of a follow-up that a passing retest closed starts ("Retest passed on 2026-12-08").</summary>
    public const string RetestPassedPrefix = "Retest passed on ";

    /// <summary>The TestID of a verification barrier's follow-up (unique with SessionID 0).</summary>
    public static string VerificationTestId(int verificationId, string barrierKey) =>
        $"verification:{verificationId.ToString(CultureInfo.InvariantCulture)}:{barrierKey}";

    private const string Columns =
        "ID, SessionID, TestID, TestName, Severity, NotifiedDate, Responsible, OpenedDate, ResolvedDate, Resolution, RetestSessionID";

    private static TestIssue Read(SqliteDataReader r) => new(
        r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) ?? string.Empty, r.Str(3) ?? string.Empty, r.Str(4) ?? Major, r.Date(5),
        r.Str(6), r.Date(7) ?? DateTime.MinValue, r.Date(8), r.Str(9), r.Int(10), r.FieldCount > 11 ? r.Int(11) ?? 0 : 0,
        r.FieldCount > 12 ? r.Int(12) : null, ReadResponse(r, 13), ReadTracking(r, 17))
    {
        FindingKey = r.FieldCount > 24 ? r.Str(24) : null
    };

    /// <summary>Open issues, or every issue when <paramref name="includeResolved"/> is true; for one unit or all units.</summary>
    /// <summary>The follow-ups of every unit of a site (open and resolved): one query for the Site Workspace (SWS-07).</summary>
    public static List<TestIssue> ForSite(int siteId) => Db.Query($"""
        SELECT i.ID, i.SessionID, i.TestID, i.TestName, i.Severity, i.NotifiedDate, i.Responsible, i.OpenedDate,
               i.ResolvedDate, i.Resolution, i.RetestSessionID, {UnitOfIssue}, i.ServiceCallID, {ResponseColumns}, {TrackingColumns}, i.FindingKey
        FROM TestIssues i
        LEFT JOIN TestSessions s ON s.ID = i.SessionID AND i.VerificationID IS NULL
        LEFT JOIN ShieldingVerifications v ON v.ID = i.VerificationID
        LEFT JOIN QcRecords q ON q.ID = i.QcRecordID
        WHERE (s.ID IS NOT NULL OR v.ID IS NOT NULL OR q.ID IS NOT NULL OR i.UnitID IS NOT NULL) AND {UnitOfIssue} IN (SELECT ID FROM Units WHERE SiteID = $site)
        ORDER BY i.OpenedDate, i.ID
        """, Read, ("$site", siteId));

    public static List<TestIssue> Get(int? unitId = null, bool includeResolved = false)
    {
        var unit = unitId is null ? "" : $" AND {UnitOfIssue} = $u";
        var open = includeResolved ? "" : " AND i.ResolvedDate IS NULL";
        // The open work of every unit leaves out the archived sites (Q75); one unit's own record shows all of its follow-ups.
        if (unitId is null && !includeResolved) open += $" AND {LiveRecords.UnitId("COALESCE(s.UnitID, v.UnitID, q.UnitID)")}";
        return Db.Query($"""
                         SELECT i.ID, i.SessionID, i.TestID, i.TestName, i.Severity, i.NotifiedDate, i.Responsible, i.OpenedDate,
                                i.ResolvedDate, i.Resolution, i.RetestSessionID, {UnitOfIssue}, i.ServiceCallID, {ResponseColumns}, {TrackingColumns}, i.FindingKey
                         FROM TestIssues i
                         LEFT JOIN TestSessions s ON s.ID = i.SessionID AND i.VerificationID IS NULL
                         LEFT JOIN ShieldingVerifications v ON v.ID = i.VerificationID
                         LEFT JOIN QcRecords q ON q.ID = i.QcRecordID
                         WHERE (s.ID IS NOT NULL OR v.ID IS NOT NULL OR q.ID IS NOT NULL OR i.UnitID IS NOT NULL){unit}{open}
                         ORDER BY i.OpenedDate, i.ID
                         """, Read, unitId is null ? Array.Empty<(string Name, object? Value)>() : new[] { ("$u", (object?)unitId) });
    }

    /// <summary>The test ids of the session's open follow-ups (resolved ones left out); empty for an unsaved session.</summary>
    public static IReadOnlySet<string> OpenTestIds(int? sessionId) => sessionId is not { } id
        ? new HashSet<string>()
        : Db.Query("SELECT TestID FROM TestIssues WHERE SessionID = $s AND ResolvedDate IS NULL", r => r.Str(0) ?? string.Empty, ("$s", id))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Opens an issue for each failed result of the session that counts (<see cref="TestSession.CountedResults"/>) and doesn't have one yet. Returns how many were opened.</summary>
    public static int OpenForFailures(TestSession session, DateTime now)
    {
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var opened = OpenForFailures(transaction, session, now);
        transaction.Commit();
        return opened;
    }

    /// <summary>
    /// <see cref="OpenForFailures(TestSession, DateTime)"/> inside the caller's transaction: the session's save, so the
    /// follow-ups commit with it or not at all (WP-68). The caller commits.
    /// </summary>
    internal static int OpenForFailures(SqliteTransaction transaction, TestSession session, DateTime now)
    {
        if (session.Id is not { } sessionId) return 0;
        var opened = 0;
        foreach (var result in session.CountedResults)
        {
            // Only Fail opens a follow-up: a Recorded result has no judgement, so it never does.
            if (result.Status != TestStatus.Fail) continue;
            var existing = Db.ScalarLong(transaction,
                "SELECT COUNT(*) FROM TestIssues WHERE SessionID = $s AND TestID = $t",
                ("$s", sessionId), ("$t", result.TestId));
            if (existing > 0) continue;

            // TST.10: the wording, severity and responsible person the physicist chose before Complete, else the defaults.
            var plan = session.FollowUpPlans.GetValueOrDefault(result.TestId);
            Insert(transaction, sessionId, result.TestId, plan?.Title.NullIfBlank() ?? result.TestName,
                plan is not null && Severities.Contains(plan.Severity) ? plan.Severity : Major, plan?.Responsible.NullIfBlank(), now);
            opened++;
        }

        return opened;
    }

    private static int Insert(SqliteTransaction transaction, int sessionId, string testId, string name, string severity, string? responsible,
        DateTime now)
    {
        var issueId = (int)Db.Insert(transaction, """
                                                  INSERT INTO TestIssues (SessionID, TestID, TestName, Severity, Responsible, OpenedDate, Uid)
                                                  VALUES ($s, $t, $n, $sev, $resp, $opened, $uid)
                                                  """,
            ("$s", sessionId), ("$t", testId), ("$n", name), ("$sev", severity), ("$resp", responsible), ("$opened", now),
            ("$uid", SyncStore.TestIssueUid(transaction, sessionId, testId)));
        AuditTrail.Record(transaction, Entity, issueId.ToString(CultureInfo.InvariantCulture), AuditTrail.Created,
            "TestName", null, name, now);
        return issueId;
    }

    /// <summary>
    /// Opens a follow-up for one failed test of a saved session now (TST.01, the failed test's Create follow-up now), before the test is
    /// completed. Returns the follow-up's id, or the existing one's when the test already has one. Completing the test later opens no
    /// second follow-up for it.
    /// </summary>
    public static int OpenForTest(int sessionId, string testId, string testName, string severity, DateTime now)
    {
        ClientAccess.EnsureCanEdit();
        if (!Severities.Contains(severity)) throw new ArgumentException("Choose Minor, Major or Critical.", nameof(severity));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM TestSessions WHERE ID = $s", ("$s", sessionId)) == 0)
            throw new InvalidOperationException("Save the test first.");
        var existing = Db.Query(transaction, "SELECT ID FROM TestIssues WHERE SessionID = $s AND TestID = $t", r => r.Int(0),
            ("$s", sessionId), ("$t", testId)).FirstOrDefault();
        if (existing is { } id) return id;
        var issueId = Insert(transaction, sessionId, testId, testName, severity, null, now);
        transaction.Commit();
        return issueId;
    }

    /// <summary>
    /// Opens a follow-up for each void and each failed barrier of a completed shielding verification that doesn't
    /// have one yet (SessionID 0, <see cref="VerificationVoidTestId"/> / <see cref="VerificationTestId"/>). A barrier
    /// that fails only because of voids gets no barrier follow-up of its own. Returns how many were opened.
    /// </summary>
    public static int OpenForVerification(Shielding.ShieldingVerification verification, DateTime now)
    {
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var opened = OpenForVerification(transaction, verification, now);
        transaction.Commit();
        return opened;
    }

    /// <summary>
    /// <see cref="OpenForVerification(Shielding.ShieldingVerification, DateTime)"/> inside the caller's transaction: the
    /// verification's save, so the follow-ups commit with it or not at all (WP-68). The caller commits.
    /// </summary>
    internal static int OpenForVerification(SqliteTransaction transaction, Shielding.ShieldingVerification verification, DateTime now)
    {
        if (verification.Id is not { } verificationId || !verification.IsComplete) return 0;
        var opened = 0;
        foreach (var barrier in verification.Barriers)
        {
            var voids = verification.VoidsFor(barrier).ToList();
            for (var i = 0; i < voids.Count; i++)
                if (Open(VerificationVoidTestId(verificationId, voids[i].VoidKey),
                        $"Shielding verification · {barrier.Label} · void {voids[i].DisplayName(i)}"))
                    opened++;

            // A barrier that fails only because of voids is followed up through the voids' own follow-ups.
            if (barrier.Result != Shielding.VerificationResults.Fail) continue;
            var onlyVoids = voids.Count > 0 && barrier.ThicknessResult != Shielding.VerificationResults.Fail &&
                            barrier.InspectionResult != Shielding.VerificationResults.Fail;
            if (onlyVoids) continue;
            // SHD.11: the name states the shortfall so the follow-up list and the client notice say how much lead is missing.
            var shortfall = Services.ShieldingShortfall.For(verification, barrier);
            var name = $"Shielding verification · {barrier.Label}" + (shortfall is null ? "" : $" · {shortfall.ShortText}");
            if (Open(VerificationTestId(verificationId, barrier.BarrierKey), name)) opened++;
        }

        return opened;

        bool Open(string testId, string name)
        {
            var existing = Db.ScalarLong(transaction,
                "SELECT COUNT(*) FROM TestIssues WHERE SessionID = 0 AND TestID = $t", ("$t", testId));
            if (existing > 0) return false;
            var issueId = Db.Insert(transaction, """
                                    INSERT INTO TestIssues (SessionID, TestID, TestName, Severity, OpenedDate, VerificationID, Uid)
                                    VALUES (0, $t, $n, $sev, $opened, $v, $uid)
                                    """,
                ("$t", testId), ("$n", name), ("$sev", Major), ("$opened", now), ("$v", verificationId),
                ("$uid", SyncStore.TestIssueUid(transaction, 0, testId)));
            AuditTrail.Record(transaction, Entity, issueId.ToString(CultureInfo.InvariantCulture), AuditTrail.Created,
                "TestName", null, name, now);
            return true;
        }
    }

    /// <summary>The TestID of a void's follow-up (unique with SessionID 0; the void key survives saves).</summary>
    public static string VerificationVoidTestId(int verificationId, string voidKey) =>
        $"verification:{verificationId.ToString(CultureInfo.InvariantCulture)}:void:{voidKey}";

    /// <summary>Records who is responsible, when the site was told, and the severity. Blank values clear the field.</summary>
    public static void Update(int issueId, string severity, string? responsible, DateTime? notifiedDate, FollowUpTracking? tracking = null)
    {
        ClientAccess.EnsureCanEdit();
        if (!Severities.Contains(severity)) throw new ArgumentException($"Unknown severity '{severity}'.", nameof(severity));
        using var connection = Db.Open();
        var before = Db.Query(connection, $"SELECT {Columns} FROM TestIssues WHERE ID = $id", Read, ("$id", issueId));
        if (before.Count == 0) throw new InvalidOperationException("That issue no longer exists.");
        var old = before[0];
        var who = responsible.NullIfBlank();

        using var transaction = Db.BeginWrite(connection);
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
        if (tracking is not null) WriteTracking(transaction, issueId, tracking);
        transaction.Commit();
    }

    /// <summary>Closes an issue with a description of the fix. The resolution date is the time given.</summary>
    public static void Resolve(int issueId, string resolution, DateTime now)
    {
        ClientAccess.EnsureCanEdit();
        if (string.IsNullOrWhiteSpace(resolution)) throw new ArgumentException("Describe how the fault was fixed.", nameof(resolution));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var open = Db.ScalarLong(transaction, "SELECT COUNT(*) FROM TestIssues WHERE ID = $id AND ResolvedDate IS NULL", ("$id", issueId));
        if (open == 0) throw new InvalidOperationException("That issue is already resolved or no longer exists.");
        Db.Execute(transaction, "UPDATE TestIssues SET ResolvedDate = $d, Resolution = $r WHERE ID = $id",
            ("$d", now), ("$r", resolution.Trim()), ("$id", issueId));
        AuditTrail.Record(transaction, Entity, issueId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed,
            "ResolvedDate", null, now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), now);
        transaction.Commit();
    }

    /// <summary>The issues with these ids (open or resolved), for patching rows after a write (FUP-08).</summary>
    public static List<TestIssue> GetByIds(IEnumerable<int> issueIds)
    {
        var ids = issueIds.Distinct().ToList();
        if (ids.Count == 0) return new List<TestIssue>();
        var list = string.Join(",", ids.Select(i => i.ToString(CultureInfo.InvariantCulture)));
        return Db.Query($"""
                         SELECT i.ID, i.SessionID, i.TestID, i.TestName, i.Severity, i.NotifiedDate, i.Responsible, i.OpenedDate,
                                i.ResolvedDate, i.Resolution, i.RetestSessionID, {UnitOfIssue}, i.ServiceCallID, {ResponseColumns}, {TrackingColumns}, i.FindingKey
                         FROM TestIssues i
                         LEFT JOIN TestSessions s ON s.ID = i.SessionID AND i.VerificationID IS NULL
                         LEFT JOIN ShieldingVerifications v ON v.ID = i.VerificationID
                         LEFT JOIN QcRecords q ON q.ID = i.QcRecordID
                         WHERE (s.ID IS NOT NULL OR v.ID IS NOT NULL OR q.ID IS NOT NULL OR i.UnitID IS NOT NULL) AND i.ID IN ({list})
                         ORDER BY i.OpenedDate, i.ID
                         """, Read);
    }

    /// <summary>
    /// <see cref="Update"/> for several issues in one write (the Follow-ups bulk actions, FUP-06): each gets its own severity,
    /// responsible and date told, with its audit rows. Refused as a whole when one issue no longer exists.
    /// </summary>
    public static void UpdateMany(IReadOnlyList<(int Id, string Severity, string? Responsible, DateTime? NotifiedDate)> changes)
    {
        ClientAccess.EnsureCanEdit();
        if (changes.FirstOrDefault(c => !Severities.Contains(c.Severity)) is { Severity: not null } bad)
            throw new ArgumentException($"Unknown severity '{bad.Severity}'.", nameof(changes));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        foreach (var (id, severity, responsible, notifiedDate) in changes)
        {
            var before = Db.Query(transaction, $"SELECT {Columns} FROM TestIssues WHERE ID = $id", Read, ("$id", id));
            if (before.Count == 0) throw new InvalidOperationException("One of those follow-ups no longer exists.");
            var old = before[0];
            var who = responsible.NullIfBlank();
            Db.Execute(transaction, "UPDATE TestIssues SET Severity = $sev, Responsible = $who, NotifiedDate = $notified WHERE ID = $id",
                ("$sev", severity), ("$who", who), ("$notified", notifiedDate), ("$id", id));
            AuditTrail.RecordChanges(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), new (string, string?, string?)[]
            {
                ("Severity", old.Severity, severity),
                ("Responsible", old.Responsible, who),
                ("NotifiedDate", old.NotifiedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    notifiedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            });
        }

        transaction.Commit();
    }

    /// <summary>Opens a resolved issue again (the Undo of Resolve, FUP-05): clears the resolution date and text, audited.</summary>
    public static void Reopen(int issueId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var resolved = Db.ScalarLong(transaction, "SELECT COUNT(*) FROM TestIssues WHERE ID = $id AND ResolvedDate IS NOT NULL", ("$id", issueId));
        if (resolved == 0) throw new InvalidOperationException("That follow-up is already open or no longer exists.");
        Db.Execute(transaction, "UPDATE TestIssues SET ResolvedDate = NULL, Resolution = NULL WHERE ID = $id", ("$id", issueId));
        AuditTrail.Record(transaction, Entity, issueId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed,
            "ResolvedDate", "resolved", null, DateTime.UtcNow);
        transaction.Commit();
    }

    /// <summary>
    /// Links the issues of a failed session that have no retest yet (resolved ones too) to the retest that re-measured them, with one audit row per issue. Refused
    /// when the retest is of another unit. Returns how many issues were linked.
    /// </summary>
    public static int LinkRetest(int originalSessionId, int retestSessionId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var units = Db.Query(transaction, "SELECT ID, UnitID FROM TestSessions WHERE ID IN ($s, $r)", r => (Id: r.GetInt32(0), Unit: r.Int(1)),
            ("$s", originalSessionId), ("$r", retestSessionId));
        int? UnitOf(int id) => units.FirstOrDefault(u => u.Id == id).Unit;
        if (originalSessionId == retestSessionId) throw new InvalidOperationException(RetestOfItself);
        if (UnitOf(originalSessionId) is not { } unit || UnitOf(retestSessionId) != unit)
            throw new InvalidOperationException(RetestOfOtherUnit);

        var retest = Db.Query(transaction, "SELECT TestType || ', ' || substr(TestDate, 1, 10) FROM TestSessions WHERE ID = $id",
            r => r.Str(0), ("$id", retestSessionId)).FirstOrDefault();
        var issues = Db.Query(transaction, "SELECT ID FROM TestIssues WHERE SessionID = $s AND RetestSessionID IS NULL",
            r => r.GetInt32(0), ("$s", originalSessionId));
        Db.Execute(transaction, """
                                UPDATE TestIssues SET RetestSessionID = $r
                                WHERE SessionID = $s AND RetestSessionID IS NULL
                                """, ("$r", retestSessionId), ("$s", originalSessionId));
        foreach (var id in issues)
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "RetestSession", null, retest);
        ResolvePassedByRetest(transaction, originalSessionId, retestSessionId, DateTime.UtcNow);
        transaction.Commit();
        return issues.Count;
    }

    /// <summary>
    /// Resolves the original session's open follow-ups whose test the retest measured again and passed (every result of
    /// that test in the retest is Pass), with the resolution "Retest passed on {retest date}". A test the retest failed,
    /// left out or did not perform stays open. Inside the caller's transaction (<see cref="LinkRetest"/>); returns how many.
    /// </summary>
    internal static int ResolvePassedByRetest(SqliteTransaction transaction, int originalSessionId, int retestSessionId, DateTime now)
    {
        var retestDate = Db.Query(transaction, "SELECT TestDate FROM TestSessions WHERE ID = $r", r => r.Date(0), ("$r", retestSessionId))
            .FirstOrDefault() ?? now;
        var resolution = RetestPassedPrefix + retestDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var passed = Db.Query(transaction, """
                                           SELECT i.ID FROM TestIssues i
                                           WHERE i.SessionID = $s AND i.ResolvedDate IS NULL
                                             AND EXISTS (SELECT 1 FROM TestResults t WHERE t.SessionID = $r AND t.TestID = i.TestID AND t.Status = $pass)
                                             AND NOT EXISTS (SELECT 1 FROM TestResults t WHERE t.SessionID = $r AND t.TestID = i.TestID AND t.Status <> $pass)
                                           """, r => r.GetInt32(0), ("$s", originalSessionId), ("$r", retestSessionId), ("$pass", TestStatus.Pass));
        foreach (var id in passed)
        {
            Db.Execute(transaction, "UPDATE TestIssues SET ResolvedDate = $d, Resolution = $res WHERE ID = $id",
                ("$d", now), ("$res", resolution), ("$id", id));
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed,
                "ResolvedDate", null, now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), now);
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed,
                "Resolution", null, resolution, now);
        }

        return passed.Count;
    }

    private const string RetestOfItself = "A test can't be linked as a retest of itself.";
    private const string RetestOfOtherUnit = "A retest can only be linked to a test of the same unit.";

    /// <summary>
    /// Why a test of <paramref name="unitId"/> (saved as <paramref name="retestSessionId"/>, or not saved yet) can't be linked as
    /// the retest of <paramref name="originalSessionId"/>, or null. The testing dialog checks it before saving, so a refused link
    /// saves nothing.
    /// </summary>
    public static string? RetestLinkProblem(int originalSessionId, int unitId, int? retestSessionId)
    {
        if (retestSessionId == originalSessionId) return RetestOfItself;
        var unit = Db.Query("SELECT UnitID FROM TestSessions WHERE ID = $s", r => r.Int(0), ("$s", originalSessionId)).FirstOrDefault();
        return unit == unitId ? null : RetestOfOtherUnit;
    }

    /// <summary>
    /// Writes a Deleted row for each follow-up matching <paramref name="where"/>, inside the caller's transaction and before it
    /// deletes them (the deletion of their test session, shielding verification or unit).
    /// </summary>
    internal static void RecordDeleted(SqliteTransaction transaction, string where, params (string Name, object? Value)[] parameters)
    {
        foreach (var (id, name) in Db.Query(transaction, $"SELECT ID, TestName FROM TestIssues WHERE {where}",
                     r => (r.GetInt32(0), r.Str(1)), parameters))
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted, "TestName", name, null);
        UnitDowntime.ForgetFollowUps(transaction, where, parameters);   // B3.06: the flag goes with its follow-up
        RecordAttachments.DeleteFor(transaction, "TestIssues", where, parameters);
        // Follow-ups grouped under one of these (FUP.04) are no longer grouped: the root cause goes with them.
        Db.Execute(transaction, $"UPDATE TestIssues SET RootCauseID = NULL WHERE RootCauseID IN (SELECT ID FROM TestIssues WHERE {where})", parameters);
    }
}
