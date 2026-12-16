namespace Olympus.Sync.Contracts;

/// <summary>
/// Tables under a record that older apps delete (a unit, a site), with the catalogue version they came with. An app from before that version
/// can't name their rows in its delete, so the service lets them go with their record instead of refusing the delete for ever.
/// </summary>
public static class NewerTables
{
    private static readonly Dictionary<string, int> Since = new(StringComparer.OrdinalIgnoreCase) { ["UnitDownMarks"] = 71, ["VisitRatings"] = 71, [MoneyTables.ReplacementPlans] = MoneyTables.FirstCatalogue,
        // QoL D4 (73): the compliance rows of a site or unit (a site delete is refused while they exist, the delete from an older app goes with the record)
        [ComplianceWrites.ApronItems] = 73, [ComplianceWrites.Badges] = 73, [ComplianceWrites.Readers] = 73, [ComplianceWrites.Training] = 73, [ComplianceWrites.Inspections] = 73, [ComplianceWrites.NoticeUnits] = 73 };

    /// <summary>True when an app of <paramref name="catalogueVersion"/> does not know the table.</summary>
    public static bool IsUnknownTo(string table, int catalogueVersion) => Since.TryGetValue(table, out var since) && catalogueVersion < since;
}
