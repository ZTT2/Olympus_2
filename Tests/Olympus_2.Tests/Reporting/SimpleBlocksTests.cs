using System;
using System.Collections.Generic;
using System.Linq;
using Docnet.Core;
using Docnet.Core.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Olympus_2.Services.Reporting.Blocks;
using SkiaSharp;
using Xunit;

namespace Olympus_2.Tests.Reporting;

public class SimpleBlocksTests
{
    private static IReadOnlyDictionary<string, IBlockRenderer> Renderers() =>
        SimpleBlocks.All.ToDictionary(r => r.Type);

    private static byte[] Render(ReportContext context, params ReportBlock[] blocks) =>
        ReportRenderer.Render(new ReportLayout { Body = blocks.ToList() }, context, new RenderOptions(), Renderers());

    private static string AllText(byte[] pdf) => string.Join(" ", PdfText.PageTexts(pdf));

    private static byte[] TinyPng()
    {
        using var bitmap = new SKBitmap(2, 2);
        bitmap.Erase(SKColors.Red);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    [Fact]
    public void TextExpandsTokensAndOptionalSegment()
    {
        var block = ReportTestContext.Block("text",
            @"{""text"":""Site {site.name}[[, Room {unit.room}]] for {unit.make}""}");

        var withRoom = AllText(Render(ReportTestContext.Sample(), block));
        Assert.Contains("Riverside Imaging", withRoom);
        Assert.Contains("Room 2", withRoom);
        Assert.Contains("Acme", withRoom);
        Assert.DoesNotContain("{site.name}", withRoom);

        var noRoom = ReportTestContext.Sample();
        noRoom.Unit.Room = string.Empty;
        var withoutRoom = AllText(Render(noRoom, block));
        Assert.Contains("Riverside Imaging", withoutRoom);
        Assert.DoesNotContain("Room", withoutRoom);
    }

    [Fact]
    public void TextStylesAndAlignmentsDrawWithoutFailureBox()
    {
        var styles = new[] { "body", "title", "subtitle", "caption", "small" };
        var aligns = new[] { "left", "center", "right" };
        var blocks = new List<ReportBlock>();
        foreach (var style in styles)
        {
            foreach (var align in aligns)
            {
                blocks.Add(ReportTestContext.Block("text",
                    $@"{{""text"":""Style {style} {align}"",""style"":""{style}"",""align"":""{align}""}}",
                    $"{style}-{align}"));
            }
        }

        var text = AllText(Render(ReportTestContext.Sample(), blocks.ToArray()));

        foreach (var style in styles)
        {
            foreach (var align in aligns)
            {
                Assert.Contains($"Style {style} {align}", text);
            }
        }

        Assert.DoesNotContain("could not be drawn", text);
    }

    [Fact]
    public void PageTokensPrintPageNumberAndCount()
    {
        var pdf = Render(ReportTestContext.Sample(),
            ReportTestContext.Block("text", @"{""text"":""Page {page.number} of {page.count}""}", "t1"),
            ReportTestContext.Block("pageBreak", null, "pb"),
            ReportTestContext.Block("text", @"{""text"":""Page {page.number} of {page.count}""}", "t2"));

        var pages = PdfText.PageTexts(pdf);

        Assert.Equal(2, pages.Count);
        Assert.Contains("Page 1 of 2", pages[0]);
        Assert.Contains("Page 2 of 2", pages[1]);
    }

    [Fact]
    public void HeadingLevelsPrintTheirText()
    {
        var pdf = Render(ReportTestContext.Sample(),
            ReportTestContext.Block("heading", @"{""text"":""Level One Heading"",""level"":1}", "h1"),
            ReportTestContext.Block("heading", @"{""text"":""Level Two Heading"",""level"":2}", "h2"),
            ReportTestContext.Block("heading", @"{""text"":""Level Three Heading"",""level"":3}", "h3"));

        var text = AllText(pdf);

        Assert.Contains("Level One Heading", text);
        Assert.Contains("Level Two Heading", text);
        Assert.Contains("Level Three Heading", text);
        Assert.DoesNotContain("could not be drawn", text);
    }

    [Fact]
    public void SpacerRuleAndPageBreakDraw()
    {
        var pdf = Render(ReportTestContext.Sample(),
            ReportTestContext.Block("text", @"{""text"":""Before break""}", "t1"),
            ReportTestContext.Block("spacer", @"{""height"":30}", "s1"),
            ReportTestContext.Block("rule", @"{""thickness"":0.5,""color"":""accent""}", "r1"),
            ReportTestContext.Block("rule", null, "r2"),
            ReportTestContext.Block("pageBreak", null, "pb"),
            ReportTestContext.Block("text", @"{""text"":""After break""}", "t2"));

        var pages = PdfText.PageTexts(pdf);

        Assert.Equal(2, pages.Count);
        Assert.Contains("Before break", pages[0]);
        Assert.Contains("After break", pages[1]);
    }

    [Fact]
    public void PageBreakAloneMakesTwoPages()
    {
        var pdf = Render(ReportTestContext.Sample(),
            ReportTestContext.Block("text", @"{""text"":""First""}", "t1"),
            ReportTestContext.Block("pageBreak", null, "pb"),
            ReportTestContext.Block("text", @"{""text"":""Second""}", "t2"));

        Assert.Equal(2, PdfText.PageTexts(pdf).Count);
    }

    [Fact]
    public void ImagePrintsItsCaption()
    {
        var context = ReportTestContext.Sample() with
        {
            Bitmaps = new Dictionary<string, byte[]>
            {
                ["image:ReportTemplates/images/sample.png"] = TinyPng()
            }
        };

        var pdf = Render(context,
            ReportTestContext.Block("image",
                @"{""image"":""ReportTemplates/images/sample.png"",""caption"":""Figure one"",""width"":60,""align"":""center""}",
                "img"));

        var text = AllText(pdf);
        Assert.Contains("Figure one", text);
        Assert.DoesNotContain("Picture missing", text);
        Assert.DoesNotContain("could not be drawn", text);
    }

    /// <summary>The ink (not near white) of the first page at the given scale: left, top, right and bottom in pixels; null when blank.</summary>
    private static (int Left, int Top, int Right, int Bottom)? Ink(byte[] pdf, double scale = 1.0)
    {
        using var reader = DocLib.Instance.GetDocReader(pdf, new PageDimensions(scale));
        using var page = reader.GetPageReader(0);
        var width = page.GetPageWidth();
        var height = page.GetPageHeight();
        var raw = page.GetImage();
        int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var i = (y * width + x) * 4;
                if (raw[i] > 160 && raw[i + 1] > 160 && raw[i + 2] > 160) continue;
                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y);
            }
        return right < 0 ? null : (left, top, right, bottom);
    }

    [Fact]
    public void ImageWithAFixedWidthIsAlignedAsAWholeNotInsideItsWidth()
    {
        var context = ReportTestContext.Sample() with
        {
            Bitmaps = new Dictionary<string, byte[]> { ["image:p.png"] = TinyPng() }
        };

        var left = Ink(Render(context, ReportTestContext.Block("image", @"{""image"":""p.png"",""width"":100}", "i1")))!.Value;
        var centre = Ink(Render(context, ReportTestContext.Block("image", @"{""image"":""p.png"",""width"":100,""align"":""center""}", "i1")))!.Value;
        var right = Ink(Render(context, ReportTestContext.Block("image", @"{""image"":""p.png"",""width"":100,""align"":""right""}", "i1")))!.Value;

        Assert.InRange(left.Left, 40, 46);       // the 43.2 pt margin
        Assert.InRange(centre.Left, 250, 262);   // (612 - 100) / 2
        Assert.InRange(right.Left, 465, 472);    // 612 - 43.2 - 100
    }

    [Fact]
    public void ImageThatDoesNotFitTheRestOfThePageMovesToTheNextPageInsteadOfShrinking()
    {
        var context = ReportTestContext.Sample() with
        {
            Bitmaps = new Dictionary<string, byte[]> { ["image:p.png"] = TinyPng() }
        };

        var pdf = Render(context,
            ReportTestContext.Block("spacer", @"{""height"":650}", "s1"),
            ReportTestContext.Block("image", @"{""image"":""p.png"",""caption"":""Moved figure""}", "i1"));

        var pages = PdfText.PageTexts(pdf);
        Assert.Equal(2, pages.Count);
        Assert.Contains("Moved figure", pages[1]);
    }

    [Fact]
    public void HeadingPageTokensTakeTheHeadingStyle()
    {
        var heading = Render(ReportTestContext.Sample(), ReportTestContext.Block("heading", @"{""text"":""{page.number}"",""level"":3}", "h1"));
        var text = Render(ReportTestContext.Sample(), ReportTestContext.Block("text", @"{""text"":""{page.number}""}", "t1"));

        var h = Ink(heading, 2.0)!.Value;
        var t = Ink(text, 2.0)!.Value;

        // An 11 pt semi-bold digit is taller than the 9 pt page default the text block uses.
        Assert.True(h.Bottom - h.Top > t.Bottom - t.Top + 2, $"heading {h.Bottom - h.Top} px, text {t.Bottom - t.Top} px");
    }

    [Fact]
    public void TextSizeSemiboldAndLetterSpacingChangeHowItPrints()
    {
        const string words = "HEADER LINE OF A REPORT";
        var plain = Ink(Render(ReportTestContext.Sample(), ReportTestContext.Block("text", $@"{{""text"":""{words}""}}", "t1")), 2.0)!.Value;
        var larger = Ink(Render(ReportTestContext.Sample(), ReportTestContext.Block("text", $@"{{""text"":""{words}"",""size"":14}}", "t1")), 2.0)!.Value;
        var spaced = Ink(Render(ReportTestContext.Sample(), ReportTestContext.Block("text", $@"{{""text"":""{words}"",""letterSpacing"":0.08}}", "t1")), 2.0)!.Value;
        var semibold = Ink(Render(ReportTestContext.Sample(), ReportTestContext.Block("text", $@"{{""text"":""{words}"",""semibold"":true}}", "t1")), 2.0)!.Value;

        Assert.True(larger.Bottom - larger.Top > plain.Bottom - plain.Top + 4, "size makes the text taller");
        Assert.True(spaced.Right - spaced.Left > plain.Right - plain.Left + 10, "letter spacing makes the text wider");
        Assert.True(semibold.Right - semibold.Left > plain.Right - plain.Left, "semi-bold makes the text wider");
    }

    [Fact]
    public void MissingPictureDrawsPlaceholderAndLaterBlocksStillPrint()
    {
        var pdf = Render(ReportTestContext.Sample(),
            ReportTestContext.Block("image",
                @"{""image"":""ReportTemplates/images/gone.png"",""caption"":""Test equipment photo""}", "img"),
            ReportTestContext.Block("text", @"{""text"":""Still printed after the missing picture""}", "t1"));

        var text = AllText(pdf);
        Assert.Contains("Picture missing: Test equipment photo", text);
        Assert.Contains("Still printed after the missing picture", text);
        Assert.DoesNotContain("could not be drawn", text);
    }

    [Fact]
    public void EmptyPictureUsesStoredPathInPlaceholder()
    {
        var context = ReportTestContext.Sample() with
        {
            Bitmaps = new Dictionary<string, byte[]>
            {
                ["image:ReportTemplates/images/empty.png"] = System.Array.Empty<byte>()
            }
        };

        var pdf = Render(context,
            ReportTestContext.Block("image", @"{""image"":""ReportTemplates/images/empty.png""}", "img"),
            ReportTestContext.Block("text", @"{""text"":""Report still made""}", "t1"));

        var text = AllText(pdf);
        Assert.Contains("Picture missing: ReportTemplates/images/empty.png", text);
        Assert.Contains("Report still made", text);
    }
}
