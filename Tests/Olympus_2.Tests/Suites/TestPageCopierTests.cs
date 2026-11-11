using Olympus_2.Models.Testing.Suites;
namespace Olympus_2.Tests.Suites;
public class TestPageCopierTests
{
    private static SuitePage KvpRun() => new()
    {
        Id = "kvpRun", Name = "Run", Test = "kvp",
        Tables = { new PageTable { Id = "exposures", Columns = { new PageColumn { Id = "set" }, new PageColumn { Id = "err", Kind = PageColumn.Calculated, Formula = "{data.kvpRun.exposures.set} * 2 + {row.mean}" } } } },
        Cells = { new PageCell { Id = "total", Kind = PageColumn.Calculated, Formula = "{data.kvpRun.exposures.err.mean} + {data.kvpRun2.x}" } }
    };
    private static SuiteTest Kvp() => new()
    {
        Id = "kvp", Formula = "mean({data.kvpRun.exposures.set})",
        Limits = new SuiteLimits { Min = "{data.kvpRun.exposures.set.mean} - 1", Max = "{data.kvpRun.exposures.set.mean} + 1", Pass = "{data.kvpRun.exposures.err.mean} < 2" },
        Applies = "{data.kvpRun.exposures.set.mean} > 0"
    };
    private static SuiteDefinition Target(SuitePage page, SuiteTest test) => new() { Pages = { page }, Tests = { test } };

    [Fact]
    public void Page_ids_stay_unique_after_two_copies()
    {
        var target = Target(KvpRun(), Kvp());
        var first = TestPageCopier.Copy(target.Tests[0], target.Pages, target);
        target.Tests.Add(first.Test); target.Pages.AddRange(first.Pages);
        var second = TestPageCopier.Copy(target.Tests[0], new[] { target.Pages[0] }, target);
        target.Tests.Add(second.Test); target.Pages.AddRange(second.Pages);
        Assert.Equal(3, target.Pages.Select(p => p.Id).Distinct().Count());
        Assert.Equal(3, target.Tests.Select(t => t.Id).Distinct().Count());
        Assert.All(new[] { first, second }, c => Assert.Equal(c.Test.Id, c.Pages[0].Test));
    }

    [Fact]
    public void Data_references_are_rewritten_in_formula_limits_applies_and_calculated_columns()
    {
        var target = Target(KvpRun(), Kvp());
        var copy = TestPageCopier.Copy(target.Tests[0], target.Pages, target);
        var id = copy.Pages[0].Id; Assert.NotEqual("kvpRun", id);
        Assert.Equal($"mean({{data.{id}.exposures.set}})", copy.Test.Formula);
        Assert.Equal($"{{data.{id}.exposures.set.mean}} - 1", copy.Test.Limits!.Min);
        Assert.Equal($"{{data.{id}.exposures.set.mean}} + 1", copy.Test.Limits.Max);
        Assert.Equal($"{{data.{id}.exposures.err.mean}} < 2", copy.Test.Limits.Pass);
        Assert.Equal($"{{data.{id}.exposures.set.mean}} > 0", copy.Test.Applies);
        var err = copy.Pages[0].Tables[0].Columns[1];
        Assert.Equal($"{{data.{id}.exposures.set}} * 2 + {{row.mean}}", err.Formula);
        Assert.Equal($"{{data.{id}.exposures.err.mean}} + {{data.kvpRun2.x}}", copy.Pages[0].Cells[0].Formula);
        Assert.Contains("{data.kvpRun.exposures.set.mean}", target.Tests[0].Applies);
    }

    [Fact]
    public void A_shared_page_the_test_reads_becomes_an_owned_copy_and_the_shared_page_is_unchanged()
    {
        var shared = KvpRun(); shared.Test = null;
        var test = Kvp(); var target = Target(shared, test);
        var before = TestPageCopier.Clone(shared);
        var copy = TestPageCopier.Copy(test, Array.Empty<SuitePage>(), target, new[] { shared });
        var page = Assert.Single(copy.Pages);
        Assert.Equal(copy.Test.Id, page.Test); Assert.NotEqual("kvpRun", page.Id);
        Assert.Equal($"mean({{data.{page.Id}.exposures.set}})", copy.Test.Formula);
        Assert.Null(shared.Test); Assert.Equal("kvpRun", shared.Id);
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(before), System.Text.Json.JsonSerializer.Serialize(shared));
        Assert.Equal("mean({data.kvpRun.exposures.set})", test.Formula);
    }

    [Fact]
    public void A_shared_page_the_test_does_not_read_is_not_copied()
    {
        var other = new SuitePage { Id = "other", Name = "Other" };
        var copy = TestPageCopier.Copy(Kvp(), Array.Empty<SuitePage>(), new SuiteDefinition(), new[] { other });
        Assert.Empty(copy.Pages);
    }
}
