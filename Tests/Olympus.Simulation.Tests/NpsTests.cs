using Olympus.Simulation.Truth;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.7b: the 2D NPS tools (<see cref="Nps"/>) on seeded white noise, whose NPS is flat at σ²·Δx·Δy: its integral is the pixel
/// variance, every ring of the radial average is flat to within its own sampling error (4/√n, n the independent periodogram samples in
/// the ring), the integral to the Nyquist circle is π/4 of the total, and the mean frequency is half the Nyquist. A ring-filtered noise
/// checks the peak frequency.
/// </summary>
public class NpsTests
{
    private const int ImageSize = 256, RoiSize = 64, Images = 8;
    private const double PixelMm = 0.5, NoiseSd = 10.0;

    private static readonly Lazy<float[][]> Noise = new(() =>
        [.. Enumerable.Range(0, Images).Select(k => WhiteNoise.Image(seed: 2026, stream: (ulong)k, ImageSize * ImageSize, NoiseSd))]);

    private static NoisePowerSpectrum WhiteNps() =>
        Nps.Measure(Noise.Value, ImageSize, PixelMm, RoiSize, Nps.Tiles(ImageSize, ImageSize, RoiSize));

    /// <summary>The sample variance of every pixel of every ROI (all images are tiled completely).</summary>
    private static double PixelVariance()
    {
        double sum = 0, sum2 = 0;
        long n = 0;
        foreach (float[] img in Noise.Value)
            foreach (float v in img)
            {
                sum += v;
                sum2 += (double)v * v;
                n++;
            }
        double mean = sum / n;
        return (sum2 - n * mean * mean) / (n - 1);
    }

    [Fact]
    public void Integral_of_the_nps_is_the_pixel_variance_within_1_percent()
    {
        NoisePowerSpectrum nps = WhiteNps();
        Assert.Equal(Images * 16, nps.RoiCount);
        double variance = PixelVariance();
        Assert.True(Math.Abs(nps.Integral() / variance - 1.0) <= 0.01, $"∫NPS {nps.Integral():F3} vs pixel variance {variance:F3}");
    }

    [Fact]
    public void Every_radial_bin_of_white_noise_is_flat_within_4_over_root_n()
    {
        NoisePowerSpectrum nps = WhiteNps();
        double flat = PixelVariance() * PixelMm * PixelMm;
        Assert.Equal(RoiSize / 2, nps.Radial.Values.Count); // rings 1 … N/2 (the zero frequency is left out)
        for (int k = 0; k < nps.Radial.Values.Count; k++)
        {
            // A ring holds conjugate pairs (u, v) and (−u, −v) with equal values: half its samples are independent.
            double n = Math.Max(1.0, nps.Radial.Counts[k] / 2.0);
            double deviation = Math.Abs(nps.Radial.Values[k] / flat - 1.0);
            Assert.True(deviation <= 4.0 / Math.Sqrt(n), $"ring at {nps.Radial.FrequenciesLpPerCm[k]:F2} lp/cm: {deviation:P1} off flat (n = {n})");
        }
    }

    [Fact]
    public void Integral_to_the_nyquist_circle_is_pi_over_4_and_the_mean_frequency_is_half_the_nyquist()
    {
        NoisePowerSpectrum nps = WhiteNps();
        Assert.Equal(10.0, nps.NyquistLpPerCm, 12);
        Assert.Equal(Math.PI / 4.0, nps.Integral(nps.NyquistLpPerCm) / nps.Integral(), 0.01);
        Assert.Equal(1.0 - Math.PI / 4.0, nps.FractionAbove(nps.NyquistLpPerCm), 0.01);
        Assert.Equal(nps.NyquistLpPerCm / 2.0, nps.MeanLpPerCm, 0.1); // 1 % of the Nyquist
    }

    [Fact]
    public void Peak_of_ring_filtered_noise_is_at_the_ring()
    {
        const double ringLpPerCm = 5.0, widthLpPerCm = 1.0;
        var filtered = Noise.Value.Select(img => RingFilter(img, ImageSize, PixelMm, ringLpPerCm, widthLpPerCm)).ToList();
        NoisePowerSpectrum nps = Nps.Measure(filtered, ImageSize, PixelMm, RoiSize, Nps.Tiles(ImageSize, ImageSize, RoiSize));
        Assert.True(Math.Abs(nps.PeakLpPerCm - ringLpPerCm) <= nps.StepLpPerCm / 2.0, $"peak at {nps.PeakLpPerCm:F3} lp/cm");
        Assert.InRange(nps.MeanLpPerCm, ringLpPerCm - 0.5, ringLpPerCm + 0.5);
    }

    [Fact]
    public void Noise_only_difference_removes_the_structure_and_keeps_the_variance()
    {
        int n = ImageSize * ImageSize;
        float[] structure = MtfTests.RodImage(ImageSize, PixelMm, 128, 128, 20.0, [(1.0, 0.6)], contrast: 500.0, background: 40.0);
        float[] a = [.. structure.Select((s, i) => s + Noise.Value[0][i])];
        float[] b = [.. structure.Select((s, i) => s + Noise.Value[1][i])];
        float[] d = Nps.NoiseOnly(a, b);
        double mean = d.Average(v => (double)v), variance = d.Sum(v => (v - mean) * (v - mean)) / (n - 1);
        Assert.Equal(NoiseSd * NoiseSd, variance, NoiseSd * NoiseSd * 0.02);
        Assert.Equal(0.0, mean, 0.2);
    }

    [Fact]
    public void Rois_that_do_not_fit_are_rejected()
    {
        Assert.Equal(16, Nps.Tiles(ImageSize, ImageSize, RoiSize).Count);
        Assert.Throws<ArgumentException>(() => Nps.Measure(Noise.Value, ImageSize, PixelMm, RoiSize, [new PixelRoi(200, 0)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => Nps.Measure(Noise.Value, ImageSize, PixelMm, 48, [new PixelRoi(0, 0)]));
    }

    /// <summary>White noise filtered by a Gaussian ring |H(ρ)| = exp(−(ρ − ρ₀)² / 2w²) (whole-image FFT).</summary>
    private static float[] RingFilter(float[] img, int n, double pixelMm, double ringLpPerCm, double widthLpPerCm)
    {
        var re = img.Select(v => (double)v).ToArray();
        var im = new double[n * n];
        Fourier2D.Forward(re, im, n);
        double step = 10.0 / (n * pixelMm);
        for (int r = 0; r < n; r++)
            for (int c = 0; c < n; c++)
            {
                int u = Fourier2D.Signed(c, n), v = Fourier2D.Signed(r, n);
                double rho = Math.Sqrt((double)u * u + (double)v * v) * step;
                double h = Math.Exp(-(rho - ringLpPerCm) * (rho - ringLpPerCm) / (2.0 * widthLpPerCm * widthLpPerCm));
                re[r * n + c] *= h;
                im[r * n + c] *= h;
            }
        Fourier2D.Inverse(re, im, n);
        return [.. re.Select(v => (float)v)];
    }
}
