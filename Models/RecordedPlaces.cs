using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models;

/// <summary>
/// The unit and site a test names itself (Q72). A test of a duplicate that was merged is read under the kept record everywhere, but
/// its report is the document that was signed: it names the unit and the site it was made for, and its previous values, trend, counts
/// and contact come from the records that name the same ones. A merge and its undo so change no report, and a draft's report is the
/// one that is signed.
/// </summary>
public static class RecordedPlaces
{
    /// <summary>
    /// The SQL text of the Uid that a record names in a link column: the one remembered when a merge moved the link here, else that of the
    /// linked row. <paramref name="alias"/> is the record's table name or alias in the query.
    /// </summary>
    internal static string NamedUid(string table, string alias, string column, string target) =>
        $"COALESCE((SELECT named.OriginalUid FROM SyncMergedLinks named WHERE named.TableName = '{table}' AND named.RowUid = {alias}.Uid AND named.ColumnName = '{column}'), " +
        $"(SELECT linked.Uid FROM {target} linked WHERE linked.ID = CAST({alias}.{column} AS INTEGER)))";

    /// <summary>The SQL condition that the test session <paramref name="alias"/> names the same unit as the one of <paramref name="parameter"/>.</summary>
    internal static string SameUnit(string alias, string parameter) =>
        $"{NamedUid("TestSessions", alias, "UnitID", "Units")} IS (SELECT {NamedUid("TestSessions", "same", "UnitID", "Units")} FROM TestSessions same WHERE same.ID = {parameter})";

    /// <summary>The SQL condition that the test session <paramref name="alias"/> names the unit of <paramref name="parameter"/> itself: what a new test of it is compared with.</summary>
    internal static string NamesUnit(string alias, string parameter) =>
        $"{NamedUid("TestSessions", alias, "UnitID", "Units")} IS (SELECT own.Uid FROM Units own WHERE own.ID = {parameter})";

    /// <summary>The test sessions of a unit that its report compares with: those that name the same unit as the test, or the unit itself for a new test.</summary>
    internal static HashSet<int> ComparedWith(int unitId, int? sessionId) =>
        Db.Query($"SELECT ID FROM TestSessions WHERE UnitID = $u AND {(sessionId is null ? NamesUnit("TestSessions", "$u") : SameUnit("TestSessions", "$x"))}",
            r => r.GetInt32(0), ("$u", unitId), ("$x", sessionId)).ToHashSet();

    /// <summary>The site and unit to print for <paramref name="session"/>: those given, or the merged records its own link names.</summary>
    public static (Sites Site, Units Unit) For(TestSession session, Sites site, Units unit)
    {
        if (session.Id is not { } id) return (site, unit);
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
