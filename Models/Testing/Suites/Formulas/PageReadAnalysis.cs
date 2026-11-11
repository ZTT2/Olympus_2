using System;
using System.Collections.Generic;
using System.Linq;
namespace Olympus_2.Models.Testing.Suites.Formulas;

/// <summary>The transitive value reads and row references of the tests, before unit conditions.</summary>
public sealed class PageReadAnalysis
{
    public HashSet<string> ValueReads { get; } = new(StringComparer.Ordinal);
    public HashSet<string> RowReferences { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, HashSet<string>> Readers { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, HashSet<string>> PagesByTest { get; } = new(StringComparer.Ordinal);
    public static PageReadAnalysis Analyze(IReadOnlyList<SuitePage> pages, IReadOnlyList<SuiteTest> tests)
    {
        var result = new PageReadAnalysis(); var byPage = pages.GroupBy(p => p.Id).ToDictionary(g => g.Key,g => g.First(),StringComparer.Ordinal);
        foreach (var page in pages) result.Readers[page.Id] = new(StringComparer.Ordinal);
        foreach (var test in tests)
        {
            var pending = new Queue<(SuitePage Page,PageTable? Table,string Formula)>();
            var visited = new HashSet<string>(StringComparer.Ordinal); var usedPages = new HashSet<string>(StringComparer.Ordinal); result.PagesByTest[test.Id] = usedPages;
            void UsePage(string id) { usedPages.Add(id); if (result.Readers.TryGetValue(id,out var readers)) readers.Add(test.Id); }
            void Value(SuitePage page,PageTable? table,string item)
            {
                var id = page.Id+"."+(table is null ? "" : table.Id+".")+item; result.ValueReads.Add(id); UsePage(page.Id);
                if (!visited.Add(id)) return;
                var column = table?.Columns.FirstOrDefault(c => c.Id == item); var cell = table is null ? page.Cells.FirstOrDefault(c => c.Id == item) : null;
                var formula = column?.Kind == PageColumn.Calculated ? column.Formula : cell?.Kind == PageColumn.Calculated ? cell.Formula : null;
                if (formula is not null) pending.Enqueue((page,table,formula));
            }
            void Read(Expr root)
            {
                foreach (var r in FormulaWalker.DataReferences(root))
                {
                    UsePage(r.Page);
                    if (!byPage.TryGetValue(r.Page,out var page)) continue;
                    if (r.Table is null) { if (!r.RowReference) Value(page,null,r.Item); continue; }
                    var table = page.Tables.FirstOrDefault(t => t.Id == r.Table); if (table is null) continue;
                    if (r.RowReference || r.IsRows) { result.RowReferences.Add(page.Id+"."+table.Id+"."+r.Item); continue; }
                    if (r.IsRow)
                        foreach (var stat in table.StatColumns ?? table.Columns.Where(c => c.Kind == PageColumn.Reading).Select(c => c.Id).ToList()) Value(page,table,stat);
                    else Value(page,table,r.Item);
                }
            }
            foreach (var text in new[] { test.Formula,test.Limits?.Min,test.Limits?.Max,test.Limits?.Pass,test.Applies })
                if (FormulaParser.Parse(text).Root is { } root) Read(root);
            while (pending.Count > 0)
            {
                var (page,table,formula) = pending.Dequeue();
                if (FormulaParser.Parse(formula,false,table is not null).Root is not { } root) continue;
                Read(root);
                if (table is null) continue;
                foreach (var local in FormulaWalker.InputIds(root)) if (table.Columns.Any(c => c.Id == local)) Value(page,table,local);
                foreach (var row in FormulaWalker.RowReferences(root))
                {
                    result.RowReferences.Add(page.Id+"."+table.Id);
                    if (row.Property is "n" or "count") continue;
                    foreach (var stat in table.StatColumns ?? table.Columns.Where(c => c.Kind == PageColumn.Reading).Select(c => c.Id).ToList()) Value(page,table,stat);
                }
            }
        }
        return result;
    }
}
