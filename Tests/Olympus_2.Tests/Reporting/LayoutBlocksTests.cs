using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Olympus_2.Services.Reporting.Blocks;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using SkiaSharp;
using Xunit;

namespace Olympus_2.Tests.Reporting;

public class LayoutBlocksTests
{
    private sealed class TextRenderer(string type, string text) : IBlockRenderer
    {
        public string Type => type;
        public void Compose(IContainer container, ReportBlock block, ReportContext context) => container.Text(text);
    }

    private sealed class ThrowRenderer : IBlockRenderer
    {
        public string Type => "throwNow";
        public void Compose(IContainer container, ReportBlock block, ReportContext context) =>
            throw new InvalidOperationException("boom now");
    }

    private static IReadOnlyDictionary<string, IBlockRenderer> Renderers() =>
        LayoutBlocks.All.Concat(new IBlockRenderer[]
        {
            new TextRenderer("a", "ALPHA-TEXT"), new TextRenderer("b", "BRAVO-TEXT"), new TextRenderer("c", "CHARLIE-TEXT"), new TextRenderer("heading", "HEADING-TEXT"),
            BlockRenderers.ByType["pageBreak"],
            new ThrowRenderer()
        }).ToDictionary(r => r.Type);

    private static byte[] Png()
    {
        using var bitmap = new SKBitmap(8, 8);
        bitmap.Erase(SKColors.SteelBlue);
        using var image = SKImage.FromBitmap(bitmap);
        return image.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    private static ReportBlock Columns(string widths, string id, params ReportBlock[][] cells) =>
        new()
        {
            Type = "columns", Id = id,
            Props = ReportTestContext.Block("columns", $"{{\"widths\":{widths}}}").Props,
            Children = cells.Select(c => c.ToList()).ToList()
        };

    private static ReportBlock T(string type, string id) => ReportTestContext.Block(type, null, id);

    private static byte[] RenderPdf(ReportContext context, RenderOptions options, params ReportBlock[] blocks) =>
        ReportRenderer.Render(new ReportLayout { Body = blocks.ToList() }, context, options, Renderers());

    private static string Render(ReportBlock block, RenderOptions? options = null, ReportContext? context = null, params ReportBlock[] more)
    {
        var pdf = RenderPdf(context ?? ReportTestContext.Sample(), options ?? new RenderOptions(), new[] { block }.Concat(more).ToArray());
        return string.Join("\n", PdfText.PageTexts(pdf)).Replace("\r", " ").Replace("\n", " ");
    }

    [Fact]
    public void Two_columns_print_children_in_order()
    {
        var text = Render(Columns("[1,1]", "c1", new[] { T("a", "a1") }, new[] { T("b", "b1") }));
        var a = text.IndexOf("ALPHA-TEXT", StringComparison.Ordinal);
        Assert.True(a >= 0);
        Assert.True(text.IndexOf("BRAVO-TEXT", StringComparison.Ordinal) > a);
    }

    [Fact]
    public void Three_columns_print_children_in_order()
    {
        var text = Render(Columns("[1,2,1]", "c1", new[] { T("a", "a1") }, new[] { T("b", "b1") }, new[] { T("c", "c2") }));
        var a = text.IndexOf("ALPHA-TEXT", StringComparison.Ordinal);
        var b = text.IndexOf("BRAVO-TEXT", StringComparison.Ordinal);
        var c = text.IndexOf("CHARLIE-TEXT", StringComparison.Ordinal);
        Assert.True(a >= 0 && b > a && c > b);
    }

    private static ReportBlock Hidden(string type, string id)
    {
        var block = T(type, id);
        block.When = "1 = 2";
        return block;
    }

    // Regression: a kept-together section (heading to page break) that ended in a columns block whose children were all left
    // out lost every block of the section from the PDF (seen on the C-arm template's radiographic ESE charts).
    [Fact]
    public void A_section_ending_in_a_columns_block_whose_children_are_all_hidden_still_prints()
    {
        var hidden = Columns("[1,1,1]", "c1", new[] { Hidden("b", "x1") }, new[] { Hidden("b", "x2") }, new[] { Hidden("b", "x3") });
        var text = Render(T("heading", "h1"), null, null, T("a", "a1"), hidden, T("pageBreak", "pb"), T("c", "c1"));
        Assert.Contains("HEADING-TEXT", text);
        Assert.Contains("ALPHA-TEXT", text);
        Assert.Contains("CHARLIE-TEXT", text);
    }

    [Fact]
    public void A_columns_block_whose_children_are_all_hidden_is_left_out()
    {
        var context = ReportTestContext.Sample();
        Assert.True(ReportRenderer.LeftOut(Columns("[1,1]", "c1", new[] { Hidden("b", "x1") }, new[] { Hidden("b", "x2") }), context));
        Assert.False(ReportRenderer.LeftOut(Columns("[1,1]", "c2", new[] { Hidden("b", "x3") }, new[] { T("b", "x4") }), context));
    }

    [Fact]
    public void Unequal_widths_are_accepted()
    {
        var text = Render(Columns("[3,1]", "c1", new[] { T("a", "a1") }, new[] { T("b", "b1") }));
        Assert.Contains("ALPHA-TEXT", text);
        Assert.Contains("BRAVO-TEXT", text);
    }

    [Fact]
    public void A_missing_child_list_draws_an_empty_cell()
    {
        var text = Render(Columns("[1,1,1]", "c1", new[] { T("a", "a1") }));
        Assert.Contains("ALPHA-TEXT", text);
    }

    [Fact]
    public void A_nested_columns_block_draws()
    {
        var inner = Columns("[1,1]", "inner", new[] { T("b", "b1") }, new[] { T("c", "c2") });
        var text = Render(Columns("[1,1]", "outer", new[] { T("a", "a1") }, new[] { inner }));
        Assert.Contains("ALPHA-TEXT", text);
        Assert.Contains("BRAVO-TEXT", text);
        Assert.Contains("CHARLIE-TEXT", text);
    }

    [Fact]
    public void An_internal_child_is_left_out_of_a_client_copy_and_kept_otherwise()
    {
        var secret = T("b", "b1");
        secret.Tags.Add("internal");
        var block = Columns("[1,1]", "c1", new[] { T("a", "a1") }, new[] { secret });
        var client = Render(block, new RenderOptions(ClientCopy: true));
        Assert.DoesNotContain("BRAVO-TEXT", client);
        Assert.Contains("ALPHA-TEXT", client);
        Assert.Contains("BRAVO-TEXT", Render(block));
    }

    [Fact]
    public void A_failing_child_draws_the_box_and_the_sibling_still_prints()
    {
        var text = Render(Columns("[1,1]", "c1", new[] { T("throwNow", "x1") }, new[] { T("b", "b1") }));
        Assert.Contains("This block could not be drawn", text);
        Assert.Contains("BRAVO-TEXT", text);
    }

    [Fact]
    public void Formula_without_a_bitmap_draws_nothing_and_does_not_fail()
    {
        var context = ReportTestContext.Sample() with { Suite = new ResolvedSuite() };
        var formula = ReportTestContext.Block("formula", "{\"testId\":\"kvp\"}", "f1");
        var text = Render(formula, null, context, T("a", "a1"));
        Assert.DoesNotContain("could not be drawn", text);
        Assert.Contains("ALPHA-TEXT", text);
    }

    [Fact]
    public void Formula_with_a_bitmap_draws_it()
    {
        var without = ReportTestContext.Sample() with { Suite = new ResolvedSuite() };
        var with = without with { Bitmaps = new Dictionary<string, byte[]> { ["formula:kvp"] = Png() } };
        var block = ReportTestContext.Block("formula", "{\"testId\":\"kvp\"}", "f1");
        var pdfWith = RenderPdf(with, new RenderOptions(), block);
        Assert.True(pdfWith.Length > RenderPdf(without, new RenderOptions(), block).Length);
    }

    [Fact]
    public void Formula_with_show_work_draws_both_bitmaps()
    {
        var baseContext = ReportTestContext.Sample() with { Suite = new ResolvedSuite() };
        var formulaOnly = baseContext with { Bitmaps = new Dictionary<string, byte[]> { ["formula:kvp"] = Png() } };
        var both = baseContext with
        {
            Bitmaps = new Dictionary<string, byte[]> { ["formula:kvp"] = Png(), ["work:kvp"] = Png() }
        };
        var block = ReportTestContext.Block("formula", "{\"testId\":\"kvp\",\"showWork\":true}", "f1");
        var pdfBoth = RenderPdf(both, new RenderOptions(), block);
        Assert.DoesNotContain("could not be drawn", string.Join(" ", PdfText.PageTexts(pdfBoth)));
        Assert.True(pdfBoth.Length > RenderPdf(formulaOnly, new RenderOptions(), block).Length);
    }

    [Fact]
    public void Chart_with_a_bitmap_draws_the_title_and_no_empty_note()
    {
        var context = ReportTestContext.Sample() with
        {
            Bitmaps = new Dictionary<string, byte[]> { ["chart:ch1"] = Png() }
        };
        var block = ReportTestContext.Block("chart", "{\"title\":\"Output history\",\"height\":120}", "ch1");
        var text = Render(block, null, context);
        Assert.Contains("OUTPUT HISTORY", text.ToUpperInvariant());
        Assert.DoesNotContain("No chart data", text);
    }

    private static byte[] WidePng(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.SteelBlue);
        using var image = SKImage.FromBitmap(bitmap);
        return image.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    [Fact]
    public void Chart_wider_than_its_cell_is_scaled_to_fit_and_the_other_cells_still_print()
    {
        var context = ReportTestContext.Sample() with
        {
            Bitmaps = new Dictionary<string, byte[]> { ["chart:ch1"] = WidePng(480, 160) }
        };
        var chart = ReportTestContext.Block("chart", "{\"title\":\"Output history\",\"height\":160}", "ch1");

        var text = Render(Columns("[1,1]", "c1", new[] { chart }, new[] { T("a", "a1") }), null, context);

        Assert.Contains("ALPHA-TEXT", text);
        Assert.Contains("OUTPUT HISTORY", text.ToUpperInvariant());
        Assert.DoesNotContain("could not be drawn", text);
    }

    [Fact]
    public void Chart_without_a_bitmap_prints_no_chart_data()
    {
        var block = ReportTestContext.Block("chart", "{\"title\":\"Output history\"}", "ch1");
        var text = Render(block);
        Assert.Contains("OUTPUT HISTORY", text.ToUpperInvariant());
        Assert.Contains("No chart data", text);
    }
}
