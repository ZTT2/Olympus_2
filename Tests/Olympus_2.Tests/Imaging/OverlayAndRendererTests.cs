using Avalonia.Headless.XUnit;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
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
        var png = ImageRenderer.RenderPng(Disc(), new WindowLevel(50, 100), false, new[] { a }, new ImageTextContent { SliceCounter = "1 / 1" }, scale: 2);
        using var bmp = SKBitmap.Decode(png);
        Assert.Equal(40, bmp.Width);
        Assert.Equal(40, bmp.Height);
    }

    private static int DarkPixels(byte[] png)
    {
        using var bmp = SKBitmap.Decode(png);
        var n = 0;
        for (var y = 0; y < bmp.Height; y++)
        for (var x = 0; x < bmp.Width; x++)
            if (bmp.GetPixel(x, y).Red < 128) n++;
        return n;
    }

    [Fact]
    public void Rendered_labels_sit_on_a_dark_box()
    {
        var f = new ImageFrame(200, 200, Enumerable.Repeat(1000f, 200 * 200).ToArray()) { RowSpacingMm = 1, ColumnSpacingMm = 1 };
        var a = Make(AnnotationKind.Distance, (40, 100), (120, 100));
        a.Measure(f);
        var wl = new WindowLevel(0, 100);
        var withText = DarkPixels(ImageRenderer.RenderPng(f, wl, false, new[] { a }, new ImageTextContent(), scale: 2));
        var without = DarkPixels(ImageRenderer.RenderPng(f, wl, false, new[] { a }, new ImageTextContent { ShowText = false }, scale: 2));
        Assert.True(withText >= 200);
        Assert.True(withText > without);
    }

    [Fact]
    public void A_probe_is_drawn_as_a_cross_at_any_scale()
    {
        var f = Disc();
        var a = Make(AnnotationKind.Probe, (10, 10));
        a.Measure(f);
        var none = new ImageTextContent { ShowText = false };
        var wl = new WindowLevel(50, 100);
        int Differing(int scale)
        {
            using var bare = SKBitmap.Decode(ImageRenderer.RenderPng(f, wl, false, Array.Empty<Annotation>(), none, scale));
            using var with = SKBitmap.Decode(ImageRenderer.RenderPng(f, wl, false, new[] { a }, none, scale));
            var n = 0;
            for (var y = 0; y < bare.Height; y++)
            for (var x = 0; x < bare.Width; x++)
                if (bare.GetPixel(x, y) != with.GetPixel(x, y)) n++;
            return n;
        }
        var one = Differing(1);
        var three = Differing(3);
        Assert.True(one > 0);
        Assert.True(three > one);
    }

    [AvaloniaFact]
    public async Task An_export_has_no_zoom_line()
    {
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(t.Path, 2);
        var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync(new[] { t.Path });
        await vm.ActivePane.LoadTask;
        Assert.NotNull(vm.BuildPng());
        Assert.Null(vm.ExportImageText().Zoom);
        vm.ShowImageText = false;
        Assert.False(vm.ExportImageText().ShowText);
    }
}
