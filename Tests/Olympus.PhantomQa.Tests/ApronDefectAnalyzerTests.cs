using Olympus.PhantomQa.Xray;

namespace Olympus.PhantomQa.Tests;

/// <summary>B5.30: defect area and length on synthetic apron images with holes of a known size.</summary>
public class ApronDefectAnalyzerTests
{
    private const int W = 200, H = 160;

    // A scale marker of 10 cm along 100 pixels: 0.1 cm per pixel, so one pixel is 0.01 cm².
    private static readonly ApronScaleMarker Marker = new(10, 10, 110, 10, 10);
    private static readonly ApronRect Apron = new(20, 30, 180, 150);

    private static float[] Image(float apron = 100, float beam = 400)
    {
        var v = new float[W * H];
        for (var y = 0; y < H; y++)
            for (var x = 0; x < W; x++)
                v[y * W + x] = Apron.Contains(x, y) ? apron : beam;
        return v;
    }

    private static void Hole(float[] v, int x0, int y0, int w, int h, float value = 300)
    {
        for (var y = y0; y < y0 + h; y++)
            for (var x = x0; x < x0 + w; x++) v[y * W + x] = value;
    }

    [Fact]
    public void A_hole_has_its_known_area_and_length_and_the_beam_around_the_apron_is_not_counted()
    {
        var v = Image();
        Hole(v, 60, 60, 10, 10);   // 100 pixels = 1 cm², 10 px (14.1 px diagonal) across
        var r = ApronDefectAnalyzer.Measure(v, W, H, Apron, Marker, []);
        var d = Assert.Single(r.Defects);
        Assert.Equal(0.1, r.CmPerPixel, 9);
        Assert.Equal(100, d.PixelCount);
        Assert.Equal(1.0, d.AreaCm2, 9);
        Assert.Equal(Math.Sqrt(2) * 10 * 0.1, d.LengthCm, 6);   // the corner to corner diagonal of the 1 cm square
        Assert.Equal(ApronDefectAnalyzer.Elsewhere, d.Region);
        Assert.Equal(65, d.CentroidX, 6);
    }

    [Fact]
    public void A_thin_crack_has_its_length_and_a_diagonal_crack_is_one_defect()
    {
        var v = Image();
        Hole(v, 40, 100, 40, 1);   // 40 x 1 pixels = 0.4 cm², 4 cm long (plus the pixel's width)
        for (var i = 0; i < 20; i++) v[(50 + i) * W + 120 + i] = 300;   // a diagonal line of single pixels
        var r = ApronDefectAnalyzer.Measure(v, W, H, Apron, Marker, [], new ApronDefectSettings(MinAreaCm2: 0.005));
        Assert.Equal(2, r.Defects.Count);
        var crack = r.Defects.Single(d => d.PixelCount == 40);
        Assert.Equal(0.4, crack.AreaCm2, 9);
        Assert.Equal(Math.Sqrt(40 * 40 + 1) * 0.1, crack.LengthCm, 6);
        Assert.Equal(20, r.Defects.Single(d => d.PixelCount == 20).PixelCount);
    }

    [Fact]
    public void Defects_are_numbered_largest_first_tagged_by_region_and_small_pieces_are_counted_but_not_listed()
    {
        var v = Image();
        Hole(v, 100, 100, 20, 10);   // 2 cm²
        Hole(v, 50, 50, 5, 5);       // 0.25 cm², inside the thyroid rectangle
        Hole(v, 140, 120, 1, 1);     // 0.01 cm², below the listing filter
        Hole(v, 30, 140, 1, 1);      // also below it
        var tagged = new[] { new ApronTaggedRegion("Thyroid", new ApronRect(40, 40, 70, 70)) };
        var r = ApronDefectAnalyzer.Measure(v, W, H, Apron, Marker, tagged, new ApronDefectSettings(MinAreaCm2: 0.02));
        Assert.Equal([1, 2], r.ListedDefects.Select(d => d.Index));
        Assert.Equal(["Elsewhere", "Thyroid"], r.ListedDefects.Select(d => d.Region));
        Assert.Equal(4, r.Defects.Count);
        Assert.Equal(2.27, r.TotalAreaCm2, 9);   // the two one-pixel pieces still count in the total
    }

    [Fact]
    public void A_dark_defect_image_needs_the_darker_setting_and_noise_alone_gives_no_defect()
    {
        var v = Image();
        Hole(v, 60, 60, 4, 4, value: 20);
        Assert.Empty(ApronDefectAnalyzer.Measure(v, W, H, Apron, Marker, []).Defects);
        var dark = ApronDefectAnalyzer.Measure(v, W, H, Apron, Marker, [], new ApronDefectSettings(DefectsAreBrighter: false));
        Assert.Equal(0.16, Assert.Single(dark.Defects).AreaCm2, 9);

        var rng = new Random(3);
        var noisy = Image();
        for (var i = 0; i < noisy.Length; i++) noisy[i] += (float)(rng.NextDouble() * 2 - 1);
        Assert.Empty(ApronDefectAnalyzer.Measure(noisy, W, H, Apron, Marker, []).Defects);
    }

    [Fact]
    public void Polarity_is_worked_out_from_the_beam_outside_the_apron_and_recorded()
    {
        // Beam brighter than the apron: a hole is brighter, a dark spot is not a hole.
        var bright = Image(apron: 100, beam: 400);
        Hole(bright, 60, 60, 4, 4, value: 300);
        var r = ApronDefectAnalyzer.Measure(bright, W, H, Apron, Marker, []);
        Assert.True(r.DefectsAreBrighter);
        Assert.Equal(0.16, Assert.Single(r.Defects).AreaCm2, 9);
        Assert.Contains("brighter", r.PolarityText);

        // The same geometry with the beam darker than the apron (an inverted display or MONOCHROME1 stored values): the hole is darker.
        var inverted = Image(apron: 300, beam: 50);
        Hole(inverted, 60, 60, 4, 4, value: 100);
        var q = ApronDefectAnalyzer.Measure(inverted, W, H, Apron, Marker, []);
        Assert.False(q.DefectsAreBrighter);
        Assert.Equal(0.16, Assert.Single(q.Defects).AreaCm2, 9);
        Assert.Contains("darker", q.PolarityText);
        Assert.Contains(q.Notes, n => n.StartsWith("Polarity from the image"));

        // A forced polarity wins over the image.
        var forced = ApronDefectAnalyzer.Measure(inverted, W, H, Apron, Marker, [], new ApronDefectSettings(DefectsAreBrighter: true));
        Assert.Empty(forced.Defects);
        Assert.Contains(forced.Notes, n => n.Contains("No defects were found"));
    }

    [Fact]
    public void A_defect_takes_the_strictest_region_any_of_its_pixels_touches_and_a_region_outside_the_apron_is_noted()
    {
        var v = Image();
        Hole(v, 60, 60, 20, 4);   // spans x 60..79: only its left end lies in the thyroid rectangle
        var thyroid = new ApronTaggedRegion("Thyroid", new ApronRect(40, 40, 62, 90));
        var critical = new ApronTaggedRegion("Critical organs", new ApronRect(50, 50, 120, 120));   // overlaps the thyroid rectangle and the whole hole
        var r = ApronDefectAnalyzer.Measure(v, W, H, Apron, Marker, [thyroid, critical]);
        Assert.Equal("Thyroid", Assert.Single(r.Defects).Region);
        Assert.Equal("Critical organs", ApronDefectAnalyzer.Measure(v, W, H, Apron, Marker, [critical]).Defects[0].Region);
        var outside = ApronDefectAnalyzer.Measure(v, W, H, Apron, Marker, [new ApronTaggedRegion("Thyroid", new ApronRect(0, 0, 10, 10))]);
        Assert.Contains(outside.Notes, n => n.Contains("outside the apron rectangle"));
        var partly = ApronDefectAnalyzer.Measure(v, W, H, Apron, Marker, [new ApronTaggedRegion("Thyroid", new ApronRect(10, 20, 50, 60))]);
        Assert.Contains(partly.Notes, n => n.Contains("reaches outside"));
    }

    [Fact]
    public void A_bad_marker_or_rectangle_is_refused_and_a_rectangle_that_takes_in_the_beam_is_noted()
    {
        var v = Image();
        Assert.Throws<ArgumentException>(() => ApronDefectAnalyzer.Measure(v, W, H, Apron, new ApronScaleMarker(5, 5, 5, 5, 10), []));
        Assert.Throws<ArgumentException>(() => ApronDefectAnalyzer.Measure(v, W, H, Apron, new ApronScaleMarker(0, 0, 10, 0, 0), []));
        Assert.Throws<ArgumentException>(() => ApronDefectAnalyzer.Measure(v, W, H, new ApronRect(10, 10, 11, 11), Marker, []));
        var wide = ApronDefectAnalyzer.Measure(v, W, H, new ApronRect(0, 0, 90, H), Marker, []);   // 40 % beam, 60 % apron
        Assert.Contains(wide.Notes, n => n.Contains("beam"));
    }
}
