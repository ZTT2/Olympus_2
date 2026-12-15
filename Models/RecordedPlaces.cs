using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models;

/// <summary>
/// The unit and site a signed test names (Q72). A test of a duplicate that was merged is read under the kept record everywhere, but
/// its report is the document that was signed: it keeps naming the unit and the site it was signed for.
/// </summary>
public static class RecordedPlaces
{
    /// <summary>The site and unit to print for <paramref name="session"/>: those given, or the merged records its own link names.</summary>
    public static (Sites Site, Units Unit) For(TestSession session, Sites site, Units unit)
    {
        if (!session.IsSigned || session.Id is not { } id) return (site, unit);
        using var connection = Db.Open();
        if (!Db.TableExists(connection, "SyncMergedLinks")) return (site, unit);
        var recordedUnit = Named(connection, "Units", "TestSessions", "UnitID", id) is { } unitId && unitId != unit.id ? EquipmentManager.GetUnit(unitId) : null;
        var printed = recordedUnit ?? unit;
        var siteId = printed.id is { } printedId ? Named(connection, "Sites", "Units", "SiteID", printedId) ?? printed.SiteID : printed.SiteID;
        var recordedSite = siteId is { } s && s != site.SiteID ? EquipmentManager.GetSite(s) : null;
        return (recordedSite ?? site, printed);
    }

    /// <summary>The row ID of the merged record that <paramref name="table"/>'s row names in <paramref name="column"/>, or null when its link was not moved.</summary>
    private static int? Named(Microsoft.Data.Sqlite.SqliteConnection connection, string target, string table, string column, int rowId) =>
        Db.Query(connection, $"""
                              SELECT o.ID FROM SyncMergedLinks m JOIN {table} t ON t.Uid = m.RowUid JOIN {target} o ON o.Uid = m.OriginalUid
                              WHERE m.TableName = $t AND m.ColumnName = $c AND m.TargetTable = $tt AND t.ID = $id
                              """, r => r.Int(0), ("$t", table), ("$c", column), ("$tt", target), ("$id", rowId)).FirstOrDefault();
}
