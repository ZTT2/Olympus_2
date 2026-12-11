using System.Collections.Generic;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>
/// The page JSON schema shared by the page reader, the page-patch merge and the page-patch diff: the keys each page object type
/// takes, its identity keys (which a page layer cannot change), and its keyed collections with their child type and order key.
/// </summary>
internal static class PageSchema
{
    private static readonly string[] CellKeys = { "id", "label", "unit", "kind", "formula", "decimals", "symbol", "demo" };

    private static readonly Dictionary<string, string[]> Keys = new()
    {
        ["page"] = new[] { "id", "name", "test", "tables", "cells" },
        ["table"] = new[] { "id", "label", "rows", "rowLabel", "statColumns", "import", "columns", "cells" },
        ["rows"] = new[] { "mode", "labels", "start", "maxRows" },
        ["import"] = new[] { "columns", "rowHeader", "skipRows", "decimal" },
        ["column"] = new[] { "id", "label", "unit", "kind", "formula", "decimals", "symbol", "items", "defaults", "demo", "inRows" },
        ["tableCell"] = new[] { "id", "row", "column", "label", "unit", "decimals", "source", "value", "tolerance" },
        ["tolerance"] = new[] { "within", "percent", "of", "min", "max" },
        ["cell"] = CellKeys
    };

    private static readonly HashSet<(string Type, string Key)> Identity = new() { ("page", "test"), ("column", "kind"), ("cell", "kind"), ("rows", "mode"), ("tableCell", "row"), ("tableCell", "column") };

    private static readonly Dictionary<(string Type, string Key), (string Child, string Order)> Collections = new()
    {
        [("page", "tables")] = ("table", "tableOrder"),
        [("page", "cells")] = ("cell", "cellOrder"),
        [("table", "columns")] = ("column", "columnOrder"),
        [("table", "cells")] = ("tableCell", "cellOrder")
    };

    private static readonly Dictionary<string, string> OrderCollections = new() { ["tableOrder"] = "tables", ["cellOrder"] = "cells", ["columnOrder"] = "columns" };

    /// <summary>The keys a page object of <paramref name="type"/> takes in a page file; any other type takes the cell keys.</summary>
    public static string[] KeysOf(string type) => Keys.GetValueOrDefault(type) ?? CellKeys;

    /// <summary>True when <paramref name="key"/> is a page patch key for <paramref name="type"/>: its keys plus the order keys of its keyed collections.</summary>
    public static bool IsPatchKey(string type, string key) =>
        System.Array.IndexOf(KeysOf(type), key) >= 0 || OrderCollections.TryGetValue(key, out var collection) && Collections.ContainsKey((type, collection));

    /// <summary>True for an identity key (<c>id</c>, a page's <c>test</c>, a column's or cell's <c>kind</c>, the rows' <c>mode</c>).</summary>
    public static bool IsIdentity(string type, string key) => key == "id" || Identity.Contains((type, key));

    /// <summary>True when <paramref name="key"/> of <paramref name="type"/> is a keyed collection; gives its child type and order key.</summary>
    public static bool IsKeyed(string type, string key, out string child, out string order)
    {
        var found = Collections.TryGetValue((type, key), out var c);
        (child, order) = c;
        return found;
    }

    /// <summary>The keyed collection an order key reorders (<c>tableOrder</c> → <c>tables</c>).</summary>
    public static string CollectionOf(string orderKey) => OrderCollections[orderKey];
}
