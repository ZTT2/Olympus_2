using Olympus_2.Models.Imaging;

namespace Olympus_2.Tests.Imaging;

public class RoiAndProfileTests
{
    private static ImageFrame Field(int w, int h, Func<int, int, float> value, double? spacing = 0.5)
    {
        var v = new float[w * h];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
            v[y * w + x] = value(x, y);
        return new ImageFrame(w, h, v) { RowSpacingMm = spacing, ColumnSpacingMm = spacing };
    }

    [Fact]
    public void Rectangle_stats_on_known_block()
    {
        var f = Field(10, 10, (x, y) => x is >= 2 and <= 5 && y is >= 2 and <= 5 ? 100 : 0);
        var s = RoiStatistics.Compute(f, RoiShape.Rectangle, new[] { new PixelPoint(2, 2), new PixelPoint(6, 6) })!;
        Assert.Equal(100, s.Mean, 6);
        Assert.Equal(0, s.StandardDeviation, 6);
        Assert.Equal(16, s.PixelCount);
        Assert.Equal(16 * 0.25, s.AreaMm2!.Value, 6);
        Assert.Equal(100, s.Min);
        Assert.Equal(100, s.Max);
    }

    [Fact]
    public void Ellipse_includes_centre_pixels_only()
    {
        var f = Field(20, 20, (_, _) => 1);
        var s = RoiStatistics.Compute(f, RoiShape.Ellipse, new[] { new PixelPoint(5, 5), new PixelPoint(15, 15) })!;
        Assert.InRange(s.PixelCount, 76, 81);
    }

    [Fact]
    public void Corners_in_any_order_give_the_same_rectangle()
    {
        var f = Field(10, 10, (x, _) => x);
        var a = RoiStatistics.Compute(f, RoiShape.Rectangle, new[] { new PixelPoint(2, 2), new PixelPoint(6, 6) })!;
        var b = RoiStatistics.Compute(f, RoiShape.Rectangle, new[] { new PixelPoint(6, 6), new PixelPoint(2, 2) })!;
        Assert.Equal(a, b);
    }

    [Fact]
    public void Freehand_triangle_counts_pixel_centres_inside()
    {
        var f = Field(12, 12, (_, _) => 1);
        var s = RoiStatistics.Compute(f, RoiShape.Freehand, new[] { new PixelPoint(0, 0), new PixelPoint(10, 0), new PixelPoint(0, 10) })!;
        Assert.Equal(45, s.PixelCount);
    }

    [Fact]
    public void Sd_is_sample_sd()
    {
        var f = Field(4, 1, (x, _) => x + 1, spacing: 1);
        var s = RoiStatistics.Compute(f, RoiShape.Rectangle, new[] { new PixelPoint(0, 0), new PixelPoint(4, 1) })!;
        Assert.Equal(2.5, s.Mean, 6);
        Assert.Equal(1.2910, s.StandardDeviation, 4);
    }

    [Fact]
    public void Area_is_null_without_spacing()
    {
        var f = Field(4, 4, (_, _) => 1, spacing: null);
        Assert.Null(RoiStatistics.Compute(f, RoiShape.Rectangle, new[] { new PixelPoint(0, 0), new PixelPoint(2, 2) })!.AreaMm2);
    }

    [Fact]
    public void Roi_outside_the_image_is_null()
    {
        var f = Field(4, 4, (_, _) => 1);
        Assert.Null(RoiStatistics.Compute(f, RoiShape.Rectangle, new[] { new PixelPoint(10, 10), new PixelPoint(12, 12) }));
    }

    [Fact]
    public void Too_few_points_or_a_degenerate_shape_give_no_statistics()
    {
        var f = Field(10, 10, (_, _) => 1);
        Assert.Null(RoiStatistics.Compute(f, RoiShape.Rectangle, new[] { new PixelPoint(2, 2) }));
        Assert.Null(RoiStatistics.Compute(f, RoiShape.Freehand, new[] { new PixelPoint(0, 0), new PixelPoint(5, 5) }));
        Assert.Null(RoiStatistics.Compute(f, RoiShape.Ellipse, new[] { new PixelPoint(5, 5), new PixelPoint(5, 5) }));
    }

    [Fact]
    public void Fwhm_is_null_for_a_flat_profile_or_fewer_than_three_samples()
    {
        var flat = LineProfile.Sample(Field(40, 3, (_, _) => 7), new PixelPoint(0, 1.5), new PixelPoint(40, 1.5));
        Assert.Null(LineProfile.Fwhm(flat));
        Assert.Null(LineProfile.Fwhm(new ProfileData(new[] { 0.0, 1 }, new[] { 0.0, 5 }, true)));
    }

    [Fact]
    public void A_profile_running_past_the_image_edge_repeats_the_edge_value()
    {
        var f = Field(10, 3, (x, _) => x);
        var p = LineProfile.Sample(f, new PixelPoint(0, 1.5), new PixelPoint(20, 1.5));
        Assert.Equal(9, p.Values[^1], 6);
        Assert.Equal(0, p.Values[0], 6);
    }

    [Fact]
    public void Fwhm_of_top_hat_equals_its_width()
    {
        var f = Field(40, 3, (x, _) => x is >= 15 and <= 24 ? 100 : 0);
        var p = LineProfile.Sample(f, new PixelPoint(0, 1.5), new PixelPoint(40, 1.5));
        Assert.True(p.DistancesInMm);
        Assert.Equal(5.0, LineProfile.Fwhm(p)!.Value, 1);
    }

    [Fact]
    public void Fwhm_null_when_peak_at_edge()
    {
        var f = Field(40, 3, (x, _) => x < 10 ? 100 : 0);
        Assert.Null(LineProfile.Fwhm(LineProfile.Sample(f, new PixelPoint(0, 1.5), new PixelPoint(40, 1.5))));
    }

    [Fact]
    public void Profile_without_spacing_is_in_pixels()
    {
        var f = Field(10, 3, (_, _) => 1, spacing: null);
        var p = LineProfile.Sample(f, new PixelPoint(0, 1.5), new PixelPoint(10, 1.5));
        Assert.False(p.DistancesInMm);
        Assert.Equal(10, p.Distances[^1], 6);
    }
}
