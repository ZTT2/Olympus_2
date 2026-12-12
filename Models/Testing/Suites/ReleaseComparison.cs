using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Comparison;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>The test-level changes of one modality between two releases (SUI.15).</summary>
/// <param name="Modality">The modality, such as CT.</param>
/// <param name="Heading">"CT: v2 → v4", "CT: only in the second release".</param>
/// <param name="Bullets">The suite diff as bullets (<see cref="SuiteDiffBullets"/>), and "Report layout changed" when a template changed.</param>
public sealed record ReleaseModalityChanges(string Modality, string Heading, IReadOnlyList<string> Bullets);

/// <summary>Two releases side by side: the comparison table (shared block 5) and the test-level changes per modality.</summary>
public sealed record ReleaseComparisonResult(IReadOnlyList<CompareItem> Items, IReadOnlyList<CompareField> Fields, IReadOnlyList<ReleaseModalityChanges> Changes);

/// <summary>
/// Release differences (SUI.15): compares two releases per modality — the suite version, the report template version and each make
/// template — as a <see cref="CompareTable"/>, and lists the test-level changes where the suite version differs. Pure: the caller passes
/// the labels and the suite definitions.
/// </summary>
public static class ReleaseComparison
{
    /// <summary>The line a modality gets when only its report or make template differs.</summary>
    public const string ReportLayoutLine = "Report layout changed";

    /// <summary>Builds the comparison of release <paramref name="a"/> (older) with <paramref name="b"/> (newer).</summary>
    /// <param name="nameA">The first release's name (the table's first column).</param>
    /// <param name="a">The first release's items.</param>
    /// <param name="nameB">The second release's name.</param>
    /// <param name="b">The second release's items.</param>
    /// <param name="suiteLabel">The label of a suite version, such as "v3".</param>
    /// <param name="templateLabel">The label of a report template version; null means the Standard template.</param>
    /// <param name="definition">The definition of a suite version, or null when it cannot be read.</param>
    public static ReleaseComparisonResult Build(string nameA, IReadOnlyList<ReleaseItem> a, string nameB, IReadOnlyList<ReleaseItem> b,
        Func<int, string> suiteLabel, Func<int?, string> templateLabel, Func<int, SuiteDefinition?> definition)
    {
        var modalities = a.Select(i => i.Modality).Union(b.Select(i => i.Modality), StringComparer.OrdinalIgnoreCase)
            .OrderBy(m => m, StringComparer.OrdinalIgnoreCase).ToList();
        var fields = new List<CompareField>();
        var valuesA = new Dictionary<string, string?>(StringComparer.Ordinal);
        var valuesB = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var m in modalities)
        {
            var itemA = a.FirstOrDefault(i => string.Equals(i.Modality, m, StringComparison.OrdinalIgnoreCase));
            var itemB = b.FirstOrDefault(i => string.Equals(i.Modality, m, StringComparison.OrdinalIgnoreCase));
            Add(fields, valuesA, valuesB, $"suite:{m}", "Suite version", m,
                itemA is null ? null : suiteLabel(itemA.SuiteVersionId), itemB is null ? null : suiteLabel(itemB.SuiteVersionId));
            Add(fields, valuesA, valuesB, $"template:{m}", "Report template", m,
                itemA is null ? null : templateLabel(itemA.TemplateVersionID), itemB is null ? null : templateLabel(itemB.TemplateVersionID));
            var makes = (itemA?.MakeTemplates ?? new()).Concat(itemB?.MakeTemplates ?? new()).Select(t => MakeNames.Brand(t.Make))
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase);
            foreach (var brand in makes)
            {
                string? Make(ReleaseItem? item) => item?.MakeTemplates.FirstOrDefault(t => string.Equals(MakeNames.Brand(t.Make), brand, StringComparison.OrdinalIgnoreCase)) is { } t
                    ? templateLabel(t.TemplateVersionID) : null;
                Add(fields, valuesA, valuesB, $"make:{m}:{brand}", $"Make template · {brand}", m, Make(itemA), Make(itemB));
            }
        }

        var layout = ReleaseDiff.CompareTemplates(a, b).Select(c => c.Modality).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var changes = new List<ReleaseModalityChanges>();
        foreach (var change in ReleaseDiff.Compare(a, b))
        {
            if (change.OldVersionId is null)
            {
                changes.Add(new ReleaseModalityChanges(change.Modality, $"{change.Modality}: only in {nameB}", new[] { $"Suite {suiteLabel(change.NewVersionId!.Value)} added" }));
                continue;
            }
            if (change.NewVersionId is null)
            {
                changes.Add(new ReleaseModalityChanges(change.Modality, $"{change.Modality}: only in {nameA}", new[] { $"Suite {suiteLabel(change.OldVersionId.Value)} left out" }));
                continue;
            }
            var heading = $"{change.Modality}: {suiteLabel(change.OldVersionId.Value)} → {suiteLabel(change.NewVersionId.Value)}";
            var older = definition(change.OldVersionId.Value);
            var newer = definition(change.NewVersionId.Value);
            var bullets = older is null || newer is null
                ? new List<string> { "The suite versions could not be read to compare their tests." }
                : SuiteDiffBullets.Build(SuiteDiff.Compare(older, newer), older, newer).ToList();
            if (layout.Remove(change.Modality)) bullets.Add(ReportLayoutLine);
            changes.Add(new ReleaseModalityChanges(change.Modality, heading, bullets));
        }
        foreach (var m in layout.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            changes.Add(new ReleaseModalityChanges(m, $"{m}: suite unchanged", new[] { ReportLayoutLine }));
        changes.Sort((x, y) => string.Compare(x.Modality, y.Modality, StringComparison.OrdinalIgnoreCase));

        return new ReleaseComparisonResult(
            new[] { new CompareItem(nameA, valuesA), new CompareItem(nameB, valuesB) }, fields, changes);
    }

    private static void Add(List<CompareField> fields, Dictionary<string, string?> a, Dictionary<string, string?> b, string key, string label, string group,
        string? valueA, string? valueB)
    {
        fields.Add(new CompareField(key, label, group));
        a[key] = valueA;
        b[key] = valueB;
    }
}
