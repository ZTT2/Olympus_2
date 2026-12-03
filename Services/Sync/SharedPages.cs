using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Services.Sync;

/// <summary>
/// The draft rule for shared input pages on the sync client (design OLY-19 §8.7, D71, rev. 2 P5; D168). A page's values are
/// copied into every <c>TestResults.InputData</c> that reads it, with its revision under <c>@page#rev</c>. Whole-record last
/// write wins would drop a page another installation saved at a higher revision, so wherever a version of a draft session
/// meets the local one, the pages are merged: the higher revision wins, and a different page at the same revision is kept
/// as a second copy in another result row, which the session editor already shows as a page conflict to settle (Keep This
/// or Keep Other; <c>PageRevisions.Load</c>). There is no per-cell merge. A signed session is never changed (§8.2).
/// Uses only <see cref="PageKeys"/> (pure parsing) from the app (§11.1 design note).
/// </summary>
internal static class SharedPages
{
    private const string Results = "TestResults";

    /// <summary>
    /// <paramref name="primary"/> with <paramref name="other"/>'s pages merged in, or null when nothing changes (no page of
    /// <paramref name="other"/> is newer or different, or either is signed).
    /// </summary>
    public static JsonObject? Merge(TableDef table, JsonObject primary, JsonObject other)
    {
        if (table.Name != "TestSessions" || ConflictResolver.IsLocked(table, primary) || ConflictResolver.IsLocked(table, other)) return null;
        if (SyncPayload.Children(primary)?[Results] is not JsonArray primaryRows || SyncPayload.Children(other)?[Results] is not JsonArray otherRows) return null;

        var mine = primaryRows.Select(Inputs).ToList();
        var theirs = otherRows.Select(Inputs).ToList();
        var touched = new HashSet<int>();
        foreach (var page in theirs.SelectMany(PagesOf).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var (theirRevision, theirVersions) = Versions(theirs, page);
            var (myRevision, myVersions) = Versions(mine, page);
            if (theirRevision < myRevision) continue;
            var carriers = Enumerable.Range(0, mine.Count).Where(i => mine[i] is { } m && PagesOf(m).Contains(page)).ToList();
            if (theirRevision > myRevision)
            {
                // Newer there: every copy here takes it; with no copy here, the rows that read it there carry it.
                var targets = carriers.Count > 0 ? carriers : Matching(primaryRows, otherRows, theirs, page);
                foreach (var i in targets.Where(i => Put(mine, i, page, theirVersions[0]))) touched.Add(i);
                continue;
            }

            // The same revision: a version there that no copy here has becomes a second copy, so the editor asks (D71).
            foreach (var version in theirVersions.Where(v => !myVersions.Any(m => Same(m, v))))
            {
                var spare = Enumerable.Range(0, mine.Count).Where(i => mine[i] is not null)
                    .OrderBy(i => carriers.Contains(i) ? 1 : 0).ThenBy(i => i)
                    .FirstOrDefault(i => !carriers.Contains(i) || carriers.Count > 1, -1);
                if (spare < 0) continue;   // one row only: both versions can't be kept as copies; the loser stays in the conflicts list
                if (Put(mine, spare, page, version)) touched.Add(spare);
                carriers.Remove(spare);
                myVersions.Add(version);
            }
        }

        if (touched.Count == 0) return null;
        var merged = primary.DeepClone().AsObject();
        var rows = (JsonArray)SyncPayload.Children(merged)![Results]!;
        foreach (var i in touched)
            if (mine[i] is { } inputs && rows[i] is JsonObject row)
                row["InputData"] = JsonSerializer.Serialize(inputs);   // only the rows that changed are rewritten
        return merged;
    }

    private static Dictionary<string, string?>? Inputs(JsonNode? row)
    {
        if (row?["InputData"] is not JsonValue v || !v.TryGetValue<string>(out var json) || string.IsNullOrWhiteSpace(json))
            return row is null ? null : new Dictionary<string, string?>(StringComparer.Ordinal);
        try { return JsonSerializer.Deserialize<Dictionary<string, string?>>(json) ?? new Dictionary<string, string?>(StringComparer.Ordinal); }
        catch (JsonException) { return null; }   // not a page store: left alone
    }

    private static HashSet<string> PagesOf(Dictionary<string, string?>? inputs) =>
        inputs is null ? [] : inputs.Keys.Select(k => PageKeys.TryParse(k, out var p) ? p.Page : null).OfType<string>().ToHashSet(StringComparer.Ordinal);

    /// <summary>The page's highest revision among the copies and the distinct contents at it (content keys plus the revision key).</summary>
    private static (long Revision, List<Dictionary<string, string?>> Versions) Versions(List<Dictionary<string, string?>?> rows, string page)
    {
        var copies = rows.OfType<Dictionary<string, string?>>().Where(r => PagesOf(r).Contains(page)).ToList();
        var highest = copies.Select(r => Revision(r, page)).DefaultIfEmpty(0).Max();
        var versions = new List<Dictionary<string, string?>>();
        foreach (var copy in copies.Where(r => Revision(r, page) == highest))
        {
            var content = copy.Where(p => PageKeys.TryParse(p.Key, out var k) && k.Page == page).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
            if (!versions.Any(v => Same(v, content))) versions.Add(content);
        }

        return (highest, versions);
    }

    private static long Revision(IReadOnlyDictionary<string, string?> inputs, string page) =>
        long.TryParse(inputs.GetValueOrDefault(PageKeys.Revision(page)), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;

    private static bool Same(Dictionary<string, string?> a, Dictionary<string, string?> b) =>
        a.Count == b.Count && a.All(p => b.TryGetValue(p.Key, out var v) && v == p.Value);

    /// <summary>Replaces the page's keys in row <paramref name="i"/> with <paramref name="version"/>; true when that changed it.</summary>
    private static bool Put(List<Dictionary<string, string?>?> rows, int i, string page, Dictionary<string, string?> version)
    {
        var row = rows[i]!;
        var before = row.Where(p => PageKeys.TryParse(p.Key, out var k) && k.Page == page).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        if (Same(before, version)) return false;
        foreach (var key in before.Keys) row.Remove(key);
        foreach (var (key, value) in version) row[key] = value;
        return true;
    }

    /// <summary>The primary's rows whose test reads the page in the other version (same TestID).</summary>
    private static List<int> Matching(JsonArray primaryRows, JsonArray otherRows, List<Dictionary<string, string?>?> theirs, string page)
    {
        var tests = Enumerable.Range(0, otherRows.Count).Where(i => PagesOf(theirs[i]).Contains(page))
            .Select(i => otherRows[i]?["TestID"]?.ToString()).OfType<string>().ToHashSet(StringComparer.Ordinal);
        return Enumerable.Range(0, primaryRows.Count).Where(i => primaryRows[i]?["TestID"]?.ToString() is { } id && tests.Contains(id)).ToList();
    }
}
