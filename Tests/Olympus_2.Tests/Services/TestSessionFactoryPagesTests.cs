using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Xunit;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Services;

public class TestSessionFactoryPagesTests
{
    internal static ResolvedSuite Suite() => new()
    {
        Pages = new[] { new SuitePage { Id = "p", Cells = new() { new() { Id = "c" } } } },
        Tests = new[] { new ResolvedTest(new SuiteTest { Id = "a", Name = "A", Formula = "{data.p.c}" }, ResolvedOrigin.Base),
            new ResolvedTest(new SuiteTest { Id = "b", Name = "B", Formula = "{data.p.c}" }, ResolvedOrigin.Base) }
    };
    internal static TestSession Session() => new() { Results = new() { new() { TestId = "a" }, new() { TestId = "b" } } };
    [Fact]
    public void Shared_pages_copy_the_highest_revision_without_revisions_or_stray_keys()
    {
        var suite = Suite(); var source = Session(); var target = Session();
        source.Results[0].Inputs = new() { ["@p.c"] = "2", ["@p#rev"] = "1" };
        source.Results[1].Inputs = new() { ["@p.c"] = "4", ["@p#rev"] = "3", ["@p.missing"] = "9" };
        TestSessionFactory.CopyPages(source, target, suite, sourceResolved: suite);
        foreach (var result in target.Results) Assert.Equal(new KeyValuePair<string, string?>("@p.c", "4"), Assert.Single(result.Inputs));
        Assert.Contains("keys weren't copied", target.StartNotice);
        source.Results[0].Inputs["@p#rev"] = "3";
        target = Session();
        TestSessionFactory.CopyPages(source, target, suite, sourceResolved: suite);
        Assert.All(target.Results, r => Assert.Empty(r.Inputs));
        Assert.Contains("unresolved conflict", target.StartNotice);
    }
    [Fact]
    public void Failed_retest_readers_stay_empty_and_passed_readers_receive_values()
    {
        var suite = Suite(); var source = Session(); var target = Session();
        source.Results[0].Inputs["@p.c"] = "8";
        TestSessionFactory.CopyPages(source, target, suite, new HashSet<string> { "a" }, suite);
        Assert.Empty(target.Results[0].Inputs);
        Assert.Equal("8", target.Results[1].Inputs["@p.c"]);
        Assert.Equal("8", source.Results[0].Inputs["@p.c"]);
    }
}

public class DemoDataPagesTests
{
    [Fact]
    public void Demonstration_results_and_retests_receive_deterministic_page_keys()
    {
        var suite = TestSessionFactoryPagesTests.Suite();
        var session = TestSessionFactoryPagesTests.Session();
        var inputs = suite.TestList.ToDictionary(t => t.Id, _ => new Dictionary<string, string?>());
        DemoDataService.FillResults(session.Results, suite, inputs, null);
        Assert.All(session.Results, r => { Assert.Equal("10", r.Inputs["@p.c"]); Assert.Equal(10, r.ResultValue); });
        var retest = new[] { new TestResult { TestId = "b" } };
        DemoDataService.FillResults(retest, suite, new Dictionary<string, Dictionary<string, string?>> { ["b"] = new() }, inputs);
        Assert.Equal("10", retest[0].Inputs["@p.c"]);
    }
}
