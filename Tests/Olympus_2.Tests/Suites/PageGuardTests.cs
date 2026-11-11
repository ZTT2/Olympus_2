using Olympus_2.Models.Testing.Suites;
using Xunit;
namespace Olympus_2.Tests.Suites;
public class PageGuardTests
{
    [Fact] public void A_test_that_owns_a_page_uses_pages()
    {
        var d = new SuiteDefinition { Pages = { new SuitePage { Test = "A" } } };
        Assert.True(PageGuard.UsesPages(d, new SuiteTest { Id = "a" }));
    }
    [Fact] public void A_test_whose_formula_reads_a_data_variable_uses_pages() => Assert.True(PageGuard.UsesPages(new(), new() { Formula = "max({DATA.p.t.c})" }));
    [Theory] [InlineData("min")] [InlineData("max")] [InlineData("pass")] [InlineData("when")]
    public void A_test_whose_limit_reads_a_data_variable_uses_pages(string field)
    {
        var t = new SuiteTest { Limits = new() };
        if (field == "min") t.Limits.Min = "{data.p.c}";
        if (field == "max") t.Limits.Max = "{data.p.c}";
        if (field == "pass") t.Limits.Pass = "{data.p.c}";
        if (field == "when") t.When = "{data.p.c}";
        Assert.True(PageGuard.UsesPages(new(), t));
    }
    [Fact] public void A_plain_test_uses_no_pages() => Assert.False(PageGuard.UsesPages(new(), new() { Formula = "{x}" }));
    [Fact] public void OwnedBy_returns_only_the_pages_of_that_test()
    {
        var p = new SuitePage { Test = "a" };
        Assert.Same(p, Assert.Single(PageGuard.OwnedBy(new() { Pages = { p, new() { Test = "b" }, new() } }, "A")));
    }

    [Fact] public void A_test_with_an_applies_condition_uses_the_copy_guard() => Assert.True(PageGuard.UsesPages(new(),new() { Applies = "1 = 1" }));
}
