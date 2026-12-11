using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Dosimetry;

/// <summary>A typical-value line of one radiograph projection: its entrance surface dose per radiograph in mGy (backscatter included).</summary>
public sealed record RadiographyReferenceLevel(string Projection, double EsdMgy);

/// <summary>
/// The built-in guidance levels for common radiographs (DOS.14): entrance surface dose per radiograph by projection, drawn on the
/// Dosimetry page's Levels view beside the practice's notification levels and compared with a radiography report that names its
/// projection. Reference values only, never notification levels.
/// </summary>
public static class RadiographyReferenceLevels
{
    /// <summary>The source line shown with the lines.</summary>
    public const string Source =
        "Typical values: IAEA Safety Series No. 115 (1996) guidance levels for diagnostic radiography, entrance surface dose per radiograph " +
        "with backscatter, typical adult. Built in; check them against your current national diagnostic reference levels.";

    public static IReadOnlyList<RadiographyReferenceLevel> All { get; } = new[]
    {
        new RadiographyReferenceLevel("Chest PA", 0.4),
        new RadiographyReferenceLevel("Chest LAT", 1.5),
        new RadiographyReferenceLevel("Abdomen AP", 10),
        new RadiographyReferenceLevel("Pelvis AP", 10),
        new RadiographyReferenceLevel("Hip AP", 10),
        new RadiographyReferenceLevel("Lumbar spine AP", 10),
        new RadiographyReferenceLevel("Lumbar spine LAT", 30),
        new RadiographyReferenceLevel("Lumbosacral joint LAT", 40),
        new RadiographyReferenceLevel("Thoracic spine AP", 7),
        new RadiographyReferenceLevel("Thoracic spine LAT", 20),
        new RadiographyReferenceLevel("Skull PA", 5),
        new RadiographyReferenceLevel("Skull LAT", 3),
        new RadiographyReferenceLevel("Dental periapical", 7),
        new RadiographyReferenceLevel("Dental AP", 5),
    };

    /// <summary>The projection names, for the worksheet's hint.</summary>
    public static string Names => string.Join(", ", All.Select(l => l.Projection));

    /// <summary>The level of a projection typed in the worksheet (case, spacing and "lateral"/"LAT" ignored); null when it is not one of them.</summary>
    public static RadiographyReferenceLevel? For(string? projection)
    {
        if (string.IsNullOrWhiteSpace(projection)) return null;
        var key = Key(projection);
        return All.FirstOrDefault(l => Key(l.Projection) == key);
    }

    private static string Key(string text) =>
        text.Trim().ToUpperInvariant().Replace("LATERAL", "LAT", StringComparison.Ordinal).Replace("POSTEROANTERIOR", "PA", StringComparison.Ordinal)
            .Replace("ANTEROPOSTERIOR", "AP", StringComparison.Ordinal).Replace(" ", "", StringComparison.Ordinal).Replace("-", "", StringComparison.Ordinal);

    /// <summary>
    /// A radiography report's entrance dose per exposure against its projection's guidance level: "Abdomen AP: 3.20 mGy per radiograph,
    /// guidance level 10 mGy (below)"; null when the report names no known projection or has no result.
    /// </summary>
    public static string? Compare(DoseReport report)
    {
        if (report.ExamType != DoseReport.Radiography || !report.Inputs.TryGetValue(DoseWorksheet.ProjectionKey, out var name)
                                                      || For(name) is not { } level
                                                      || !report.Results.TryGetValue(DoseWorksheet.EsdPerExposure, out var v) || v is not { } esd)
            return null;
        var word = esd > level.EsdMgy ? "above" : "below";
        return $"{level.Projection}: {DoseWorksheet.F(esd)} mGy per radiograph, guidance level {DoseWorksheet.F(level.EsdMgy)} mGy ({word}).";
    }
}
