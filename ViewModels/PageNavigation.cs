using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.ViewModels;

public sealed record PageNavigationTable(bool Open, int RowCount, int MaxRows, int HighestStoredPosition, IReadOnlyList<int> EntryColumns);
public sealed record PageNavigationShape(IReadOnlyList<PageNavigationTable> Tables, IReadOnlyList<int> PageCells);
public sealed record PagePosition(int Table, int Row, int Column); // Table = -1 for a page cell.
public enum PageMove { Tab, BackTab, Enter, BackEnter, Up, Down, NewRow }
public sealed record PageNavigationResult(PagePosition? Target = null, bool RowLimit = false, bool NextInput = false, bool PreviousInput = false)
{
    public bool Stay => Target is null && !NextInput && !PreviousInput;
}

/// <summary>Pure keyboard targets, with one-based row and physical column positions.</summary>
public static class PageNavigation
{
    public static PageNavigationResult Move(PageNavigationShape shape, PagePosition current, PageMove move)
    {
        var order = new List<PagePosition>();
        for (var t = 0; t < shape.Tables.Count; t++)
            for (var r = 1; r <= shape.Tables[t].RowCount; r++)
                foreach (var c in shape.Tables[t].EntryColumns) order.Add(new(t, r, c));
        order.AddRange(shape.PageCells.Select(c => new PagePosition(-1, 1, c)));
        var index = order.IndexOf(current);
        if (index < 0) return new();
        var backwards = move is PageMove.BackTab or PageMove.BackEnter or PageMove.Up;
        if (move == PageMove.NewRow)
        {
            if (current.Table < 0 || !shape.Tables[current.Table].Open) return new();
            var table = shape.Tables[current.Table];
            var row = table.HighestStoredPosition + 1;
            if (row > table.MaxRows) return new(RowLimit: true);
            // With no stored value, Ctrl+Enter targets row 1, including from later start rows.
            return table.HighestStoredPosition == 0 || row > current.Row ? new(new(current.Table, row, current.Column)) : new();
        }
        if (move is PageMove.Tab or PageMove.BackTab || current.Table < 0)
        {
            var next = index + (backwards ? -1 : 1);
            return next < 0 ? new(PreviousInput: true) : next >= order.Count ? new(NextInput: true) : new(order[next]);
        }
        var definition = shape.Tables[current.Table];
        var target = current.Row + (backwards ? -1 : 1);
        if (target < 1) return new();
        if (target <= definition.RowCount) return new(current with { Row = target });
        if (definition.Open) return new(RowLimit: move == PageMove.Enter && definition.RowCount == definition.MaxRows);
        if (move == PageMove.Down) return new();
        var following = order.Skip(index + 1).FirstOrDefault(p => p.Table != current.Table);
        return following is null ? new(NextInput: true) : new(following);
    }
}
