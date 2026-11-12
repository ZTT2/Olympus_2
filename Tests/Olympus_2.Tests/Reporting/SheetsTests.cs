using System.Linq;
using Olympus_2.Models.Reporting;
using Olympus_2.Services.Reporting;
using Xunit;

namespace Olympus_2.Tests.Reporting;

/// <summary>The pure parts of the multi-page canvas: <see cref="LayoutEditor.AddPage"/>, <see cref="BodySheets"/> and <see cref="PageOverflow"/>.</summary>
public class SheetsTests
{
    private static ReportBlock B(string type, string id) => new() { Type = type, Id = id };

    private static ReportLayout Layout(params ReportBlock[] body)
    {
        var layout = new ReportLayout();
        layout.Body.AddRange(body);
        return layout;
    }

    private static string Ids(System.Collections.Generic.IEnumerable<ReportBlock> blocks) => string.Join(",", blocks.Select(b => b.Id));

    // ------------------------------------------------------------------ LayoutEditor.AddPage

    [Fact]
    public void AddPage_puts_a_page_break_at_the_end_of_the_body_with_a_fresh_id()
    {
        var layout = Layout(B("text", "b1"), B("pageBreak", "b2"), B("text", "b3"));
        var before = LayoutJson.Canonical(layout);

        var edit = LayoutEditor.AddPage(layout);

        Assert.True(edit.Ok);
        Assert.Equal("b4", edit.BlockId);
        Assert.Equal("b1,b2,b3,b4", Ids(edit.Layout.Body));
        Assert.Equal("pageBreak", edit.Layout.Body[^1].Type);
        Assert.Equal(before, LayoutJson.Canonical(layout));   // the input is not changed
    }

    [Fact]
    public void AddPage_on_an_empty_body_gives_two_sheets()
    {
        var edit = LayoutEditor.AddPage(new ReportLayout());

        Assert.True(edit.Ok);
        Assert.Equal(2, BodySheets.Split(edit.Layout.Body).Count);
    }

    // ------------------------------------------------------------------ BodySheets

    [Fact]
    public void An_empty_body_is_one_empty_sheet()
    {
        var sheet = Assert.Single(BodySheets.Split(new ReportLayout().Body));
        Assert.Equal(1, sheet.Number);
        Assert.Empty(sheet.Blocks);
        Assert.False(sheet.EndsWithBreak);
    }

    [Fact]
    public void A_new_sheet_starts_after_each_page_break_and_the_break_ends_its_sheet()
    {
        var body = Layout(B("text", "b1"), B("text", "b2"), B("pageBreak", "b3"), B("text", "b4"), B("pageBreak", "b5"), B("text", "b6")).Body;

        var sheets = BodySheets.Split(body);

        Assert.Equal(3, sheets.Count);
        Assert.Equal(new[] { "b1,b2,b3", "b4,b5", "b6" }, sheets.Select(s => Ids(s.Blocks)));
        Assert.Equal(new[] { 0, 3, 5 }, sheets.Select(s => s.StartIndex));
        Assert.Equal(new[] { 1, 2, 3 }, sheets.Select(s => s.Number));
        Assert.Equal(new[] { true, true, false }, sheets.Select(s => s.EndsWithBreak));
    }

    [Fact]
    public void A_page_break_at_the_end_gives_an_empty_last_sheet_and_two_breaks_in_a_row_give_an_empty_sheet_between()
    {
        var trailing = BodySheets.Split(Layout(B("text", "b1"), B("pageBreak", "b2")).Body);
        Assert.Equal(2, trailing.Count);
        Assert.Empty(trailing[1].Blocks);
        Assert.Equal(2, trailing[1].StartIndex);

        var doubled = BodySheets.Split(Layout(B("pageBreak", "b1"), B("pageBreak", "b2"), B("text", "b3")).Body);
        Assert.Equal(new[] { "b1", "b2", "b3" }, doubled.Select(s => Ids(s.Blocks)));
    }

    // ------------------------------------------------------------------ PageOverflow

    private static PageMap Map(ReportLayout layout, params string[] pageTexts) => PageMap.From(pageTexts, layout);

    private static string Ends(System.Collections.Generic.IEnumerable<PdfPageEnd> ends) => string.Join(" ", ends.Select(e => $"{e.AfterBlockId}:{e.PdfPage}"));

    [Fact]
    public void No_map_or_one_page_gives_no_page_ends()
    {
        var layout = Layout(B("text", "b1"), B("text", "b2"));

        Assert.Empty(PageOverflow.Compute(layout, null));
        Assert.Empty(PageOverflow.Compute(null, null));
        Assert.Empty(PageOverflow.Compute(layout, Map(layout, "@@b1@@ @@b2@@")));
    }

    [Fact]
    public void A_block_that_starts_on_a_later_page_without_a_page_break_puts_a_page_end_before_it()
    {
        var layout = Layout(B("text", "b1"), B("text", "b2"), B("text", "b3"));

        var ends = PageOverflow.Compute(layout, Map(layout, "@@b1@@ @@b2@@", "@@b3@@"));

        Assert.Equal("b2:1", Ends(ends));
    }

    [Fact]
    public void A_block_that_runs_over_several_pages_puts_a_page_end_for_each_page_after_it()
    {
        var layout = Layout(B("text", "b1"), B("text", "b2"));

        var ends = PageOverflow.Compute(layout, Map(layout, "@@b1@@", "long table", "long table", "@@b2@@"));

        Assert.Equal("b1:1 b1:2 b1:3", Ends(ends));
    }

    [Fact]
    public void A_page_break_ends_its_page_on_purpose_so_it_is_not_a_page_end_but_an_overflowing_sheet_still_is()
    {
        var layout = Layout(B("text", "b1"), B("pageBreak", "b2"), B("text", "b3"), B("text", "b4"));

        // sheet 1 fits page 1; sheet 2 (b3, b4) runs from page 2 onto page 3
        var ends = PageOverflow.Compute(layout, Map(layout, "@@b1@@", "@@b3@@", "@@b4@@"));

        Assert.Equal("b3:2", Ends(ends));
    }

    [Fact]
    public void A_long_block_before_a_page_break_gets_page_ends_for_its_extra_pages_only()
    {
        var layout = Layout(B("text", "b1"), B("pageBreak", "b2"), B("text", "b3"));

        // b1 fills pages 1 and 2, the break moves b3 to page 3: page 1 ends by itself, page 2 ends at the break
        var ends = PageOverflow.Compute(layout, Map(layout, "@@b1@@", "rest of b1", "@@b3@@"));

        Assert.Equal("b1:1", Ends(ends));
    }

    [Fact]
    public void The_last_block_running_onto_more_pages_gets_page_ends_up_to_the_last_page()
    {
        var layout = Layout(B("text", "b1"), B("text", "b2"));

        var ends = PageOverflow.Compute(layout, Map(layout, "@@b1@@ @@b2@@", "rest of b2", "rest of b2"));

        Assert.Equal("b2:1 b2:2", Ends(ends));
    }

    [Fact]
    public void A_block_with_no_marker_is_skipped()
    {
        var layout = Layout(B("text", "b1"), B("text", "b2"), B("text", "b3"));

        var ends = PageOverflow.Compute(layout, Map(layout, "@@b1@@", "@@b3@@"));   // b2 was hidden by its condition

        Assert.Equal("b1:1", Ends(ends));
    }
}
