using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Services.Reporting;

/// <summary>The block renderers by block type.</summary>
public static class BlockRenderers
{
    // Each block renderer file adds its All list to this list.
    private static readonly List<IBlockRenderer> Registered = new();

    /// <summary>Every block renderer, keyed by block type.</summary>
    public static IReadOnlyDictionary<string, IBlockRenderer> ByType { get; } =
        Registered.ToDictionary(r => r.Type);
}
