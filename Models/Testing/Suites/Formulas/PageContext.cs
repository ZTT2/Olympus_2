using System;
using System.Collections.Generic;
using System.Linq;
namespace Olympus_2.Models.Testing.Suites.Formulas;

public sealed record PageItemContext(string Id, string Label, string Kind, IReadOnlyList<string> Items, bool IsYesNo, string? Symbol)
{
    /// <summary>True for a calculated item whose formula gives text (<see cref="PageEvaluator.IsText"/>): shown and printed only, never read.</summary>
    public bool IsText { get; init; }
}
public sealed record PageTableContext(string PageId, string Id, string Label, int RowCount, bool FixedRows, IReadOnlyDictionary<string, PageItemContext> Columns, IReadOnlyList<string> StatColumns)
{
    /// <summary>The cells a jagged row leaves out (schema 6), by column id and row position.</summary>
    public IReadOnlySet<(string Column, int Row)> Missing { get; init; } = new HashSet<(string, int)>();
}
public sealed record PageContext(string Id, string? Test, IReadOnlyDictionary<string, PageTableContext> Tables, IReadOnlyDictionary<string, PageItemContext> Cells)
{
    public static IReadOnlyDictionary<string, PageContext> From(IEnumerable<SuitePage> pages)
    {
        static bool Boolean(string? formula) => PageEvaluator.IsYesNo(formula);
        return pages.GroupBy(p => p.Id,StringComparer.Ordinal).ToDictionary(g => g.Key,g =>
        {
            var p = g.First();
            var tables = p.Tables.GroupBy(t => t.Id,StringComparer.Ordinal).ToDictionary(tg => tg.Key,tg =>
            {
                var t = tg.First();
                var columns = t.Columns.GroupBy(c => c.Id,StringComparer.Ordinal).ToDictionary(cg => cg.Key,cg =>
                {
                    var c = cg.First(); return new PageItemContext(c.Id,c.Label ?? c.Id,c.Kind,c.Items ?? new(),c.Kind == PageColumn.Calculated && Boolean(c.Formula),c.Symbol)
                        { IsText = c.Kind == PageColumn.Calculated && PageEvaluator.IsText(c.Formula) };
                },StringComparer.Ordinal);
                return new PageTableContext(p.Id,t.Id,t.Label ?? t.Id,PageRowRule.MaxRows(t),t.Rows.Mode == PageRows.Fixed,columns,t.StatColumns ?? t.Columns.Where(c => c.Kind == PageColumn.Reading).Select(c => c.Id).ToList())
                    { Missing = t.Columns.SelectMany(c => Enumerable.Range(1,PageRowRule.MaxRows(t)).Where(r => !PageGrid.HasCell(t,c,r)).Select(r => (c.Id,r))).ToHashSet() };
            },StringComparer.Ordinal);
            var cells = p.Cells.GroupBy(c => c.Id,StringComparer.Ordinal).ToDictionary(cg => cg.Key,cg =>
            {
                var c = cg.First();
                return new PageItemContext(c.Id,c.Label ?? c.Id,c.Kind,Array.Empty<string>(),c.Kind == PageColumn.Calculated && Boolean(c.Formula),c.Symbol)
                    { IsText = c.Kind == PageColumn.Calculated && PageEvaluator.IsText(c.Formula) };
            },StringComparer.Ordinal);
            return new PageContext(p.Id,p.Test,tables,cells);
        },StringComparer.Ordinal);
    }
}
