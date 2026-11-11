using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Testing.Suites;

public sealed record PageVersion(IReadOnlyDictionary<string, string?> Keys, DateTime? Time = null, string? Computer = null);

public sealed class LoadedPage
{
    public string PageId { get; }
    public long Revision { get; private set; }
    public IReadOnlyList<PageVersion> Versions { get; }
    public IReadOnlyDictionary<string, string?> Keys { get; private set; }
    public bool Conflict { get; private set; }

    internal LoadedPage(string pageId, long revision, IReadOnlyList<PageVersion> versions)
    {
        PageId = pageId;
        Revision = revision;
        Versions = versions;
        Keys = versions.FirstOrDefault()?.Keys ?? new Dictionary<string, string?>();
        Conflict = versions.Count > 1;
    }

    public Dictionary<string, string?>? Written(IReadOnlyDictionary<string, string?> values, bool hidden = false)
    {
        if (Conflict) return null;
        var result = PageRevisions.Content(values, PageId);
        if (hidden)
        {
            if (Keys.TryGetValue(PageKeys.Revision(PageId), out var rev)) result[PageKeys.Revision(PageId)] = rev;
        }
        else result[PageKeys.Revision(PageId)] = checked(++Revision).ToString(CultureInfo.InvariantCulture);
        Keys = result;
        return result;
    }

    public Dictionary<string, string?> Resolve(int versionIndex)
    {
        if (!Conflict || versionIndex < 0 || versionIndex >= Versions.Count) throw new ArgumentOutOfRangeException(nameof(versionIndex));
        Keys = Versions[versionIndex].Keys;
        Conflict = false;
        // The next save writes the chosen content at highest + 1.
        return PageRevisions.Content(Keys, PageId);
    }
}

public static class PageRevisions
{
    public static long NextRevision(LoadedPage loaded) => checked(loaded.Revision + 1);

    internal static Dictionary<string, string?> Content(IReadOnlyDictionary<string, string?> inputs, string page) =>
        inputs.Where(p => PageKeys.TryParse(p.Key, out var k) && k.Page == page && !k.IsRevision)
            .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);

    public static LoadedPage Load(IReadOnlyList<TestResult> copies, string pageId)
    {
        var candidates = copies.Where(c => c.Inputs.Keys.Any(k => PageKeys.TryParse(k, out var p) && p.Page == pageId))
            .Select(c => (Inputs: c.Inputs, Revision: Revision(c.Inputs, pageId))).ToList();
        var highest = candidates.Select(c => c.Revision).DefaultIfEmpty(0).Max();
        var versions = new List<PageVersion>();
        foreach (var candidate in candidates.Where(c => c.Revision == highest))
        {
            var content = Content(candidate.Inputs, pageId);
            if (versions.Any(v => Equal(Content(v.Keys, pageId), content))) continue;
            if (candidate.Inputs.TryGetValue(PageKeys.Revision(pageId), out var rev)) content[PageKeys.Revision(pageId)] = rev;
            versions.Add(new PageVersion(content));
        }
        return new LoadedPage(pageId, highest, versions);
    }

    private static long Revision(IReadOnlyDictionary<string, string?> inputs, string page) =>
        long.TryParse(inputs.GetValueOrDefault(PageKeys.Revision(page)), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
    private static bool Equal(Dictionary<string, string?> a, Dictionary<string, string?> b) =>
        a.Count == b.Count && a.All(p => b.TryGetValue(p.Key, out var value) && value == p.Value);
}
