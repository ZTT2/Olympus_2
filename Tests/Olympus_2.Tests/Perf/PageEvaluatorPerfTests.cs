using System.Diagnostics;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
namespace Olympus_2.Tests.Perf;
public class PageEvaluatorPerfTests
{
    [Fact] public void A_page_of_10_tables_of_100_by_20_evaluates_within_the_budget()
    {
        var p = new SuitePage { Id = "p" }; var entries = new PageEntries(); var tests = new List<SuiteTest>();
        for (var t=0;t<10;t++)
        {
            var id = "t"+t; var table = new PageTable { Id = id,Rows = new() { Mode = PageRows.Open,MaxRows = 100 },Columns = { new() { Id = "x" } } };
            for (var c=1;c<20;c++) { table.Columns.Add(new() { Id = "c"+c,Kind = PageColumn.Calculated,Formula = "{x}*2" }); tests.Add(new() { Id = id+"c"+c,Formula = "mean({data.p."+id+".c"+c+"})" }); }
            for (var r=1;r<=100;r++) entries.TableCell(id,"x",r,r.ToString(System.Globalization.CultureInfo.InvariantCulture)); p.Tables.Add(table);
        }
        var watch = Stopwatch.StartNew(); var slots = PageSlots.From(p,entries); PageEvaluator.Evaluate(slots,tests); watch.Stop(); Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5),watch.Elapsed.ToString()); Assert.Equal(200,slots.Tables["t9"].Cell("c19",100).Value!.Value.Number);
    }
}
