using Olympus_2.Models.Testing.Suites;
using Xunit;
namespace Olympus_2.Tests.Suites;
public class PageGuardTests
{
    [Fact] public void OwnedBy_returns_only_the_pages_of_that_test()
    {
        var p = new SuitePage { Test = "a" };
        Assert.Same(p, Assert.Single(PageGuard.OwnedBy(new() { Pages = { p, new() { Test = "b" }, new() } }, "A")));
    }
}
