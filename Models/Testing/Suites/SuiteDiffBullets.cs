using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>
/// A suite diff as short plain-English bullets for a physicist (the release notes panel): tests added, removed, renamed and
/// changed by name, make/model versions (override layers) by kind, input pages by name, layer page edits as one count per
/// make/model, and suite details. Long name lists stop after <see cref="MaxNames"/> names with "and N more".
/// <see cref="SuiteDiffResult.Summary"/> stays the one-line form for the other callers.
/// </summary>
public static class SuiteDiffBullets
{
    /// <summary>The most names a bullet lists before "and N more".</summary>
    public const int MaxNames = 6;

    /// <summary>The bullet for a diff with no changes.</summary>
    public const string NoChanges = "No changes to the tests";

    /// <summary>The bullets of <paramref name="diff"/>, the diff from <paramref name="older"/> to <paramref name="newer"/>; the definitions give the page and test names.</summary>
    public static IReadOnlyList<string> Build(SuiteDiffResult diff, SuiteDefinition older, SuiteDefinition newer)
    {
        if (diff.IsEmpty) return new[] { NoChanges };
        var bullets = new List<string>();
        if (diff.Added.Count > 0) bullets.Add($"Tests added ({Count(diff.Added.Count)}): {Names(diff.Added.Select(t => t.Name))}");
        if (diff.Removed.Count > 0) bullets.Add($"Tests removed ({Count(diff.Removed.Count)}): {Names(diff.Removed.Select(t => t.Name))}");

        var oldTests = older.Tests.GroupBy(t => t.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Name, StringComparer.Ordinal);
        var renamed = diff.Changed.Where(t => t.RenamedFrom is not null).ToList();
        if (renamed.Count > 0)
            bullets.Add($"Tests renamed ({Count(renamed.Count)}): " + Names(renamed.Select(t =>
            {
                var oldName = oldTests.GetValueOrDefault(t.RenamedFrom!) ?? t.RenamedFrom!;
                return oldName == t.Name ? $"{t.Name} (id {t.RenamedFrom} → {t.Id})" : $"{oldName} → {t.Name}";
            })));

        // A rename is listed above; a test only counts as changed for what else changed.
        var modified = diff.Changed.Where(t => t.FieldChanges.Any(f => f.Path != "id")).ToList();
        if (modified.Count > 0)
            bullets.Add($"Tests changed ({Count(modified.Count)}): " + Names(modified.Select(t => $"{t.Name} ({string.Join(", ", What(t))})")));

        if (diff.HeaderChanges.Count > 0)
            bullets.Add("Suite details changed (" + string.Join(", ", diff.HeaderChanges.Select(c => HeaderPart(c.Path)).Distinct(StringComparer.Ordinal)) + ")");

        foreach (var kind in new[] { "added", "removed", "changed" })
        {
            var layers = diff.OverrideChanges.Where(o => o.Kind == kind).ToList();
            if (layers.Count > 0) bullets.Add($"Make/model versions {kind} ({Count(layers.Count)}): {Names(layers.Select(LayerName))}");
        }

        AddPages(bullets, diff.PageChanges ?? Array.Empty<FieldChange>(), older, newer);

        var layerEdits = diff.OverrideChanges
            .Select(o => (Name: LayerName(o), Pages: o.Changes.Select(c => PageIdOf(c.Path, "ops[page:")).Where(id => id is not null).Distinct(StringComparer.Ordinal).Count()))
            .Where(x => x.Pages > 0).ToList();
        if (layerEdits.Count > 0)
            bullets.Add($"Input page edits for makes/models ({Count(layerEdits.Sum(x => x.Pages))}): " +
                        Names(layerEdits.Select(x => $"{x.Name} ({x.Pages.ToString(CultureInfo.InvariantCulture)})")));
        return bullets;
    }

    /// <summary>"A, B, C" or, past <see cref="MaxNames"/>, "A, B, … F and 4 more".</summary>
    public static string Names(IEnumerable<string> names)
    {
        var list = names.ToList();
        // Semicolons between names: a test name may hold a comma ("Integral uniformity, UFOV").
        if (list.Count <= MaxNames) return string.Join("; ", list);
        return string.Join("; ", list.Take(MaxNames)) + $" and {Count(list.Count - MaxNames)} more";
    }

    private static string Count(int n) => n.ToString(CultureInfo.InvariantCulture);

    private static string LayerName(OverrideChange o) => string.IsNullOrWhiteSpace(o.Model) ? o.Make : o.Make + " / " + o.Model;

    /// <summary>What changed in one test, in summary-category order: formula, limits, inputs, references, walkthrough, order, details.</summary>
    private static IEnumerable<string> What(TestChange t)
    {
        var paths = t.FieldChanges.Where(f => f.Path != "id").Select(f => f.Path).ToList();
        foreach (var category in SuiteDiffResult.Categories)
        {
            if (category == "other")
            {
                if (paths.Contains("position")) yield return "order";
                if (paths.Any(p => p != "position" && SuiteDiffResult.CategoryOf(p) == "other")) yield return "details";
            }
            else if (paths.Any(p => SuiteDiffResult.CategoryOf(p) == category)) yield return category;
        }
    }

    private static string HeaderPart(string path) => path switch
    {
        "equipment" => "equipment",
        "generalNotes" => "general notes",
        _ when path.StartsWith("constants", StringComparison.Ordinal) => "constants",
        _ => path
    };

    /// <summary>The page id in a change path that starts with <paramref name="prefix"/> ("pages[" or "ops[page:"); null otherwise.</summary>
    private static string? PageIdOf(string path, string prefix)
    {
        if (!path.StartsWith(prefix, StringComparison.Ordinal)) return null;
        var end = path.IndexOf(']', prefix.Length);
        return end < 0 ? null : path[prefix.Length..end];
    }

    private static void AddPages(List<string> bullets, IReadOnlyList<FieldChange> changes, SuiteDefinition older, SuiteDefinition newer)
    {
        var added = new List<string>();
        var removed = new List<string>();
        var changed = new List<string>();
        foreach (var group in changes.GroupBy(c => PageIdOf(c.Path, "pages[")).Where(g => g.Key is not null))
        {
            var id = group.Key!;
            var whole = group.FirstOrDefault(c => c.Path == "pages[" + id + "]");
            if (whole is { Old: null }) added.Add(id);
            else if (whole is { New: null }) removed.Add(id);
            else changed.Add(id);
        }

        string Name(SuiteDefinition d, string id) => d.Pages.FirstOrDefault(p => p.Id == id) is { Name: { Length: > 0 } name } ? name : id;
        if (added.Count > 0) bullets.Add($"Input pages added ({Count(added.Count)}): {Names(added.Select(id => Name(newer, id)))}");
        if (removed.Count > 0) bullets.Add($"Input pages removed ({Count(removed.Count)}): {Names(removed.Select(id => Name(older, id)))}");
        if (changed.Count > 0) bullets.Add($"Input pages changed ({Count(changed.Count)}): {Names(changed.Select(id => Name(newer, id)))}");
    }
}
