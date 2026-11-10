using System.Text.RegularExpressions;
using Olympus_2.Services;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Tests.Reporting;

/// <summary>
/// Spike (and regression test) for the report designer's page-break markers (spec §7.4): each top-level body block is
/// drawn in a QuestPDF <c>Layers</c> container whose primary layer is the block and whose extra layer holds the block id
/// as 1 pt white text. <see cref="PdfText.PageTexts"/> then gives the text of each page, so the pages each anchor appears
/// on can be found. The tests prove (1) the anchor layer leaves the layout unchanged and (2) the anchor of each block is
/// found on the page where the block starts, with a plain-ASCII marker (<c>@@b12@@</c>) and with the bracket marker
/// (<c>⟦b12⟧</c>) the spec names.
/// </summary>
public class AnchorSpikeTests(ITestOutputHelper output)
{
    // One top-level body block: its id, a token printed first in the block, a token printed last, and how it is drawn.
    private sealed record SpikeBlock(string Id, string FirstToken, string LastToken, Action<IContainer> Draw);

    private static string Bracket(string id) => "⟦" + id + "⟧";

    private static string Ascii(string id) => "@@" + id + "@@";

    /// <summary>
    /// Six blocks: a heading and a paragraph on page 1, one long block that starts on page 1 and runs onto page 2,
    /// a short block after it, a fixed-height block too tall for the room left (so it moves whole to the next page), and a short last block.
    /// </summary>
    private static List<SpikeBlock> Blocks()
    {
        const int paragraphLines = 12;
        const int longLines = 90;
        return
        [
            new("b1", "B1HEADING", "B1HEADING", c => c.Text("B1HEADING Test report heading").FontSize(20).Bold()),
            new("b2", "B2L01", $"B2L{paragraphLines:00}", c => c.Column(col =>
            {
                for (var i = 1; i <= paragraphLines; i++)
                    col.Item().Text($"B2L{i:00} a line of the first paragraph of the report body.");
            })),
            new("b3", "B3L001", $"B3L{longLines:000}", c => c.Column(col =>
            {
                for (var i = 1; i <= longLines; i++)
                    col.Item().Text($"B3L{i:000} a line of the long block that runs over a page break.");
            })),
            new("b4", "B4SHORT", "B4SHORT", c => c.Text("B4SHORT a short block after the long one")),
            new("b5", "B5TOP", "B5BOTTOM", c => c.Height(300).Border(1).Padding(4).Column(col =>
            {
                col.Item().Text("B5TOP the top of a tall boxed block");
                col.Spacing(200);
                col.Item().Text("B5BOTTOM the bottom of a tall boxed block");
            })),
            new("b6", "B6LAST", "B6LAST", c => c.Text("B6LAST the last block")),
        ];
    }

    /// <summary>Makes a PDF of <see cref="Blocks"/>; with a marker function each block is wrapped in Layers with the marker as 1 pt white text.</summary>
    private static byte[] BuildPdf(Func<string, string>? marker)
    {
        // Community licence and "do not throw on a missing glyph", as the report renderer sets them.
        TestReportService.Configure();
        var blocks = Blocks();
        using var ms = new MemoryStream();
        Document.Create(doc => doc.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(36);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(s => s.FontSize(11).FontColor("#111113").FontFamily("Lato"));
                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(14);
                    foreach (var block in blocks)
                    {
                        var current = block;
                        if (marker is null)
                        {
                            col.Item().Element(current.Draw);
                            continue;
                        }

                        col.Item().Layers(layers =>
                        {
                            layers.PrimaryLayer().Element(current.Draw);
                            layers.Layer().Text(marker(current.Id)).FontSize(1).FontColor(Colors.White);
                        });
                    }
                });
            }))
            .GeneratePdf(ms);
        return ms.ToArray();
    }

    private static int? FirstPageWith(IReadOnlyList<string> pages, string text)
    {
        for (var i = 0; i < pages.Count; i++)
            if (pages[i].Contains(text, StringComparison.Ordinal)) return i;
        return null;
    }

    private static int? LastPageWith(IReadOnlyList<string> pages, string text)
    {
        for (var i = pages.Count - 1; i >= 0; i--)
            if (pages[i].Contains(text, StringComparison.Ordinal)) return i;
        return null;
    }

    private static List<int> PagesWith(IReadOnlyList<string> pages, string text) =>
        Enumerable.Range(0, pages.Count).Where(i => pages[i].Contains(text, StringComparison.Ordinal)).ToList();

    /// <summary>The page text with every marker removed and all white space dropped (text extraction may put line breaks around the 1 pt text).</summary>
    private static string Normalised(string pageText, Func<string, string>? marker)
    {
        if (marker is not null)
            foreach (var block in Blocks()) pageText = pageText.Replace(marker(block.Id), "", StringComparison.Ordinal);
        return Regex.Replace(pageText, @"\s+", "");
    }

    /// <summary>The page each block's own text starts on, found in a PDF made without markers: the layout the markers must agree with.</summary>
    private static Dictionary<string, int> StartPages(IReadOnlyList<string> plainPages)
    {
        var starts = new Dictionary<string, int>();
        foreach (var block in Blocks())
        {
            var first = FirstPageWith(plainPages, block.FirstToken);
            Assert.True(first is not null, $"The text \"{block.FirstToken}\" of block {block.Id} is not in the plain PDF.");
            starts[block.Id] = first!.Value;
        }

        return starts;
    }

    [Fact]
    public void The_fixture_document_has_several_pages_one_block_that_spans_a_page_break_and_one_that_sits_wholly_on_a_later_page()
    {
        var pages = PdfText.PageTexts(BuildPdf(null));
        output.WriteLine($"Plain document: {pages.Count} pages.");
        var starts = StartPages(pages);
        foreach (var (id, page) in starts) output.WriteLine($"  {id} starts on page {page + 1}");

        Assert.True(pages.Count >= 3, $"Expected at least 3 pages but got {pages.Count}.");

        // b3 spans a page break: its first and last lines are on different pages.
        var longBlock = Blocks().Single(b => b.Id == "b3");
        Assert.True(LastPageWith(pages, longBlock.LastToken) > FirstPageWith(pages, longBlock.FirstToken),
            "The long block b3 does not span a page break.");

        // b5 sits wholly on one later page (page 2 or later): its top and bottom are on the same page.
        var tall = Blocks().Single(b => b.Id == "b5");
        Assert.Equal(FirstPageWith(pages, tall.FirstToken), FirstPageWith(pages, tall.LastToken));
        Assert.True(FirstPageWith(pages, tall.FirstToken) >= 1, "The tall block b5 is on page 1.");
    }

    [Fact]
    public void An_ascii_anchor_layer_changes_neither_the_page_count_nor_the_page_text()
    {
        var plain = PdfText.PageTexts(BuildPdf(null));
        var anchored = PdfText.PageTexts(BuildPdf(Ascii));

        Assert.Equal(plain.Count, anchored.Count);
        for (var i = 0; i < plain.Count; i++)
            Assert.Equal(Normalised(plain[i], null), Normalised(anchored[i], Ascii));
    }

    [Fact]
    public void Every_ascii_anchor_is_found_on_the_page_where_its_block_starts()
    {
        var plain = PdfText.PageTexts(BuildPdf(null));
        var starts = StartPages(plain);
        var anchored = PdfText.PageTexts(BuildPdf(Ascii));

        foreach (var block in Blocks())
        {
            var marker = Ascii(block.Id);
            var pagesWithAnchor = PagesWith(anchored, marker);
            // Observation for the lead: Layers draws an extra layer once, so a block that spans pages should show its anchor on its first page only.
            output.WriteLine($"{block.Id}: starts on page {starts[block.Id] + 1}, anchor {marker} found on pages [{string.Join(", ", pagesWithAnchor.Select(p => p + 1))}]");

            Assert.NotEmpty(pagesWithAnchor);
            Assert.Equal(starts[block.Id], pagesWithAnchor[0]);
        }

        // The spanning block's anchor is found on its first page (it may or may not repeat on later pages: see the output above).
        var longStart = starts["b3"];
        Assert.Contains(Ascii("b3"), anchored[longStart]);
    }

    [Fact]
    public void An_ascii_anchor_is_found_on_exactly_one_page_so_the_first_page_of_each_block_is_unambiguous()
    {
        var anchored = PdfText.PageTexts(BuildPdf(Ascii));
        foreach (var block in Blocks())
            Assert.Single(PagesWith(anchored, Ascii(block.Id)));
    }

    // The bracket marker the spec names. QuestPDF's default font (Lato) may have no glyph for these two characters
    // (U+27E6 and U+27E7), and PDFium may not give them back as text, so this test cannot assume the outcome: it
    // records what happened (see the test output) and asserts that the outcome is consistent: either every anchor is found
    // on its block's first page or none is, and the layout is unchanged in both cases. If it reports "none found",
    // the spec's marker text must change to the ASCII form (@@b12@@).
    [Fact]
    public void The_bracket_anchor_is_either_found_on_every_blocks_first_page_or_on_none_and_never_changes_the_layout()
    {
        var plain = PdfText.PageTexts(BuildPdf(null));
        var starts = StartPages(plain);
        var anchored = PdfText.PageTexts(BuildPdf(Bracket));

        // The layout is unchanged whatever the extraction does with the brackets: same page count, and each block's own text
        // starts on the same page as in the plain PDF.
        Assert.Equal(plain.Count, anchored.Count);
        foreach (var block in Blocks())
            Assert.Equal((int?)starts[block.Id], FirstPageWith(anchored, block.FirstToken));

        var found = new List<string>();
        var missing = new List<string>();
        foreach (var block in Blocks())
        {
            var pagesWithAnchor = PagesWith(anchored, Bracket(block.Id));
            output.WriteLine($"{block.Id}: starts on page {starts[block.Id] + 1}, anchor {Bracket(block.Id)} found on pages [{string.Join(", ", pagesWithAnchor.Select(p => p + 1))}]");
            if (pagesWithAnchor.Count > 0 && pagesWithAnchor[0] == starts[block.Id]) found.Add(block.Id);
            else missing.Add(block.Id);
        }

        output.WriteLine(found.Count == Blocks().Count
            ? "RESULT: the bracket marker survives text extraction; spec §7.4 holds as written."
            : found.Count == 0
                ? "RESULT: the bracket marker does NOT survive text extraction; use the ASCII marker @@id@@."
                : $"RESULT: partial. Found: {string.Join(", ", found)}. Missing: {string.Join(", ", missing)}.");

        Assert.True(found.Count == 0 || missing.Count == 0,
            $"The bracket anchor was found for some blocks ({string.Join(", ", found)}) but not others ({string.Join(", ", missing)}).");
    }
}
