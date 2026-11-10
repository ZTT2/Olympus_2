using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace Olympus_2.Models.Reporting;

/// <summary>A block that is in both template versions but sits in a different place.</summary>
/// <param name="BlockId">The block's id.</param>
/// <param name="FromPath">Where it was, for example "body[2]" or "body[4].columns[1][0]".</param>
/// <param name="ToPath">Where it is now.</param>
public sealed record BlockMove(string BlockId, string FromPath, string ToPath);

/// <summary>A block that is in both template versions and whose property, condition or tags changed.</summary>
/// <param name="BlockId">The block's id.</param>
/// <param name="Path">What changed, for example "props.title", "when" or "tags".</param>
/// <param name="Old">The old value as text; null when it was not set.</param>
/// <param name="New">The new value as text; null when it is no longer set.</param>
public sealed record BlockChange(string BlockId, string Path, string? Old, string? New);

/// <summary>
/// The differences between two template versions' layouts, shown in the report designer before a template version is published:
/// page and style settings that changed, and blocks (matched by id) that were added, removed, moved or changed.
/// </summary>
/// <remarks>
/// A location path is the region and the index in it ("header[0]", "body[3]", "footer[1]"); a block inside a columns
/// block adds the parent's path, the column (counted from 0) and the index in the column: "body[2].columns[1][0]".
/// The index is the block's real index in its list in that layout.
/// </remarks>
public sealed class TemplateDiff
{
    /// <summary>The names of the page settings that changed (for example "margins"), in alphabetical order.</summary>
    public IReadOnlyList<string> PageChanges { get; init; } = Array.Empty<string>();

    /// <summary>The names of the style settings that changed (for example "accent"), in alphabetical order.</summary>
    public IReadOnlyList<string> StyleChanges { get; init; } = Array.Empty<string>();

    /// <summary>Blocks only in the second layout.</summary>
    public IReadOnlyList<ReportBlock> Added { get; init; } = Array.Empty<ReportBlock>();

    /// <summary>Blocks only in the first layout.</summary>
    public IReadOnlyList<ReportBlock> Removed { get; init; } = Array.Empty<ReportBlock>();

    /// <summary>Blocks in both layouts that sit in a different place.</summary>
    public IReadOnlyList<BlockMove> Moved { get; init; } = Array.Empty<BlockMove>();

    /// <summary>Blocks in both layouts whose properties, condition or tags changed, one entry per changed value.</summary>
    public IReadOnlyList<BlockChange> Changed { get; init; } = Array.Empty<BlockChange>();

    /// <summary>True when the two layouts do not differ.</summary>
    public bool IsEmpty =>
        PageChanges.Count == 0 && StyleChanges.Count == 0 && Added.Count == 0 &&
        Removed.Count == 0 && Moved.Count == 0 && Changed.Count == 0;

    /// <summary>One block of a layout with where it sits: its region, its container (region, or parent block and column) and its path.</summary>
    private sealed record Entry(ReportBlock Block, string Container, string Path);

    /// <summary>
    /// Compares the layout <paramref name="a"/> (the earlier template version) with <paramref name="b"/> (the later one).
    /// </summary>
    /// <remarks>
    /// Blocks are matched by id across header, body, footer and the columns of columns blocks. A block counts as moved when it
    /// is now in another container (another region, or another column or parent block), or when it is out of order among the
    /// blocks that stayed in the same container: the longest run of blocks whose relative order is unchanged is taken as
    /// standing still (the first such run when there are several) and the others are the moved ones. A block that only shifts
    /// index because blocks before it were added or removed is not moved.
    /// </remarks>
    public static TemplateDiff Compare(ReportLayout a, ReportLayout b)
    {
        var entriesA = Flatten(a);
        var entriesB = Flatten(b);
        var byIdA = Index(entriesA);
        var byIdB = Index(entriesB);

        var added = new List<ReportBlock>();
        var seenAdded = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in entriesB)
            if (!byIdA.ContainsKey(e.Block.Id) && seenAdded.Add(e.Block.Id)) added.Add(e.Block);

        var removed = new List<ReportBlock>();
        var seenRemoved = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in entriesA)
            if (!byIdB.ContainsKey(e.Block.Id) && seenRemoved.Add(e.Block.Id)) removed.Add(e.Block);

        var movedIds = FindMoved(entriesA, entriesB, byIdA, byIdB);
        var moved = new List<BlockMove>();
        var changed = new List<BlockChange>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in entriesB)
        {
            if (!byIdA.TryGetValue(e.Block.Id, out var old) || !seen.Add(e.Block.Id)) continue;
            if (movedIds.Contains(e.Block.Id)) moved.Add(new BlockMove(e.Block.Id, old.Path, byIdB[e.Block.Id].Path));
            changed.AddRange(BlockChanges(old.Block, byIdB[e.Block.Id].Block));
        }

        return new TemplateDiff
        {
            PageChanges = PageDifferences(a.Page, b.Page),
            StyleChanges = StyleDifferences(a.Styles, b.Styles),
            Added = added,
            Removed = removed,
            Moved = moved,
            Changed = changed,
        };
    }

    /// <summary>One line such as "2 added, 1 removed, 3 changed; page: margins"; "No changes" when <see cref="IsEmpty"/>.</summary>
    /// <remarks>
    /// Parts with a count of 0 are left out. The block parts come in the order added, removed, moved, changed; "changed" counts
    /// the blocks that changed, not the changed values. They are followed by "page: ..." and "style: ..." (names in
    /// alphabetical order), each separated by "; ".
    /// </remarks>
    public string Summary()
    {
        if (IsEmpty) return "No changes";

        var counts = new List<string>();
        if (Added.Count > 0) counts.Add($"{Added.Count} added");
        if (Removed.Count > 0) counts.Add($"{Removed.Count} removed");
        if (Moved.Count > 0) counts.Add($"{Moved.Count} moved");
        var changedBlocks = Changed.Select(c => c.BlockId).Distinct(StringComparer.Ordinal).Count();
        if (changedBlocks > 0) counts.Add($"{changedBlocks} changed");

        var parts = new List<string>();
        if (counts.Count > 0) parts.Add(string.Join(", ", counts));
        if (PageChanges.Count > 0) parts.Add("page: " + string.Join(", ", PageChanges));
        if (StyleChanges.Count > 0) parts.Add("style: " + string.Join(", ", StyleChanges));
        return string.Join("; ", parts);
    }

    private static List<Entry> Flatten(ReportLayout layout)
    {
        var result = new List<Entry>();
        Walk(layout.Header, "header", "header", result);
        Walk(layout.Body, "body", "body", result);
        Walk(layout.Footer, "footer", "footer", result);
        return result;
    }

    /// <summary>Adds the blocks of one list in document order: each block, then the blocks of its columns.</summary>
    private static void Walk(List<ReportBlock> list, string container, string pathPrefix, List<Entry> result)
    {
        for (var i = 0; i < list.Count; i++)
        {
            var block = list[i];
            var path = $"{pathPrefix}[{i}]";
            result.Add(new Entry(block, container, path));
            if (block.Children is null) continue;
            for (var c = 0; c < block.Children.Count; c++)
                Walk(block.Children[c], $"{block.Id}/{c}", $"{path}.columns[{c}]", result);
        }
    }

    /// <summary>The first block with each id (an id used twice is an error the validator reports, not this diff).</summary>
    private static Dictionary<string, Entry> Index(List<Entry> entries)
    {
        var map = new Dictionary<string, Entry>(StringComparer.Ordinal);
        foreach (var e in entries) map.TryAdd(e.Block.Id, e);
        return map;
    }

    private static HashSet<string> FindMoved(
        List<Entry> entriesA, List<Entry> entriesB,
        Dictionary<string, Entry> byIdA, Dictionary<string, Entry> byIdB)
    {
        var moved = new HashSet<string>(StringComparer.Ordinal);

        // Blocks now in another container (another region, column or parent block) are moved.
        foreach (var id in byIdB.Keys)
        {
            if (!byIdA.TryGetValue(id, out var old)) continue;
            if (old.Container != byIdB[id].Container) moved.Add(id);
        }

        // Within one container only the blocks that stayed matter; of those, the ones out of order are moved.
        var groupsB = entriesB
            .Where(e => byIdA.ContainsKey(e.Block.Id) && !moved.Contains(e.Block.Id) && ReferenceEquals(byIdB[e.Block.Id], e))
            .GroupBy(e => e.Container, StringComparer.Ordinal);
        foreach (var group in groupsB)
        {
            var orderInB = group.Select(e => e.Block.Id).ToList();
            var orderInA = entriesA
                .Where(e => ReferenceEquals(byIdA[e.Block.Id], e) && orderInB.Contains(e.Block.Id))
                .Select(e => e.Block.Id).ToList();
            var positions = orderInB.Select(id => orderInA.IndexOf(id)).ToArray();
            foreach (var i in OutsideLongestRun(positions)) moved.Add(orderInB[i]);
        }

        return moved;
    }

    /// <summary>The indexes that are not in the first longest increasing run of <paramref name="values"/>.</summary>
    private static IEnumerable<int> OutsideLongestRun(int[] values)
    {
        var n = values.Length;
        if (n == 0) yield break;
        var length = new int[n];
        var previous = new int[n];
        var best = 0;
        for (var i = 0; i < n; i++)
        {
            length[i] = 1;
            previous[i] = -1;
            for (var j = 0; j < i; j++)
                if (values[j] < values[i] && length[j] + 1 > length[i])
                {
                    length[i] = length[j] + 1;
                    previous[i] = j;
                }
            if (length[i] > length[best]) best = i;
        }

        var inRun = new bool[n];
        for (var k = best; k >= 0; k = previous[k]) inRun[k] = true;
        for (var i = 0; i < n; i++)
            if (!inRun[i]) yield return i;
    }

    /// <summary>The changes of one block present in both layouts: its type, each property, its condition, its tags and its column count.</summary>
    private static IEnumerable<BlockChange> BlockChanges(ReportBlock old, ReportBlock now)
    {
        var id = now.Id;
        if (!string.Equals(old.Type, now.Type, StringComparison.Ordinal))
            yield return new BlockChange(id, "type", old.Type, now.Type);

        var names = now.Props.Select(p => p.Key).Concat(old.Props.Select(p => p.Key)).Distinct(StringComparer.Ordinal);
        foreach (var name in names)
        {
            var hadOld = old.Props.TryGetPropertyValue(name, out var oldNode);
            var hadNew = now.Props.TryGetPropertyValue(name, out var newNode);
            if (hadOld && hadNew && JsonNode.DeepEquals(oldNode, newNode)) continue;
            yield return new BlockChange(id, "props." + name, JsonText(hadOld, oldNode), JsonText(hadNew, newNode));
        }

        if (!string.Equals(old.When, now.When, StringComparison.Ordinal))
            yield return new BlockChange(id, "when", old.When, now.When);

        if (!old.Tags.SequenceEqual(now.Tags, StringComparer.Ordinal))
            yield return new BlockChange(id, "tags", TagText(old.Tags), TagText(now.Tags));

        var oldColumns = old.Children?.Count;
        var newColumns = now.Children?.Count;
        if (oldColumns != newColumns)
            yield return new BlockChange(id, "columns", oldColumns?.ToString(), newColumns?.ToString());
    }

    private static string? JsonText(bool present, JsonNode? node) => !present ? null : node?.ToJsonString() ?? "null";

    private static string? TagText(List<string> tags) => tags.Count == 0 ? null : string.Join(",", tags);

    private static IReadOnlyList<string> PageDifferences(PageSettings a, PageSettings b)
    {
        var names = new List<string>();
        if (a.BaseSize != b.BaseSize) names.Add("baseSize");
        if (!string.Equals(a.Font, b.Font, StringComparison.Ordinal)) names.Add("font");
        if (a.Margins != b.Margins) names.Add("margins");
        if (!string.Equals(a.Orientation, b.Orientation, StringComparison.Ordinal)) names.Add("orientation");
        if (!string.Equals(a.Size, b.Size, StringComparison.Ordinal)) names.Add("size");
        return names;
    }

    private static IReadOnlyList<string> StyleDifferences(StyleSettings a, StyleSettings b)
    {
        var names = new List<string>();
        if (!string.Equals(a.Accent, b.Accent, StringComparison.OrdinalIgnoreCase)) names.Add("accent");
        if (a.TableStripe != b.TableStripe) names.Add("tableStripe");
        return names;
    }
}
