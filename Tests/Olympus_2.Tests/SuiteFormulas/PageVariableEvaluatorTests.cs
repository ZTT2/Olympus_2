using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
namespace Olympus_2.Tests.SuiteFormulas;
internal static class PageFormulaTestData
{
    internal static FormulaScope Scope()
    {
        var definition = new PageTable { Id = "t",Label = "Exposures",Rows = new() { Labels = new() { "A","B","C" } },Columns = { new() { Id = "x",Label = "X" },new() { Id = "y",Label = "Y" },new() { Id = "calc",Kind = PageColumn.Calculated },new() { Id = "pick",Kind = PageColumn.Choice,Items = new() { "None","Al 1 mm" } } } };
        var table = new TableSlots { Definition = definition,RowCount = 3,StatColumns = new[] { "x","y" } }; table.UsedRows.UnionWith(new[] { 1,3 });
        foreach (var row in new[] { 1,2,3 })
        {
            table.Cells[("x",row)] = new() { Label = "X",Value = FormulaValue.Of((double)row) };
            table.Cells[("y",row)] = new() { Label = "Y",Value = FormulaValue.Of(row*2.0) };
            table.Cells[("pick",row)] = new() { Label = "Filter",Kind = PageColumn.Choice,Text = "None",Value = FormulaValue.Of("None") };
            table.Cells[("calc",row)] = new() { Label = "Error",Kind = PageColumn.Calculated,Error = new("E302","Division by zero",0,0) };
        }
        var page = new PageSlots { Definition = new() { Id = "p",Tables = { definition } } }; page.Tables["t"] = table; page.Cells["temp"] = new() { Label = "Temperature",Value = FormulaValue.Of(20.0) };
        var scope = new FormulaScope(); scope.Pages["p"] = page; return scope;
    }
}
public class PageVariableEvaluatorTests
{
    [Fact] public void Cell_index_reads_a_used_row() => Assert.Equal(3,FormulaEvaluator.Evaluate("{data.p.t.x.3}",PageFormulaTestData.Scope()).Number);
    [Fact] public void E316_comes_before_E318_in_a_table_without_used_rows()
    {
        var s = PageFormulaTestData.Scope(); s.Pages["p"].Tables["t"].UsedRows.Clear(); Assert.Equal("E316",FormulaEvaluator.Evaluate("{data.p.t.x.2}",s).Error!.Code);
    }
    [Fact] public void E318_for_an_unused_position_in_a_table_with_used_rows() => Assert.Equal("E318",FormulaEvaluator.Evaluate("{data.p.t.x.2}",PageFormulaTestData.Scope()).Error!.Code);
    [Fact] public void E315_for_an_empty_reading_in_a_used_row()
    {
        var s = PageFormulaTestData.Scope(); s.Pages["p"].Tables["t"].Cell("x",1).Value = null; Assert.Equal("E315",FormulaEvaluator.Evaluate("mean({data.p.t.x})",s).Error!.Code);
    }
    [Fact] public void Count_never_raises_E315_or_E317()
    {
        var s = PageFormulaTestData.Scope(); s.Pages["p"].Tables["t"].Cell("x",1).Value = null;
        Assert.Equal(2,FormulaEvaluator.Evaluate("count({data.p.t.x})",s).Number); Assert.Equal(2,FormulaEvaluator.Evaluate("count({data.p.t.calc})",s).Number); Assert.Equal(2,FormulaEvaluator.Evaluate("{data.p.t.r1.count}",s).Number);
    }
    [Fact] public void Rows_is_the_highest_used_position() => Assert.Equal(3,FormulaEvaluator.Evaluate("{data.p.t.rows}",PageFormulaTestData.Scope()).Number);
    [Theory] [InlineData("mean",1.5)] [InlineData("sum",3.0)] [InlineData("min",1.0)] [InlineData("max",2.0)] [InlineData("range",1.0)] [InlineData("median",1.5)] [InlineData("count",2.0)]
    public void Row_statistics_follow_3_3(string statistic,double value) => Assert.Equal(value,FormulaEvaluator.Evaluate("{data.p.t.r1."+statistic+"}",PageFormulaTestData.Scope()).Number);
    [Fact] public void sd_of_one_value_is_E304()
    {
        var s = PageFormulaTestData.Scope(); var t = new TableSlots { Definition = s.Pages["p"].Tables["t"].Definition,StatColumns = new[] { "x" } }; t.UsedRows.Add(1); t.Cells[("x",1)] = new() { Value = FormulaValue.Of(2.0) }; s.Pages["p"].Tables["t"] = t; Assert.Equal("E304",FormulaEvaluator.Evaluate("{data.p.t.r1.sd}",s).Error!.Code);
    }
    [Fact] public void Choice_cell_equals_a_literal_ignoring_case_and_spaces() => Assert.True(FormulaEvaluator.Evaluate("{data.p.t.pick.2} = \" none \"",PageFormulaTestData.Scope()).Value!.Value.Boolean);
    [Fact] public void Empty_choice_cell_in_a_formula_is_E319()
    {
        var s = PageFormulaTestData.Scope(); s.Pages["p"].Tables["t"].Cells[("pick",1)] = new() { Label = "Filter",Kind = PageColumn.Choice }; Assert.Equal("E319",FormulaEvaluator.Evaluate("{data.p.t.pick.1} = \"None\"",s).Error!.Code);
    }
    [Fact] public void Missing_page_is_E300_not_an_exception() => Assert.Equal("E300",FormulaEvaluator.Evaluate("{data.absent.c}",PageFormulaTestData.Scope()).Error!.Code);

    [Fact] public void Count_of_an_indexed_or_local_calculated_cell_never_reads_its_error()
    {
        var s = PageFormulaTestData.Scope(); var table = s.Pages["p"].Tables["t"];
        table.Cell("x",1).Value = null;
        Assert.Equal(1,FormulaEvaluator.Evaluate("count({data.p.t.x.1})",s).Number);
        Assert.Equal(1,FormulaEvaluator.Evaluate("count({data.p.t.calc.1})",s).Number);
        s.Row = new(s.Pages["p"],table,1);
        Assert.Equal(1,FormulaEvaluator.Evaluate("count({calc})",s).Number);
        Assert.Equal(1,FormulaEvaluator.Evaluate("count({row.mean})",s).Number);
    }
}
