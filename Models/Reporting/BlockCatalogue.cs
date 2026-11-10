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
    Widths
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

    static partial void AddEntries(List<BlockDescription> entries);
}
