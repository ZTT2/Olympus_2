using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>One modality whose suite version differs between two releases.</summary>
public sealed record ReleaseItemChange(string Modality, int? OldVersionId, int? NewVersionId);

/// <summary>One modality whose test report template version differs between two releases (null means Standard version 1).</summary>
public sealed record ReleaseTemplateChange(string Modality, int? OldTemplateVersionId, int? NewTemplateVersionId);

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

    /// <summary>The modalities present in both releases whose test report template version differs (the "Report layout changed" lines), sorted by modality.</summary>
    public static IReadOnlyList<ReleaseTemplateChange> CompareTemplates(IReadOnlyList<ReleaseItem> a, IReadOnlyList<ReleaseItem> b)
    {
        var ai = a.GroupBy(i => i.Modality, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().TemplateVersionID, StringComparer.OrdinalIgnoreCase);
        var bi = b.GroupBy(i => i.Modality, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().TemplateVersionID, StringComparer.OrdinalIgnoreCase);
        var result = new List<ReleaseTemplateChange>();
        foreach (var m in ai.Keys.Where(bi.ContainsKey).OrderBy(m => m, StringComparer.OrdinalIgnoreCase))
            if (ai[m] != bi[m]) result.Add(new ReleaseTemplateChange(m, ai[m], bi[m]));
        return result;
    }
}
