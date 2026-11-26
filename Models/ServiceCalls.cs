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

    /// <summary>The units that have an open service call; empty when the table does not exist yet.</summary>
    public static HashSet<int> OpenUnitIds()
    {
        try
        {
            return Db.Query("SELECT DISTINCT UnitID FROM ServiceCalls WHERE ClosedDate IS NULL", r => r.Int(0) ?? 0).ToHashSet();
        }
        catch (SqliteException)
        {
            return new HashSet<int>();   // no service log table in this database yet
        }
    }

    /// <summary>Adds a service call to a unit's service log and returns its ID.</summary>
    public static int Add(int unitId, DateTime opened, DateTime? closed, string vendor, string? description)
    {
        ClientAccess.EnsureCanEdit();
        var (who, what) = Check(opened, closed, vendor, description);
        using var connection = Db.Open();
        using var transaction = connection.BeginTransaction();
        Db.Execute(transaction, """
                                INSERT INTO ServiceCalls (UnitID, OpenedDate, ClosedDate, Vendor, Description, CreatedDate)
                                VALUES ($u, $o, $c, $v, $d, $now)
                                """, ("$u", unitId), ("$o", opened.Date), ("$c", closed?.Date), ("$v", who), ("$d", what), ("$now", DateTime.UtcNow));
        var id = (int)Db.ScalarLong(transaction, "SELECT last_insert_rowid()");
        AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created,
            null, null, $"Unit {AuditTrail.UnitLabel(transaction, unitId)}, {who}, opened {Day(opened)}");
        transaction.Commit();
        return id;
    }

    /// <summary>Changes a service call; a closed date closes it, a blank one opens it again.</summary>
    public static void Update(int id, DateTime opened, DateTime? closed, string vendor, string? description)
    {
        ClientAccess.EnsureCanEdit();
        var (who, what) = Check(opened, closed, vendor, description);
        using var connection = Db.Open();
        var before = Db.Query(connection, $"SELECT {Columns} FROM ServiceCalls WHERE ID = $id", Read, ("$id", id));
        if (before.Count == 0) throw new InvalidOperationException("That service call no longer exists.");
        var old = before[0];
        using var transaction = connection.BeginTransaction();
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
        transaction.Commit();
    }

    public static void Delete(int id)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = connection.BeginTransaction();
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
        return (vendor.Trim(), string.IsNullOrWhiteSpace(description) ? null : description.Trim());
    }

    private static string Day(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
