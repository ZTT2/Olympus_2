using System;
using System.Collections.Generic;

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
public sealed class TemplateDiff
{
    /// <summary>The names of the page settings that changed (for example "margins").</summary>
    public IReadOnlyList<string> PageChanges { get; init; } = Array.Empty<string>();

    /// <summary>The names of the style settings that changed (for example "accent").</summary>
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
    public bool IsEmpty => throw new NotImplementedException();

    /// <summary>Compares the layout <paramref name="a"/> (the earlier template version) with <paramref name="b"/> (the later one).</summary>
    public static TemplateDiff Compare(ReportLayout a, ReportLayout b) => throw new NotImplementedException();

    /// <summary>One line such as "2 added, 1 removed, 3 changed; page: margins"; "No changes" when <see cref="IsEmpty"/>.</summary>
    public string Summary() => throw new NotImplementedException();
}
