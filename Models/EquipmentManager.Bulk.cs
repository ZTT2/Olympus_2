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
/// unit audited as a unit edit is. Units already at the value are left alone and not counted. A caller that passes a
/// <c>before</c> dictionary gets each changed unit's earlier value, which <see cref="RestoreUnits"/> writes back (Undo, EQM.04).
/// </summary>
public static partial class EquipmentManager
{
    /// <summary>The bulk columns: what the register's bulk bar, inline editing and Undo may set.</summary>
    public const string OwnerColumn = "Owner", IntervalColumn = "TestIntervalMonths", ServiceStatusColumn = "ServiceStatus", RoomColumn = "Room";

    /// <summary>Sets the Primary physicist of the units (blank clears it). Returns the number of units changed.</summary>
    public static int SetUnitsPrimaryPhysicist(IEnumerable<int> unitIds, string? physicist, IDictionary<int, string?>? before = null) =>
        SetUnitsColumn(unitIds.Distinct().ToDictionary(id => id, _ => physicist.NullIfBlank()), OwnerColumn, before);

    /// <summary>Sets the Room of the units (blank clears it): inline editing and the data check's Merge (EQM.14, EQM.06).</summary>
    public static int SetUnitsRoom(IEnumerable<int> unitIds, string? room, IDictionary<int, string?>? before = null) =>
        SetUnitsColumn(unitIds.Distinct().ToDictionary(id => id, _ => room.NullIfBlank()), RoomColumn, before);

    /// <summary>
    /// Sets the units' own test interval in months (null: use the modality's standard interval; 0: not scheduled). Returns the
    /// number of units changed.
    /// </summary>
    public static int SetUnitsTestInterval(IEnumerable<int> unitIds, int? months, IDictionary<int, string?>? before = null)
    {
        if (months is < 0 or > TestSchedule.MaxCustomMonths) throw new ArgumentOutOfRangeException(nameof(months));
        var text = months?.ToString(CultureInfo.InvariantCulture);
        return SetUnitsColumn(unitIds.Distinct().ToDictionary(id => id, _ => text), IntervalColumn, before);
    }

    /// <summary>
    /// Sets the service status of the units that are not retired to In service or Out of service. Retiring asks for a date and a
    /// reason (Retire Unit…) and a retired unit returns to service with Return to Service, so neither is a bulk change. Returns the
    /// number of units changed.
    /// </summary>
    public static int SetUnitsServiceStatus(IEnumerable<int> unitIds, string status, IDictionary<int, string?>? before = null)
    {
        var normal = UnitServiceStatus.Normalize(status);
        if (normal == UnitServiceStatus.Retired) throw new ArgumentException("Retire units one at a time with Retire Unit.", nameof(status));
        var stored = UnitServiceStatus.ToStored(normal);
        return SetUnitsColumn(unitIds.Distinct().ToDictionary(id => id, _ => stored), ServiceStatusColumn, before);
    }

    /// <summary>
    /// Undo of a bulk change (EQM.04): writes back each unit's earlier value of <paramref name="column"/>, as the <c>before</c>
    /// dictionary of the change collected it, in one transaction with an audit row per unit (the reversal is in the audit trail as a
    /// change back). Units changed again since keep the newer value only where it equals the earlier one. Returns the units changed.
    /// </summary>
    public static int RestoreUnits(string column, IReadOnlyDictionary<int, string?> before) =>
        SetUnitsColumn(before.ToDictionary(p => p.Key, p => p.Value), column, null);

    private sealed record BulkUnit(int Id, string? Owner, int? Months, string? Status, string? Room);

    private static string? Current(BulkUnit unit, string column) => column switch
    {
        OwnerColumn => unit.Owner,
        IntervalColumn => unit.Months?.ToString(CultureInfo.InvariantCulture),
        ServiceStatusColumn => UnitServiceStatus.IsRetired(unit.Status) ? null : UnitServiceStatus.ToStored(unit.Status),
        _ => unit.Room
    };

    /// <summary>
    /// Writes <paramref name="column"/> (one of the bulk columns) on each unit whose current value differs from its target text,
    /// with an audit row per unit. Retired units keep their service status. <paramref name="before"/> collects the changed units'
    /// earlier values.
    /// </summary>
    private static int SetUnitsColumn(IReadOnlyDictionary<int, string?> targets, string column, IDictionary<int, string?>? before)
    {
        if (column is not (OwnerColumn or IntervalColumn or ServiceStatusColumn or RoomColumn))
            throw new ArgumentException("Not a bulk column.", nameof(column));
        ClientAccess.EnsureCanEdit();
        if (targets.Count == 0) return 0;
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var changed = 0;
        foreach (var (id, text) in targets)
        {
            var unit = Db.Query(transaction, "SELECT ID, Owner, TestIntervalMonths, ServiceStatus, Room FROM Units WHERE ID = $id",
                r => new BulkUnit(r.GetInt32(0), r.Str(1), r.Int(2), r.Str(3), r.Str(4)), ("$id", id)).FirstOrDefault();
            if (unit is null) continue;
            if (column == ServiceStatusColumn && UnitServiceStatus.IsRetired(unit.Status)) continue;
            var was = Current(unit, column);
            if (string.Equals(was, text, StringComparison.Ordinal)) continue;
            object? stored = column == IntervalColumn && text is not null ? int.Parse(text, CultureInfo.InvariantCulture) : text;
            Db.Execute(transaction, $"UPDATE Units SET {column} = $value WHERE ID = $id", ("$value", stored), ("$id", id));
            AuditTrail.RecordChanges(transaction, UnitEntity, Text(id), new (string, string?, string?)[] { (column, was, text) });
            before?.TryAdd(id, was);
            changed++;
        }

        transaction.Commit();
        return changed;
    }
}
