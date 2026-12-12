using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>
/// The draft change note of a publish (SUI.11): a short plain-English line written from the diff against the latest published version,
/// such as "2 tests added (Noise; Slice thickness); kVp accuracy: limit max 5 → 3; formula changed: CTDI". The administrator edits it
/// on the Publish sheet instead of typing it from nothing. Pure.
/// </summary>
public static class SuiteChangeNote
{
    /// <summary>The most test names one part lists before "and N more".</summary>
    public const int MaxNames = 3;

    /// <summary>The note of the diff from <paramref name="older"/> to <paramref name="newer"/>; "First version" when <paramref name="older"/> has no tests and nothing else.</summary>
    public static string Draft(SuiteDiffResult diff, SuiteDefinition older, SuiteDefinition newer)
    {
        if (older.Tests.Count == 0 && older.Pages.Count == 0 && older.Constants.Count == 0)
            return newer.Tests.Count == 0 ? "First version" : $"First version: {Plural(newer.Tests.Count, "test")}";
        if (diff.IsEmpty) return "No changes to the tests";
        var parts = new List<string>();
        if (diff.Added.Count > 0) parts.Add($"{Plural(diff.Added.Count, "test")} added ({Names(diff.Added.Select(t => t.Name))})");
        if (diff.Removed.Count > 0) parts.Add($"{Plural(diff.Removed.Count, "test")} removed ({Names(diff.Removed.Select(t => t.Name))})");
        var oldNames = older.Tests.GroupBy(t => t.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Name, StringComparer.Ordinal);
        foreach (var t in diff.Changed.Where(t => t.RenamedFrom is not null))
        {
            var was = oldNames.GetValueOrDefault(t.RenamedFrom!) ?? t.RenamedFrom!;
            parts.Add(was == t.Name ? $"{t.Name}: id {t.RenamedFrom} → {t.Id}" : $"{was} renamed to {t.Name}");
        }

        // Limit changes are spelled out with their values, because they matter most to a reader.
        foreach (var t in diff.Changed)
            foreach (var f in t.FieldChanges.Where(f => f.Path is "limits.min" or "limits.max" or "limits.pass"))
                parts.Add($"{t.Name}: limit {f.Path["limits.".Length..]} {Value(f)}");

        // Every other change: one part per category with the test names.
        foreach (var category in new[] { "formula", "inputs", "references", "walkthrough" })
        {
            var names = diff.Changed.Where(t => t.FieldChanges.Any(f => f.Path != "id" && SuiteDiffResult.CategoryOf(f.Path) == category)).Select(t => t.Name).ToList();
            if (names.Count > 0) parts.Add($"{Category(category)} changed: {Names(names)}");
        }
        var strict = diff.Changed.Where(t => t.FieldChanges.Any(f => f.Path is "limits.minExclusive" or "limits.maxExclusive")).Select(t => t.Name).ToList();
        if (strict.Count > 0) parts.Add($"strict limit flags changed: {Names(strict)}");
        var details = diff.Changed
            .Where(t => t.FieldChanges.Any(f => f.Path is not ("id" or "position" or "previousIds") && SuiteDiffResult.CategoryOf(f.Path) == "other"))
            .Select(t => t.Name).ToList();
        if (details.Count > 0) parts.Add($"details changed: {Names(details)}");
        if (diff.Changed.Any(t => t.FieldChanges.Any(f => f.Path == "position"))) parts.Add("tests reordered");

        foreach (var c in diff.HeaderChanges)
        {
            if (c.Path.StartsWith("constants[", StringComparison.Ordinal))
            {
                var id = c.Path["constants[".Length..c.Path.IndexOf(']')];
                if (c.Path.EndsWith("].value", StringComparison.Ordinal) || !c.Path.Contains("].", StringComparison.Ordinal))
                    parts.Add($"constant {id} {Value(c)}");
            }
            else parts.Add(c.Path == "equipment" ? "equipment list changed" : c.Path == "generalNotes" ? "general notes changed" : c.Path + " changed");
        }
        if (diff.PageChanges is { Count: > 0 } pages)
            parts.Add($"input pages changed ({Plural(pages.Select(p => PageId(p.Path)).Distinct(StringComparer.Ordinal).Count(), "page")})");
        foreach (var kind in new[] { "added", "removed", "changed" })
        {
            var layers = diff.OverrideChanges.Where(o => o.Kind == kind).Select(o => string.IsNullOrWhiteSpace(o.Model) ? o.Make : o.Make + " " + o.Model).ToList();
            if (layers.Count > 0) parts.Add($"make/model versions {kind}: {Names(layers)}");
        }
        var text = string.Join("; ", parts.Distinct(StringComparer.Ordinal));
        return text.Length == 0 ? "Minor changes" : char.ToUpper(text[0], CultureInfo.CurrentCulture) + text[1..];
    }

    private static string Category(string category) => category switch
    {
        "references" => "references",
        "walkthrough" => "walkthrough",
        _ => category
    };

    private static string Value(FieldChange f) =>
        f.Old is null ? $"set to {f.New}" : f.New is null ? $"cleared (was {f.Old})" : $"{f.Old} → {f.New}";

    private static string PageId(string path)
    {
        var start = path.IndexOf('[');
        var end = path.IndexOf(']');
        return start >= 0 && end > start ? path[(start + 1)..end] : path;
    }

    private static string Plural(int n, string word) => n == 1 ? $"1 {word}" : $"{n.ToString(CultureInfo.InvariantCulture)} {word}s";

    private static string Names(IEnumerable<string> names)
    {
        var list = names.Distinct(StringComparer.Ordinal).ToList();
        return list.Count <= MaxNames ? string.Join("; ", list) : string.Join("; ", list.Take(MaxNames)) + $" and {list.Count - MaxNames} more";
    }
}
