using System;
using System.Collections.Generic;
using System.Linq;
using Docnet.Core;
using Docnet.Core.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using Xunit;

namespace Olympus_2.Tests.Reporting;

public class ReportRendererTests
{
    private sealed class TextRenderer(string type, string text) : IBlockRenderer
    {
        public string Type => type;
        public void Compose(IContainer container, ReportBlock block, ReportContext context) => container.Text(text);
    }

    private sealed class EmptyRenderer(string type, string text) : IBlockRenderer
    {
        public string Type => type;
        public void Compose(IContainer container, ReportBlock block, ReportContext context) => container.Text(text);
        public bool IsEmpty(ReportBlock block, ReportContext context) => true;
    }

    private sealed class ThrowNowRenderer : IBlockRenderer
    {
        public string Type => "throwNow";
        public void Compose(IContainer container, ReportBlock block, ReportContext context) =>
            throw new InvalidOperationException("boom now");
    }

    private sealed class ThrowAfterRenderer : IBlockRenderer
    {
        public string Type => "throwAfter";
        public void Compose(IContainer container, ReportBlock block, ReportContext context)
        {
            container.Text("PARTIAL-CONTENT");
            throw new InvalidOperationException("boom after");
        }
    }

    private sealed class CorruptImageRenderer : IBlockRenderer
    {
        public string Type => "corruptImage";
        public void Compose(IContainer container, ReportBlock block, ReportContext context) =>
            container.Image(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
    }

    private sealed class ColumnsRenderer : IBlockRenderer
    {
        public string Type => "cols";
        public void Compose(IContainer container, ReportBlock block, ReportContext context) =>
            ReportRenderer.ComposeBlocks(container, block.Children![0], context);
    }

    private static ReportBlock B(string type, string id) => ReportTestContext.Block(type, null, id);

    private static IReadOnlyDictionary<string, IBlockRenderer> Renderers(params IBlockRenderer[] all) =>
        all.ToDictionary(r => r.Type);

    private static ReportLayout Layout(string? font = null, string size = "Letter", string orientation = "portrait",
        double? margins = null, List<ReportBlock>? header = null, List<ReportBlock>? body = null, List<ReportBlock>? footer = null)
    {
        var layout = new ReportLayout
        {
            Header = header ?? new(),
            Body = body ?? new(),
            Footer = footer ?? new()
        };
        layout.Page.Size = size;
        layout.Page.Orientation = orientation;
        if (margins is { } m) layout.Page.Margins = m;
        if (font is not null) layout.Page.Font = font;
        return layout;
    }

    private static string AllText(byte[] pdf) =>
        string.Join("\n", PdfText.PageTexts(pdf)).Replace("\r", " ").Replace("\n", " ");

    private static (double Width, double Height) FirstPageSize(byte[] pdf)
    {
        using var reader = DocLib.Instance.GetDocReader(pdf, new PageDimensions(1.0));
        using var page = reader.GetPageReader(0);
        return (page.GetPageWidth(), page.GetPageHeight());
    }

    private static byte[] Render(ReportLayout layout, RenderOptions? options = null, params IBlockRenderer[] renderers) =>
        ReportRenderer.Render(layout, ReportTestContext.Sample(), options ?? new RenderOptions(), Renderers(renderers));

    [Fact]
    public void Letter_portrait_page_size()
    {
        var pdf = Render(Layout(body: new() { B("t", "1") }), null, new TextRenderer("t", "HELLO"));
        var (w, h) = FirstPageSize(pdf);
        Assert.InRange(w, 611, 613);
        Assert.InRange(h, 791, 793);
    }

    [Fact]
    public void A4_portrait_page_size()
    {
        var pdf = Render(Layout(size: "A4", body: new() { B("t", "1") }), null, new TextRenderer("t", "HELLO"));
        var (w, h) = FirstPageSize(pdf);
        Assert.InRange(w, 594, 596);
        Assert.InRange(h, 841, 843);
    }

    [Fact]
    public void Landscape_rotates_the_page()
    {
        var pdf = Render(Layout(orientation: "landscape", body: new() { B("t", "1") }), null, new TextRenderer("t", "HELLO"));
        var (w, h) = FirstPageSize(pdf);
        Assert.True(w > h);
    }

    [Theory]
    [InlineData(10.0)]
    [InlineData(120.0)]
    public void Margins_are_accepted_and_the_text_is_drawn(double margins)
    {
        var pdf = Render(Layout(margins: margins, body: new() { B("t", "1") }), null, new TextRenderer("t", "MARGIN-TEXT"));
        Assert.Contains("MARGIN-TEXT", AllText(pdf));
    }

    [Fact]
    public void Header_body_and_footer_all_print()
    {
        var layout = Layout(header: new() { B("h", "h1") }, body: new() { B("b", "b1") }, footer: new() { B("f", "f1") });
        var text = AllText(Render(layout, null, new TextRenderer("h", "HEAD-TEXT"), new TextRenderer("b", "BODY-TEXT"),
            new TextRenderer("f", "FOOT-TEXT")));
        Assert.Contains("HEAD-TEXT", text);
        Assert.Contains("BODY-TEXT", text);
        Assert.Contains("FOOT-TEXT", text);
    }

    [Fact]
    public void Body_blocks_print_in_layout_order()
    {
        var layout = Layout(body: new() { B("a", "1"), B("b", "2"), B("c", "3") });
        var text = AllText(Render(layout, null, new TextRenderer("a", "ALPHA"), new TextRenderer("b", "BRAVO"),
            new TextRenderer("c", "CHARLIE")));
        Assert.True(text.IndexOf("ALPHA", StringComparison.Ordinal) < text.IndexOf("BRAVO", StringComparison.Ordinal));
        Assert.True(text.IndexOf("BRAVO", StringComparison.Ordinal) < text.IndexOf("CHARLIE", StringComparison.Ordinal));
    }

    [Fact]
    public void When_true_keeps_the_block_and_false_leaves_it_out()
    {
        var keep = B("t", "1");
        keep.When = "{session.overall} = \"Incomplete\"";
        var drop = B("u", "2");
        drop.When = "{session.overall} = \"Fail\"";
        var text = AllText(Render(Layout(body: new() { keep, drop }), null, new TextRenderer("t", "KEPT-BLOCK"),
            new TextRenderer("u", "DROPPED-BLOCK")));
        Assert.Contains("KEPT-BLOCK", text);
        Assert.DoesNotContain("DROPPED-BLOCK", text);
    }

    [Fact]
    public void When_that_fails_to_evaluate_keeps_the_block()
    {
        var block = B("t", "1");
        block.When = "{session.noSuchVariable} = 1";
        var text = AllText(Render(Layout(body: new() { block }), null, new TextRenderer("t", "STILL-HERE")));
        Assert.Contains("STILL-HERE", text);
    }

    [Fact]
    public void Internal_block_is_left_out_only_on_a_client_copy()
    {
        var internalBlock = B("i", "1");
        internalBlock.Tags.Add("internal");
        var layout = Layout(body: new() { internalBlock, B("p", "2") });
        var renderers = new IBlockRenderer[] { new TextRenderer("i", "INTERNAL-NOTE"), new TextRenderer("p", "PUBLIC-NOTE") };

        var full = AllText(Render(layout, new RenderOptions(ClientCopy: false), renderers));
        var client = AllText(Render(layout, new RenderOptions(ClientCopy: true), renderers));

        Assert.Contains("INTERNAL-NOTE", full);
        Assert.DoesNotContain("INTERNAL-NOTE", client);
        Assert.Contains("PUBLIC-NOTE", client);
    }

    [Fact]
    public void Internal_child_is_left_out_of_a_client_copy_inside_a_child_list()
    {
        var internalChild = B("i", "c1");
        internalChild.Tags.Add("internal");
        var columns = B("cols", "1");
        columns.Children = new() { new() { internalChild, B("p", "c2") } };
        var layout = Layout(body: new() { columns });
        var renderers = new IBlockRenderer[] { new ColumnsRenderer(), new TextRenderer("i", "INTERNAL-CHILD"), new TextRenderer("p", "PUBLIC-CHILD") };

        var full = AllText(Render(layout, new RenderOptions(ClientCopy: false), renderers));
        var client = AllText(Render(layout, new RenderOptions(ClientCopy: true), renderers));

        Assert.Contains("INTERNAL-CHILD", full);
        Assert.DoesNotContain("INTERNAL-CHILD", client);
        Assert.Contains("PUBLIC-CHILD", client);
    }

    [Fact]
    public void HideWhenEmpty_leaves_out_an_empty_block_only_when_the_flag_is_set()
    {
        var hidden = ReportTestContext.Block("e", "{\"hideWhenEmpty\": true}", "1");
        var shown = ReportTestContext.Block("e", "{\"hideWhenEmpty\": false}", "2");
        var onlyHidden = AllText(Render(Layout(body: new() { hidden }), null, new EmptyRenderer("e", "EMPTY-BLOCK")));
        var onlyShown = AllText(Render(Layout(body: new() { shown }), null, new EmptyRenderer("e", "EMPTY-BLOCK")));
        Assert.DoesNotContain("EMPTY-BLOCK", onlyHidden);
        Assert.Contains("EMPTY-BLOCK", onlyShown);
    }

    [Fact]
    public void Compose_that_throws_at_once_draws_a_box_and_the_rest_prints()
    {
        var layout = Layout(body: new() { B("before", "1"), B("throwNow", "2"), B("after", "3") });
        var text = AllText(Render(layout, null, new TextRenderer("before", "BEFORE-TEXT"), new ThrowNowRenderer(),
            new TextRenderer("after", "AFTER-TEXT")));
        Assert.Contains("This block could not be drawn: throwNow", text);
        Assert.Contains("BEFORE-TEXT", text);
        Assert.Contains("AFTER-TEXT", text);
    }

    [Fact]
    public void Compose_that_adds_content_then_throws_draws_a_box_and_the_rest_prints()
    {
        var layout = Layout(body: new() { B("before", "1"), B("throwAfter", "2"), B("after", "3") });
        var text = AllText(Render(layout, null, new TextRenderer("before", "BEFORE-TEXT"), new ThrowAfterRenderer(),
            new TextRenderer("after", "AFTER-TEXT")));
        Assert.Contains("This block could not be drawn: throwAfter", text);
        Assert.DoesNotContain("PARTIAL-CONTENT", text);
        Assert.Contains("BEFORE-TEXT", text);
        Assert.Contains("AFTER-TEXT", text);
    }

    [Fact]
    public void Corrupt_picture_that_fails_only_at_layout_draws_a_box_and_the_rest_prints()
    {
        var layout = Layout(body: new() { B("before", "1"), B("corruptImage", "2"), B("after", "3") });
        var text = AllText(Render(layout, null, new TextRenderer("before", "BEFORE-TEXT"), new CorruptImageRenderer(),
            new TextRenderer("after", "AFTER-TEXT")));
        Assert.Contains("This block could not be drawn: corruptImage", text);
        Assert.Contains("BEFORE-TEXT", text);
        Assert.Contains("AFTER-TEXT", text);
    }

    [Fact]
    public void Failing_child_in_a_column_draws_its_box_and_the_column_stays()
    {
        var columns = B("cols", "1");
        columns.Children = new() { new() { B("t", "c1"), B("throwNow", "c2"), B("u", "c3") } };
        var text = AllText(Render(Layout(body: new() { columns }), null, new ColumnsRenderer(), new ThrowNowRenderer(),
            new TextRenderer("t", "CHILD-ONE"), new TextRenderer("u", "CHILD-THREE")));
        Assert.Contains("This block could not be drawn: throwNow", text);
        Assert.Contains("CHILD-ONE", text);
        Assert.Contains("CHILD-THREE", text);
    }

    [Fact]
    public void Unknown_block_type_draws_a_box_and_the_rest_prints()
    {
        var layout = Layout(body: new() { B("mystery", "1"), B("t", "2") });
        var text = AllText(Render(layout, null, new TextRenderer("t", "KNOWN-BLOCK")));
        Assert.Contains("This block could not be drawn: mystery", text);
        Assert.Contains("KNOWN-BLOCK", text);
    }

    [Fact]
    public void Formula_block_is_left_out_for_an_unlinked_legacy_session()
    {
        var context = ReportTestContext.Sample();
        Assert.Null(context.Suite);
        var layout = Layout(body: new() { B("formula", "1"), B("t", "2") });
        var text = AllText(ReportRenderer.Render(layout, context, new RenderOptions(),
            Renderers(new TextRenderer("formula", "FORMULA-BLOCK"), new TextRenderer("t", "OTHER-BLOCK"))));
        Assert.DoesNotContain("FORMULA-BLOCK", text);
        Assert.Contains("OTHER-BLOCK", text);
    }

    [Fact]
    public void Combined_document_has_both_reports_each_on_its_own_pages()
    {
        var one = (Layout(body: new() { B("one", "1") }), ReportTestContext.Sample());
        var two = (Layout(size: "A4", body: new() { B("two", "1") }), ReportTestContext.Sample());
        var pdf = ReportRenderer.RenderCombined(new[] { one, two }, "Site visit", new RenderOptions());
        // The public overload reads the registered block renderers, which know neither test type: both draw a box.
        var pages = PdfText.PageTexts(pdf);
        Assert.Equal(2, pages.Count);
        Assert.Contains("one", pages[0]);
        Assert.Contains("two", pages[1]);
    }

    [Fact]
    public void Combined_with_no_reports_throws()
    {
        Assert.Throws<ArgumentException>(() =>
            ReportRenderer.RenderCombined(Array.Empty<(ReportLayout, ReportContext)>(), "Empty", new RenderOptions()));
    }

    private static byte[] RenderWithRegisteredBlocks(ReportLayout layout, ReportContext? context = null) =>
        ReportRenderer.Render(layout, context ?? ReportTestContext.Sample(), new RenderOptions(), BlockRenderers.ByType);

    private static ReportBlock Real(string type, string props, string id) => ReportTestContext.Block(type, props, id);

    private static void AssertIsPdf(byte[] pdf) =>
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));

    [Fact]
    public void A_block_that_passes_alone_but_not_beside_a_tall_header_is_drawn_as_a_box()
    {
        var layout = Layout(
            header: new() { Real("spacer", "{\"height\":600}", "h1") },
            body: new() { Real("spacer", "{\"height\":200}", "b1"), Real("text", "{\"text\":\"AFTER-TEXT\"}", "b2") });

        var pdf = RenderWithRegisteredBlocks(layout);

        AssertIsPdf(pdf);
        Assert.Contains("AFTER-TEXT", AllText(pdf));
        Assert.Contains("could not be drawn", AllText(pdf));
    }

    [Fact]
    public void A_margin_too_large_for_the_page_still_gives_a_report_with_a_notice()
    {
        var layout = Layout(margins: 400, body: new() { Real("text", "{\"text\":\"MARGIN-BODY\"}", "b1") });

        var pdf = RenderWithRegisteredBlocks(layout);

        AssertIsPdf(pdf);
        var text = AllText(pdf);
        Assert.Contains("MARGIN-BODY", text);
        Assert.Contains("could not be laid out as designed", text);
    }

    [Fact]
    public void A_header_block_that_cannot_fit_the_page_is_boxed_and_the_body_still_prints()
    {
        var layout = Layout(
            header: new() { Real("spacer", "{\"height\":5000}", "h1") },
            body: new() { Real("text", "{\"text\":\"BODY-SURVIVES\"}", "b1") });

        var pdf = RenderWithRegisteredBlocks(layout);

        AssertIsPdf(pdf);
        Assert.Contains("BODY-SURVIVES", AllText(pdf));
    }

    [Fact]
    public void A_portrait_key_image_that_fits_a_bare_page_but_not_the_real_one_is_drawn_as_a_box()
    {
        byte[] png;
        using (var bitmap = new SkiaSharp.SKBitmap(14, 17))
        {
            bitmap.Erase(SkiaSharp.SKColors.SteelBlue);
            using var image = SkiaSharp.SKImage.FromBitmap(bitmap);
            png = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100).ToArray();
        }

        var context = ReportTestContext.Sample() with { KeyImages = new List<Olympus_2.Services.Imaging.ReportImage> { new(png, "Portrait view") } };
        var layout = Layout(
            header: new() { Real("spacer", "{\"height\":40}", "h1") },
            body: new() { Real("keyImages", "{\"perRow\":1}", "b1"), Real("text", "{\"text\":\"AFTER-IMAGE\"}", "b2") });

        var pdf = RenderWithRegisteredBlocks(layout, context);

        AssertIsPdf(pdf);
        Assert.Contains("AFTER-IMAGE", AllText(pdf));
    }

    [Fact]
    public void Missing_font_falls_back_to_Lato_without_failing()
    {
        var pdf = Render(Layout(font: "No Such Font Family 12345", body: new() { B("t", "1") }), null,
            new TextRenderer("t", "FONT-FALLBACK"));
        Assert.Contains("FONT-FALLBACK", AllText(pdf));
    }
}
