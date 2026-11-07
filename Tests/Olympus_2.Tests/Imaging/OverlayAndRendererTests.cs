using Olympus_2.Models.Imaging;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using SkiaSharp;

namespace Olympus_2.Tests.Imaging;

public class OverlayAndRendererTests
{
    public OverlayAndRendererTests() => TestEnvironment.UseInvariantNumbers();

    private static ImageFrame Disc(double? spacing = 0.5, string units = "HU")
    {
        var v = new float[20 * 20];
        for (var y = 0; y < 20; y++)
        for (var x = 0; x < 20; x++)
            v[y * 20 + x] = x is >= 4 and < 8 && y is >= 4 and < 8 ? 100 : 0;
        return new ImageFrame(20, 20, v) { RowSpacingMm = spacing, ColumnSpacingMm = spacing, Units = units };
    }

    private static Annotation Make(AnnotationKind kind, params (double X, double Y)[] pts)
    {
        var a = new Annotation(kind);
        a.Points.AddRange(pts.Select(p => new PixelPoint(p.X, p.Y)));
        return a;
    }

    [Fact]
    public void Distance_value_text_in_mm()
    {
        var a = Make(AnnotationKind.Distance, (0, 0), (20, 0));
        a.Measure(Disc());
        Assert.Equal("10.0 mm", a.ValueText);
    }

    [Fact]
    public void Distance_value_text_in_px_without_spacing()
    {
        var a = Make(AnnotationKind.Distance, (0, 0), (20, 0));
        a.Measure(Disc(spacing: null));
        Assert.Equal("20.0 px", a.ValueText);
    }

    [Fact]
    public void Roi_value_text_has_mean_sd_area()
    {
        var a = Make(AnnotationKind.Rectangle, (4, 4), (8, 8));
        a.Measure(Disc());
        Assert.Equal("Mean 100.0 HU  SD 0.0  Area 4.0 mm²", a.ValueText);
        Assert.NotNull(a.Stats);
    }

    [Fact]
    public void Roi_value_text_without_spacing_has_no_area()
    {
        var a = Make(AnnotationKind.Rectangle, (4, 4), (8, 8));
        a.Measure(Disc(spacing: null, units: ""));
        Assert.Equal("Mean 100.0  SD 0.0", a.ValueText);
    }

    [Fact]
    public void Angle_and_probe_and_text_values()
    {
        var angle = Make(AnnotationKind.Angle, (10, 0), (0, 0), (0, 10));
        angle.Measure(Disc());
        Assert.Equal("90.0°", angle.ValueText);
        var probe = Make(AnnotationKind.Probe, (5.5, 5.5));
        probe.Measure(Disc());
        Assert.Equal("(5, 5): 100 HU", probe.ValueText);
        var text = Make(AnnotationKind.Text, (1, 1));
        text.Label = "Ring artifact";
        text.Measure(Disc());
        Assert.Equal("Ring artifact", text.ValueText);
    }

    [Fact]
    public void Layout_for_ellipse_has_shape_and_label()
    {
        var a = Make(AnnotationKind.Ellipse, (4, 4), (8, 8));
        a.Measure(Disc());
        var prims = OverlayLayout.Build(a);
        Assert.Contains(prims, p => p is OverlayEllipse);
        var label = Assert.Single(prims.OfType<OverlayText>());
        Assert.Equal(a.ValueText, label.Text);
    }

    [Fact]
    public void ToBgra_maps_window_edges_to_black_and_white()
    {
        var bgra = ImageRenderer.ToBgra(Disc(), new WindowLevel(50, 100), invert: false);
        Assert.Equal(20 * 20 * 4, bgra.Length);
        var inside = (5 * 20 + 5) * 4;
        Assert.Equal(255, bgra[inside]);
        Assert.Equal(255, bgra[inside + 3]);
        Assert.Equal(0, bgra[0]);
    }

    [Fact]
    public void Invert_flips_grey()
    {
        var bgra = ImageRenderer.ToBgra(Disc(), new WindowLevel(50, 100), invert: true);
        Assert.Equal(255, bgra[0]);
    }

    [Fact]
    public void Monochrome1_frame_is_shown_inverted()
    {
        var f = new ImageFrame(1, 1, new float[] { 0 }) { InvertDisplay = true };
        Assert.Equal(255, ImageRenderer.ToBgra(f, new WindowLevel(50, 100), invert: false)[0]);
    }

    [Fact]
    public void Colour_frame_ignores_window()
    {
        var f = new ImageFrame(1, 1, new float[] { 0 }) { Rgb = new uint[] { 0x112233 } };
        var bgra = ImageRenderer.ToBgra(f, new WindowLevel(0, 1), invert: false);
        Assert.Equal(new byte[] { 0x33, 0x22, 0x11, 0xFF }, bgra);
    }

    [Fact]
    public void RenderPng_produces_png_of_expected_size()
    {
        var a = Make(AnnotationKind.Distance, (0, 0), (10, 10));
        a.Measure(Disc());
        var png = ImageRenderer.RenderPng(Disc(), new WindowLevel(50, 100), false, new[] { a }, new[] { "1 / 1" }, scale: 2);
        using var bmp = SKBitmap.Decode(png);
        Assert.Equal(40, bmp.Width);
        Assert.Equal(40, bmp.Height);
    }
}
