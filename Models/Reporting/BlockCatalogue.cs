using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace Olympus_2.Models.Reporting;

/// <summary>Where a block type may be placed.</summary>
[Flags]
public enum BlockPlacement
{
    /// <summary>In the header.</summary>
    Header = 1,

    /// <summary>In the footer.</summary>
    Footer = 2,

    /// <summary>In the body.</summary>
    Body = 4,

    /// <summary>Inside a column of a columns block.</summary>
    Column = 8
}

/// <summary>What kind of editor a block property needs in the report designer.</summary>
public enum PropertyKind
{
    /// <summary>Plain text.</summary>
    Text,

    /// <summary>Text that may hold tokens.</summary>
    TokenText,

    /// <summary>A whole number.</summary>
    Integer,

    /// <summary>A number.</summary>
    Number,

    /// <summary>True or false.</summary>
    Boolean,

    /// <summary>One of a fixed list.</summary>
    Choice,

    /// <summary>A chosen, ordered subset of a fixed list.</summary>
    OrderedChoices,

    /// <summary>A list of text lines.</summary>
    TextList,

    /// <summary>A list of text lines that may hold tokens.</summary>
    TokenTextList,

    /// <summary>Rows of label and token text.</summary>
    InfoRows,

    /// <summary>A template image path.</summary>
    ImagePath,

    /// <summary>A suite test id.</summary>
    TestId,

    /// <summary>A suite section name.</summary>
    Section,

    /// <summary>Column widths.</summary>
    Widths,

    /// <summary>The name of a shared text (RPT.07, <see cref="ReportSnippets"/>).</summary>
    Snippet
}

/// <summary>One property of a block type in the block catalogue.</summary>
public sealed record PropertyDescription(
    string Name,
    string Label,
    PropertyKind Kind,
    JsonNode? Default,
    double? Min = null,
    double? Max = null,
    IReadOnlyList<string>? Choices = null);

/// <summary>One block type in the block catalogue: label, icon, where it may go and its properties.</summary>
public sealed record BlockDescription(
    string Type,
    string Label,
    string Icon,
    BlockPlacement Placement,
    IReadOnlyList<PropertyDescription> Properties);

/// <summary>The block catalogue: every block type a test report template may use. The entries are added in BlockCatalogue.Entries.cs.</summary>
public static partial class BlockCatalogue
{
    private static readonly Lazy<IReadOnlyList<BlockDescription>> Described = new(() =>
    {
        var list = new List<BlockDescription>();
        AddEntries(list);
        return list;
    });

    /// <summary>Every block description, in catalogue order.</summary>
    public static IReadOnlyList<BlockDescription> All => Described.Value;

    /// <summary>The description of a block type, or null when the type is unknown.</summary>
    public static BlockDescription? Find(string type) =>
        All.FirstOrDefault(d => string.Equals(d.Type, type, StringComparison.Ordinal));

    /// <summary>How many levels of columns a template may nest.</summary>
    public const int MaxColumnLevels = 2;

    /// <summary>The problem for columns nested deeper than <see cref="MaxColumnLevels"/> (no full stop; the editor adds one).</summary>
    public const string NestedColumnsProblem = "Columns can't be nested more than two levels deep";

    /// <summary>
    /// The one placement rule of the editor and the validator: null when a block of this type may stand in the region
    /// ("header", "body" or "footer"; see <see cref="BlockTarget"/>), inside a column when <paramref name="inColumn"/>;
    /// otherwise the reason, such as "An info panel block can't be placed in the header" (no full stop; the editor adds one).
    /// </summary>
    public static string? PlacementProblem(BlockDescription d, string region, bool inColumn)
    {
        var name = d.Label.ToLowerInvariant();
        var article = "aeiou".Contains(name.FirstOrDefault()) ? "An" : "A";
        var needed = region switch
        {
            BlockTarget.Header => BlockPlacement.Header,
            BlockTarget.Footer => BlockPlacement.Footer,
            _ => BlockPlacement.Body
        };
        if (!d.Placement.HasFlag(needed))
        {
            var where = region is BlockTarget.Header or BlockTarget.Footer ? "the " + region : "the body";
            return $"{article} {name} block can't be placed in {where}";
        }

        return inColumn && !d.Placement.HasFlag(BlockPlacement.Column) ? $"{article} {name} block can't be placed in a column" : null;
    }

    static partial void AddEntries(List<BlockDescription> entries);

    /// <summary>
    /// True for a property the properties pane does not show: one the app sets itself, such as the text a published Shared Text
    /// block keeps (<see cref="ReportSnippets.FrozenTextProperty"/>, RPT.07).
    /// </summary>
    public static bool IsHidden(PropertyDescription property) => property.Name == ReportSnippets.FrozenTextProperty && property.Label == FrozenTextLabel;

    /// <summary>The label of the hidden frozen-text property of the Shared Text block.</summary>
    internal const string FrozenTextLabel = "Text as published";
}
