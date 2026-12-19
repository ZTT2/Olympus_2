using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>
/// One entry of a unit's service log: a vendor service call, open from <see cref="OpenedDate"/> until
/// <see cref="ClosedDate"/>. While a call is open the unit's work state is Awaiting service.
/// </summary>
public sealed record ServiceCall(
    int Id,
    int UnitId,
    DateTime OpenedDate,
    DateTime? ClosedDate,
    string Vendor,
    string? Description)
{
    public bool IsOpen => ClosedDate is null;
    public string OpenedDisplay => OpenedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public string ClosedDisplay => ClosedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "Open";
}

/// <summary>Reads and changes the service log (table <c>ServiceCalls</c>). Changes are written to the audit trail.</summary>
public static class ServiceCalls
{
    private const string Entity = "ServiceCall";
    private const string Columns = "ID, UnitID, OpenedDate, ClosedDate, Vendor, Description";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS ServiceCalls (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UnitID  INTEGER NOT NULL,
                                   OpenedDate  TEXT NOT NULL,
                                   ClosedDate  TEXT,
                                   Vendor  TEXT NOT NULL,
                                   Description  TEXT,
                                   CreatedDate  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_ServiceCalls_Unit ON ServiceCalls(UnitID);
                               """);
    }

    private static ServiceCall Read(SqliteDataReader r) =>
        new(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Date(2) ?? DateTime.MinValue, r.Date(3), r.Str(4) ?? string.Empty, r.Str(5));

    /// <summary>The unit's service calls, newest first.</summary>
    public static List<ServiceCall> Get(int unitId) =>
        Db.Query($"SELECT {Columns} FROM ServiceCalls WHERE UnitID = $u ORDER BY OpenedDate DESC, ID DESC", Read, ("$u", unitId));

    /// <summary>The service calls of these units, newest first (the unit timeline); empty when the table does not exist yet.</summary>
    public static List<ServiceCall> ForUnits(IEnumerable<int> unitIds)
    {
        try
        {
            return unitIds.Distinct().SelectMany(Get).OrderByDescending(c => c.OpenedDate).ThenByDescending(c => c.Id).ToList();
        }
        catch (SqliteException e) when (DatabaseSchema.IsMissingTable(e))
        {
            return new List<ServiceCall>();   // no service log table in this database yet
        }
    }

    /// <summary>The units that have an open service call; empty when the table does not exist yet.</summary>
    public static HashSet<int> OpenUnitIds()
    {
        try
        {
            return Db.Query("SELECT DISTINCT UnitID FROM ServiceCalls WHERE ClosedDate IS NULL", r => r.Int(0) ?? 0).ToHashSet();
        }
        catch (SqliteException e) when (DatabaseSchema.IsMissingTable(e))
        {
            return new HashSet<int>();   // no service log table in this database yet
        }
    }

    /// <summary>The service calls with these IDs (the follow-ups' linked calls), by ID; empty when the table does not exist yet.</summary>
    public static Dictionary<int, ServiceCall> GetByIds(IEnumerable<int> ids)
    {
        var list = ids.Distinct().ToList();
        if (list.Count == 0) return new Dictionary<int, ServiceCall>();
        try
        {
            var names = string.Join(", ", list.Select((_, i) => $"$id{i}"));
            return Db.Query($"SELECT {Columns} FROM ServiceCalls WHERE ID IN ({names})", Read,
                    list.Select((id, i) => ($"$id{i}", (object?)id)).ToArray())
                .ToDictionary(c => c.Id);
        }
        catch (SqliteException e) when (DatabaseSchema.IsMissingTable(e))
        {
            return new Dictionary<int, ServiceCall>();
        }
    }

    /// <summary>The follow-ups (<c>TestIssues</c> IDs) that the service call fixes.</summary>
    public static HashSet<int> LinkedIssueIds(int callId) =>
        Db.Query("SELECT ID FROM TestIssues WHERE ServiceCallID = $c", r => r.GetInt32(0), ("$c", callId)).ToHashSet();

    /// <summary>
    /// Adds a service call to a unit's service log and returns its ID. <paramref name="fixes"/> are the unit's follow-ups
    /// the call fixes (the corrective action loop); they are linked in the same transaction.
    /// </summary>
    public static int Add(int unitId, DateTime opened, DateTime? closed, string vendor, string? description,
        IReadOnlyCollection<int>? fixes = null)
    {
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var id = Add(transaction, unitId, opened, closed, vendor, description, fixes);
        transaction.Commit();
        return id;
    }

    /// <summary><c>Add</c> inside the caller's transaction.</summary>
    internal static int Add(SqliteTransaction transaction, int unitId, DateTime opened, DateTime? closed, string vendor, string? description, IReadOnlyCollection<int>? fixes)
    {
        ClientAccess.EnsureCanEdit();
        var (who, what) = Check(opened, closed, vendor, description);
        var id = (int)Db.Insert(transaction, """
                                INSERT INTO ServiceCalls (UnitID, OpenedDate, ClosedDate, Vendor, Description, CreatedDate)
                                VALUES ($u, $o, $c, $v, $d, $now)
                                """, ("$u", unitId), ("$o", opened.Date), ("$c", closed?.Date), ("$v", who), ("$d", what), ("$now", DateTime.UtcNow));
        AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created,
            null, null, $"Unit {AuditTrail.UnitLabel(transaction, unitId)}, {who}, opened {Day(opened)}");
        if (fixes is not null) LinkIssues(transaction, id, unitId, fixes, $"{who}, opened {Day(opened)}");
        if (closed is { } closedDay) Qc.QcServiceCalls.ResolveFollowUps(transaction, id, closedDay.Date);   // QC.19
        return id;
    }

    /// <summary>
    /// Changes a service call; a closed date closes it, a blank one opens it again. With <paramref name="fixes"/> the call's
    /// linked follow-ups become exactly those (null leaves the links as they are).
    /// </summary>
    public static void Update(int id, DateTime opened, DateTime? closed, string vendor, string? description,
        IReadOnlyCollection<int>? fixes = null)
    {
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        Update(transaction, id, opened, closed, vendor, description, fixes);
        transaction.Commit();
    }

    /// <summary><c>Update</c> inside the caller's transaction.</summary>
    internal static void Update(SqliteTransaction transaction, int id, DateTime opened, DateTime? closed, string vendor, string? description, IReadOnlyCollection<int>? fixes)
    {
        ClientAccess.EnsureCanEdit();
        var (who, what) = Check(opened, closed, vendor, description);
        var before = Db.Query(transaction, $"SELECT {Columns} FROM ServiceCalls WHERE ID = $id", Read, ("$id", id));
        if (before.Count == 0) throw new InvalidOperationException("That service call no longer exists.");
        var old = before[0];
        Db.Execute(transaction, """
                                UPDATE ServiceCalls SET OpenedDate = $o, ClosedDate = $c, Vendor = $v, Description = $d WHERE ID = $id
                                """, ("$o", opened.Date), ("$c", closed?.Date), ("$v", who), ("$d", what), ("$id", id));
        AuditTrail.RecordChanges(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), new (string, string?, string?)[]
        {
            ("OpenedDate", Day(old.OpenedDate), Day(opened)),
            ("ClosedDate", old.ClosedDate is { } c0 ? Day(c0) : null, closed is { } c1 ? Day(c1) : null),
            ("Vendor", old.Vendor, who),
            ("Description", old.Description, what),
        });
        if (fixes is not null) LinkIssues(transaction, id, old.UnitId, fixes, $"{who}, opened {Day(opened)}");
        // QC.19: closing the call resolves the QC follow-ups it fixes.
        if (closed is { } closedDay && old.ClosedDate is null) Qc.QcServiceCalls.ResolveFollowUps(transaction, id, closedDay.Date);
    }

    /// <summary>
    /// Makes <paramref name="issueIds"/> (those of the unit's follow-ups) the ones linked to the call, unlinking the others it had,
    /// with one audit row per follow-up whose link changed. Inside the caller's transaction.
    /// </summary>
    private static void LinkIssues(SqliteTransaction transaction, int callId, int unitId, IReadOnlyCollection<int> issueIds, string label)
    {
        var wanted = issueIds.ToHashSet();
        var unitIssues = Db.Query(transaction, """
                                               SELECT i.ID, i.ServiceCallID FROM TestIssues i
                                               LEFT JOIN TestSessions s ON s.ID = i.SessionID AND i.VerificationID IS NULL
                                               LEFT JOIN ShieldingVerifications v ON v.ID = i.VerificationID
                                               LEFT JOIN QcRecords q ON q.ID = i.QcRecordID
                                               WHERE COALESCE(s.UnitID, v.UnitID, q.UnitID, i.UnitID) = $u
                                               """, r => (Id: r.GetInt32(0), Call: r.Int(1)), ("$u", unitId));
        if (wanted.Except(unitIssues.Select(i => i.Id)).Any())
            throw new InvalidOperationException("A service call can only fix follow-ups of its own unit.");
        foreach (var (issueId, current) in unitIssues)
        {
            var link = wanted.Contains(issueId);
            if (link == (current == callId)) continue;
            Db.Execute(transaction, "UPDATE TestIssues SET ServiceCallID = $c WHERE ID = $id",
                ("$c", link ? callId : null), ("$id", issueId));
            AuditTrail.Record(transaction, IssueEntity, issueId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed,
                "ServiceCall", link ? null : label, link ? label : null);
        }
    }

    private const string IssueEntity = "TestIssue";

    public static void Delete(int id)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        Delete(transaction, id);
        transaction.Commit();
    }

    /// <summary>Deletes one service call and writes its Deleted audit row inside the caller's transaction (nothing when it is gone).</summary>
    internal static void Delete(SqliteTransaction transaction, int id)
    {
        var before = Db.Query(transaction, $"SELECT {Columns} FROM ServiceCalls WHERE ID = $id", Read, ("$id", id));
        if (before.Count == 0) return;
        // Written first, so the row still names the call by Uid.
        AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted,
            null, $"Unit {AuditTrail.UnitLabel(transaction, before[0].UnitId)}, {before[0].Vendor}, opened {Day(before[0].OpenedDate)}", null);
        var label = $"{before[0].Vendor}, opened {Day(before[0].OpenedDate)}";
        foreach (var issueId in Db.Query(transaction, "SELECT ID FROM TestIssues WHERE ServiceCallID = $id", r => r.GetInt32(0), ("$id", id)))
            AuditTrail.Record(transaction, IssueEntity, issueId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "ServiceCall", label, null);
        Db.Execute(transaction, "UPDATE TestIssues SET ServiceCallID = NULL WHERE ServiceCallID = $id", ("$id", id));
        UnitDowntime.ForgetServiceCall(transaction, id);
        Db.Execute(transaction, "DELETE FROM ServiceCalls WHERE ID = $id", ("$id", id));
    }

    /// <summary>Removes a unit's service log inside the unit's own deletion, one audited <see cref="Delete(SqliteTransaction,int)"/> per call.</summary>
    public static void DeleteForUnit(SqliteTransaction transaction, int unitId)
    {
        foreach (var id in Db.Query(transaction, "SELECT ID FROM ServiceCalls WHERE UnitID = $u", r => r.GetInt32(0), ("$u", unitId)))
            Delete(transaction, id);
    }

    private static (string Vendor, string? Description) Check(DateTime opened, DateTime? closed, string? vendor, string? description)
    {
        if (string.IsNullOrWhiteSpace(vendor)) throw new ArgumentException("Enter the vendor.", nameof(vendor));
        if (closed is { } c && c.Date < opened.Date)
            throw new ArgumentException("The closed date can't be before the opened date.", nameof(closed));
        return (vendor.Trim(), description.NullIfBlank());
    }

    private static string Day(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
