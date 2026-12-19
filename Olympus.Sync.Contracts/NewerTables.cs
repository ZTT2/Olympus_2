namespace Olympus.Sync.Contracts;

/// <summary>
/// Tables under a record that older apps delete (a unit, a site), with the catalogue version they came with. An app from before that version
/// can't name their rows in its delete, so the service lets them go with their record instead of refusing the delete for ever.
/// </summary>
public static class NewerTables
{
    private static readonly Dictionary<string, int> Since = new(StringComparer.OrdinalIgnoreCase) { ["UnitDownMarks"] = 71, ["VisitRatings"] = 71, [MoneyTables.ReplacementPlans] = MoneyTables.FirstCatalogue,
        ["RadiationIncidents"] = 79, ["NmSurveys"] = 79, ["DecayStorageItems"] = 79, ["MrImplantChecks"] = 79, ["TechniqueCharts"] = 79, ["ScatterMaps"] = 79 };

    /// <summary>True when an app of <paramref name="catalogueVersion"/> does not know the table.</summary>
    public static bool IsUnknownTo(string table, int catalogueVersion) => Since.TryGetValue(table, out var since) && catalogueVersion < since;
}
