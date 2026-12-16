using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Lists;

/// <summary>One level of a list's sort: the column's header and the direction (QOL Q52).</summary>
public sealed record ListSortLevel(string Column, bool Descending)
{
    /// <summary>"Site (A to Z)" or "Next due (Z to A)".</summary>
    public override string ToString() => $"{Column} ({(Descending ? "Z to A" : "A to Z")})";
}

/// <summary>
/// What a list shows now, as plain text: its title, its filters in words, its sort levels, its column headers and its rows as text
/// values (QOL Q3 Copy, Q54 Print, Q53 column filters and Q4 statistics all read this one description). A list gives it from its
/// grid (<c>Controls/ListTools</c>) or, for a list that is not a grid, from its own column definitions.
/// </summary>
public sealed class ListSnapshot
{
    public ListSnapshot(string title, IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        Title = string.IsNullOrWhiteSpace(title) ? "List" : title.Trim();
        Headers = headers;
        Rows = rows;
    }

    /// <summary>The list's name ("Units", "Follow-ups").</summary>
    public string Title { get; }

    public IReadOnlyList<string> Headers { get; }

    /// <summary>One entry per row, one cell per header, in the order shown.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Rows { get; }

    /// <summary>The filters in words, one each ("Search: MRI", "Status: Overdue"); empty when the list is not filtered.</summary>
    public IReadOnlyList<string> Filters { get; init; } = [];

    /// <summary>
    /// True when <see cref="Filters"/> has every filter of the list. A list says so itself: without it the list may be narrower than its words, so
    /// it is never scheduled (a run would hold every site).
    /// </summary>
    public bool NamesFilters { get; init; }

    /// <summary>The sort levels, first level first; empty when the list is in its own order.</summary>
    public IReadOnlyList<ListSortLevel> Sort { get; init; } = [];

    /// <summary>The day the snapshot was made.</summary>
    public DateTime Date { get; init; } = DateTime.Now;

    /// <summary>"Search: MRI; Status: Overdue", or an empty text.</summary>
    public string FilterText => string.Join("; ", Filters);

    /// <summary>A list that sorts by a named choice (not by columns) says it here ("Due date"); it then replaces the levels in <see cref="SortText"/>.</summary>
    public string? SortNote { get; init; }

    /// <summary>"Site (A to Z), then Next due (Z to A)", the named sort, or an empty text.</summary>
    public string SortText => SortNote ?? string.Join(", then ", Sort.Select(s => s.ToString()));

    public bool IsSorted => SortNote is not null || Sort.Count > 0;

    /// <summary>"214 rows" or "1 row".</summary>
    public string RowCountText => Rows.Count.Plural("row");

    /// <summary>True for a column whose every filled cell is a number: it is aligned to the right and kept as a number.</summary>
    public bool IsNumeric(int column)
    {
        var any = false;
        foreach (var row in Rows)
        {
            if (column >= row.Count || string.IsNullOrWhiteSpace(row[column])) continue;
            if (!ListStatistics.TryParse(row[column], out _)) return false;
            any = true;
        }

        return any;
    }

    /// <summary>The same list with only <paramref name="rows"/> (a selection) and the same description.</summary>
    public ListSnapshot WithRows(IReadOnlyList<IReadOnlyList<string>> rows) => new(Title, Headers, rows)
    {
        Filters = Filters, NamesFilters = NamesFilters, Sort = Sort, SortNote = SortNote, Date = Date
    };

    /// <summary>A snapshot from a list's own column definitions (the CSV export's headers and row builder).</summary>
    public static ListSnapshot Of(string title, IEnumerable<string> headers, IEnumerable<IEnumerable<string?>> rows)
    {
        var head = headers.Select(h => h ?? string.Empty).ToList();
        var body = rows.Select(r => (IReadOnlyList<string>)r.Select(c => c ?? string.Empty).ToList()).ToList();
        return new ListSnapshot(title, head, body);
    }

    internal static string Invariant(double value) => value.ToString("R", CultureInfo.InvariantCulture);
}
