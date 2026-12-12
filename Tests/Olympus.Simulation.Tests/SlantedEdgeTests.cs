using Olympus.Simulation.Truth;

namespace Olympus.Simulation.Tests;

/// <summary>
/// The slanted-edge MTF (<see cref="SlantedEdge"/>) on analytic edges: a straight edge blurred by a Gaussian of SD σ (point-sampled, no
/// pixel aperture) has the presampled MTF exp(−2π²σ²f²), so ρ50 = √(ln 2 / 2) / (πσ).
/// </summary>
public class SlantedEdgeTests
{
    private const double PixelMm = 0.1;
    private const double SigmaPixels = 1.5;

    private static double AnalyticF50LpPerCm(double sigmaMm) => Math.Sqrt(Math.Log(2.0) / 2.0) / (Math.PI * sigmaMm) * 10.0;

    [Theory]
    [InlineData(5.0, true, false)]
    [InlineData(-4.0, true, true)]
    [InlineData(5.0, false, false)]
    [InlineData(3.0, false, true)]
    public void GaussianBlurredEdge_GivesAnalyticF50(double angleDegrees, bool vertical, bool falling)
    {
        const int size = 128;
        float[] image = Edge(size, angleDegrees, vertical, falling);

        SlantedEdgeMeasurement m = SlantedEdge.Measure(image, size, PixelMm, 14, 14, 100, 100);

        double expected = AnalyticF50LpPerCm(SigmaPixels * PixelMm);
        Assert.Equal(vertical, m.EdgeAlongColumns);
        Assert.InRange(Math.Abs(m.AngleDegrees), Math.Abs(angleDegrees) - 0.2, Math.Abs(angleDegrees) + 0.2);
        Assert.InRange(m.Mtf.FrequencyAt(0.5), 0.95 * expected, 1.05 * expected);
        Assert.Equal(1.0, m.Mtf.Values[0], 6);
        // Twice the Nyquist (1/pixel) is the last sample.
        Assert.Equal(1.0 / PixelMm * 10.0, m.Mtf.FrequenciesLpPerCm[^1], 6);
    }

    [Fact]
    public void FlatRoi_Throws()
    {
        var image = new float[64 * 64];
        Array.Fill(image, 100f);
        Assert.Throws<ArgumentException>(() => SlantedEdge.Measure(image, 64, PixelMm, 0, 0, 64, 64));
    }

    [Fact]
    public void RoiOutsideImage_Throws()
    {
        float[] image = Edge(64, 5.0, true, false);
        Assert.Throws<ArgumentException>(() => SlantedEdge.Measure(image, 64, PixelMm, 10, 10, 64, 64));
    }

    /// <summary>A blurred straight edge through the image centre, tilted <paramref name="angleDegrees"/> from the pixel grid.</summary>
    internal static float[] Edge(int size, double angleDegrees, bool vertical, bool falling, double sigmaPixels = SigmaPixels)
    {
        double t = angleDegrees * Math.PI / 180.0, c = (size - 1) / 2.0;
        var image = new float[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                double across = vertical ? (x - c) * Math.Cos(t) - (y - c) * Math.Sin(t) : (y - c) * Math.Cos(t) - (x - c) * Math.Sin(t);
                double step = 0.5 * (1.0 + Erf(across / (sigmaPixels * Math.Sqrt(2.0))));
                if (falling) step = 1.0 - step;
                image[y * size + x] = (float)(200.0 + 800.0 * step);
            }
        return image;
    }

    /// <summary>The error function (Abramowitz and Stegun 7.1.26; absolute error below 1.5·10⁻⁷).</summary>
    internal static double Erf(double x)
    {
        double s = Math.Sign(x), a = Math.Abs(x), t = 1.0 / (1.0 + 0.3275911 * a);
        double y = 1.0 - ((((1.061405429 * t - 1.453152027) * t + 1.421413741) * t - 0.284496736) * t + 0.254829592) * t * Math.Exp(-a * a);
        return s * y;
    }
}

/// <summary>The NPS's detrending (<see cref="NpsDetrend"/>): a plane or a bowl under white noise is removed before the FFT.</summary>
public class NoisePowerSpectrumDetrendTests
{
    [Theory]
    [InlineData(NpsDetrend.Plane, false)]
    [InlineData(NpsDetrend.Quadratic, true)]
    public void Trend_IsRemoved_AndIntegralIsTheNoiseVariance(NpsDetrend detrend, bool bowl)
    {
        const int size = 64;
        const double sigma = 5.0;
        var rng = new Random(11);
        var images = new List<float[]>();
        for (int k = 0; k < 8; k++)
        {
            var image = new float[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    double trend = 3.0 * x - 2.0 * y + (bowl ? 0.05 * ((x - 32) * (x - 32) + (y - 32) * (y - 32)) : 0.0);
                    image[y * size + x] = (float)(trend + sigma * Gaussian(rng));
                }
            images.Add(image);
        }
        IReadOnlyList<PixelRoi> rois = Nps.Tiles(size, size, 32);

        double withTrend = Nps.Measure(images, size, 0.5, 32, rois).Integral();
        double detrended = Nps.Measure(images, size, 0.5, 32, rois, detrend).Integral();

        Assert.True(withTrend > 4 * sigma * sigma, $"Mean-only removal should leave the trend: {withTrend}");
        Assert.InRange(detrended, 0.95 * sigma * sigma, 1.05 * sigma * sigma);
    }

    [Fact]
    public void MeanDetrend_MatchesDefault()
    {
        var rng = new Random(3);
        var image = new float[32 * 32];
        for (int k = 0; k < image.Length; k++) image[k] = (float)(100 + Gaussian(rng));
        IReadOnlyList<PixelRoi> rois = [new PixelRoi(0, 0)];
        Assert.Equal(Nps.Measure([image], 32, 1.0, 32, rois).Integral(), Nps.Measure([image], 32, 1.0, 32, rois, NpsDetrend.Mean).Integral(), 12);
    }

    private static double Gaussian(Random rng) => Math.Sqrt(-2.0 * Math.Log(1.0 - rng.NextDouble())) * Math.Cos(2.0 * Math.PI * rng.NextDouble());
}
