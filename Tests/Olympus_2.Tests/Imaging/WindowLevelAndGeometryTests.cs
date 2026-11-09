using Olympus_2.Models.Imaging;

namespace Olympus_2.Tests.Imaging;

public class WindowLevelAndGeometryTests
{
    private static ImageFrame Frame(float[] values, int w, int h, double? row = 1, double? col = 1,
        double? wc = null, double? ww = null, double[]? position = null, double[]? orientation = null) =>
        new(w, h, values)
        {
            RowSpacingMm = row,
            ColumnSpacingMm = col,
            HeaderWindowCentre = wc,
            HeaderWindowWidth = ww,
            Position = position,
            Orientation = orientation,
        };

    [Fact]
    public void Map_matches_dicom_formula()
    {
        var wl = new WindowLevel(40, 400);
        Assert.Equal(0, wl.Map(-161));
        Assert.Equal(255, wl.Map(241));
        Assert.InRange(wl.Map(40), 127, 128);
    }

    [Fact]
    public void Width_below_one_is_clamped()
    {
        var wl = new WindowLevel(10, 0);
        Assert.Equal(1, wl.Width);
        Assert.Equal(0, wl.Map(9));
        Assert.Equal(255, wl.Map(11));
    }

    [Fact]
    public void Default_uses_header_window_when_present() =>
        Assert.Equal(new WindowLevel(40, 400), WindowLevel.Default(Frame(new float[4], 2, 2, wc: 40, ww: 400)));

    [Fact]
    public void Default_uses_percentiles_otherwise()
    {
        var values = Enumerable.Range(0, 101).Select(i => (float)i).ToArray();
        var wl = WindowLevel.Default(Frame(values, 101, 1));
        Assert.Equal(50, wl.Centre, 6);
        Assert.Equal(98, wl.Width, 6);
    }

    [Fact]
    public void Ct_presets_in_order()
    {
        var p = WindowPresets.For("CT");
        Assert.Equal(new[] { "Soft tissue", "Lung", "Bone", "Brain", "ACR phantom", "ACR low contrast" }, p.Select(x => x.Name));
        Assert.Equal(new WindowLevel(40, 400), p[0].Value);
        Assert.Equal(new WindowLevel(-600, 1500), p[1].Value);
        Assert.Equal(new WindowLevel(400, 2000), p[2].Value);
        Assert.Equal(new WindowLevel(40, 80), p[3].Value);
        Assert.Equal(new WindowLevel(0, 400), p[4].Value);
        Assert.Equal(new WindowLevel(100, 100), p[5].Value);
        Assert.Empty(WindowPresets.For("MR"));
    }

    [Fact]
    public void Distance_respects_anisotropic_spacing()
    {
        var f = Frame(new float[400], 20, 20, row: 0.5, col: 1.0);
        Assert.Equal(Math.Sqrt(10 * 10 + 5 * 5), ImageGeometry.DistanceMm(f, new PixelPoint(0, 0), new PixelPoint(10, 10))!.Value, 6);
    }

    [Fact]
    public void Distance_without_spacing_is_in_pixels()
    {
        var f = Frame(new float[400], 20, 20, row: null, col: null);
        Assert.Null(ImageGeometry.DistanceMm(f, new PixelPoint(0, 0), new PixelPoint(10, 10)));
        Assert.Equal(14.142, ImageGeometry.DistancePixels(new PixelPoint(0, 0), new PixelPoint(10, 10)), 3);
    }

    [Fact]
    public void Angle_of_right_angle_is_90()
    {
        var f = Frame(new float[400], 20, 20);
        Assert.Equal(90, ImageGeometry.AngleDegrees(new PixelPoint(10, 0), new PixelPoint(0, 0), new PixelPoint(0, 10), f), 6);
    }

    [Fact]
    public void Patient_round_trip()
    {
        var f = Frame(new float[400], 20, 20, row: 0.5, col: 0.7, position: new[] { -5.0, -7, 30 }, orientation: new[] { 1.0, 0, 0, 0, 1, 0 });
        var p = new PixelPoint(3.25, 11.5);
        var patient = ImageGeometry.ToPatient(f, p)!;
        // Image Position is the centre of pixel (0, 0), i.e. pixel coordinate (0.5, 0.5).
        Assert.Equal(-5 + (3.25 - 0.5) * 0.7, patient[0], 6);
        Assert.Equal(-7 + (11.5 - 0.5) * 0.5, patient[1], 6);
        Assert.Equal(30, patient[2], 6);
        var back = ImageGeometry.FromPatient(f, patient)!.Value;
        Assert.Equal(p.X, back.X, 6);
        Assert.Equal(p.Y, back.Y, 6);
    }

    [Fact]
    public void Slice_position_is_along_normal()
    {
        var axial = Frame(new float[4], 2, 2, position: new[] { 1.0, 2, 30 }, orientation: new[] { 1.0, 0, 0, 0, 1, 0 });
        Assert.Equal(30, ImageGeometry.SlicePosition(axial)!.Value, 6);
        var coronal = Frame(new float[4], 2, 2, position: new[] { 1.0, 42, 3 }, orientation: new[] { 1.0, 0, 0, 0, 0, -1 });
        Assert.Equal(42, ImageGeometry.SlicePosition(coronal)!.Value, 6);
        Assert.Null(ImageGeometry.SlicePosition(Frame(new float[4], 2, 2)));
    }
}
