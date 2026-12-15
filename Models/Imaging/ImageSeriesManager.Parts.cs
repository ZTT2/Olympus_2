using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Imaging;

// The software version and part serials a series was made with (Q13): stored when the series is saved, compared with the unit's own
// fields by PartChanges. Staff only.
public static partial class ImageSeriesManager
{
    private static void EnsurePartColumns(SqliteConnection connection) =>
        Db.EnsureColumns(connection, "ImageSeries", ("SoftwareVersion", "TEXT"), ("DetectorSerial", "TEXT"), ("TubeSerial", "TEXT"), ("PartsChecked", "TEXT"));

    /// <summary>The new software version or parts the unit's images show, or none (always none for a client account). Artifact series are evidence of a fault and never count.</summary>
    public static IReadOnlyList<PartChange> PartChangesOf(Units unit)
    {
        if (unit.id is not { } unitId || unit.IsRetired || GlobalConfig.currentUser is not { } user || ClientAccess.IsClient(user)) return Array.Empty<PartChange>();
        var series = Db.Query("""
                              SELECT ID, AcquisitionDate, CreatedAt, DeviceSerial, StationName, SoftwareVersion, DetectorSerial, TubeSerial, PartsChecked
                              FROM ImageSeries
                              WHERE UnitID = $u AND Kind <> $artifact AND (SoftwareVersion IS NOT NULL OR DetectorSerial IS NOT NULL OR TubeSerial IS NOT NULL)
                              """, r => new SeriesParts(r.GetInt32(0), r.Date(1) ?? r.Date(2) ?? DateTime.MinValue, r.Date(2) ?? DateTime.MinValue,
            r.Str(3), r.Str(4), r.Str(5), r.Str(6), r.Str(7), r.Str(8)), ("$u", unitId), ("$artifact", SeriesKinds.Artifact));
        if (series.Count == 0) return Array.Empty<PartChange>();
        var typed = AuditTrail.For("Unit", unitId.ToString(CultureInfo.InvariantCulture)).Where(a => a.Field is not null && PartChanges.Fields.Contains(a.Field))
            .GroupBy(a => a.Field!).ToDictionary(g => g.Key, g => g.Max(a => a.At));
        return PartChanges.Find(unit, series, field => typed.TryGetValue(field, out var at) ? at : null);
    }

    /// <summary>*Update Unit*: writes the parts the images show on the unit (audited like any edit of the unit). Returns the saved unit.</summary>
    public static Units UpdateUnitParts(int unitId, IEnumerable<PartChange> changes)
    {
        var unit = EquipmentManager.GetUnit(unitId) ?? throw new InvalidOperationException("That unit no longer exists.");
        foreach (var change in changes) PartChanges.SetValue(unit, change.Field, change.Seen);
        if (!EquipmentManager.EditUnit(unit)) throw new InvalidOperationException("The unit could not be updated.");
        return unit;
    }

    /// <summary>*Not a Change*: the series that showed these values is marked as looked at, so it asks no more.</summary>
    public static void MarkPartsChecked(IEnumerable<PartChange> changes)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        foreach (var group in changes.GroupBy(c => c.SeriesId))
        {
            var stored = Db.Scalar<string>(transaction, "SELECT PartsChecked FROM ImageSeries WHERE ID = $id", ("$id", group.Key));
            var now = string.Join(",", (stored ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Concat(group.Select(c => c.Field)).Distinct().Order());
            Db.Execute(transaction, "UPDATE ImageSeries SET PartsChecked = $p, ModifiedAt = $now WHERE ID = $id", ("$p", now), ("$now", DateTime.UtcNow), ("$id", group.Key));
            AuditTrail.RecordChanges(transaction, Entity, IdText(group.Key), new (string, string?, string?)[] { ("PartsChecked", stored, now) });
        }

        transaction.Commit();
    }
}
