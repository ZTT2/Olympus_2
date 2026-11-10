using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Controls;

namespace Olympus_2.ViewModels;

/// <summary>
/// A row of a grouped list: a group header (no <see cref="Item"/>, its rows in <see cref="Children"/>) or one
/// item. A header's <see cref="Label"/> carries the number of items under it, e.g. "MRI (6)".
/// </summary>
public sealed class GroupRow<T> where T : class
{
    private readonly string _label;

    /// <summary>An item row.</summary>
    public GroupRow(T item, string label)
    {
        Item = item;
        _label = label;
    }

    /// <summary>A group header row.</summary>
    public GroupRow(string header, IEnumerable<GroupRow<T>> children)
    {
        _label = header;
        foreach (var child in children) Children.Add(child);
    }

    public T? Item { get; }
    public bool IsHeader => Item is null;
    public ObservableCollection<GroupRow<T>> Children { get; } = new();

    /// <summary>The group's name without the count ("MRI"); empty for an item row.</summary>
    public string Header => IsHeader ? _label : string.Empty;

    /// <summary>The items under this row (itself, for an item row).</summary>
    public int Count => IsHeader ? Children.Sum(c => c.Count) : 1;

    /// <summary>What the first column shows: "MRI (6)" for a header, the item's own text otherwise.</summary>
    public string Label => IsHeader ? $"{_label} ({Count})" : _label;

    /// <summary>A column value of the item; null on a header row. Used by the grid's column expressions.</summary>
    public TValue? Get<TValue>(Func<T, TValue?> value) => Item is null ? default : value(Item);

    public override string ToString() => Label;
}

/// <summary>Builds and searches the rows of a grouped list (glossary: grouped list).</summary>
public static class GroupedRows
{
    /// <summary>The group of items whose grouping value is empty; always listed last.</summary>
    public const string NoValue = "Unspecified";

    /// <summary>
    /// Groups <paramref name="items"/> by <paramref name="key"/> (and, inside each group, by
    /// <paramref name="subKey"/> when given). Groups follow <paramref name="order"/> where it names them, then
    /// the alphabet; items keep the order they came in. Empty groups are not made.
    /// </summary>
    /// <param name="label">The first-column text of an item row.</param>
    public static List<GroupRow<T>> Build<T>(IEnumerable<T> items, Func<T, string?> label, Func<T, string?> key,
        Func<T, string?>? subKey = null, IReadOnlyList<string>? order = null, IReadOnlyList<string>? subOrder = null) where T : class
    {
        return Level(items.ToList(), key, order, group =>
            subKey is null
                ? group.Select(i => new GroupRow<T>(i, label(i) ?? string.Empty))
                : Level(group, subKey, subOrder, sub => sub.Select(i => new GroupRow<T>(i, label(i) ?? string.Empty))));
    }

    private static List<GroupRow<T>> Level<T>(IReadOnlyList<T> items, Func<T, string?> key, IReadOnlyList<string>? order,
        Func<IReadOnlyList<T>, IEnumerable<GroupRow<T>>> children) where T : class
    {
        static string Name(string? value) => string.IsNullOrWhiteSpace(value) ? NoValue : value.Trim();

        int Rank(string name)
        {
            if (name == NoValue) return int.MaxValue;
            if (order is null) return 0;
            for (var i = 0; i < order.Count; i++)
                if (string.Equals(order[i], name, StringComparison.OrdinalIgnoreCase)) return i;
            return order.Count;
        }

        return items.GroupBy(i => Name(key(i)), StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => Rank(g.Key))
            .ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new GroupRow<T>(g.Key, children(g.ToList())))
            .ToList();
    }

    /// <summary>Every item under <paramref name="rows"/>, in display order.</summary>
    public static IEnumerable<T> Items<T>(IEnumerable<GroupRow<T>> rows) where T : class =>
        rows.SelectMany(r => r.Item is { } item ? new[] { item } : Items(r.Children));

    /// <summary>Where the first item matching <paramref name="match"/> is in the tree; null when there is none.</summary>
    public static IndexPath? PathOf<T>(IReadOnlyList<GroupRow<T>> rows, Func<T, bool> match) where T : class
    {
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].Item is { } item)
            {
                if (match(item)) return new IndexPath(i);
            }
            else if (PathOf(rows[i].Children, match) is { } inner)
            {
                return new IndexPath(new[] { i }.Concat(inner).ToArray());
            }
        }
        return null;
    }

    /// <summary>
    /// Selects the first item matching <paramref name="match"/> in a grouped grid (its groups are expanded on the
    /// way); clears the selection when there is none. Returns whether an item was selected.
    /// </summary>
    public static bool Select<T>(HierarchicalTreeDataGridSource<GroupRow<T>> source, IReadOnlyList<GroupRow<T>> rows, Func<T, bool> match)
        where T : class
    {
        if (PathOf(rows, match) is not { } path)
        {
            source.RowSelection?.Clear();
            return false;
        }

        for (var depth = 1; depth < path.Count; depth++) source.Expand(new IndexPath(path.Take(depth).ToArray()));
        source.RowSelection!.SelectedIndex = path;
        return true;
    }
}
