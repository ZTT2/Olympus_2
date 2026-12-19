namespace Olympus.Sync.Contracts;

/// <summary>
/// Tables under a record that older apps delete (a unit, a site), with the catalogue version they came with. An app from before that version
/// can't name their rows in its delete, so the service lets them go with their record instead of refusing the delete for ever.
/// </summary>
public static class NewerTables
{
    private static readonly Dictionary<string, int> Since = new(StringComparer.OrdinalIgnoreCase)
    {
        ["UnitDownMarks"] = 71, ["VisitRatings"] = 71, [MoneyTables.ReplacementPlans] = MoneyTables.FirstCatalogue,
        // Catalogue 79: MammoExams (B5.17), MrSeriesRecords (B5.19); 80: DoseDrlSets (B5.15), CtCenteringSeries and CtCenteringUnits (B5.21);
        // 81: ContractSpecs (B5.27). Each lies under a unit, which an app from before them deletes without naming them.
        ["MammoExams"] = 79, ["MrSeriesRecords"] = 79,
        ["DoseDrlSets"] = 80, ["CtCenteringSeries"] = 80, ["CtCenteringUnits"] = 80,
        ["ContractSpecs"] = 81
    };

    /// <summary>True when an app of <paramref name="catalogueVersion"/> does not know the table.</summary>
    public static bool IsUnknownTo(string table, int catalogueVersion) => Since.TryGetValue(table, out var since) && catalogueVersion < since;
}
