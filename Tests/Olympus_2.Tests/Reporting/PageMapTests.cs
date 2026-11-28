using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Models.Reporting;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using Xunit;

namespace Olympus_2.Tests.Reporting;

/// <summary>Tests the page-break anchors the renderer draws (<see cref="RenderOptions.Anchors"/>) and the <see cref="PageMap"/> read from them.</summary>
public class PageMapTests
{
    // A one-line block.
    private sealed class ShortRenderer : IBlockRenderer
    {
        public string Type => "short";
        public void Compose(IContainer container, ReportBlock block, ReportContext context) =>
            container.Text($"SHORT-{block.Id} a short block");
    }

    // A block of many lines, longer than a page.
    private sealed class LongRenderer : IBlockRenderer
    {
        public string Type => "long";
        public void Compose(IContainer container, ReportBlock block, ReportContext context) =>
            container.Column(col =>
            {
                for (var i = 1; i <= 220; i++) col.Item().Text($"LONG-{block.Id}-L{i:000} a line of the long block that runs over a page break.");
            });
    }

    private sealed class PageBreakRenderer : IBlockRenderer
    {
        public string Type => "pageBreak";
        public void Compose(IContainer container, ReportBlock block, ReportContext context) => container.PageBreak();
    }

    private sealed class ThrowRenderer : IBlockRenderer
    {
        public string Type => "throws";
        public void Compose(IContainer container, ReportBlock block, ReportContext context) =>
            throw new InvalidOperationException("boom");
    }

    private static readonly IReadOnlyDictionary<string, IBlockRenderer> Renderers = new IBlockRenderer[]
    {
        new ShortRenderer(), new LongRenderer(), new PageBreakRenderer(), new ThrowRenderer()
    }.ToDictionary(r => r.Type);

    private static ReportBlock B(string type, string id) => ReportTestContext.Block(type, null, id);

    private static ReportLayout Layout(params ReportBlock[] body)
    {
        var layout = new ReportLayout { Body = body.ToList() };
        layout.Page.Size = "A4";
        return layout;
    }

    private static IReadOnlyList<string> Pages(ReportLayout layout, bool anchors, bool clientCopy = false) =>
        PdfText.PageTexts(ReportRenderer.Render(layout, ReportTestContext.Sample(), new RenderOptions(clientCopy, anchors), Renderers));

    private static string AllText(IReadOnlyList<string> pages) => string.Join(" ", pages);

    private static string Squeezed(string text) => Regex.Replace(text, @"\s+", string.Empty);

    // The page text with the markers and all white space removed, to compare an anchored render with a plain one.
    private static string WithoutMarkers(string pageText) => Regex.Replace(Squeezed(pageText), @"@@[A-Za-z0-9_-]+@@", string.Empty);

    // a (short), l (long), c (short), pageBreak, d (short).
    private static ReportLayout MixedLayout() =>
        Layout(B("short", "a"), B("long", "l"), B("short", "c"), B("pageBreak", "pb"), B("short", "d"));

    [Fact]
    public void Anchors_change_neither_the_page_count_nor_the_page_text()
    {
        var layout = MixedLayout();
        var plain = Pages(layout, anchors: false);
        var anchored = Pages(layout, anchors: true);

        Assert.True(plain.Count >= 3, $"Expected at least 3 pages but got {plain.Count}.");
        Assert.Equal(plain.Count, anchored.Count);
        for (var i = 0; i < plain.Count; i++)
            Assert.Equal(WithoutMarkers(plain[i]), WithoutMarkers(anchored[i]));
    }

    [Fact]
    public void Anchors_off_leaves_no_marker_text_in_the_pdf()
    {
        var text = AllText(Pages(MixedLayout(), anchors: false));
        Assert.DoesNotContain("@@", text);
        Assert.Contains("SHORT-a", text);
    }

    [Fact]
    public void Anchors_on_put_a_marker_in_the_pdf()
    {
        var text = Squeezed(AllText(Pages(MixedLayout(), anchors: true)));
        Assert.Contains("@@a@@", text);
        Assert.Contains("@@l@@", text);
    }

    [Fact]
    public void The_map_finds_every_drawn_block_in_layout_order_on_the_page_where_it_starts()
    {
        var layout = MixedLayout();
        var pages = Pages(layout, anchors: true);
        var map = PageMap.From(pages, layout);

        Assert.Equal(pages.Count, map.PageCount);
        Assert.Equal(1, map.FirstPage("a"));
        Assert.Equal(1, map.FirstPage("l"));
        Assert.NotNull(map.FirstPage("c"));
        Assert.NotNull(map.FirstPage("d"));
        Assert.True(map.FirstPage("c") >= map.FirstPage("l"));
        Assert.True(map.FirstPage("d") >= map.FirstPage("c"));
        foreach (var id in new[] { "a", "l", "c", "d" })
        {
            Assert.Single(map.Pages(id));
            Assert.Equal(map.FirstPage(id), map.Pages(id)[0]);
        }

        // Each block's own text is on the page the map gives (the first page for the long block).
        Assert.Contains("SHORT-c", pages[map.FirstPage("c")!.Value - 1]);
        Assert.Contains("LONG-l-L001", pages[0]);
    }

    [Fact]
    public void A_block_left_out_by_when_has_no_page()
    {
        var hidden = B("short", "gone");
        hidden.When = "{session.overall} = \"Fail\"";
        var layout = Layout(B("short", "a"), hidden, B("short", "c"));
        var pages = Pages(layout, anchors: true);
        var map = PageMap.From(pages, layout);

        Assert.DoesNotContain("SHORT-gone", AllText(pages));
        Assert.Null(map.FirstPage("gone"));
        Assert.Empty(map.Pages("gone"));
        Assert.Null(map.LastPage("gone"));
        Assert.False(map.SpansPages("gone"));
        Assert.False(map.IsFirstOnPage("gone"));
        Assert.Equal(1, map.FirstPage("a"));
        Assert.Equal(1, map.FirstPage("c"));
    }

    [Fact]
    public void An_internal_block_has_no_page_on_a_client_copy_and_one_on_the_full_report()
    {
        var note = B("short", "note");
        note.Tags.Add("internal");
        var layout = Layout(B("short", "a"), note, B("short", "c"));

        var full = PageMap.From(Pages(layout, anchors: true, clientCopy: false), layout);
        var client = PageMap.From(Pages(layout, anchors: true, clientCopy: true), layout);

        Assert.Equal(1, full.FirstPage("note"));
        Assert.Null(client.FirstPage("note"));
        Assert.Equal(1, client.FirstPage("c"));
    }

    [Fact]
    public void A_page_break_puts_the_next_block_on_page_two_and_it_is_first_on_that_page()
    {
        var layout = Layout(B("short", "a"), B("pageBreak", "pb"), B("short", "d"));
        var pages = Pages(layout, anchors: true);
        var map = PageMap.From(pages, layout);

        Assert.Equal(2, map.PageCount);
        Assert.Equal(1, map.FirstPage("a"));
        Assert.Equal(2, map.FirstPage("d"));
        Assert.Equal(1, map.LastPage("a"));
        Assert.False(map.SpansPages("a"));
        Assert.Equal(2, map.LastPage("d"));
        Assert.Equal(new[] { "a" }, map.BlocksStartingOn(1));
        Assert.Equal(new[] { "d" }, map.BlocksStartingOn(2));
        Assert.True(map.IsFirstOnPage("a"));
        Assert.True(map.IsFirstOnPage("d"));
        // A page break carries no marker, so it has no page of its own.
        Assert.Null(map.FirstPage("pb"));
    }

    [Fact]
    public void A_long_block_spans_pages_and_a_short_one_does_not()
    {
        var layout = Layout(B("short", "a"), B("long", "l"), B("short", "c"));
        var map = PageMap.From(Pages(layout, anchors: true), layout);

        Assert.True(map.PageCount >= 3);
        Assert.Equal(1, map.FirstPage("l"));
        Assert.True(map.SpansPages("l"));
        Assert.True(map.LastPage("l") > 1);
        Assert.False(map.SpansPages("a"));
        Assert.Equal(1, map.LastPage("a"));
        Assert.True(map.IsFirstOnPage("a"));
        Assert.False(map.IsFirstOnPage("l"));
        Assert.Equal(map.PageCount, map.LastPage("c"));
    }

    [Fact]
    public void Ids_that_start_the_same_are_told_apart_in_a_real_render()
    {
        var layout = Layout(B("short", "b1"), B("pageBreak", "pb"), B("short", "b12"));
        var map = PageMap.From(Pages(layout, anchors: true), layout);

        Assert.Equal(1, map.FirstPage("b1"));
        Assert.Equal(2, map.FirstPage("b12"));
    }

    [Fact]
    public void A_marker_is_matched_whole_and_extracted_white_space_is_ignored()
    {
        var layout = Layout(B("short", "b1"), B("short", "b12"), B("short", "b2"));
        // Page 1 has only b12; page 2 has b1 and b2 with line breaks around and inside the extracted markers.
        var map = PageMap.From(new[] { "Header\n@@b12@@\nBody", "x @@b1\n@@\r\n@@ b2 @@ y" }, layout);

        Assert.Equal(2, map.PageCount);
        Assert.Equal(1, map.FirstPage("b12"));
        Assert.Equal(2, map.FirstPage("b1"));
        Assert.Equal(2, map.FirstPage("b2"));

        // With only @@b12@@ on a page, b1 is not found inside it.
        var only12 = PageMap.From(new[] { "@@b12@@" }, layout);
        Assert.Null(only12.FirstPage("b1"));
        Assert.Equal(1, only12.FirstPage("b12"));
    }

    [Fact]
    public void A_block_that_failed_to_draw_still_has_its_anchor_beside_the_failed_box()
    {
        var layout = Layout(B("short", "a"), B("throws", "bad"), B("short", "c"));
        var pages = Pages(layout, anchors: true);
        var map = PageMap.From(pages, layout);

        Assert.Contains("couldnotbedrawn", Squeezed(AllText(pages)));
        Assert.Equal(1, map.FirstPage("a"));
        Assert.Equal(1, map.FirstPage("bad"));
        Assert.Equal(1, map.FirstPage("c"));
    }

    [Fact]
    public void Unknown_ids_empty_input_and_a_missing_layout_never_throw()
    {
        var map = PageMap.From(Array.Empty<string>(), Layout());
        Assert.Equal(0, map.PageCount);
        Assert.Null(map.FirstPage("nope"));
        Assert.Null(map.LastPage("nope"));
        Assert.Empty(map.Pages("nope"));
        Assert.False(map.SpansPages("nope"));
        Assert.False(map.IsFirstOnPage("nope"));
        Assert.Empty(map.BlocksStartingOn(1));
        Assert.Empty(map.BlocksStartingOn(0));

        var none = PageMap.From(new[] { "no markers here" }, Layout(B("short", "a")));
        Assert.Equal(1, none.PageCount);
        Assert.Null(none.FirstPage("a"));
    }

    [Fact]
    public void A_page_break_still_counts_when_an_unmarked_block_sits_between_it_and_the_next_marked_block()
    {
        // a, pageBreak, b (no marker: hidden by its condition), c. The break belongs to a, as PageOverflow reads it.
        var layout = Layout(B("short", "a"), B("pageBreak", "pb"), B("short", "b"), B("short", "c"));
        var map = PageMap.From(new[] { "@@a@@", "@@c@@" }, layout);

        Assert.Equal(1, map.LastPage("a"));
        Assert.False(map.SpansPages("a"));
    }
}
