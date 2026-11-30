using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>One modality whose suite version differs between two releases.</summary>
public sealed record ReleaseItemChange(string Modality, int? OldVersionId, int? NewVersionId);

/// <summary>
/// One modality whose test report template version differs between two releases: its default (<paramref name="Make"/> null; a null
/// version means Standard version 1) or its make template for one make (a null version means the release has none for that make).
/// </summary>
public sealed record ReleaseTemplateChange(string Modality, int? OldTemplateVersionId, int? NewTemplateVersionId, string? Make = null);

/// <summary>Compares the items of two releases.</summary>
public static class ReleaseDiff
{
    /// <summary>The modalities added, removed or pointing at another suite version, sorted by modality.</summary>
    public static IReadOnlyList<ReleaseItemChange> Compare(IReadOnlyList<ReleaseItem> a, IReadOnlyList<ReleaseItem> b)
    {
        var ai = a.GroupBy(i => i.Modality, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().SuiteVersionId, StringComparer.OrdinalIgnoreCase);
        var bi = b.GroupBy(i => i.Modality, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().SuiteVersionId, StringComparer.OrdinalIgnoreCase);
        var result = new List<ReleaseItemChange>();
        foreach (var m in ai.Keys.Union(bi.Keys, StringComparer.OrdinalIgnoreCase).OrderBy(m => m, StringComparer.OrdinalIgnoreCase))
        {
            int? o = ai.TryGetValue(m, out var ov) ? ov : null;
            int? n = bi.TryGetValue(m, out var nv) ? nv : null;
            if (o != n) result.Add(new ReleaseItemChange(m, o, n));
        }

        return result;
    }

    /// <summary>
    /// The template changes of the modalities present in both releases (the "Report layout changed" lines), sorted by modality: the
    /// default template version, then each make (by brand, in make order) whose make template was added, removed or changed.
    /// </summary>
    public static IReadOnlyList<ReleaseTemplateChange> CompareTemplates(IReadOnlyList<ReleaseItem> a, IReadOnlyList<ReleaseItem> b)
    {
        var ai = a.GroupBy(i => i.Modality, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var bi = b.GroupBy(i => i.Modality, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var result = new List<ReleaseTemplateChange>();
        foreach (var m in ai.Keys.Where(bi.ContainsKey).OrderBy(m => m, StringComparer.OrdinalIgnoreCase))
        {
            var (oldItem, newItem) = (ai[m], bi[m]);
            if (oldItem.TemplateVersionID != newItem.TemplateVersionID) result.Add(new ReleaseTemplateChange(m, oldItem.TemplateVersionID, newItem.TemplateVersionID));
            var oldMakes = oldItem.MakeTemplates.GroupBy(t => MakeNames.Brand(t.Make), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            var newMakes = newItem.MakeTemplates.GroupBy(t => MakeNames.Brand(t.Make), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            foreach (var brand in oldMakes.Keys.Union(newMakes.Keys, StringComparer.OrdinalIgnoreCase).OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
            {
                var before = oldMakes.GetValueOrDefault(brand);
                var after = newMakes.GetValueOrDefault(brand);
                if (before?.TemplateVersionID != after?.TemplateVersionID)
                    result.Add(new ReleaseTemplateChange(m, before?.TemplateVersionID, after?.TemplateVersionID, (after ?? before)!.Make));
            }
        }

        return result;
    }
}
