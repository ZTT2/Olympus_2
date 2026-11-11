using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services.Reporting;
using Xunit;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Reporting;

/// <summary>The input pages the readings block prints (E§7.1): which test they go under, which rows, and the words Yes / No.</summary>
public sealed class ReportPagesContextTests
{
    private static SuitePage SharedPage(string id = "p") => new()
    {
        Id = id, Name = "Page " + id,
        Tables =
        {
            new PageTable
            {
                Id = "t", Label = "Run", RowLabel = "Row",
                Rows = new PageRows { Mode = PageRows.Fixed, Labels = new() { "A", "B", "C" } },
                Columns =
                {
                    new PageColumn { Id = "x", Label = "Dose", Unit = "mGy", Kind = PageColumn.Reading },
                    new PageColumn { Id = "ok", Label = "In range", Kind = PageColumn.Calculated, Formula = "{row.mean} > 5" },
                    new PageColumn { Id = "note", Label = "Note", Kind = PageColumn.Text }
                }
            }
        },
        Cells = { new PageCell { Id = "kv", Label = "kV", Unit = "kV", Kind = PageColumn.Reading } }
    };

    private static ResolvedSuite Suite(IEnumerable<SuiteTest> tests, params SuitePage[] pages) => new()
    {
        Tests = tests.Select(t => new ResolvedTest(t, "base")).ToList(),
        Pages = pages
    };

    private static SuiteTest Test(string id, string section, string pageId = "p") =>
        new() { Id = id, Name = "Test " + id, Section = section, Formula = "mean({data." + pageId + ".t.x})" };

    private static TestSession Session(params (string Key, string Value)[] inputs)
    {
        var result = new TestResult { TestId = "a", TestName = "A" };
        foreach (var (key, value) in inputs) result.Inputs[key] = value;
        return new TestSession { Results = { result } };
    }

    private static string Cell(string row, string column) => PageKeys.TableCell("p", "t", column, int.Parse(row));

    private static ReportBlock Readings(string props = "{}") => ReportTestContext.Block("readings", props, "r1");

    private static IReadOnlyList<ReportPageTable> For(Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<ReportPageTable>>> pages, string testId) =>
        new ReportContext { Pages = pages }.PagesFor("r1", testId);

    [Fact]
    public void A_shared_page_is_printed_once_under_the_first_test_that_reads_it()
    {
        var suite = Suite(new[] { Test("a", "S1"), Test("b", "S1") }, SharedPage());
        var pages = ReportContextBuilder.PagesOf(new[] { Readings() }, Session((Cell("1", "x"), "8")), suite);

        Assert.Single(For(pages, "a"));
        Assert.Empty(For(pages, "b"));
    }

    [Fact]
    public void A_page_read_only_by_a_test_outside_the_sections_is_skipped_and_goes_to_the_next_reader_inside()
    {
        var suite = Suite(new[] { Test("a", "Other"), Test("b", "S1") }, SharedPage());
        var pages = ReportContextBuilder.PagesOf(new[] { Readings("{\"sections\":[\"S1\"]}") }, Session((Cell("1", "x"), "8")), suite);
        Assert.Empty(For(pages, "a"));
        Assert.Single(For(pages, "b"));

        var onlyOutside = Suite(new[] { Test("a", "Other") }, SharedPage());
        var none = ReportContextBuilder.PagesOf(new[] { Readings("{\"sections\":[\"S1\"]}") }, Session((Cell("1", "x"), "8")), onlyOutside);
        Assert.Empty(For(none, "a"));
    }

    [Fact]
    public void Rows_that_are_not_used_are_skipped_and_yes_no_and_units_are_printed()
    {
        var suite = Suite(new[] { Test("a", "S1") }, SharedPage());
        var session = Session((Cell("1", "x"), "8"), (Cell("2", "note"), "unused"), (Cell("3", "x"), "2"), (PageKeys.Cell("p", "kv"), "80"));
        var page = Assert.Single(For(ReportContextBuilder.PagesOf(new[] { Readings() }, session, suite), "a"));

        var grid = Assert.Single(page.Tables);
        Assert.Equal(new[] { "Dose (mGy)", "In range", "Note" }, grid.Columns.Select(c => c.Header));
        Assert.Equal(new[] { "A", "C" }, grid.Rows.Select(r => r.Label));
        Assert.Equal(new[] { "8", "Yes", "" }, grid.Rows[0].Cells);
        Assert.Equal("No", grid.Rows[1].Cells[1]);
        var cell = Assert.Single(page.Cells);
        Assert.Equal(("kV (kV)", "80"), (cell.Label, cell.Value));
    }

    [Fact]
    public void A_suite_without_pages_gives_an_empty_list()
    {
        var suite = Suite(new[] { new SuiteTest { Id = "a", Name = "A", Section = "S1", Formula = "1" } });
        var pages = ReportContextBuilder.PagesOf(new[] { Readings() }, Session(), suite);

        Assert.Empty(For(pages, "a"));
        Assert.Empty(new ReportContext().PagesFor("r1", "a"));
    }

    [Fact]
    public void Show_pages_false_gives_none()
    {
        var suite = Suite(new[] { Test("a", "S1") }, SharedPage());
        var pages = ReportContextBuilder.PagesOf(new[] { Readings("{\"showPages\":false}") }, Session((Cell("1", "x"), "8")), suite);

        Assert.Empty(pages);
        Assert.Empty(For(pages, "a"));
    }

    [Fact]
    public void The_readings_block_has_a_show_pages_property_that_defaults_to_true()
    {
        var property = BlockCatalogue.Find("readings")!.Properties.Single(p => p.Name == "showPages");
        Assert.Equal(PropertyKind.Boolean, property.Kind);
        Assert.True(property.Default!.GetValue<bool>());
    }
}
