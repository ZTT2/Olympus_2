using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
namespace Olympus_2.Tests.SuiteFormulas;
public class PageDependencyTests
{
    private static SuitePage P(string a,string b) => new() { Id = "p",Tables = { new() { Id = "t",Columns = { new() { Id = "a",Kind = PageColumn.Calculated,Formula = a },new() { Id = "b",Kind = PageColumn.Calculated,Formula = b } } } } };
    [Theory] [InlineData("{b}")] [InlineData("mean({data.p.t.b})")]
    public void A_column_reading_another_column_depends_on_it(string formula)
    {
        var g = SuiteDependencyGraph.Build(Array.Empty<SuiteTest>(),new[] { P(formula,"1") }).PageGraph!; Assert.Equal(new[] { "p.t.b" },g.DependsOn("p.t.a")); Assert.Equal(new[] { "p.t.b","p.t.a" },g.Order);
    }
    [Fact] public void A_cycle_through_two_columns_is_found_with_its_path() => Assert.Equal(new[] { "p.t.a","p.t.b","p.t.a" },Assert.Single(SuiteDependencyGraph.Build(Array.Empty<SuiteTest>(),new[] { P("{b}","{a}") }).PageGraph!.Cycles));
    [Fact] public void A_column_reading_its_own_list_is_a_cycle() => Assert.Single(SuiteDependencyGraph.Build(Array.Empty<SuiteTest>(),new[] { P("mean({data.p.t.a})","1") }).PageGraph!.Cycles);
    [Fact] public void A_test_reading_a_page_item_has_a_page_edge()
    {
        var tests = new[] { new SuiteTest { Id = "test",Formula = "mean({data.p.t.b})" } }; var g = SuiteDependencyGraph.Build(tests,new[] { P("1","2") }); Assert.Equal(new[] { "p" },g.PagesReadBy("test")); Assert.Equal(SuiteDependencyGraph.Build(tests).Order,g.Order);
    }

    [Fact] public void PagesReadBy_follows_calculated_page_dependencies()
    {
        var p = new SuitePage { Id = "p",Cells = { new() { Id = "c",Kind = PageColumn.Calculated,Formula = "{data.other.x}" } } };
        var other = new SuitePage { Id = "other",Cells = { new() { Id = "x" } } };
        var graph = SuiteDependencyGraph.Build(new[] { new SuiteTest { Id = "a",Formula = "{data.p.c}" } },new[] { p,other }); Assert.Equal(new[] { "p","other" },graph.PagesReadBy("a"));
    }
}
