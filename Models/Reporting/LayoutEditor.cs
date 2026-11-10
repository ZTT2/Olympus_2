using System;
using System.Text.Json.Nodes;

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
/// forbids (a page break in the header, a columns block inside a column, and so on) with a readable problem.
/// </summary>
public static class LayoutEditor
{
    /// <summary>Adds a new block of the catalogue type <paramref name="type"/> (with a fresh id and the catalogue's default properties) at <paramref name="target"/>.</summary>
    public static LayoutEdit Insert(ReportLayout layout, string type, BlockTarget target) =>
        throw new NotImplementedException();

    /// <summary>Moves the block <paramref name="blockId"/> (with its children) to <paramref name="target"/>.</summary>
    public static LayoutEdit Move(ReportLayout layout, string blockId, BlockTarget target) =>
        throw new NotImplementedException();

    /// <summary>Removes the block <paramref name="blockId"/> and its children.</summary>
    public static LayoutEdit Remove(ReportLayout layout, string blockId) =>
        throw new NotImplementedException();

    /// <summary>Adds a copy of the block <paramref name="blockId"/> (new ids for it and its children) right after it.</summary>
    public static LayoutEdit Duplicate(ReportLayout layout, string blockId) =>
        throw new NotImplementedException();

    /// <summary>Sets one property of the block <paramref name="blockId"/>; a null <paramref name="value"/> removes the property so the catalogue default applies.</summary>
    public static LayoutEdit SetProp(ReportLayout layout, string blockId, string property, JsonNode? value) =>
        throw new NotImplementedException();

    /// <summary>Sets or clears (null or empty) the condition (<c>when</c>) of the block <paramref name="blockId"/>.</summary>
    public static LayoutEdit SetWhen(ReportLayout layout, string blockId, string? when) =>
        throw new NotImplementedException();

    /// <summary>Adds or removes the <c>internal</c> tag of the block <paramref name="blockId"/> (the Internal tick: the block is left out of a client copy).</summary>
    public static LayoutEdit SetInternal(ReportLayout layout, string blockId, bool on) =>
        throw new NotImplementedException();
}
