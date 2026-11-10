using System;
using System.Linq;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using SkiaSharp;
using Xunit;

namespace Olympus_2.Tests.Imaging;

public class ColourBarTests
{
    public ColourBarTests() => TestEnvironment.UseInvariantNumbers();

    static readonly MeasureText M = (t, size, _) => (t.Length * size * 0.5, size * 1.25);
    static readonly WindowLevel Wl = new(40, 400);

    /// <summary>A LUT whose entry i is opaque (R i, G 0x20, B 255 - i), so every entry is distinct.</summary>
    static ColourLut Rainbowish()
    {
        var entries = new uint[ColourLut.Size];
        for (var i = 0; i < entries.Length; i++)
            entries[i] = 0xFF000000u | ((uint)i << 16) | (0x20u << 8) | (uint)(255 - i);
        return new ColourLut("Test colours", entries);
    }

    static ImageTextContent Content(ColourLut? lut) => new ImageTextContent
    {
        Title = "CT",
        SliceCounter = "12 / 40",
        Letters = new EdgeLetters("R", "L", "A", "P"),
    }.WithColourBar(lut, Wl, colourFrame: false);

    static ImageTextPlan Plan(ImageTextContent c, double w = 900, double h = 700) =>
        ImageTextLayout.Arrange(c, Array.Empty<LabelRequest>(), w, h, 1.0, 1.0, M);

    [Fact]
    public void Non_grey_lut_gives_a_strip_on_the_right_edge_inside_the_pane()
    {
        var bar = Plan(Content(Rainbowish())).ColourBar;
        Assert.NotNull(bar);
        Assert.True(bar!.Strip.Right <= 900);
        Assert.True(bar.Strip.Right > 900 - 30);
        Assert.True(bar.Strip.Y >= 0 && bar.Strip.Bottom <= 700);
        Assert.True(bar.Strip.Height > 100);
    }

    [Fact]
    public void Grey_lut_gives_no_colour_bar()
    {
        Assert.Null(Plan(Content(ColourLuts.Grey)).ColourBar);
        Assert.Null(Plan(Content(null)).ColourBar);
    }

    [Fact]
    public void Image_text_off_gives_no_colour_bar()
    {
        Assert.Null(Plan(Content(Rainbowish()) with { ShowText = false }).ColourBar);
    }

    [Fact]
    public void Colour_frame_gives_no_colour_bar()
    {
        var c = new ImageTextContent().WithColourBar(Rainbowish(), Wl, colourFrame: true);
        Assert.Null(Plan(c).ColourBar);
    }

    [Fact]
    public void Labels_carry_the_window_top_and_bottom()
    {
        var bar = Plan(Content(Rainbowish())).ColourBar!;
        Assert.Equal("240", bar.TopLabel.Runs.Single().Text);
        Assert.Equal("-160", bar.BottomLabel.Runs.Single().Text);
        Assert.True(bar.TopLabel.Box.Bottom <= bar.Strip.Y);
        Assert.True(bar.BottomLabel.Box.Y >= bar.Strip.Bottom);
    }

    [Fact]
    public void Colour_bar_does_not_overlap_the_other_image_text()
    {
        var plan = Plan(Content(Rainbowish()));
        var bar = plan.ColourBar!;
        var others = new[] { plan.TopLeft, plan.TopRight, plan.BottomLeft, plan.BottomRight }
            .Where(b => b != null).Select(b => b!.Box).Concat(plan.Letters.Select(b => b.Box));
        foreach (var box in others)
        {
            Assert.False(box.Intersects(bar.Strip));
            Assert.False(box.Intersects(bar.TopLabel.Box));
            Assert.False(box.Intersects(bar.BottomLabel.Box));
        }
    }

    static ImageFrame Flat() => new(300, 200, new float[300 * 200]);

    [Fact]
    public void RenderPng_strip_runs_from_the_top_colour_to_the_bottom_colour()
    {
        var lut = Rainbowish();
        var png = ImageRenderer.RenderPng(Flat(), Wl, false, Array.Empty<Annotation>(),
            new ImageTextContent(), scale: 1, lut: lut);
        using var bmp = SKBitmap.Decode(png);
        // 300 x 200 pane: strip is 12 wide at x 280..292 and half the height, rows 50..149.
        Assert.Equal(new SKColor(0xFF, 0x20, 0x00), bmp.GetPixel(286, 50));
        Assert.Equal(new SKColor(0x00, 0x20, 0xFF), bmp.GetPixel(286, 149));
    }

    [Fact]
    public void RenderPng_with_image_text_off_has_no_strip()
    {
        var lut = Rainbowish();
        var off = ImageRenderer.RenderPng(Flat(), Wl, false, Array.Empty<Annotation>(),
            new ImageTextContent { ShowText = false }, scale: 1, lut: lut);
        using var bmp = SKBitmap.Decode(off);
        // The flat frame has one value, so without a strip every pixel has the same colour.
        Assert.Equal(bmp.GetPixel(286, 50), bmp.GetPixel(286, 149));
    }

    [Fact]
    public void RenderPng_grey_lut_is_byte_for_byte_the_same_as_no_lut()
    {
        var none = ImageRenderer.RenderPng(Flat(), Wl, false, Array.Empty<Annotation>(), new ImageTextContent(), scale: 1);
        var grey = ImageRenderer.RenderPng(Flat(), Wl, false, Array.Empty<Annotation>(), new ImageTextContent(), scale: 1, lut: ColourLuts.Grey);
        Assert.Equal(none, grey);
    }
}
