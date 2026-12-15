using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>
/// The values of the <c>{fleet.&lt;testId&gt;.&lt;stat&gt;}</c> formula variable: for each test, the mean, min, max and count of
/// the latest Complete result on each other unit of the same make and model (the fleet of <see cref="PerformanceAverages"/>).
/// They travel with the unit attributes, so a test session keeps the fleet values it was created with in its snapshot.
/// </summary>
public static class FleetAverages
{
    /// <summary>The statistics a formula may read.</summary>
    public static readonly string[] Statistics = { "mean", "min", "max", "count" };

    /// <summary>The key of one value among the unit attributes: <c>fleet.&lt;testId&gt;.&lt;stat&gt;</c>.</summary>
    public static string Key(string testId, string statistic) => $"fleet.{testId}.{statistic}";

    /// <summary>The fleet values of a unit, read from the database; the unit itself is left out. Empty for a unit with no fleet.</summary>
    public static IReadOnlyDictionary<string, UnitAttributeValue> For(Units unit)
    {
        var group = ModalityGroup.ForModality(unit.Modality)?.Name;
        if (group is null) return new Dictionary<string, UnitAttributeValue>(StringComparer.Ordinal);
        var others = PerformanceAverages.FindUnits(group, unit.ReferenceModelID, unit.Make, unit.Model)
            .Select(u => u.UnitId).Where(id => id != unit.id).ToList();
        return others.Count == 0
            ? new Dictionary<string, UnitAttributeValue>(StringComparer.Ordinal)
            // Formulas judge with these values, so only what Olympus measured counts: an imported result (Q37) never moves a pass or fail.
            : FromResults(TestManager.GetResults(others).Where(p => !p.IsImported));
    }

    /// <summary>
    /// The pure part: the latest numeric result of each test on each unit (by test date, then session), then per test the
    /// mean, min, max and count over the units.
    /// </summary>
    public static IReadOnlyDictionary<string, UnitAttributeValue> FromResults(IEnumerable<ResultPoint> points)
    {
        var values = new Dictionary<string, UnitAttributeValue>(StringComparer.Ordinal);
        // Each unit's latest session per test; a for-each test (D119) keeps every component of that session.
        var latest = TestStatistics.ByBaseTest(points).Where(p => p.Value is { } v && double.IsFinite(v))
            .GroupBy(p => (p.UnitId, p.TestId))
            .SelectMany(g =>
            {
                var last = g.OrderBy(p => p.Date).ThenBy(p => p.SessionId).Last();
                return g.Where(p => p.SessionId == last.SessionId && p.Date == last.Date);
            });
        foreach (var test in latest.GroupBy(p => p.TestId, StringComparer.Ordinal))
        {
            var numbers = test.Select(p => p.Value!.Value).ToList();
            Add(test.Key, "mean", numbers.Average());
            Add(test.Key, "min", numbers.Min());
            Add(test.Key, "max", numbers.Max());
            Add(test.Key, "count", numbers.Count);
        }

        return values;

        void Add(string testId, string statistic, double value) =>
            values[Key(testId, statistic)] = new UnitAttributeValue(
                $"Fleet {statistic} of {testId}", FormulaValue.Of(value));
    }
}
