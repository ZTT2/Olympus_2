namespace Olympus_2.Models;

/// <summary>
/// The SQL conditions for the sites and units in use: not archived (an archived client, Q75) and not a duplicate merged into
/// another record (Q72). One place, so a query that reads Sites or Units itself leaves out what <see cref="EquipmentManager.GetSites"/>
/// and <see cref="EquipmentManager.GetUnits"/> leave out.
/// </summary>
public static class LiveRecords
{
    /// <summary>The site (table alias or name <paramref name="alias"/>) is in use.</summary>
    public static string Site(string alias) => $"({alias}.MergedIntoID IS NULL AND {alias}.ArchivedDate IS NULL)";

    /// <summary>The unit is in use: its site is not archived and it is not a merged duplicate.</summary>
    public static string Unit(string alias) =>
        $"({alias}.MergedIntoID IS NULL AND NOT EXISTS (SELECT 1 FROM Sites ars WHERE ars.ID = CAST({alias}.SiteID AS INTEGER) AND ars.ArchivedDate IS NOT NULL))";

    /// <summary>The site whose row ID is <paramref name="id"/> is not archived; true for a NULL ID.</summary>
    public static string SiteId(string id) => $"NOT EXISTS (SELECT 1 FROM Sites ars WHERE ars.ID = CAST({id} AS INTEGER) AND ars.ArchivedDate IS NOT NULL)";

    /// <summary>The unit whose row ID is <paramref name="id"/> is not of an archived site; true for a NULL ID.</summary>
    public static string UnitId(string id) =>
        $"NOT EXISTS (SELECT 1 FROM Units aru JOIN Sites ars ON ars.ID = CAST(aru.SiteID AS INTEGER) WHERE aru.ID = CAST({id} AS INTEGER) AND ars.ArchivedDate IS NOT NULL)";
}
