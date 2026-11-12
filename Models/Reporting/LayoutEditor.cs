using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Olympus_2.Models.Reporting;

/// <summary>
/// Where a block goes in a test report template: a region (header, body or footer), optionally inside one column of a
/// columns block, and a position in that list.
/// </summary>
/// <param name="Region">"header", "body" or "footer" (see <see cref="Header"/>, <see cref="Body"/>, <see cref="Footer"/>).</param>
/// <param name="ParentColumnsId">The id of the columns block whose column receives the block; null for a top-level placement in the region.</param>
/// <param name="Column">The column index inside the columns block (ignored when <paramref name="ParentColumnsId"/> is null).</param>
/// <param name="Position">The zero-based place in the list of blocks (the end of the list when it is at or past the count).</param>
public sealed record BlockTarget(string Region, string? ParentColumnsId, int Column, int Position)
{
    /// <summary>The region name of the header.</summary>
    public const string Header = "header";

    /// <summary>The region name of the body.</summary>
    public const string Body = "body";

    /// <summary>The region name of the footer.</summary>
    public const string Footer = "footer";
}

/// <summary>
/// The outcome of one <see cref="LayoutEditor"/> call: the new layout, or the unchanged layout and a readable reason it was refused.
/// </summary>
/// <param name="Layout">The new report layout; the unchanged input when the edit was refused.</param>
/// <param name="Problem">Null when the edit worked, otherwise one readable sentence saying why it was refused.</param>
/// <param name="BlockId">The id of the block that was inserted, moved or duplicated; null for other edits and on refusal.</param>
public sealed record LayoutEdit(ReportLayout Layout, string? Problem, string? BlockId = null)
{
    /// <summary>True when the edit was applied.</summary>
    public bool Ok => Problem is null;
}

/// <summary>
/// The edits the report designer makes to a test report template's <see cref="ReportLayout"/>. Each is a pure function:
/// it never changes the layout it is given, it returns a changed copy, and it refuses a placement the block catalogue
/// forbids (a page break in the header, a columns block nested too deep, and so on) with a readable problem.
/// A position past either end of a list is clamped to the nearest end.
/// </summary>
public static class LayoutEditor
{
    /// <summary>The paper sizes a template may use (page setting <c>size</c>).</summary>
    public static readonly IReadOnlyList<string> PageSizes = new[] { "Letter", "A4" };

    /// <summary>The page orientations a template may use (page setting <c>orientation</c>).</summary>
    public static readonly IReadOnlyList<string> PageOrientations = new[] { "portrait", "landscape" };

    /// <summary>The smallest page margin in points.</summary>
    public const double MinMargins = 18;

    /// <summary>The largest page margin in points.</summary>
    public const double MaxMargins = 72;

    /// <summary>The smallest base text size in points.</summary>
    public const double MinBaseSize = 8;

    /// <summary>The largest base text size in points.</summary>
    public const double MaxBaseSize = 12;

    private static readonly Regex IdPattern = new("^b([0-9]+)$", RegexOptions.Compiled);

    private static readonly Regex AccentPattern = new("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

    private const string InternalTag = "internal";

    /// <summary>Adds a new block of the catalogue type <paramref name="type"/> (with a fresh id and the catalogue's default properties) at <paramref name="target"/>.</summary>
    public static LayoutEdit Insert(ReportLayout layout, string type, BlockTarget target)
    {
        var description = BlockCatalogue.Find(type ?? string.Empty);
        if (description is null) return Refuse(layout, $"There is no block type '{type}'.");

        var work = Clone(layout);
        var block = new ReportBlock { Type = description.Type, Id = "b" + NextIdNumber(work).ToString(CultureInfo.InvariantCulture) };
        foreach (var p in description.Properties)
            if (p.Default is not null) block.Props[p.Name] = p.Default.DeepClone();

        if (description.Type == "columns")
        {
            var count = description.Properties.FirstOrDefault(p => p.Name == "widths")?.Default is JsonArray w ? w.Count : 2;
            block.Children = Enumerable.Range(0, Math.Max(count, 2)).Select(_ => new List<ReportBlock>()).ToList();
        }

        var problem = Place(work, block, target);
        return problem is null ? new LayoutEdit(work, null, block.Id) : Refuse(layout, problem);
    }

    /// <summary>
    /// Adds a page to the report: a Page Break block at the end of the body, so the canvas draws one more (empty) sheet.
    /// <see cref="LayoutEdit.BlockId"/> is the new page break block.
    /// </summary>
    public static LayoutEdit AddPage(ReportLayout layout) =>
        Insert(layout, "pageBreak", new BlockTarget(BlockTarget.Body, null, 0, int.MaxValue));

    /// <summary>
    /// Moves the block <paramref name="blockId"/> (with its children) to <paramref name="target"/>. The block keeps its id.
    /// The position in <paramref name="target"/> counts the list AFTER the block has been taken out of its old place, so
    /// moving the first of three blocks to position 2 puts it last.
    /// </summary>
    public static LayoutEdit Move(ReportLayout layout, string blockId, BlockTarget target)
    {
        var work = Clone(layout);
        var old = Locate(work, blockId);
        if (old is null) return Refuse(layout, NoBlock(blockId));

        var block = old.Block;
        if (target.ParentColumnsId is { } parentId && Subtree(block).Any(b => b.Id == parentId))
            return Refuse(layout, "A block can't be moved into itself.");

        old.List.RemoveAt(old.Index);
        var problem = Place(work, block, target);
        return problem is null ? new LayoutEdit(work, null, block.Id) : Refuse(layout, problem);
    }

    /// <summary>Removes the block <paramref name="blockId"/> and its children.</summary>
    public static LayoutEdit Remove(ReportLayout layout, string blockId)
    {
        var work = Clone(layout);
        var at = Locate(work, blockId);
        if (at is null) return Refuse(layout, NoBlock(blockId));
        at.List.RemoveAt(at.Index);
        return new LayoutEdit(work, null);
    }

    /// <summary>Adds a copy of the block <paramref name="blockId"/> (new ids for it and its children) right after it.</summary>
    public static LayoutEdit Duplicate(ReportLayout layout, string blockId)
    {
        var work = Clone(layout);
        var at = Locate(work, blockId);
        if (at is null) return Refuse(layout, NoBlock(blockId));

        var copy = CloneBlock(at.Block);
        var next = NextIdNumber(work);
        foreach (var b in Subtree(copy)) b.Id = "b" + (next++).ToString(CultureInfo.InvariantCulture);
        at.List.Insert(at.Index + 1, copy);
        return new LayoutEdit(work, null, copy.Id);
    }

    /// <summary>
    /// Sets one property of the block <paramref name="blockId"/>; a null <paramref name="value"/> removes the property so the
    /// catalogue default applies. A property the block type does not have, a number outside the catalogue's range, or a value of
    /// the wrong kind is refused. For a columns block, a list of widths of a different length adds empty columns or drops
    /// trailing empty ones (a trailing column that still holds blocks is refused).
    /// </summary>
    public static LayoutEdit SetProp(ReportLayout layout, string blockId, string property, JsonNode? value)
    {
        var work = Clone(layout);
        var at = Locate(work, blockId);
        if (at is null) return Refuse(layout, NoBlock(blockId));

        var block = at.Block;
        var description = BlockCatalogue.Find(block.Type);
        if (description is null) return Refuse(layout, $"Block {blockId} has an unknown type '{block.Type}'.");
        var p = description.Properties.FirstOrDefault(x => x.Name == property);
        if (p is null) return Refuse(layout, $"A {description.Label.ToLowerInvariant()} block has no property '{property}'.");

        var isWidths = block.Type == "columns" && p.Name == "widths";
        if (value is null)
        {
            if (isWidths && (block.Children?.Count ?? 0) != ((p.Default as JsonArray)?.Count ?? 2))
                return Refuse(layout, "The widths of a columns block can't be cleared while it has a different number of columns than the default.");
            block.Props.Remove(property);
            return new LayoutEdit(work, null);
        }

        var wrong = CheckValue(p, value);
        if (wrong is not null) return Refuse(layout, wrong);

        if (isWidths)
        {
            var count = ((JsonArray)value).Count;
            var children = block.Children ??= new List<List<ReportBlock>>();
            if (children.Count > count && children.Skip(count).Any(c => c.Count > 0))
                return Refuse(layout, "Move the blocks out of the columns that would be removed first.");
            while (children.Count < count) children.Add(new List<ReportBlock>());
            if (children.Count > count) children.RemoveRange(count, children.Count - count);
        }

        block.Props[property] = value.DeepClone();
        return new LayoutEdit(work, null);
    }

    /// <summary>Sets or clears (null, empty or white space) the condition (<c>when</c>) of the block <paramref name="blockId"/>.</summary>
    public static LayoutEdit SetWhen(ReportLayout layout, string blockId, string? when)
    {
        var work = Clone(layout);
        var at = Locate(work, blockId);
        if (at is null) return Refuse(layout, NoBlock(blockId));
        at.Block.When = string.IsNullOrWhiteSpace(when) ? null : when;
        return new LayoutEdit(work, null);
    }

    /// <summary>Adds or removes the <c>internal</c> tag of the block <paramref name="blockId"/> (the Internal tick: the block is left out of a client copy).</summary>
    public static LayoutEdit SetInternal(ReportLayout layout, string blockId, bool on)
    {
        var work = Clone(layout);
        var at = Locate(work, blockId);
        if (at is null) return Refuse(layout, NoBlock(blockId));

        var tags = at.Block.Tags;
        tags.RemoveAll(t => string.Equals(t, InternalTag, StringComparison.OrdinalIgnoreCase));
        if (on) tags.Add(InternalTag);
        return new LayoutEdit(work, null);
    }

    /// <summary>Sets one page setting (<c>size</c>, <c>orientation</c>, <c>margins</c>, <c>font</c> or <c>baseSize</c>); a value the setting cannot hold is refused.</summary>
    public static LayoutEdit SetPage(ReportLayout layout, string setting, JsonNode? value)
    {
        var work = Clone(layout);
        var page = work.Page;
        switch (setting)
        {
            case "size":
                if (AsString(value) is not { } size || !PageSizes.Contains(size, StringComparer.Ordinal))
                    return Refuse(layout, "The paper size must be Letter or A4.");
                page.Size = size;
                break;
            case "orientation":
                if (AsString(value) is not { } orientation || !PageOrientations.Contains(orientation, StringComparer.Ordinal))
                    return Refuse(layout, "The orientation must be portrait or landscape.");
                page.Orientation = orientation;
                break;
            case "margins":
                if (AsNumber(value) is not { } margins || margins < MinMargins || margins > MaxMargins)
                    return Refuse(layout, $"The margins must be a number from {Fmt(MinMargins)} to {Fmt(MaxMargins)} points.");
                page.Margins = margins;
                break;
            case "font":
                if (AsString(value) is not { } font || string.IsNullOrWhiteSpace(font))
                    return Refuse(layout, "The font must be a font family name.");
                page.Font = font.Trim();
                break;
            case "baseSize":
                if (AsNumber(value) is not { } baseSize || baseSize < MinBaseSize || baseSize > MaxBaseSize)
                    return Refuse(layout, $"The base size must be a number from {Fmt(MinBaseSize)} to {Fmt(MaxBaseSize)} points.");
                page.BaseSize = baseSize;
                break;
            default:
                return Refuse(layout, $"There is no page setting '{setting}'.");
        }

        return new LayoutEdit(work, null);
    }

    /// <summary>Sets one style setting (<c>accent</c> as #RRGGBB, or <c>tableStripe</c> as true or false); a value the setting cannot hold is refused.</summary>
    public static LayoutEdit SetStyle(ReportLayout layout, string setting, JsonNode? value)
    {
        var work = Clone(layout);
        switch (setting)
        {
            case "accent":
                if (AsString(value) is not { } accent || !AccentPattern.IsMatch(accent))
                    return Refuse(layout, "The accent colour must be written as #RRGGBB, for example #1F4E79.");
                work.Styles.Accent = accent;
                break;
            case "tableStripe":
                if (AsBool(value) is not { } stripe)
                    return Refuse(layout, "The table stripe setting must be true or false.");
                work.Styles.TableStripe = stripe;
                break;
            default:
                return Refuse(layout, $"There is no style setting '{setting}'.");
        }

        return new LayoutEdit(work, null);
    }

    // ---- results and messages ----

    private static LayoutEdit Refuse(ReportLayout original, string problem) => new(original, problem);

    private static string NoBlock(string blockId) => $"There is no block '{blockId}' in this template.";

    private static string Fmt(double d) => d.ToString("0.##", CultureInfo.InvariantCulture);

    // ---- finding blocks ----

    /// <summary>Where a block sits: its list, its index, the region and how many columns enclose it.</summary>
    private sealed record Location(List<ReportBlock> List, int Index, string Region, int ColumnDepth)
    {
        public ReportBlock Block => List[Index];
    }

    private static List<ReportBlock>? RegionList(ReportLayout layout, string? region) => region switch
    {
        BlockTarget.Header => layout.Header,
        BlockTarget.Body => layout.Body,
        BlockTarget.Footer => layout.Footer,
        _ => null
    };

    private static Location? Locate(ReportLayout layout, string? id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (var region in new[] { BlockTarget.Header, BlockTarget.Body, BlockTarget.Footer })
            if (Find(RegionList(layout, region)!, region, 0, id) is { } found) return found;
        return null;
    }

    private static Location? Find(List<ReportBlock> list, string region, int depth, string id)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (string.Equals(list[i].Id, id, StringComparison.Ordinal)) return new Location(list, i, region, depth);
            if (list[i].Children is { } columns)
                foreach (var column in columns)
                    if (Find(column, region, depth + 1, id) is { } nested) return nested;
        }

        return null;
    }

    /// <summary>The block and every block nested in its columns, in reading order.</summary>
    private static IEnumerable<ReportBlock> Subtree(ReportBlock block)
    {
        yield return block;
        if (block.Children is null) yield break;
        foreach (var column in block.Children)
            foreach (var child in column)
                foreach (var inner in Subtree(child))
                    yield return inner;
    }

    private static IEnumerable<ReportBlock> AllBlocks(ReportLayout layout) =>
        layout.Header.Concat(layout.Body).Concat(layout.Footer).SelectMany(Subtree);

    /// <summary>One more than the highest number in any id of the form b + number, across all regions and nested columns.</summary>
    private static long NextIdNumber(ReportLayout layout)
    {
        long max = 0;
        foreach (var b in AllBlocks(layout))
            if (IdPattern.Match(b.Id ?? string.Empty) is { Success: true } m && long.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > max)
                max = n;
        return max + 1;
    }

    // ---- placing ----

    /// <summary>Checks the placement rules and puts the block at the target in the working copy; returns the problem, or null when it was placed.</summary>
    private static string? Place(ReportLayout work, ReportBlock block, BlockTarget target)
    {
        var region = target.Region;
        var targetList = RegionList(work, region);
        if (targetList is null) return $"The region '{region}' must be header, body or footer.";

        var columnDepth = 0;
        if (target.ParentColumnsId is { } parentId)
        {
            var parent = Locate(work, parentId);
            if (parent is null) return NoBlock(parentId);
            if (parent.Block.Type != "columns" || parent.Block.Children is null)
                return $"Block {parentId} is not a columns block, so nothing can be placed in a column of it.";
            if (parent.Region != region)
                return $"Block {parentId} is in the {parent.Region}, not the {region}.";
            var columns = parent.Block.Children;
            if (target.Column < 0 || target.Column >= columns.Count)
                return $"Column {target.Column + 1} doesn't exist; block {parentId} has {columns.Count} columns.";
            targetList = columns[target.Column];
            columnDepth = parent.ColumnDepth + 1;
        }

        var needed = region switch
        {
            BlockTarget.Header => BlockPlacement.Header,
            BlockTarget.Footer => BlockPlacement.Footer,
            _ => BlockPlacement.Body
        };
        var wrongPlace = CheckSubtree(block, needed, region, columnDepth > 0);
        if (wrongPlace is not null) return wrongPlace;

        var levels = ColumnLevels(block);
        if (levels > 0 && columnDepth + levels > 2)
            return "Columns can't be nested more than two levels deep.";

        targetList.Insert(Math.Clamp(target.Position, 0, targetList.Count), block);
        return null;
    }

    /// <summary>The block and everything in its columns must be allowed in the region (and, for nested blocks, in a column).</summary>
    private static string? CheckSubtree(ReportBlock block, BlockPlacement needed, string region, bool inColumn)
    {
        var d = BlockCatalogue.Find(block.Type);
        if (d is not null)
        {
            var name = d.Label.ToLowerInvariant();
            if (!d.Placement.HasFlag(needed))
            {
                var where = region == BlockTarget.Header ? "the header" : region == BlockTarget.Footer ? "the footer" : "the body";
                return $"A {name} block can't be placed in {where}.";
            }

            if (inColumn && !d.Placement.HasFlag(BlockPlacement.Column))
                return $"A {name} block can't be placed in a column.";
        }

        if (block.Children is not null)
            foreach (var column in block.Children)
                foreach (var child in column)
                    if (CheckSubtree(child, needed, region, true) is { } problem)
                        return problem;
        return null;
    }

    /// <summary>How many levels of columns the block holds: 0 for a block that is not a columns block, 1 for columns, 2 for columns with columns inside.</summary>
    private static int ColumnLevels(ReportBlock block)
    {
        if (block.Type != "columns") return 0;
        var deepest = 0;
        foreach (var child in block.Children?.SelectMany(c => c) ?? Enumerable.Empty<ReportBlock>())
            deepest = Math.Max(deepest, ColumnLevels(child));
        return 1 + deepest;
    }

    // ---- values ----

    private static string? AsString(JsonNode? n) =>
        n is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : null;

    private static bool? AsBool(JsonNode? n)
    {
        if (n is not JsonValue v) return null;
        var kind = v.GetValueKind();
        if (kind == JsonValueKind.True) return true;
        if (kind == JsonValueKind.False) return false;
        return null;
    }

    private static double? AsNumber(JsonNode? n)
    {
        if (n is not JsonValue v || v.GetValueKind() != JsonValueKind.Number) return null;
        try
        {
            var d = double.Parse(v.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture);
            return double.IsFinite(d) ? d : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static bool AllStrings(JsonNode n) => n is JsonArray a && a.All(x => AsString(x) is not null);

    /// <summary>Null when the value fits the property's kind, range and choices; otherwise one readable sentence.</summary>
    private static string? CheckValue(PropertyDescription p, JsonNode value)
    {
        var label = p.Label;
        switch (p.Kind)
        {
            case PropertyKind.Text:
            case PropertyKind.TokenText:
            case PropertyKind.ImagePath:
                return AsString(value) is null ? $"{label} must be text." : null;
            case PropertyKind.Choice:
                if (AsString(value) is not { } choice) return $"{label} must be one of the listed choices.";
                return p.Choices is not null && !p.Choices.Contains(choice, StringComparer.Ordinal)
                    ? $"'{choice}' is not a choice for {label}."
                    : null;
            case PropertyKind.Integer:
            case PropertyKind.Number:
                if (AsNumber(value) is not { } n) return $"{label} must be a number.";
                if (p.Kind == PropertyKind.Integer && n != Math.Floor(n)) return $"{label} must be a whole number.";
                if ((p.Min is { } min && n < min) || (p.Max is { } max && n > max))
                    return $"{label} must be {Range(p)}.";
                return null;
            case PropertyKind.Boolean:
                return AsBool(value) is null ? $"{label} must be true or false." : null;
            case PropertyKind.TestId:
            case PropertyKind.Section:
                return AsString(value) is not null || AllStrings(value) ? null : $"{label} must be text or a list of text.";
            case PropertyKind.TextList:
            case PropertyKind.TokenTextList:
                return AllStrings(value) ? null : $"{label} must be a list of text.";
            case PropertyKind.OrderedChoices:
                if (!AllStrings(value)) return $"{label} must be a list of choices.";
                if (p.Choices is not null)
                    foreach (var item in ((JsonArray)value).Select(AsString))
                        if (!p.Choices.Contains(item!, StringComparer.Ordinal))
                            return $"'{item}' is not a choice for {label}.";
                return null;
            case PropertyKind.Widths:
                if (value is not JsonArray widths || widths.Count is not (2 or 3) || widths.Any(w => AsNumber(w) is not > 0))
                    return $"{label} must be 2 or 3 positive numbers.";
                return null;
            case PropertyKind.InfoRows:
                if (value is not JsonArray rows) return $"{label} must be a list of rows.";
                foreach (var row in rows)
                {
                    if (row is not JsonObject o || o.Any(kv => kv.Key is not ("label" or "value") || (kv.Value is not null && AsString(kv.Value) is null)))
                        return $"Each row of {label} must have a label and a value, both text.";
                }

                return null;
            default:
                return null;
        }
    }

    private static string Range(PropertyDescription p) => (p.Min, p.Max) switch
    {
        ({ } lo, { } hi) => $"from {Fmt(lo)} to {Fmt(hi)}",
        ({ } lo, null) => $"at least {Fmt(lo)}",
        (null, { } hi) => $"at most {Fmt(hi)}",
        _ => "in range"
    };

    // ---- copying ----

    private static ReportLayout Clone(ReportLayout layout) => new()
    {
        Page = new PageSettings
        {
            Size = layout.Page.Size,
            Orientation = layout.Page.Orientation,
            Margins = layout.Page.Margins,
            Font = layout.Page.Font,
            BaseSize = layout.Page.BaseSize
        },
        Styles = new StyleSettings { Accent = layout.Styles.Accent, TableStripe = layout.Styles.TableStripe },
        Header = CloneList(layout.Header),
        Body = CloneList(layout.Body),
        Footer = CloneList(layout.Footer)
    };

    private static List<ReportBlock> CloneList(IEnumerable<ReportBlock> blocks) => blocks.Select(CloneBlock).ToList();

    private static ReportBlock CloneBlock(ReportBlock b) => new()
    {
        Type = b.Type,
        Id = b.Id,
        Props = b.Props.DeepClone() as JsonObject ?? new JsonObject(),
        When = b.When,
        Tags = b.Tags.ToList(),
        Children = b.Children?.Select(CloneList).ToList()
    };
}
