using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models;

/// <summary>Everything the Performance Averages tab shows for one make and model.</summary>
public sealed record PerformanceSummary(
    string Modality,
    string Make,
    string Model,
    int UnitCount,
    int SiteCount,
    int UnitsWithResults,
    int SessionCount,
    double? OverallPassRate,
    IReadOnlyList<TestAverage> Metrics,
    TestAverage? Headline,
    IReadOnlyList<YearPoint> HeadlineTrend)
{
    public bool HasMetrics => Metrics.Count > 0;

    /// <summary>Model lore (B4.18): what the practice's own findings say about this make and model.</summary>
    public IReadOnlyList<LoreLine> Lore { get; init; } = Array.Empty<LoreLine>();
}

/// <summary>
/// The average test performance of every unit of a make and model, across all sites (a client account: its own sites,
/// D298), worked out from the completed test sessions recorded in Olympus. The Equipment Manager's Reference Comparisons tab
/// compares a single unit with these averages.
/// </summary>
public static class PerformanceAverages
{
    /// <summary>Tabulates a reference model (by its id, or by make and model for units not linked yet). <paramref name="idsOf"/> joins results under a test's previous ids; null keeps ids as they are.</summary>
    public static PerformanceSummary Tabulate(string modality, int? referenceModelId, string? make, string? model,
        Func<string, IReadOnlyList<string>>? idsOf = null)
    {
        make = make?.Trim() ?? string.Empty;
        model = model?.Trim() ?? string.Empty;
        var units = FindUnits(modality, referenceModelId, make, model);
        var points = TestManager.GetResults(units.Select(u => u.UnitId).ToList());
        return Summarize(modality, make, model, units.Count, units.Select(u => u.SiteId).Distinct().Count(), points, idsOf)
            with { Lore = ModelLoreStore.Lore(units.Select(u => u.UnitId).ToList()) };
    }

    /// <summary>The averaging itself, from results already read. The overall pass rate leaves Recorded results out; averages and the trend include them. <paramref name="idsOf"/> (for example <c>ResolvedSuite.IdsOf</c>) joins results under a test previous ids; null keeps ids as they are.</summary>
    public static PerformanceSummary Summarize(string modality, string make, string model, int unitCount, int siteCount,
        IReadOnlyList<ResultPoint> points, Func<string, IReadOnlyList<string>>? idsOf = null)
    {
        var metrics = TestStatistics.Summarize(points, idsOf);
        var headline = metrics.Where(m => m.IsNumeric).OrderByDescending(m => m.Results).FirstOrDefault();
        var trend = headline is null ? new List<YearPoint>() : TestStatistics.ByYear(points, headline.TestId, idsOf);
        return new PerformanceSummary(modality, make, model, unitCount, siteCount,
            points.Select(p => p.UnitId).Distinct().Count(), points.Select(p => p.SessionId).Distinct().Count(),
            TestStatistics.PassRate(points), metrics, headline, trend);
    }

    public sealed record UnitRef(int UnitId, int SiteId);

    /// <summary>
    /// Units of this make and model in the modality group: those linked to the reference model, plus
    /// unlinked units with the same make and model. A signed-in client account gets only the units at its own sites
    /// (D298): averages of other clients' units are their results too. With nobody signed in (start-up, tests) every unit.
    /// </summary>
    public static List<UnitRef> FindUnits(string modality, int? referenceModelId, string? make, string? model) =>
        FindUnits(modality, referenceModelId, make, model,
            GlobalConfig.currentUser is { } user ? ClientAccess.VisibleSiteIds(user) : null);

    /// <summary><see cref="FindUnits(string,int?,string?,string?)"/> limited to <paramref name="siteIds"/> (null: every site).</summary>
    public static List<UnitRef> FindUnits(string modality, int? referenceModelId, string? make, string? model, IReadOnlySet<int>? siteIds)
    {
        if (referenceModelId is null && (string.IsNullOrWhiteSpace(make) || string.IsNullOrWhiteSpace(model)))
            return new List<UnitRef>();

        var rows = Db.Query("""
                            SELECT ID, SiteID, Modality FROM Units
                            WHERE ($ref IS NOT NULL AND ReferenceModelID = $ref)
                               OR (ReferenceModelID IS NULL AND TRIM(Make) = $make COLLATE NOCASE AND TRIM(Model) = $model COLLATE NOCASE)
                            """, r => (Id: r.Int(0) ?? 0, Site: r.Int(1) ?? 0, Modality: r.Str(2)),
            ("$ref", referenceModelId), ("$make", make?.Trim() ?? ""), ("$model", model?.Trim() ?? ""));

        return rows.Where(r => string.Equals(ModalityGroup.ForModality(r.Modality)?.Name, modality, StringComparison.OrdinalIgnoreCase))
            .Where(r => siteIds is null || siteIds.Contains(r.Site))
            .Where(r => ClientAccess.InArea(GlobalConfig.currentUser, r.Modality))   // Q77
            .Select(r => new UnitRef(r.Id, r.Site))
            .ToList();
    }

    /// <summary>How many units are this make and model in this modality group.</summary>
    public static int CountUnits(string modality, string? make, string? model, int? referenceModelId = null) =>
        FindUnits(modality, referenceModelId, make, model).Count;
}
