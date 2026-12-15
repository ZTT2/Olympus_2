using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Testing;

/// <summary>What a shared finding says (Q21): the text, severity and responsible person each unit's follow-up starts with.</summary>
public sealed record SharedFinding(string Title, string Severity, string? Responsible = null, DateTime? DueDate = null);

// One finding for several units (Q21): the same follow-up raised for every unit it touches in one write. Each unit gets a follow-up
// of its own (SessionID 0, TestID "unit:{uid}", UnitID), told, assigned and resolved on its own; they share a FindingKey, which only
// says that they are the same finding. This is not a root-cause group (FUP.04): resolving one never resolves another.
public static partial class TestIssues
{
    /// <summary>How the TestID of a follow-up raised on a unit itself starts (no test, verification or QC value behind it).</summary>
    public const string UnitTestIdPrefix = "unit:";

    /// <summary>The unit a follow-up belongs to: of its test, its shielding verification or its QC value, else the unit it was raised on.</summary>
    internal const string UnitOfIssue = "COALESCE(s.UnitID, v.UnitID, q.UnitID, i.UnitID)";

    /// <summary>
    /// The unit's follow-ups, resolved ones too, that name the same unit as the test session <paramref name="sessionId"/>: the report of a test
    /// does not count those of a duplicate that was merged (<see cref="RecordedPlaces"/>).
    /// </summary>
    internal static List<TestIssue> OfSameUnit(int? unitId, int? sessionId)
    {
        var all = Get(unitId, includeResolved: true);
        if (sessionId is null) return all;
        string Named(string table, string alias) => RecordedPlaces.NamedUid(table, alias, "UnitID", "Units");
        var same = Db.Query($"""
                             SELECT i.ID FROM TestIssues i
                             LEFT JOIN TestSessions s ON s.ID = i.SessionID AND i.VerificationID IS NULL
                             LEFT JOIN ShieldingVerifications v ON v.ID = i.VerificationID
                             LEFT JOIN QcRecords q ON q.ID = i.QcRecordID
                             WHERE {UnitOfIssue} = $u AND COALESCE({Named("TestSessions", "s")}, {Named("ShieldingVerifications", "v")}, {Named("QcRecords", "q")}, {Named("TestIssues", "i")})
                                 IS (SELECT {Named("TestSessions", "t")} FROM TestSessions t WHERE t.ID = $s)
                             """, r => r.GetInt32(0), ("$u", unitId), ("$s", sessionId)).ToHashSet();
        return all.Where(i => same.Contains(i.Id)).ToList();
    }

    private static void EnsureSharedFindingColumns(SqliteConnection connection) =>
        Db.EnsureColumns(connection, "TestIssues", ("UnitID", "INTEGER"), ("FindingKey", "TEXT"));

    /// <summary>
    /// Opens one follow-up per unit of <paramref name="unitIds"/> for the same finding, all in one write. With
    /// <paramref name="sourceIssueId"/> they are linked to that follow-up, and its own unit and the units that already have an open
    /// follow-up for the finding are left out. Returns the new follow-ups' ids.
    /// </summary>
    public static IReadOnlyList<int> OpenForUnits(SharedFinding finding, IEnumerable<int> unitIds, int? sourceIssueId, DateTime now)
    {
        ClientAccess.EnsureCanEdit();
        var title = finding.Title.NullIfBlank()?.Trim() ?? throw new ArgumentException("Say what was found.", nameof(finding));
        if (!Severities.Contains(finding.Severity)) throw new ArgumentException("Choose Minor, Major or Critical.", nameof(finding));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var key = sourceIssueId is { } source ? KeyOf(transaction, source) : SyncUid.New();
        var taken = UnitsWithFinding(transaction, key);
        var wanted = unitIds.Distinct().Where(u => !taken.Contains(u)).ToList();
        if (wanted.Count == 0) throw new ArgumentException("Tick at least one unit.", nameof(unitIds));
        var created = new List<int>();
        foreach (var unitId in wanted)
        {
            if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM Units WHERE ID = $u", ("$u", unitId)) == 0)
                throw new InvalidOperationException("One of the units no longer exists. Nothing was created.");
            var uid = SyncUid.New();
            var id = (int)Db.Insert(transaction, """
                                                 INSERT INTO TestIssues (SessionID, TestID, TestName, Severity, Responsible, OpenedDate, DueDate, UnitID, FindingKey, Uid)
                                                 VALUES (0, $t, $n, $sev, $resp, $opened, $due, $unit, $key, $uid)
                                                 """,
                ("$t", UnitTestIdPrefix + uid), ("$n", title), ("$sev", finding.Severity), ("$resp", finding.Responsible.NullIfBlank()?.Trim()),
                ("$opened", now), ("$due", Day(finding.DueDate)), ("$unit", unitId), ("$key", key), ("$uid", uid));
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, "TestName", null, title, now);
            created.Add(id);
        }

        transaction.Commit();
        return created;
    }

    /// <summary>
    /// Takes back the follow-ups one <see cref="OpenForUnits"/> made (its Undo). One that was told, resolved or linked to a service call
    /// since then stays: only follow-ups nobody has used yet are removed. Returns how many were removed.
    /// </summary>
    public static int RemoveUnused(IReadOnlyCollection<int> issueIds)
    {
        ClientAccess.EnsureCanEdit();
        if (issueIds.Count == 0) return 0;
        var list = string.Join(",", issueIds.Select(i => i.ToString(CultureInfo.InvariantCulture)));
        var where = $"ID IN ({list}) AND UnitID IS NOT NULL AND SessionID = 0 AND NotifiedDate IS NULL AND ResolvedDate IS NULL AND ServiceCallID IS NULL";
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var removed = Db.ScalarLong(transaction, $"SELECT COUNT(*) FROM TestIssues WHERE {where}");
        RecordDeleted(transaction, where);
        Db.Execute(transaction, $"DELETE FROM TestIssues WHERE {where}");
        CalendarTaskRepository.ClearDanglingLinks(transaction);
        transaction.Commit();
        return (int)removed;
    }

    /// <summary>The finding key of a follow-up, given to it now when it has none yet.</summary>
    private static string KeyOf(SqliteTransaction transaction, int issueId)
    {
        var row = Db.Query(transaction, "SELECT ID, FindingKey FROM TestIssues WHERE ID = $id", r => (Id: r.Int(0), Key: r.Str(1)), ("$id", issueId));
        if (row.Count == 0) throw new InvalidOperationException("That follow-up no longer exists.");
        if (row[0].Key.NullIfBlank() is { } key) return key;
        key = SyncUid.New();
        Db.Execute(transaction, "UPDATE TestIssues SET FindingKey = $k WHERE ID = $id", ("$k", key), ("$id", issueId));
        return key;
    }

    private static HashSet<int> UnitsWithFinding(SqliteTransaction transaction, string key) => Db.Query(transaction, $"""
        SELECT {UnitOfIssue} FROM TestIssues i
        LEFT JOIN TestSessions s ON s.ID = i.SessionID AND i.VerificationID IS NULL
        LEFT JOIN ShieldingVerifications v ON v.ID = i.VerificationID
        LEFT JOIN QcRecords q ON q.ID = i.QcRecordID
        WHERE i.FindingKey = $k AND i.ResolvedDate IS NULL
        """, r => r.Int(0) ?? 0, ("$k", key)).ToHashSet();

    /// <summary>Every follow-up of the same finding as <paramref name="key"/> (open and resolved), in the order they were opened.</summary>
    public static List<TestIssue> WithFinding(string? key) => string.IsNullOrWhiteSpace(key)
        ? new List<TestIssue>()
        : GetByIds(Db.Query("SELECT ID FROM TestIssues WHERE FindingKey = $k", r => r.GetInt32(0), ("$k", key)));

    /// <summary>Removes the follow-ups raised on the unit itself, inside the unit's own deletion.</summary>
    internal static void DeleteForUnit(SqliteTransaction transaction, int unitId)
    {
        RecordDeleted(transaction, "UnitID = $u AND SessionID = 0", ("$u", unitId));
        Db.Execute(transaction, "DELETE FROM TestIssues WHERE UnitID = $u AND SessionID = 0", ("$u", unitId));
    }
}
