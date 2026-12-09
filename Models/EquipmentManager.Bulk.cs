using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models;

/// <summary>
/// Bulk changes from the Equipment Manager's unit register (EQM-05): one field set on many units in one transaction, each changed
/// unit audited as a unit edit is. Units already at the value are left alone and not counted.
/// </summary>
public static partial class EquipmentManager
{
    /// <summary>Sets the Primary physicist of the units (blank clears it). Returns the number of units changed.</summary>
    public static int SetUnitsPrimaryPhysicist(IEnumerable<int> unitIds, string? physicist) =>
        SetUnitsColumn(unitIds, "Owner", physicist.NullIfBlank(), u => u.Owner);

    /// <summary>
    /// Sets the units' own test interval in months (null: use the modality's standard interval; 0: not scheduled). Returns the
    /// number of units changed.
    /// </summary>
    public static int SetUnitsTestInterval(IEnumerable<int> unitIds, int? months)
    {
        if (months is < 0 or > TestSchedule.MaxCustomMonths) throw new ArgumentOutOfRangeException(nameof(months));
        return SetUnitsColumn(unitIds, "TestIntervalMonths", months?.ToString(CultureInfo.InvariantCulture),
            u => u.Months?.ToString(CultureInfo.InvariantCulture), months);
    }

    /// <summary>
    /// Sets the service status of the units that are not retired to In service or Out of service. Retiring asks for a date and a
    /// reason (Retire Unit…) and a retired unit returns to service with Return to Service, so neither is a bulk change. Returns the
    /// number of units changed.
    /// </summary>
    public static int SetUnitsServiceStatus(IEnumerable<int> unitIds, string status)
    {
        var normal = UnitServiceStatus.Normalize(status);
        if (normal == UnitServiceStatus.Retired) throw new ArgumentException("Retire units one at a time with Retire Unit.", nameof(status));
        var stored = UnitServiceStatus.ToStored(normal);
        return SetUnitsColumn(unitIds, "ServiceStatus", stored, u => UnitServiceStatus.IsRetired(u.Status) ? null : UnitServiceStatus.ToStored(u.Status),
            stored, skip: u => UnitServiceStatus.IsRetired(u.Status));
    }

    private sealed record BulkUnit(int Id, string? Owner, int? Months, string? Status);

    /// <summary>
    /// Writes <paramref name="column"/> (one of Owner, TestIntervalMonths, ServiceStatus) on each unit whose current value differs,
    /// with an audit row per unit. <paramref name="stored"/> is what is written (defaults to <paramref name="text"/>).
    /// </summary>
    private static int SetUnitsColumn(IEnumerable<int> unitIds, string column, string? text, Func<BulkUnit, string?> current,
        object? stored = null, Func<BulkUnit, bool>? skip = null)
    {
        if (column is not ("Owner" or "TestIntervalMonths" or "ServiceStatus")) throw new ArgumentException("Not a bulk column.", nameof(column));
        ClientAccess.EnsureCanEdit();
        var ids = unitIds.Distinct().ToList();
        if (ids.Count == 0) return 0;
        stored ??= text;
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var changed = 0;
        foreach (var id in ids)
        {
            var unit = Db.Query(transaction, "SELECT ID, Owner, TestIntervalMonths, ServiceStatus FROM Units WHERE ID = $id",
                r => new BulkUnit(r.GetInt32(0), r.Str(1), r.Int(2), r.Str(3)), ("$id", id)).FirstOrDefault();
            if (unit is null || skip?.Invoke(unit) == true) continue;
            var before = current(unit);
            if (string.Equals(before, text, StringComparison.Ordinal)) continue;
            Db.Execute(transaction, $"UPDATE Units SET {column} = $value WHERE ID = $id", ("$value", stored), ("$id", id));
            AuditTrail.RecordChanges(transaction, UnitEntity, Text(id), new (string, string?, string?)[] { (column, before, text) });
            changed++;
        }

        transaction.Commit();
        return changed;
    }
}
