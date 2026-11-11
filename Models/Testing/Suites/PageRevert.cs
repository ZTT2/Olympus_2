using System;
using System.Linq;
namespace Olympus_2.Models.Testing.Suites;
public sealed record PageItemPath(string Page, string? Table = null, string? Item = null);
public static class PageRevert
{
    public static SuitePage Drop(SuitePage edited, SuitePage basePage, PageItemPath path)
    {
        if (path.Table is null && path.Item is null) return TestPageCopier.Clone(basePage);
        var copy = TestPageCopier.Clone(edited);
        if (path.Table is null)
        {
            copy.Cells.RemoveAll(c => c.Id == path.Item);
            if (basePage.Cells.FirstOrDefault(c => c.Id == path.Item) is { } cell) copy.Cells.Insert(Math.Min(basePage.Cells.IndexOf(cell), copy.Cells.Count), TestPageCopier.Clone(cell));
        }
        else if (path.Item is null)
        {
            copy.Tables.RemoveAll(t => t.Id == path.Table);
            if (basePage.Tables.FirstOrDefault(t => t.Id == path.Table) is { } table) copy.Tables.Insert(Math.Min(basePage.Tables.IndexOf(table), copy.Tables.Count), TestPageCopier.Clone(table));
        }
        else if (copy.Tables.FirstOrDefault(t => t.Id == path.Table) is { } table)
        {
            table.Columns.RemoveAll(c => c.Id == path.Item);
            if (basePage.Tables.FirstOrDefault(t => t.Id == path.Table) is { } original && original.Columns.FirstOrDefault(c => c.Id == path.Item) is { } column)
                table.Columns.Insert(Math.Min(original.Columns.IndexOf(column), table.Columns.Count), TestPageCopier.Clone(column));
        }
        return copy;
    }
}
