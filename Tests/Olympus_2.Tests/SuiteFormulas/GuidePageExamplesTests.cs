using System.Text.RegularExpressions;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Tests.Suites;
namespace Olympus_2.Tests.SuiteFormulas;
public class GuidePageExamplesTests
{
    private static string[] Examples() => FormulaGuide.Examples.Where(f => f.Contains("{data.") || f.Contains("{row.")).ToArray();
    private static FormulaScope Scope(SuiteDefinition d, PageEntries? entries = null)
    {
        var pages = FilledPageExample.Slots(d,entries); PageEvaluator.Evaluate(pages,d.Tests,d.Constants); var s = new FormulaScope(); foreach (var p in pages) s.Pages[p.Key] = p.Value; return s;
    }
    [Fact] public void Every_page_example_in_the_guide_evaluates_to_the_value_the_guide_states()
    {
        var expected = new Dictionary<string,double> { ["max({data.kvpRun.exposures.abserr})"] = 0,["{data.kvpRun.temp}"] = 21,["{data.kvpRun.exposures.kv1.1}"] = 60.5,["{data.kvpRun.exposures.kv1.2}"] = 80.5,["mean({data.kvpRun.exposures.kv1})"] = 90.5,["cases(1 \"if\" {data.kvpRun.exposures.filter.1} = \"None\", 2 \"otherwise\")"] = 1,["{row.mean}"] = 60 };
        var d = PageFixtures.Definition(); var s = Scope(d); s.Row = new(s.Pages["kvpRun"],s.Pages["kvpRun"].Tables["exposures"],1);
        foreach (var example in Examples())
        {
            var r = FormulaEvaluator.Evaluate(example,s); Assert.True(r.Ok,r.Error?.ToString());
            if (example.Contains("!=")) Assert.False(r.Value!.Value.Boolean); else Assert.Equal(expected[example],r.Number);
            var escaped = Regex.Escape(example); Assert.Matches(escaped+@"\s*```\s*Value: `"+(example.Contains("!=") ? "false" : expected[example].ToString(System.Globalization.CultureInfo.InvariantCulture))+"`",FormulaGuide.Markdown);
        }
    }
    [Theory] [InlineData("E314","{data.kvpRun.temp}")] [InlineData("E315","{data.kvpRun.exposures.kv1.1}")] [InlineData("E316","mean({data.kvpRun.exposures.kv1})")] [InlineData("E317","max({data.kvpRun.exposures.abserr})")] [InlineData("E318","{data.kvpRun.exposures.kv1.2}")] [InlineData("E319","cases(1 \"if\" {data.kvpRun.exposures.filter.1} = \"None\", 2 \"otherwise\")")]
    public void Every_E314_to_E319_row_of_the_guide_table_is_raised_by_its_example(string code,string example)
    {
        Assert.Contains(example,Examples()); var d = PageFixtures.Definition(); var e = FilledPageExample.Entries();
        if (code == "E314") e.Cells.Clear();
        if (code == "E315") e.Values.Remove(("exposures","kv1",1));
        if (code == "E316") e = new();
        if (code == "E317") e.TableCell("exposures","set",1,"0");
        if (code == "E318") foreach (var k in e.Values.Keys.Where(k => k.Row == 2).ToList()) e.Values.Remove(k);
        if (code == "E319") d.Pages[0].Tables[0].Columns.First(c => c.Id == "filter").Defaults = null;
        Assert.Equal(code,FormulaEvaluator.Evaluate(example,Scope(d,e)).Error!.Code); Assert.Contains("| "+code+" |",FormulaGuide.Markdown);
    }
    [Fact] public void The_E320_row_is_raised_by_its_applies_example()
    {
        var formula = Assert.Single(Examples(),f => f.Contains("!=")); var d = PageFixtures.Definition(); d.Tests[0].Applies = formula;
        var r = SuiteTestEvaluator.Evaluate(d.Tests[0],new Dictionary<string,string?>(),d.Constants,pages:FilledPageExample.Slots(d)); Assert.Equal("E320",r.Error!.Code); Assert.Contains("| E320 |",FormulaGuide.Markdown);
    }
    [Fact] public void The_guide_has_an_Input_pages_section_with_at_least_five_examples()
    {
        Assert.Contains("### 2.6 Input pages",FormulaGuide.Markdown); Assert.True(Examples().Length >= 5);
    }
}
