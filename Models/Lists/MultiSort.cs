using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace Olympus_2.Models.Lists;

/// <summary>
/// The sort levels of a list (QOL Q52): a plain click on a header sorts by that one column; Shift+click adds the column as the next
/// level (or turns its direction round when it is already a level). Keys are the columns' header texts.
/// </summary>
public sealed class MultiSort
{
    private readonly List<(string Key, ListSortDirection Direction)> _levels = [];

    public IReadOnlyList<(string Key, ListSortDirection Direction)> Levels => _levels;

    public bool IsEmpty => _levels.Count == 0;

    /// <summary>A plain click's result: one level.</summary>
    public void Reset(string key, ListSortDirection direction)
    {
        _levels.Clear();
        _levels.Add((key, direction));
    }

    public void Clear() => _levels.Clear();

    /// <summary>Shift+click: adds <paramref name="key"/> as the next level (A to Z), or flips its direction when it is a level already.</summary>
    public void Add(string key)
    {
        var at = _levels.FindIndex(l => l.Key == key);
        if (at >= 0)
            _levels[at] = (key, _levels[at].Direction == ListSortDirection.Ascending ? ListSortDirection.Descending : ListSortDirection.Ascending);
        else _levels.Add((key, ListSortDirection.Ascending));
    }

    /// <summary>The level number (1, 2, …) of <paramref name="key"/>, or 0 when it is not a level.</summary>
    public int NumberOf(string key) => _levels.FindIndex(l => l.Key == key) + 1;

    /// <summary>
    /// One comparison from the levels: the first level decides, a tie goes to the next. <paramref name="comparisonOf"/> gives a column's
    /// comparison for a direction (null: the column cannot be sorted and is skipped).
    /// </summary>
    public Comparison<T> Comparison<T>(Func<string, ListSortDirection, Comparison<T>?> comparisonOf)
    {
        var steps = _levels.Select(l => comparisonOf(l.Key, l.Direction)).OfType<Comparison<T>>().ToList();
        return (a, b) =>
        {
            foreach (var step in steps)
                if (step(a, b) is var result and not 0)
                    return result;
            return 0;
        };
    }

    public IReadOnlyList<ListSortLevel> ToLevels() => _levels.Select(l => new ListSortLevel(l.Key, l.Direction == ListSortDirection.Descending)).ToList();
}
