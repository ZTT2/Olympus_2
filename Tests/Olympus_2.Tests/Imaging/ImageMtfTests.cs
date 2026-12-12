using Olympus_2.Models.Imaging;

namespace Olympus_2.Tests.Imaging;

/// <summary>
/// DCM.01: the MTF of real images (<see cref="ImageMtf"/>) on synthetic frames. A Gaussian blur of SD σ has the MTF exp(−2π²σ²f²), so
/// f50 = √(ln 2 / 2) / (πσ) and f10 = √(ln 10 / 2) / (πσ).
/// </summary>
public class ImageMtfTests
{
    private const double SigmaPixels = 1.5;

    private static double AnalyticF50PerPixel(double sigmaPixels) => Math.Sqrt(Math.Log(2.0) / 2.0) / (Math.PI * sigmaPixels);

    private static double AnalyticF10PerPixel(double sigmaPixels) => Math.Sqrt(Math.Log(10.0) / 2.0) / (Math.PI * sigmaPixels);

    [Fact]
    public void Wire_GaussianPoint_GivesAnalyticF50InLpPerCm()
    {
        const double pixelMm = 0.5;
        ImageFrame frame = Frame(Point(64, 31.3, 32.6, SigmaPixels), pixelMm);

        ImageMtfResult r = ImageMtf.Wire(frame, new PixelPoint(30, 33), 12);

        double expected = AnalyticF50PerPixel(SigmaPixels) / pixelMm * 10.0;
        Assert.Equal(ImageMtfMethod.Wire, r.Method);
        Assert.Equal(SpatialFrequencyUnit.LpPerCm, r.Unit);
        Assert.InRange(r.F50, 0.95 * expected, 1.05 * expected);
        Assert.InRange(r.F10, 0.95 * AnalyticF10PerPixel(SigmaPixels) / pixelMm * 10.0, 1.05 * AnalyticF10PerPixel(SigmaPixels) / pixelMm * 10.0);
        Assert.NotNull(r.Centre);
        Assert.InRange(r.Centre!.Value.X, 31.1, 31.5);
        Assert.InRange(r.Centre!.Value.Y, 32.4, 32.8);
        Assert.Empty(r.Warnings);
    }

    [Fact]
    public void Wire_DarkBead_IsFoundToo()
    {
        float[] values = Point(64, 32, 32, SigmaPixels);
        for (int k = 0; k < values.Length; k++) values[k] = 1000f - values[k];

        ImageMtfResult r = ImageMtf.Wire(Frame(values, 0.5), new PixelPoint(32, 32), 12, SpatialFrequencyUnit.LpPerMm);

        double expected = AnalyticF50PerPixel(SigmaPixels) / 0.5;
        Assert.Equal(SpatialFrequencyUnit.LpPerMm, r.Unit);
        Assert.InRange(r.F50, 0.95 * expected, 1.05 * expected);
    }

    [Fact]
    public void Wire_WithoutSpacing_GivesCyclesPerPixel()
    {
        var frame = new ImageFrame(64, 64, Point(64, 32.2, 31.7, SigmaPixels));

        ImageMtfResult r = ImageMtf.Wire(frame, new PixelPoint(32, 32), 12);

        double expected = AnalyticF50PerPixel(SigmaPixels);
        Assert.Equal(SpatialFrequencyUnit.CyclesPerPixel, r.Unit);
        Assert.InRange(r.F50, 0.95 * expected, 1.05 * expected);
        Assert.Contains(r.Warnings, w => w.Contains("cycles/pixel", StringComparison.Ordinal));
    }

    [Fact]
    public void Wire_SmallRoi_Warns()
    {
        ImageMtfResult r = ImageMtf.Wire(Frame(Point(64, 32, 32, 1.0), 0.5), new PixelPoint(32, 32), 3);
        Assert.Contains(r.Warnings, w => w.StartsWith("ROI too small", StringComparison.Ordinal));
    }

    [Fact]
    public void SlantedEdge_FiveDegrees_GivesAnalyticF50InLpPerMm()
    {
        const double pixelMm = 0.1;
        ImageFrame frame = Frame(Edge(128, 5.0, SigmaPixels), pixelMm);

        ImageMtfResult r = ImageMtf.SlantedEdge(frame, new PixelPoint(14, 14), new PixelPoint(113, 113));

        double expected = AnalyticF50PerPixel(SigmaPixels) / pixelMm;
        Assert.Equal(ImageMtfMethod.SlantedEdge, r.Method);
        Assert.Equal(SpatialFrequencyUnit.LpPerMm, r.Unit);
        Assert.InRange(r.F50, 0.95 * expected, 1.05 * expected);
        Assert.InRange(Math.Abs(r.EdgeAngleDegrees), 4.8, 5.2);
        Assert.Null(r.Centre);
        Assert.Empty(r.Warnings);
        Assert.Equal(r.F50, ImageMtf.ToLpPerMm(ImageMtf.ToLpPerCm(r.F50)), 9);
    }

    [Fact]
    public void SlantedEdge_InLpPerCm_IsTenTimesLpPerMm()
    {
        ImageFrame frame = Frame(Edge(128, 5.0, SigmaPixels), 0.1);
        ImageMtfResult mm = ImageMtf.SlantedEdge(frame, new PixelPoint(14, 14), new PixelPoint(113, 113));
        ImageMtfResult cm = ImageMtf.SlantedEdge(frame, new PixelPoint(14, 14), new PixelPoint(113, 113), SpatialFrequencyUnit.LpPerCm);
        Assert.Equal(mm.F50 * 10.0, cm.F50, 6);
    }

    [Fact]
    public void SlantedEdge_NearlyStraight_WarnsAboutTheAngle()
    {
        ImageMtfResult r = ImageMtf.SlantedEdge(Frame(Edge(128, 0.5, SigmaPixels), 0.1), new PixelPoint(14, 14), new PixelPoint(113, 113));
        Assert.Contains(r.Warnings, w => w.StartsWith("Edge angle under 2°", StringComparison.Ordinal));
    }

    [Fact]
    public void SlantedEdge_WithoutSpacing_GivesCyclesPerPixel()
    {
        var frame = new ImageFrame(128, 128, Edge(128, 5.0, SigmaPixels));
        ImageMtfResult r = ImageMtf.SlantedEdge(frame, new PixelPoint(14, 14), new PixelPoint(113, 113));
        double expected = AnalyticF50PerPixel(SigmaPixels);
        Assert.Equal(SpatialFrequencyUnit.CyclesPerPixel, r.Unit);
        Assert.InRange(r.F50, 0.95 * expected, 1.05 * expected);
    }

    [Fact]
    public void CircularEdge_LargeRod_GivesAnalyticF50AndRefinesTheCentre()
    {
        const int size = 160;
        const double pixelMm = 0.5, radius = 40;
        var values = new float[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                double r = Math.Sqrt((x - 80.4) * (x - 80.4) + (y - 79.7) * (y - 79.7));
                values[y * size + x] = (float)(-100.0 + 1000.0 * 0.5 * (1.0 - Erf((r - radius) / (SigmaPixels * Math.Sqrt(2.0)))));
            }
        ImageFrame frame = Frame(values, pixelMm);

        ImageMtfResult res = ImageMtf.CircularEdge([frame, frame], new PixelPoint(78, 82), 38);

        double expected = AnalyticF50PerPixel(SigmaPixels) / pixelMm * 10.0;
        Assert.Equal(ImageMtfMethod.CircularEdge, res.Method);
        Assert.InRange(res.F50, 0.95 * expected, 1.05 * expected);
        Assert.InRange(res.Centre!.Value.X, 80.2, 80.6);
        Assert.InRange(res.Centre!.Value.Y, 79.5, 79.9);
    }

    [Fact]
    public void RoiOutsideTheImage_Throws()
    {
        ImageFrame frame = Frame(Point(64, 32, 32, SigmaPixels), 0.5);
        Assert.Throws<ArgumentException>(() => ImageMtf.Wire(frame, new PixelPoint(500, 500), 10));
        Assert.Throws<ArgumentException>(() => ImageMtf.SlantedEdge(frame, new PixelPoint(-50, -50), new PixelPoint(-10, -10)));
    }

    private static ImageFrame Frame(float[] values, double pixelMm)
    {
        int size = (int)Math.Sqrt(values.Length);
        return new ImageFrame(size, size, values) { RowSpacingMm = pixelMm, ColumnSpacingMm = pixelMm, Units = "HU" };
    }

    /// <summary>A point-sampled Gaussian spot of SD <paramref name="sigma"/> pixels at (<paramref name="cx"/>, <paramref name="cy"/>) on a flat background.</summary>
    private static float[] Point(int size, double cx, double cy, double sigma)
    {
        var values = new float[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                values[y * size + x] = (float)(50.0 + 1000.0 * Math.Exp(-((x - cx) * (x - cx) + (y - cy) * (y - cy)) / (2.0 * sigma * sigma)));
        return values;
    }

    /// <summary>A Gaussian-blurred near-vertical edge through the image centre, tilted <paramref name="angleDegrees"/>.</summary>
    private static float[] Edge(int size, double angleDegrees, double sigma)
    {
        double t = angleDegrees * Math.PI / 180.0, c = (size - 1) / 2.0;
        var values = new float[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                double across = (x - c) * Math.Cos(t) - (y - c) * Math.Sin(t);
                values[y * size + x] = (float)(100.0 + 900.0 * 0.5 * (1.0 + Erf(across / (sigma * Math.Sqrt(2.0)))));
            }
        return values;
    }

    /// <summary>The error function (Abramowitz and Stegun 7.1.26; absolute error below 1.5·10⁻⁷).</summary>
    private static double Erf(double x)
    {
        double s = Math.Sign(x), a = Math.Abs(x), t = 1.0 / (1.0 + 0.3275911 * a);
        double y = 1.0 - ((((1.061405429 * t - 1.453152027) * t + 1.421413741) * t - 0.284496736) * t + 0.254829592) * t * Math.Exp(-a * a);
        return s * y;
    }
}
