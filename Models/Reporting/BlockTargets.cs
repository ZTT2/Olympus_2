using System;
using System.Collections.Generic;

namespace Olympus_2.Models.Reporting;

/// <summary>Where a block sits in a layout: its region, the columns block that holds it (or null), its column and its position there.</summary>
public sealed record BlockLocation(string Region, string? ParentColumnsId, int Column, int Index);

/// <summary>Finds blocks and builds the <see cref="BlockTarget"/>s the canvas and the palette need.</summary>
public static class BlockTargets
{
    private static readonly string[] Regions = { BlockTarget.Header, BlockTarget.Body, BlockTarget.Footer };

    /// <summary>Where the block with this id sits, or null when the layout has no such block.</summary>
    public static BlockLocation? Locate(ReportLayout layout, string blockId)
    {
        if (layout is null || string.IsNullOrEmpty(blockId)) return null;
        foreach (var region in Regions)
            if (Find(RegionList(layout, region), region, null, 0, blockId) is { } found)
                return found.Location;
        return null;
    }

    /// <summary>The target just after a block, in the same list (region, column) as it. Null when the block is not in the layout.</summary>
    public static BlockTarget? After(ReportLayout layout, string blockId) =>
        Locate(layout, blockId) is { } at ? new BlockTarget(at.Region, at.ParentColumnsId, at.Column, at.Index + 1) : null;

    /// <summary>The target at the end of a region's top-level list ("header", "body" or "footer").</summary>
    public static BlockTarget EndOf(ReportLayout layout, string region) =>
        new(region, null, 0, layout is null ? 0 : RegionList(layout, region)?.Count ?? 0);

    /// <summary>
    /// The target for moving a block one place up (-1) or down (+1) among its siblings, or null when it is already first/last.
    /// Positions follow <see cref="LayoutEditor.Move"/>: counted in the list after the block has been taken out.
    /// </summary>
    public static BlockTarget? Step(ReportLayout layout, string blockId, int direction)
    {
        if (layout is null || string.IsNullOrEmpty(blockId) || direction == 0) return null;
        foreach (var region in Regions)
        {
            if (Find(RegionList(layout, region), region, null, 0, blockId) is not { } found) continue;
            var at = found.Location;
            // With the block taken out, inserting at its new index leaves it exactly there.
            var next = at.Index + Math.Sign(direction);
            if (next < 0 || next >= found.Count) return null;
            return new BlockTarget(at.Region, at.ParentColumnsId, at.Column, next);
        }

        return null;
    }

    private sealed record Found(BlockLocation Location, int Count);

    private static List<ReportBlock>? RegionList(ReportLayout layout, string? region) => region switch
    {
        BlockTarget.Header => layout.Header,
        BlockTarget.Body => layout.Body,
        BlockTarget.Footer => layout.Footer,
        _ => null
    };

    private static Found? Find(List<ReportBlock>? list, string region, string? parentId, int column, string id)
    {
        if (list is null) return null;
        for (var i = 0; i < list.Count; i++)
        {
            var block = list[i];
            if (block is null) continue;
            if (string.Equals(block.Id, id, StringComparison.Ordinal))
                return new Found(new BlockLocation(region, parentId, column, i), list.Count);
            if (block.Children is not { } columns) continue;
            for (var c = 0; c < columns.Count; c++)
                if (Find(columns[c], region, block.Id, c, id) is { } nested)
                    return nested;
        }

        return null;
    }
}
