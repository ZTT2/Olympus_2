using Olympus.Simulation.Rng;
using Olympus.Simulation.Truth;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.7b: the wire MTF and the rod's circular-edge TTF (<see cref="Mtf"/>) on analytic images. A Gaussian PSF of SD σ has the MTF
/// exp(−2π²σ²f²); a rod blurred by it has the exact radial profile ∫₀ᴿ (r/σ²) e^(−(r−ρ)²/2σ²) I₀(rρ/σ²) dr, so both methods are checked
/// against the analytic curve and against each other on noise-free data.
/// </summary>
public class MtfTests
{
    private const double MaxLpPerCm = 15.0;
    private const double WireTolerance = 0.01; // absolute, to 15 lp/cm (acceptance 5.7b)
    private const double EdgeRelativeTolerance = 0.03; // rod TTF vs wire MTF (acceptance 5.7b)
    private const double EdgeCompareFloor = 0.1; // relative comparisons where the MTF is ≥ 0.1

    private static double GaussianMtf(double sigmaMm, double lpPerCm)
    {
        double f = lpPerCm / 10.0;
        return Math.Exp(-2.0 * Math.PI * Math.PI * sigmaMm * sigmaMm * f * f);
    }

    /// <summary>A sampled 2D Gaussian PSF (peak <paramref name="peak"/>) of SD σ at a fractional pixel centre, on a constant background.</summary>
    internal static float[] GaussianSpot(int size, double pixelMm, double sigmaMm, double cx, double cy, double peak = 1000.0, double background = 0.0)
    {
        var img = new float[size * size];
        for (int r = 0; r < size; r++)
            for (int c = 0; c < size; c++)
            {
                double dx = (c - cx) * pixelMm, dy = (r - cy) * pixelMm;
                img[r * size + c] = (float)(background + peak * Math.Exp(-(dx * dx + dy * dy) / (2.0 * sigmaMm * sigmaMm)));
            }
        return img;
    }

    [Theory]
    [InlineData(0.2, 0.0)]
    [InlineData(0.35, 40.0)]
    [InlineData(0.5, -1000.0)]
    public void Wire_mtf_of_a_gaussian_psf_is_within_0_01_to_15_lp_per_cm(double sigmaMm, double background)
    {
        const int size = 128;
        const double pixelMm = 0.1;
        float[] img = GaussianSpot(size, pixelMm, sigmaMm, 64.3, 63.7, background: background);
        MtfCurve mtf = Mtf.Wire(img, size, pixelMm, 64.3, 63.7, roiRadiusMm: Math.Max(1.0, 6.0 * sigmaMm));
        double worst = 0;
        for (double f = 0; f <= MaxLpPerCm + 1e-9; f += 0.25) worst = Math.Max(worst, Math.Abs(mtf.At(f) - GaussianMtf(sigmaMm, f)));
        Assert.True(worst <= WireTolerance, $"σ {sigmaMm} mm: worst |MTF − analytic| = {worst:F4}");
        Assert.Equal(1.0, mtf.At(0.0), 9);
        double rho50 = Math.Sqrt(Math.Log(2.0) / (2.0 * Math.PI * Math.PI)) / sigmaMm * 10.0;
        Assert.InRange(mtf.FrequencyAt(0.5), rho50 * 0.99, rho50 * 1.01);
    }

    [Fact]
    public void Wire_size_correction_divides_by_the_wire_disc_transfer()
    {
        const int size = 128;
        const double pixelMm = 0.1, wireMm = 0.1;
        float[] img = GaussianSpot(size, pixelMm, 0.3, 64, 64);
        MtfCurve raw = Mtf.Wire(img, size, pixelMm, 64, 64, 2.0);
        MtfCurve corrected = Mtf.Wire(img, size, pixelMm, 64, 64, 2.0, wireDiameterMm: wireMm);
        for (int k = 1; k < corrected.Values.Count; k += 7)
        {
            double f = corrected.FrequenciesLpPerCm[k] / 10.0;
            Assert.Equal(raw.Values[k] / BesselJ1.Jinc(Math.PI * wireMm * f), corrected.Values[k], 9);
        }
    }

    [Theory]
    [InlineData(1.0, 0.4400505857)]
    [InlineData(2.0, 0.5767248078)]
    [InlineData(3.0, 0.3390589585)]
    [InlineData(5.0, -0.3275791376)]
    [InlineData(10.0, 0.0434727462)]
    [InlineData(-2.0, -0.5767248078)]
    public void Bessel_j1_matches_tabulated_values(double x, double expected) => Assert.Equal(expected, BesselJ1.Of(x), 6);

    [Theory]
    [InlineData(0.35, 25.0)]
    [InlineData(0.5, 25.0)]
    [InlineData(0.5, 6.0)]
    public void Rod_edge_ttf_matches_the_wire_mtf_within_3_percent_on_noise_free_data(double sigmaMm, double rodDiameterMm)
    {
        const int size = 160;
        const double pixelMm = 0.25, cx = 80.4, cy = 79.8;
        float[] rod = RodImage(size, pixelMm, cx, cy, rodDiameterMm / 2.0, [(1.0, sigmaMm)], contrast: 6.0, background: 40.0);
        CircularEdge edge = Mtf.RodEdge(rod, size, pixelMm, cx, cy, rodDiameterMm / 2.0);
        MtfCurve wire = Mtf.Wire(GaussianSpot(size, pixelMm, sigmaMm, cx, cy), size, pixelMm, cx, cy, 6.0 * sigmaMm);
        double worstVsWire = 0, worstVsTruth = 0;
        for (double f = 0; f <= MaxLpPerCm; f += 0.25)
        {
            double truth = GaussianMtf(sigmaMm, f);
            if (truth < EdgeCompareFloor) break;
            worstVsWire = Math.Max(worstVsWire, Math.Abs(edge.Ttf.At(f) / wire.At(f) - 1.0));
            worstVsTruth = Math.Max(worstVsTruth, Math.Abs(edge.Ttf.At(f) / truth - 1.0));
        }
        Assert.True(worstVsWire <= EdgeRelativeTolerance, $"σ {sigmaMm}, rod {rodDiameterMm} mm: worst TTF/wire − 1 = {worstVsWire:P2}");
        Assert.True(worstVsTruth <= EdgeRelativeTolerance, $"σ {sigmaMm}, rod {rodDiameterMm} mm: worst TTF/analytic − 1 = {worstVsTruth:P2}");
        Assert.True(edge.Overshoot.Overshoot <= 0.002 && edge.Overshoot.Undershoot <= 0.002, $"Gaussian blur has no overshoot: {edge.Overshoot}");
    }

    [Fact]
    public void Rod_edge_overshoot_matches_a_sharpening_psf()
    {
        // PSF (1 + b)·G(σ1) − b·G(σ2): an edge-enhancing kernel. Its 1D edge response (1+b)Φ(−x/σ1) − bΦ(−x/σ2) gives the oracle.
        const int size = 160;
        const double pixelMm = 0.25, cx = 80.4, cy = 79.8, radius = 12.5, b = 0.8, s1 = 0.4, s2 = 0.9;
        float[] rod = RodImage(size, pixelMm, cx, cy, radius, [(1.0 + b, s1), (-b, s2)], contrast: 100.0, background: 0.0);
        EdgeOvershoot measured = Mtf.RodEdge(rod, size, pixelMm, cx, cy, radius).Overshoot;
        double max = double.MinValue, min = double.MaxValue;
        for (double x = -5.0; x <= 5.0; x += 0.001)
        {
            double esf = (1.0 + b) * Phi(-x / s1) - b * Phi(-x / s2);
            max = Math.Max(max, esf);
            min = Math.Min(min, esf);
        }
        Assert.InRange(max - 1.0, 0.05, 0.5); // the oracle has a real overshoot
        Assert.Equal(max - 1.0, measured.Overshoot, 0.01);
        Assert.Equal(-min, measured.Undershoot, 0.01);
    }

    [Fact]
    public void Rod_edge_ensemble_of_noisy_images_approaches_the_noise_free_ttf()
    {
        const int size = 128, realisations = 16;
        const double pixelMm = 0.25, cx = 64.2, cy = 63.6, radius = 12.5, sigma = 0.5, contrast = 100.0, noiseSd = 10.0;
        float[] clean = RodImage(size, pixelMm, cx, cy, radius, [(1.0, sigma)], contrast, 0.0);
        var noisy = new List<float[]>();
        for (int k = 0; k < realisations; k++)
        {
            float[] noise = WhiteNoise.Image(seed: 7, stream: (ulong)k, size * size, noiseSd);
            noisy.Add([.. clean.Select((v, i) => v + noise[i])]);
        }
        MtfCurve reference = Mtf.RodEdge(clean, size, pixelMm, cx, cy, radius).Ttf;
        MtfCurve ensemble = Mtf.RodEdge(noisy, size, pixelMm, cx, cy, radius).Ttf;
        for (double f = 0; f <= 6.0; f += 0.25) Assert.True(Math.Abs(ensemble.At(f) - reference.At(f)) <= 0.03, $"at {f} lp/cm: {ensemble.At(f):F3} vs {reference.At(f):F3}");
    }

    [Fact]
    public void Mtf_curve_interpolates_and_finds_levels()
    {
        var curve = new MtfCurve([0.0, 2.0, 4.0, 6.0], [1.0, 0.8, 0.4, 0.1]);
        Assert.Equal(0.6, curve.At(3.0), 12);
        Assert.Equal(0.1, curve.At(9.0), 12);
        Assert.Equal(3.5, curve.FrequencyAt(0.5), 12);
        Assert.True(double.IsNaN(curve.FrequencyAt(0.05)));
        Assert.Throws<ArgumentException>(() => new MtfCurve([0.0, 0.0], [1.0, 1.0]));
    }

    /// <summary>
    /// A rod of radius R (contrast above a background) blurred by a sum of Gaussians (weight, σ): each pixel takes the exact radial
    /// profile at its distance from the centre (Simpson's rule over r within ± 8σ, with the exponentially scaled I₀).
    /// </summary>
    internal static float[] RodImage(int size, double pixelMm, double cx, double cy, double radiusMm, (double Weight, double Sigma)[] psf, double contrast, double background)
    {
        var img = new float[size * size];
        for (int r = 0; r < size; r++)
            for (int c = 0; c < size; c++)
            {
                double rho = Math.Sqrt((c - cx) * (c - cx) + (r - cy) * (r - cy)) * pixelMm, v = 0;
                foreach ((double w, double s) in psf) v += w * BlurredDisc(rho, radiusMm, s);
                img[r * size + c] = (float)(background + contrast * v);
            }
        return img;
    }

    private static double BlurredDisc(double rho, double radiusMm, double sigma)
    {
        const double reach = 8.0;
        const int intervals = 200;
        double lo = Math.Max(0.0, rho - reach * sigma), hi = Math.Min(radiusMm, rho + reach * sigma);
        if (lo >= hi) return rho < radiusMm ? 1.0 : 0.0;
        double h = (hi - lo) / intervals, s2 = sigma * sigma, sum = 0;
        for (int k = 0; k <= intervals; k++)
        {
            double r = lo + k * h;
            double g = r / s2 * Math.Exp(-(r - rho) * (r - rho) / (2.0 * s2)) * I0e(r * rho / s2);
            sum += g * (k == 0 || k == intervals ? 1 : k % 2 == 1 ? 4 : 2);
        }
        return sum * h / 3.0;
    }

    /// <summary>e^(−x) I₀(x), x ≥ 0 (Abramowitz and Stegun 9.8.1 and 9.8.2; relative error below 2·10⁻⁷).</summary>
    private static double I0e(double x)
    {
        if (x <= 3.75)
        {
            double t = x / 3.75 * (x / 3.75);
            return Math.Exp(-x) * (1.0 + t * (3.5156229 + t * (3.0899424 + t * (1.2067492 + t * (0.2659732 + t * (0.0360768 + t * 0.0045813))))));
        }
        double y = 3.75 / x;
        return (0.39894228 + y * (0.01328592 + y * (0.00225319 + y * (-0.00157565 + y * (0.00916281 + y * (-0.02057706 + y * (0.02635537
            + y * (-0.01647633 + y * 0.00392377)))))))) / Math.Sqrt(x);
    }

    /// <summary>The standard normal CDF (erf from Abramowitz and Stegun 7.1.26; error below 1.5·10⁻⁷).</summary>
    private static double Phi(double z)
    {
        double x = Math.Abs(z) / Math.Sqrt(2.0), t = 1.0 / (1.0 + 0.3275911 * x);
        double erf = 1.0 - t * (0.254829592 + t * (-0.284496736 + t * (1.421413741 + t * (-1.453152027 + t * 1.061405429)))) * Math.Exp(-x * x);
        return z >= 0 ? 0.5 * (1.0 + erf) : 0.5 * (1.0 - erf);
    }
}

/// <summary>Seeded Gaussian white noise images (Box–Muller on Philox streams) for the Truth tool tests.</summary>
internal static class WhiteNoise
{
    /// <summary><paramref name="count"/> independent N(0, sd²) samples from stream (<paramref name="seed"/>, <paramref name="stream"/>).</summary>
    public static float[] Image(ulong seed, ulong stream, int count, double sd)
    {
        var p = new PhiloxStream(seed, stream);
        var img = new float[count];
        for (int k = 0; k < count; k += 2)
        {
            double r = Math.Sqrt(-2.0 * Math.Log(p.NextDouble())), a = 2.0 * Math.PI * p.NextDouble();
            img[k] = (float)(sd * r * Math.Cos(a));
            if (k + 1 < count) img[k + 1] = (float)(sd * r * Math.Sin(a));
        }
        return img;
    }
}
