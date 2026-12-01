using System.Globalization;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
namespace Olympus_2.Tests.SuiteFormulas;
public class PageEvaluatorTests
{
    internal static SuitePage Page() => new() { Id = "p",Tables = { new() { Id = "t",Rows = new() { Mode = PageRows.Open,MaxRows = 5 },Columns = { new() { Id = "x" },new() { Id = "y",Kind = PageColumn.Calculated,Formula = "{x}/3" },new() { Id = "z",Kind = PageColumn.Calculated,Formula = "{y}*3" },new() { Id = "pick",Kind = PageColumn.Choice,Items = new() { "None","Al" } },new() { Id = "flag",Kind = PageColumn.Calculated,Formula = "{pick} = \"None\"" } } } },Cells = { new() { Id = "unused",Kind = PageColumn.Calculated,Formula = "1/0" } } };
    internal static SuiteTest[] Readers(string formula = "mean({data.p.t.z})") => new[] { new SuiteTest { Id = "a",Formula = formula } };
    [Fact] public void A_calculated_column_is_evaluated_per_used_row()
    {
        var e = new PageEntries(); e.TableCell("t","x",1,"1"); e.TableCell("t","x",3,"2"); var p = PageSlots.From(Page(),e); PageEvaluator.Evaluate(p,Readers()); Assert.Equal(2,p.Tables["t"].UsedRows.Count); Assert.Equal(1,p.Tables["t"].Cell("z",1).Value!.Value.Number); Assert.Equal(2,p.Tables["t"].Cell("z",3).Value!.Value.Number); Assert.Null(p.Cells["unused"].Error); Assert.Null(p.Cells["unused"].Value);
    }
    [Fact] public void An_empty_cell_nothing_reads_is_no_error()
    {
        var p = PageSlots.From(Page(),new()); PageEvaluator.Evaluate(p,Array.Empty<SuiteTest>()); Assert.Null(p.Cells["unused"].Error);
    }
    [Fact] public void A_gap_in_an_open_table_is_E318_by_index_and_fine_by_list()
    {
        var e = new PageEntries(); e.TableCell("t","x",1,"1"); e.TableCell("t","x",3,"3"); var p = PageSlots.From(Page(),e); var s = new FormulaScope(); s.Pages["p"] = p; Assert.Equal(2,FormulaEvaluator.Evaluate("mean({data.p.t.x})",s).Number); Assert.Equal("E318",FormulaEvaluator.Evaluate("{data.p.t.x.2}",s).Error!.Code);
    }
    [Fact] public void A_failed_calculated_cell_is_E317_in_its_reader()
    {
        var d = Page(); d.Tables[0].Columns[1].Formula = "1/0"; var e = new PageEntries(); e.TableCell("t","x",1,"1"); var p = PageSlots.From(d,e); PageEvaluator.Evaluate(p,Readers()); Assert.Equal("E302",p.Tables["t"].Cell("y",1).Error!.Code); Assert.Equal("E317",p.Tables["t"].Cell("z",1).Error!.Code);
    }
    [Fact] public void Typing_the_default_leaves_a_row_not_used()
    {
        var d = Page(); d.Tables[0].Rows = new() { Labels = new() { "A" } }; d.Tables[0].Columns[0].Defaults = new() { System.Text.Json.Nodes.JsonValue.Create(80) }; var e = new PageEntries(); e.TableCell("t","x",1,"80"); e.TableCell("t","pick",1,"Al"); Assert.Empty(PageSlots.From(d,e).Tables["t"].UsedRows);
    }
    [Fact] public void A_choice_pick_does_not_make_a_row_used()
    {
        var e = new PageEntries(); e.TableCell("t","pick",1,"Al"); Assert.Empty(PageSlots.From(Page(),e).Tables["t"].UsedRows);
    }
    [Fact] public void Every_item_calculates_the_items_no_test_reads_for_display()
    {
        var e = new PageEntries(); e.TableCell("t","x",1,"3"); var p = PageSlots.From(Page(),e); PageEvaluator.Evaluate(p,Array.Empty<SuiteTest>(),everyItem: true); Assert.Equal(1,p.Tables["t"].Cell("y",1).Value!.Value.Number); Assert.Equal(3,p.Tables["t"].Cell("z",1).Value!.Value.Number); Assert.Equal("E302",p.Cells["unused"].Error!.Code);
    }
    [Fact] public void Yes_no_columns_calculate_for_display_without_formula_readers()
    {
        var e = new PageEntries(); e.TableCell("t","x",1,"1"); e.TableCell("t","pick",1,"None"); var p = PageSlots.From(Page(),e); PageEvaluator.Evaluate(p,Array.Empty<SuiteTest>()); Assert.True(p.Tables["t"].Cell("flag",1).Value!.Value.Boolean); Assert.Null(p.Tables["t"].Cell("y",1).Value);
    }
    [Fact] public void Stored_point_decimals_are_independent_of_the_dialog_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        try { CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE"); var e = new PageEntries(); e.TableCell("t","x",1,"12.5"); Assert.Equal(12.5,PageSlots.From(Page(),e).Tables["t"].Cell("x",1).Value!.Value.Number); }
        finally { CultureInfo.CurrentCulture = previous; }
    }
    [Fact] public void Choice_defaults_are_read_even_in_an_unused_row()
    {
        var d = Page(); d.Tables[0].Rows = new() { Labels = new() { "A" } }; d.Tables[0].Columns[3].Defaults = new() { System.Text.Json.Nodes.JsonValue.Create("None") }; var p = PageSlots.From(d,new()); var s = new FormulaScope(); s.Pages["p"] = p; Assert.True(FormulaEvaluator.Evaluate("{data.p.t.pick.1} = \"None\"",s).Value!.Value.Boolean); Assert.Empty(p.Tables["t"].UsedRows);
    }
}
