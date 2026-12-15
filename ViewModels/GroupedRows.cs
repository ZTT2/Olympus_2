using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Controls;

namespace Olympus_2.ViewModels;

/// <summary>A grouped list's row seen without its item type: Copy, Print and the column filters (Controls/ListTools) skip header rows.</summary>
public interface IGroupRow
{
    bool IsHeader { get; }
}

/// <summary>
/// A row of a grouped list: a group header (no <see cref="Item"/>, its rows in <see cref="Children"/>) or one
/// item. A header's <see cref="Label"/> carries the number of items under it, e.g. "MRI (6)".
/// </summary>
public sealed class GroupRow<T> : IGroupRow where T : class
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

    /// <summary>A header's extra words after its count ("2 overdue"); null for none. Set before the rows are shown.</summary>
    public string? Note { get; set; }

    /// <summary>What the first column shows: "MRI (6)" ("MRI (6) · 2 overdue" with a note) for a header, the item's own text otherwise.</summary>
    public string Label => IsHeader ? $"{_label} ({Count})" + (string.IsNullOrEmpty(Note) ? string.Empty : $" · {Note}") : _label;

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

    /// <summary>Where every item row is in the tree, in display order (headers left out).</summary>
    public static IEnumerable<IndexPath> ItemPaths<T>(IReadOnlyList<GroupRow<T>> rows) where T : class => ItemPaths(rows, []);

    private static IEnumerable<IndexPath> ItemPaths<T>(IReadOnlyList<GroupRow<T>> rows, int[] parent) where T : class
    {
        for (var i = 0; i < rows.Count; i++)
        {
            int[] path = [.. parent, i];
            if (rows[i].IsHeader)
                foreach (var inner in ItemPaths(rows[i].Children, path)) yield return inner;
            else yield return new IndexPath(path);
        }
    }

    /// <summary>
    /// Selects every item row of a grouped grid, in every group (shared block #4, bulk selection: "Select all N shown" acts on the
    /// whole filtered result, not only the rows in view). Group headers are not selected. Returns the number of items selected.
    /// </summary>
    public static int SelectAll<T>(HierarchicalTreeDataGridSource<GroupRow<T>> source, IReadOnlyList<GroupRow<T>> rows) where T : class
    {
        if (source.RowSelection is not { } selection) return 0;
        var count = 0;
        selection.BeginBatchUpdate();
        try
        {
            foreach (var path in ItemPaths(rows))
            {
                for (var depth = 1; depth < path.Count; depth++) source.Expand(new IndexPath(path.Take(depth).ToArray()));
                selection.Select(path);
                count++;
            }
        }
        finally
        {
            selection.EndBatchUpdate();
        }
        return count;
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
