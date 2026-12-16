using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>
/// Retiring a unit, returning it to service, linking its replacement and Duplicate Unit's components. A retired unit keeps
/// all its records; it is never due and is hidden from the unit lists unless asked for (Show retired units).
/// </summary>
public static partial class EquipmentManager
{
    /// <summary>
    /// Retires a unit on <paramref name="date"/> with an optional reason and the unit that replaced it (another unit of the same
    /// site, or null). Refused for a unit already retired, or a replacement that is the unit itself or at another site.
    /// </summary>
    public static void RetireUnit(int unitId, DateTime date, string? reason, int? replacedByUnitId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = UnitIn(transaction, unitId);
        if (before.IsRetired) throw new InvalidOperationException("This unit is already retired.");
        RetireUnit(transaction, before, date, reason, replacedByUnitId);
        transaction.Commit();
    }

    /// <summary>Retires the unit inside the caller's transaction (the caller has checked the account may edit).</summary>
    internal static void RetireUnit(SqliteTransaction transaction, Units before, DateTime date, string? reason, int? replacedByUnitId)
    {
        var unitId = before.id!.Value;
        CheckReplacement(transaction, before, replacedByUnitId);
        Db.Execute(transaction, """
                                UPDATE Units
                                SET ServiceStatus = $status, RetiredDate = $date, RetiredReason = $reason, ReplacedByUnitID = $by
                                WHERE ID = $id
                                """, ("$status", UnitServiceStatus.Retired), ("$date", Day(date)), ("$reason", reason.NullIfBlank()),
            ("$by", replacedByUnitId), ("$id", unitId));
        AuditTrail.RecordChanges(transaction, UnitEntity, Text(unitId), new (string, string?, string?)[]
        {
            ("ServiceStatus", UnitServiceStatus.ToStored(before.ServiceStatus), UnitServiceStatus.Retired),
            ("RetiredDate", Day(before.RetiredDate), Day(date)),
            ("RetiredReason", before.RetiredReason, reason.NullIfBlank()),
            ("ReplacedBy", UnitLabel(transaction, before.ReplacedByUnitID), UnitLabel(transaction, replacedByUnitId))
        });
    }

    /// <summary>The unit, or the one it was merged into (Q72); null when there is none.</summary>
    internal static Units? UnitInUse(SqliteTransaction transaction, int unitId) =>
        Db.Query(transaction, $"SELECT {UnitColumns} FROM Units WHERE ID = $id", ReadUnit, ("$id", MergedLinks.Resolve(transaction, "Units", unitId))).FirstOrDefault();

    private static Units UnitIn(SqliteTransaction transaction, int unitId) =>
        Db.Query(transaction, $"SELECT {UnitColumns} FROM Units WHERE ID = $id", ReadUnit, ("$id", unitId)).FirstOrDefault()
        ?? throw new InvalidOperationException("That unit no longer exists.");

    /// <summary>
    /// Sets a unit In service or Out of service inside the caller's transaction (the answer to a site's down mark, Q76); false when nothing
    /// changes or the unit is retired.
    /// </summary>
    internal static bool SetServiceStatus(SqliteTransaction transaction, int unitId, string status)
    {
        var before = UnitIn(transaction, unitId);
        var stored = UnitServiceStatus.ToStored(status);
        if (before.IsRetired || UnitServiceStatus.IsRetired(status) || UnitServiceStatus.ToStored(before.ServiceStatus) == stored) return false;
        Db.Execute(transaction, "UPDATE Units SET ServiceStatus = $s WHERE ID = $id", ("$s", stored), ("$id", unitId));
        AuditTrail.RecordChanges(transaction, UnitEntity, Text(unitId),
            new (string, string?, string?)[] { ("ServiceStatus", UnitServiceStatus.ToStored(before.ServiceStatus), stored) });
        return true;
    }

    /// <summary>Return to Service: the retired unit is in service again and its retired date, reason and replacement are cleared.</summary>
    public static void ReturnToService(int unitId)
    {
        ClientAccess.EnsureCanEdit();
        var before = GetUnit(unitId) ?? throw new InvalidOperationException("That unit no longer exists.");
        if (!before.IsRetired) return;
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        ReturnToService(transaction, before);
        transaction.Commit();
    }

    /// <summary>Returns the unit to service inside the caller's transaction (the caller has checked the account may edit).</summary>
    internal static void ReturnToService(Microsoft.Data.Sqlite.SqliteTransaction transaction, Units before)
    {
        var unitId = before.id!.Value;
        Db.Execute(transaction, """
                                UPDATE Units
                                SET ServiceStatus = NULL, RetiredDate = NULL, RetiredReason = NULL, ReplacedByUnitID = NULL
                                WHERE ID = $id
                                """, ("$id", unitId));
        AuditTrail.RecordChanges(transaction, UnitEntity, Text(unitId), new (string, string?, string?)[]
        {
            ("ServiceStatus", UnitServiceStatus.ToStored(before.ServiceStatus), null),
            ("RetiredDate", Day(before.RetiredDate), null),
            ("RetiredReason", before.RetiredReason, null),
            ("ReplacedBy", UnitLabel(transaction, before.ReplacedByUnitID), null)
        });
    }

    /// <summary>Links a retired unit to the unit that replaced it (Add replacement unit now saves the new unit, then this).</summary>
    public static void SetReplacement(int retiredUnitId, int? replacedByUnitId)
    {
        ClientAccess.EnsureCanEdit();
        var before = GetUnit(retiredUnitId) ?? throw new InvalidOperationException("That unit no longer exists.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        CheckReplacement(transaction, before, replacedByUnitId);
        Db.Execute(transaction, "UPDATE Units SET ReplacedByUnitID = $by WHERE ID = $id", ("$by", replacedByUnitId), ("$id", retiredUnitId));
        AuditTrail.RecordChanges(transaction, UnitEntity, Text(retiredUnitId), new (string, string?, string?)[]
        {
            ("ReplacedBy", UnitLabel(transaction, before.ReplacedByUnitID), UnitLabel(transaction, replacedByUnitId))
        });
        transaction.Commit();
    }

    /// <summary>
    /// Fits the components of <paramref name="fromUnitId"/> to <paramref name="toUnitId"/> (Duplicate Unit): the same catalogue entries,
    /// labels and notes in the same order, without their serial numbers (those belong to the parts of the first unit).
    /// </summary>
    public static int CopyComponents(int fromUnitId, int toUnitId)
    {
        var fitted = ReferenceComponents.GetFitted(fromUnitId);
        foreach (var f in fitted) ReferenceComponents.Fit(toUnitId, f.ComponentId, null, f.Label, f.Notes);
        return fitted.Count;
    }

    /// <summary>
    /// The line a retired unit, or its replacement, shows in its details: "Retired on 05/12/2026 · Replaced by Siemens Ysio (S/N 9)",
    /// "Replaces GE Optima (S/N 4)", both for a replacement that was itself retired; null for neither. <paramref name="units"/>
    /// holds the units it may name (the site's).
    /// </summary>
    public static string? LineageText(Units unit, IEnumerable<Units> units)
    {
        var list = units as IReadOnlyCollection<Units> ?? units.ToList();
        var parts = new List<string>();
        if (unit.IsRetired)
        {
            parts.Add(unit.RetiredDate is { } d ? $"Retired on {d.ToString("d", CultureInfo.CurrentCulture)}" : "Retired");
            if (unit.ReplacedByUnitID is { } by && list.FirstOrDefault(u => u.id == by) is { } successor)
                parts.Add("Replaced by " + Units.LabelWithSerial(successor));
        }

        if (unit.id is { } id)
            parts.AddRange(list.Where(u => u.ReplacedByUnitID == id && u.IsRetired).Select(u => "Replaces " + Units.LabelWithSerial(u)));
        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    /// <summary>A replacement must be another unit of the same site.</summary>
    private static void CheckReplacement(SqliteTransaction transaction, Units unit, int? replacedByUnitId)
    {
        if (replacedByUnitId is not { } by) return;
        if (by == unit.id) throw new InvalidOperationException("A unit can't replace itself.");
        var site = Db.Query(transaction, "SELECT SiteID FROM Units WHERE ID = $id", r => r.Int(0), ("$id", by));
        if (site.Count == 0) throw new InvalidOperationException("The replacement unit no longer exists.");
        if (site[0] != unit.SiteID) throw new InvalidOperationException("The replacement must be a unit at the same site.");
    }

    /// <summary>A unit's label for audit text (never its row ID).</summary>
    private static string? UnitLabel(SqliteTransaction transaction, int? unitId) =>
        unitId is { } id ? AuditTrail.UnitLabel(transaction, id) : null;
}
