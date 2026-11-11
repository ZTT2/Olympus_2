using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
namespace Olympus_2.Tests.SuiteFormulas;
public class PageContextTests
{
    [Fact] public void PageContext_lists_tables_columns_and_cells()
    {
        var pages = PageContext.From(new[] { new SuitePage { Id = "p",Test = "a",Tables = { new() { Id = "t",Rows = new() { Labels = new() { "A","B" } },Columns = { new() { Id = "x",Label = "Reading" } } } },Cells = { new() { Id = "c" } } } });
        Assert.Equal("a",pages["p"].Test); Assert.Equal(2,pages["p"].Tables["t"].RowCount); Assert.Equal("Reading",pages["p"].Tables["t"].Columns["x"].Label); Assert.Single(pages["p"].Cells);
    }
    [Theory] [InlineData("1 = 2",true)] [InlineData("1 != 2",true)] [InlineData("1 + (2 = 3)",false)] [InlineData("1 < 2",false)]
    public void IsYesNo_is_true_only_for_a_whole_formula_comparison(string formula, bool expected)
    {
        var p = new SuitePage { Id = "p",Cells = { new() { Id = "c",Kind = PageColumn.Calculated,Formula = formula } } }; Assert.Equal(expected,PageContext.From(new[] { p })["p"].Cells["c"].IsYesNo);
    }
}
