using System.Linq;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

// Where keyboard moves (and Send to reading's move to the next cell) go on an input page.
public partial class InputPageViewModel
{
    /// <summary>True when <paramref name="cell"/> is one of this page's cells as shown now.</summary>
    public bool Owns(PageCellViewModel cell) => _cells.TryGetValue(cell.Key, out var own) && ReferenceEquals(own, cell);

    /// <summary>The page's shape for <see cref="PageNavigation.Move"/>: its tables' rows and entry columns, then its entry cells.</summary>
    internal PageNavigationShape NavigationShape()
    {
        var values = ToKeys();
        return new PageNavigationShape(Tables.Select(t => new PageNavigationTable(t.Definition.Rows.Mode == PageRows.Open,
                t.Rows.Count, PageRowRule.MaxRows(t.Definition),
                PageRowRule.HighestStoredPosition(values, Definition.Id, t.Definition),
                t.Definition.Columns.Select((c, i) => (c, i)).Where(p => p.c.Kind != PageColumn.Calculated).Select(p => p.i + 1).ToArray())).ToArray(),
            Cells.Select((c, i) => (c, i)).Where(p => !p.c.IsCalculated).Select(p => p.i + 1).ToArray());
    }

    /// <summary>The cell at a navigation position (one-based row and column; table -1 for a page cell).</summary>
    internal PageCellViewModel CellAt(PagePosition position) => position.Table < 0
        ? Cells[position.Column - 1]
        : Tables[position.Table].Rows[position.Row - 1].Cells[position.Column - 1];

    /// <summary>Where <paramref name="cell"/> is, as a navigation position; null when it is not on this page.</summary>
    internal PagePosition? PositionOf(PageCellViewModel cell)
    {
        if (!Owns(cell) || !PageKeys.TryParse(cell.Key, out var key)) return null;
        if (key.Table is null)
        {
            var index = Cells.ToList().IndexOf(cell);
            return index < 0 ? null : new PagePosition(-1, 1, index + 1);
        }
        var table = Definition.Tables.FindIndex(t => t.Id == key.Table);
        if (table < 0 || key.Row is not { } row) return null;
        var column = Definition.Tables[table].Columns.FindIndex(c => c.Id == key.Column);
        return column < 0 ? null : new PagePosition(table, row, column + 1);
    }

    /// <summary>
    /// The reading cell Enter moves to from <paramref name="cell"/> (down its column, then the next table or cell), skipping
    /// choice and text cells; null when Enter would leave the page or stay put.
    /// </summary>
    internal PageCellViewModel? NextReadingCell(PageCellViewModel cell)
    {
        var position = PositionOf(cell);
        var shape = NavigationShape();
        for (var guard = 0; position is not null && guard < 10_000; guard++)
        {
            position = PageNavigation.Move(shape, position, PageMove.Enter).Target;
            if (position is null) return null;
            var next = CellAt(position);
            if (next.IsReading && !next.IsReadOnly) return next;
        }
        return null;
    }
}
