using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Lists;

/// <summary>One value of a column with how many rows have it, as the column filter lists it (QOL Q53).</summary>
public sealed record ColumnValueCount(string Value, int Count)
{
    /// <summary>What an empty cell is called in the list of values.</summary>
    public const string BlankLabel = "(Blank)";

    public string Label => Value.Length == 0 ? BlankLabel : Value;
}

/// <summary>
/// The column filters of a list (QOL Q53): for each filtered column, the values that stay. A row stays when, for every filtered column,
/// its text is one of the kept values. Keys are the columns' header texts.
/// </summary>
public sealed class ColumnFilters
{
    private readonly Dictionary<string, HashSet<string>> _kept = new(StringComparer.Ordinal);

    public bool IsActive => _kept.Count > 0;

    public bool Has(string column) => _kept.ContainsKey(column);

    public IReadOnlyCollection<string> Columns => _kept.Keys;

    public event EventHandler? Changed;

    /// <summary>The kept values of a column, or null when it is not filtered.</summary>
    public IReadOnlySet<string>? KeptValues(string column) => _kept.TryGetValue(column, out var set) ? set : null;

    /// <summary>
    /// Keeps only <paramref name="kept"/> in <paramref name="column"/>. Keeping every one of <paramref name="allValues"/> removes the
    /// filter (nothing is hidden).
    /// </summary>
    public void Set(string column, IEnumerable<string> kept, IReadOnlyCollection<string> allValues)
    {
        var set = new HashSet<string>(kept, StringComparer.Ordinal);
        if (allValues.All(set.Contains)) _kept.Remove(column);
        else _kept[column] = set;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Clear(string column)
    {
        if (_kept.Remove(column)) Changed?.Invoke(this, EventArgs.Empty);
    }

    public void ClearAll()
    {
        if (_kept.Count == 0) return;
        _kept.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>True when a row with these <paramref name="cellOf"/> texts stays.</summary>
    public bool Keeps(Func<string, string> cellOf)
    {
        foreach (var (column, kept) in _kept)
            if (!kept.Contains(cellOf(column)))
                return false;
        return true;
    }

    /// <summary>The values of a column with their counts, in A to Z order (numbers by size), blank last.</summary>
    public static IReadOnlyList<ColumnValueCount> Count(IEnumerable<string> cells)
    {
        var counts = cells.GroupBy(c => c ?? string.Empty, StringComparer.Ordinal).Select(g => new ColumnValueCount(g.Key, g.Count()));
        return counts.OrderBy(c => c.Value.Length == 0 ? 1 : 0)
            .ThenBy(c => ListStatistics.TryParse(c.Value, out var n) ? n : double.MaxValue)
            .ThenBy(c => c.Value, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>"Status: Overdue, Due soon" for each filtered column, for a printed list's heading.</summary>
    public IReadOnlyList<string> Describe(IReadOnlyDictionary<string, IReadOnlyList<string>> orderedValues) =>
        _kept.Select(p => $"{p.Key}: " + string.Join(", ", (orderedValues.TryGetValue(p.Key, out var order) ? order.Where(p.Value.Contains) : p.Value)
            .Select(v => v.Length == 0 ? ColumnValueCount.BlankLabel : v))).ToList();
}
