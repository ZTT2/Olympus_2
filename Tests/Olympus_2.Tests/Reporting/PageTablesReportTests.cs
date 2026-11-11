using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Models.Reporting;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Olympus_2.Services.Reporting.Blocks;
using Xunit;

namespace Olympus_2.Tests.Reporting;

/// <summary>Tests of the input pages the readings block prints under a test (spec E§7.1): wrapping, row growth, column groups, header repeat.</summary>
public sealed class PageTablesReportTests
{
    private static ReportPageColumn Col(string id, string header, string kind) => new(id, header, kind);

    private static ReportPageTable Page(params ReportPageGrid[] grids) => new("p", "Run page", grids, new List<ReportPageValue>());

    private static ReportPageGrid Grid(IReadOnlyList<ReportPageColumn> columns, IEnumerable<ReportPageRow> rows) =>
        new("Run table", "Position", columns, rows.ToList());

    private static ReportPageRow Row(string label, params string[] cells) => new(label, cells);

    private static List<string> Pdf(ReportPageTable page, string props = "{}")
    {
        var block = ReportTestContext.Block("readings", props);
        var context = ReportTestContext.Sample() with
        {
            Pages = new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<ReportPageTable>>>
            {
                ["b1"] = new Dictionary<string, IReadOnlyList<ReportPageTable>> { ["kvp"] = new[] { page } }
            }
        };
        return Render(block, context);
    }

    private static List<string> Render(ReportBlock block, ReportContext context)
    {
        var layout = new ReportLayout { Body = new List<ReportBlock> { block } };
        var renderers = TableBlocks.All.ToDictionary(r => r.Type);
        return PdfText.PageTexts(ReportRenderer.Render(layout, context, new RenderOptions(), renderers)).ToList();
    }

    /// <summary>The text of the PDF with all white space removed, so a wrapped cell can be compared with its value.</summary>
    private static string Flat(IEnumerable<string> pages) => Flat(string.Join(" ", pages));

    private static string Flat(string text) => Regex.Replace(text, @"\s+", "");

    [Fact]
    public void A_long_text_cell_wraps_and_is_never_truncated()
    {
        var wrapped = "Collimator light field matched the radiation field within tolerance on every projection tested today";
        var unbroken = new string('Q', 90);
        var grid = Grid(new[] { Col("dose", "Dose (mGy)", "reading"), Col("note", "Note", "text") },
            new[] { Row("A", "1.5", wrapped), Row("B", "2.5", unbroken) });
        var flat = Flat(Pdf(Page(grid)));
        Assert.Contains(Flat(wrapped), flat);
        Assert.Contains(unbroken, flat);
    }

    [Fact]
    public void A_row_grows_with_its_tallest_cell_and_a_row_taller_than_a_page_is_printed_whole()
    {
        var tall = string.Join(" ", Enumerable.Range(1, 900).Select(i => "word" + i));
        var grid = Grid(new[] { Col("note", "Note", "text") }, new[] { Row("A", "first"), Row("B", tall), Row("C", "last") });
        var pages = Pdf(Page(grid));
        Assert.True(pages.Count >= 2);
        var flat = Flat(pages);
        // The whitespace is removed, so the words run together; all 900 must be there (page furniture holds no "word").
        var found = Regex.Matches(flat, @"word\d+").Count;
        Assert.True(found == 900, "words found " + found + " of 900, pages " + pages.Count);
        Assert.Contains("word900", flat);
        Assert.Contains("first", flat);
        Assert.Contains("last", flat);
    }

    [Fact]
    public void The_pages_print_when_showPages_is_on_and_not_when_it_is_off()
    {
        var grid = Grid(new[] { Col("dose", "Dose", "reading") }, new[] { Row("A", "424242") });
        Assert.Contains("424242", Flat(Pdf(Page(grid))));
        Assert.Contains("424242", Flat(Pdf(Page(grid), "{\"showPages\":true}")));
        var off = Flat(Pdf(Page(grid), "{\"showPages\":false}"));
        Assert.DoesNotContain("424242", off);
        Assert.DoesNotContain("Runpage", off);
    }

    [Fact]
    public void A_session_without_pages_prints_no_page_table()
    {
        var plain = Flat(Render(ReportTestContext.Block("readings"), ReportTestContext.Sample()));
        Assert.DoesNotContain("Position", plain);
        Assert.Contains("kVpaccuracy", plain);
    }

    [Fact]
    public void The_header_repeats_on_every_pdf_page_the_table_runs_over()
    {
        var rows = Enumerable.Range(1, 160).Select(i => Row("R" + i, (100 + i).ToString())).ToList();
        var grid = Grid(new[] { Col("dose", "Zebra header", "reading") }, rows);
        var pages = Pdf(Page(grid));
        Assert.True(pages.Count >= 2);
        Assert.All(pages, p => Assert.Contains("Zebraheader", Flat(p)));
    }

    [Fact]
    public void Nine_columns_split_into_two_groups_that_each_repeat_the_row_label()
    {
        var cols = Enumerable.Range(1, 9).Select(i => Col("c" + i, "Col" + i, "reading")).ToList();
        var grid = Grid(cols, new[] { Row("A", Enumerable.Range(1, 9).Select(i => "v" + i).ToArray()) });
        var text = string.Join(" ", Pdf(Page(grid)));
        Assert.Equal(2, Regex.Matches(text, "Position").Count);
        var flat = Flat(text);
        for (var i = 1; i <= 9; i++)
        {
            Assert.Contains("Col" + i, flat);
            Assert.Contains("v" + i, flat);
        }
    }

    [Fact]
    public void A_yes_no_column_prints_the_words_Yes_and_No()
    {
        var grid = Grid(new[] { Col("x", "Dose", "reading"), Col("ok", "In range", "calculated") },
            new[] { Row("A", "5", "Yes"), Row("B", "9", "No") });
        var text = string.Join(" ", Pdf(Page(grid)));
        Assert.Matches(@"\bYes\b", text);
        Assert.Matches(@"\bNo\b", text);
    }

    [Fact]
    public void Page_cells_print_as_a_label_and_value_list()
    {
        var page = new ReportPageTable("p", "Setup", new List<ReportPageGrid>(),
            new List<ReportPageValue> { new("Tube voltage (kV)", "80"), new("Filter", "2.5 mm Al") });
        var flat = Flat(Pdf(page));
        Assert.Contains("Tubevoltage(kV)", flat);
        Assert.Contains("80", flat);
        Assert.Contains("2.5mmAl", flat);
    }

    [Fact]
    public void The_worked_example_prints_every_cell_uncut_at_60_pt()
    {
        // 7 columns on Letter portrait with an 80 pt row label: the widest table that fits one group.
        var columns = new[]
        {
            Col("a", "Dose rate (mGy/min)", "reading"), Col("b", "Exposure (mAs)", "reading"), Col("c", "Mean (mGy)", "calculated"),
            Col("d", "Within 5 %", "calculated"), Col("e", "Grid type", "choice"), Col("f", "Kerma (uGy)", "reading"),
            Col("g", "Note", "text")
        };
        var rows = new[]
        {
            Row("Position A", "123456", "654321", "12.35", "Yes", "Lead strip grid ratio twelve", "999999", "Checked twice by hand"),
            Row("Position B", "100001", "200002", "45.67", "No", "No grid", "888888", "ok")
        };
        var pages = Pdf(Page(Grid(columns, rows)));
        var flat = Flat(pages);
        // One column group: the header word "Position" once, plus the two row labels "Position A" and "Position B".
        Assert.Equal(3, Regex.Matches(string.Join(" ", pages), "Position").Count);
        foreach (var column in columns) Assert.Contains(Flat(column.Header), flat);
        foreach (var row in rows)
        {
            Assert.Contains(Flat(row.Label), flat);
            foreach (var cell in row.Cells) Assert.Contains(Flat(cell), flat);
        }
    }
}
