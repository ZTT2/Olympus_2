using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Services.Reporting;

/// <summary>The block renderers by block type.</summary>
public static class BlockRenderers
{
    // Each block renderer file has an All list, joined here: the one place a new block renderer is registered.
    private static readonly List<IBlockRenderer> Registered =
        new[] { Blocks.SimpleBlocks.All, Blocks.PanelBlocks.All, Blocks.SessionBlocks.All, Blocks.TableBlocks.All, Blocks.LayoutBlocks.All, Blocks.DataBlocks.All, Blocks.InsightBlocks.All, Blocks.DocumentBlocks.All }
            .SelectMany(all => all).ToList();

    /// <summary>Every block renderer, keyed by block type.</summary>
    public static IReadOnlyDictionary<string, IBlockRenderer> ByType { get; } =
        Registered.ToDictionary(r => r.Type);
}
