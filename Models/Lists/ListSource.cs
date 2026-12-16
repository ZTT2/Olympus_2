using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Lists;

/// <summary>
/// A list of <typeparamref name="T"/> rows described by its columns (QOL Q3, Q54): the headers and what a row says in each. A page
/// makes one per list (from the same column definitions as its CSV export) and gives it to <c>ListTools.Source</c>.
/// </summary>
public sealed class ListSource<T>(string title, IReadOnlyList<string> headers, Func<IEnumerable<T>> items, Func<T, IEnumerable<string?>> row,
    Func<IReadOnlyList<string>>? filters = null, Func<string?>? sortNote = null) : IListSnapshotSource
{
    public ListSnapshot? SnapshotList(IReadOnlyList<object> selected)
    {
        var chosen = selected.OfType<T>().ToList();
        var rows = (chosen.Count > 0 ? chosen : items().ToList()).Select(item => row(item).Select(c => c ?? string.Empty).ToList());
        var list = ListSnapshot.Of(title, headers, rows);
        return new ListSnapshot(list.Title, list.Headers, list.Rows) { Filters = filters?.Invoke() ?? [], NamesFilters = filters is not null, SortNote = sortNote?.Invoke() };
    }
}
