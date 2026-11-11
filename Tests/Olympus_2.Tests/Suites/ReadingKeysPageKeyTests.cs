using System.Reflection;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services.Reporting.Blocks;
using Xunit;
using TestResult = Olympus_2.Models.Testing.TestResult;
namespace Olympus_2.Tests.Suites;
public class ReadingKeysPageKeyTests
{
    [Theory] [InlineData("@p.c")] [InlineData("@p.t.c#1")] [InlineData("@p#rev")]
    public void TryParse_rejects_page_keys(string key) => Assert.False(ReadingKeys.TryParse(key, out _, out _));
    [Theory] [InlineData("x", 1)] [InlineData("x#2", 2)]
    public void TryParse_still_reads_an_input_key_and_an_indexed_key(string key, int n)
    {
        Assert.True(ReadingKeys.TryParse(key, out var id, out var index)); Assert.Equal("x", id); Assert.Equal(n, index);
    }
    [Fact] public void MultiReadingText_ignores_page_keys() => Assert.Null(TableBlocks.MultiReadingText(new TestResult { Inputs = { ["@p.t.c#1"] = "4" } }, "@p.t.c"));
    [Fact] public void CopyReadings_drops_page_keys_and_InputsFromJson_keeps_them()
    {
        var from = new TestResult { Inputs = { ["@p.t.c#1"] = "4", ["x"] = "2" } };
        var to = new TestResult();
        typeof(TestSessionFactory).GetMethod("CopyReadings", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, new object[] { from, new SuiteTest { Inputs = { new SuiteInput { Id = "x" } } }, to });
        Assert.Equal("2", Assert.Single(to.Inputs).Value);
        var saved = from.InputsJson(); var read = new TestResult { Inputs = TestResult.InputsFromJson(saved) };
        Assert.Equal("4", read.Inputs["@p.t.c#1"]);
    }
    [Fact] public void PageKeys_builds_the_three_key_forms()
    {
        Assert.Equal("@p.c", PageKeys.Cell("p", "c")); Assert.Equal("@p.t.c#1", PageKeys.TableCell("p", "t", "c", 1)); Assert.Equal("@p#rev", PageKeys.Revision("p"));
    }
    [Theory] [InlineData("@p.c", null, null, "c", null, false)] [InlineData("@Kvp_Run.exposures.kvp#1", "exposures", "kvp", null, 1, false)] [InlineData("@Kvp_Run#rev", null, null, null, null, true)]
    public void PageKeys_TryParse_reads_each_form_back(string key, string? table, string? column, string? cell, int? row, bool rev)
    {
        Assert.True(PageKeys.TryParse(key, out var p)); Assert.Equal(table, p.Table); Assert.Equal(column, p.Column); Assert.Equal(cell, p.Cell); Assert.Equal(row, p.Row); Assert.Equal(rev, p.IsRevision);
    }
    [Theory] [InlineData("x")] [InlineData("x#1")] [InlineData("@p.t.c#0")] [InlineData("@1.c")] [InlineData("@p.t.c#2147483648")] [InlineData("@p.c.extra")] [InlineData("@p.c\n")]
    public void PageKeys_rejects_invalid_keys(string key) => Assert.False(PageKeys.IsPageKey(key));

    [Fact] public void PageKeys_builders_refuse_invalid_ids_and_rows()
    {
        Assert.Throws<ArgumentException>(() => PageKeys.Cell("1bad","x")); Assert.Throws<ArgumentException>(() => PageKeys.Revision("p.x")); Assert.Throws<ArgumentOutOfRangeException>(() => PageKeys.TableCell("p","t","c",0));
    }
}
