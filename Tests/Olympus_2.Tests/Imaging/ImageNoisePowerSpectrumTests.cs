using Olympus.Simulation.Truth;
using Olympus_2.Models.Imaging;

namespace Olympus_2.Tests.Imaging;

/// <summary>
/// DCM.02: the noise power spectrum of real images (<see cref="ImageNoisePowerSpectrum"/>) on synthetic frames. White noise of SD σ on
/// pixels of Δ mm has a flat NPS of σ²Δ² and integrates to σ²; smoothed noise moves its power to lower frequencies.
/// </summary>
public class ImageNoisePowerSpectrumTests
{
    private const int Size = 128;
    private const double Sigma = 10.0;
    private const double PixelMm = 0.5;

    private static readonly PixelPoint[] Quadrants =
        [new(32, 32), new(96, 32), new(32, 96), new(96, 96)];

    [Fact]
    public void WhiteNoise_IsFlat_AndIntegratesToTheVariance()
    {
        List<ImageFrame> frames = Frames(8, seed: 1, _ => 0.0, smooth: 0);

        ImageNpsResult r = ImageNoisePowerSpectrum.Measure(frames, 64, Quadrants);

        Assert.Equal(SpatialFrequencyUnit.LpPerCm, r.Unit);
        Assert.Equal("HU²·cm²", r.ValueUnits);
        Assert.Equal(32, r.RoiCount);
        Assert.Equal(64, r.RoiSize);
        Assert.False(r.FromRepeatScans);
        Assert.InRange(r.Integral, 0.95 * Sigma * Sigma, 1.05 * Sigma * Sigma);
        Assert.InRange(r.RoiVariance, 0.95 * Sigma * Sigma, 1.05 * Sigma * Sigma);
        Assert.InRange(r.NoiseSd, 0.975 * Sigma, 1.025 * Sigma);

        // Flat at σ²Δ² (in cm²) above the few lowest rings, which the second-order detrend thins.
        double flat = Sigma * Sigma * PixelMm * PixelMm / 100.0;
        for (int k = 3; k < r.Values.Count; k++) Assert.InRange(r.Values[k], 0.8 * flat, 1.2 * flat);
        double nyquist = 10.0 / (2.0 * PixelMm);
        Assert.InRange(r.Frequencies[^1], 0.95 * nyquist, 1.0001 * nyquist);
        // The centroid of a flat 1D radial spectrum on [0, Nyquist] is half the Nyquist.
        Assert.InRange(r.MeanFrequency, 0.45 * nyquist, 0.55 * nyquist);
    }

    [Fact]
    public void SmoothedNoise_HasALowerMeanFrequency_AndCompareSaysCoarser()
    {
        ImageNpsResult white = ImageNoisePowerSpectrum.Measure(Frames(6, seed: 2, _ => 0.0, smooth: 0), 64, Quadrants);
        ImageNpsResult smooth = ImageNoisePowerSpectrum.Measure(Frames(6, seed: 2, _ => 0.0, smooth: 1.0), 64, Quadrants);

        Assert.True(smooth.MeanFrequency < 0.8 * white.MeanFrequency, $"{smooth.MeanFrequency} vs {white.MeanFrequency}");
        Assert.True(smooth.PeakFrequency < white.MeanFrequency);

        NpsComparison c = ImageNoisePowerSpectrum.Compare(smooth, white);
        Assert.True(c.MeanFrequencyRatio < 0.8);
        Assert.True(c.NoiseChangePercent < -20);
        Assert.StartsWith("Grain coarser than baseline by ", c.Verdict, StringComparison.Ordinal);
        Assert.Contains("% lower", c.Verdict, StringComparison.Ordinal);
        Assert.StartsWith("Grain finer than baseline by ", ImageNoisePowerSpectrum.Compare(white, smooth).Verdict, StringComparison.Ordinal);
    }

    [Fact]
    public void Compare_AcrossLpPerCmAndLpPerMm_IsTheSame()
    {
        List<ImageFrame> frames = Frames(2, seed: 3, _ => 0.0, smooth: 0);
        ImageNpsResult cm = ImageNoisePowerSpectrum.Measure(frames, 64, Quadrants);
        ImageNpsResult mm = ImageNoisePowerSpectrum.Measure(frames, 64, Quadrants, unit: SpatialFrequencyUnit.LpPerMm);

        Assert.Equal(cm.MeanFrequency / 10.0, mm.MeanFrequency, 9);
        Assert.Equal(cm.Values[5] * 100.0, mm.Values[5], 9);
        NpsComparison c = ImageNoisePowerSpectrum.Compare(cm, mm);
        Assert.Equal(1.0, c.MeanFrequencyRatio, 9);
        Assert.Equal(0.0, c.NoiseChangePercent, 9);
        Assert.StartsWith("Grain the same as baseline", c.Verdict, StringComparison.Ordinal);
    }

    [Fact]
    public void RepeatScans_RemoveTheStructure()
    {
        // The same phantom (a bright disc on a slope) with independent noise in each scan.
        Func<(int X, int Y), double> structure = p =>
            2.0 * p.X + ((p.X - 64) * (p.X - 64) + (p.Y - 64) * (p.Y - 64) < 30 * 30 ? 300.0 : 0.0);
        List<ImageFrame> a = Frames(4, seed: 10, structure, smooth: 0);
        List<ImageFrame> b = Frames(4, seed: 20, structure, smooth: 0);

        ImageNpsResult single = ImageNoisePowerSpectrum.Measure(a, 64, Quadrants, NpsDetrend.Mean);
        ImageNpsResult repeat = ImageNoisePowerSpectrum.MeasureRepeatScans(a, b, 64, Quadrants, NpsDetrend.Mean);

        Assert.True(single.Integral > 10 * Sigma * Sigma, $"The structure should dominate one scan: {single.Integral}");
        Assert.True(repeat.FromRepeatScans);
        Assert.InRange(repeat.Integral, 0.95 * Sigma * Sigma, 1.05 * Sigma * Sigma);
    }

    [Fact]
    public void WithoutSpacing_WorksInCyclesPerPixel()
    {
        var rng = new Random(4);
        var frames = new List<ImageFrame>();
        for (int k = 0; k < 4; k++) frames.Add(new ImageFrame(Size, Size, Noise(rng)));

        ImageNpsResult r = ImageNoisePowerSpectrum.Measure(frames, 64, Quadrants);

        Assert.Equal(SpatialFrequencyUnit.CyclesPerPixel, r.Unit);
        Assert.Equal("value²·pixel²", r.ValueUnits);
        Assert.Contains(r.Warnings, w => w.Contains("cycles/pixel", StringComparison.Ordinal));
        Assert.InRange(r.Frequencies[^1], 0.47, 0.5001);
        Assert.InRange(r.Integral, 0.95 * Sigma * Sigma, 1.05 * Sigma * Sigma);
        double mean = r.Values.Skip(3).Average();
        Assert.InRange(mean, 0.95 * Sigma * Sigma, 1.05 * Sigma * Sigma);
    }

    [Fact]
    public void DefaultRoi_IsOneCentralRoi_AndOddSizesAreRoundedDown()
    {
        List<ImageFrame> frames = Frames(1, seed: 5, _ => 0.0, smooth: 0);

        ImageNpsResult r = ImageNoisePowerSpectrum.Measure(frames, 100);

        Assert.Equal(1, r.RoiCount);
        Assert.Equal(64, r.RoiSize);
        Assert.Contains(r.Warnings, w => w.StartsWith("ROI size set to 64", StringComparison.Ordinal));
        Assert.Contains(r.Warnings, w => w.StartsWith("Only 1 ROI:", StringComparison.Ordinal));
    }

    [Fact]
    public void RoiAtTheBorder_IsMovedInside()
    {
        ImageNpsResult r = ImageNoisePowerSpectrum.Measure(Frames(1, seed: 6, _ => 0.0, smooth: 0), 64, [new PixelPoint(2, 2)]);
        Assert.Contains(r.Warnings, w => w.Contains("moved inside", StringComparison.Ordinal));
    }

    private static List<ImageFrame> Frames(int count, int seed, Func<(int X, int Y), double> structure, double smooth)
    {
        var rng = new Random(seed);
        var frames = new List<ImageFrame>();
        for (int k = 0; k < count; k++)
        {
            float[] values = Noise(rng);
            if (smooth > 0) values = GaussianFilter(values, smooth);
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                    values[y * Size + x] += (float)structure((x, y));
            frames.Add(new ImageFrame(Size, Size, values) { RowSpacingMm = PixelMm, ColumnSpacingMm = PixelMm, Units = "HU" });
        }
        return frames;
    }

    private static float[] Noise(Random rng)
    {
        var values = new float[Size * Size];
        for (int k = 0; k < values.Length; k++)
            values[k] = (float)(Sigma * Math.Sqrt(-2.0 * Math.Log(1.0 - rng.NextDouble())) * Math.Cos(2.0 * Math.PI * rng.NextDouble()));
        return values;
    }

    /// <summary>A separable Gaussian filter of SD <paramref name="sigma"/> pixels, wrapping at the borders.</summary>
    private static float[] GaussianFilter(float[] values, double sigma)
    {
        int reach = (int)Math.Ceiling(3 * sigma);
        var kernel = new double[2 * reach + 1];
        for (int k = -reach; k <= reach; k++) kernel[k + reach] = Math.Exp(-k * k / (2 * sigma * sigma));
        double norm = kernel.Sum();
        var tmp = new float[values.Length];
        var result = new float[values.Length];
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                double s = 0;
                for (int k = -reach; k <= reach; k++) s += kernel[k + reach] * values[y * Size + (x + k + Size) % Size];
                tmp[y * Size + x] = (float)(s / norm);
            }
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                double s = 0;
                for (int k = -reach; k <= reach; k++) s += kernel[k + reach] * tmp[(y + k + Size) % Size * Size + x];
                result[y * Size + x] = (float)(s / norm);
            }
        return result;
    }
}
