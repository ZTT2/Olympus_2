namespace Olympus.Simulation.Truth;

/// <summary>
/// Task-based low-contrast detectability, AAPM TG-233 style: the non-prewhitening (NPW) model observer's d′ for a uniform disc
/// (a low-contrast rod in cross-section), from the image's 2D NPS and its task transfer function,
/// d′² = [∑ |W|² TTF²]² / ∑ |W|² TTF² NPS (sums over the NPS's 2D frequency grid times its cell area), where W is the disc's
/// Fourier transform C · πR² · 2J₁(2πRρ)/(2πRρ). The NPS's zero-frequency sample (removed with each ROI's mean) is replaced by the
/// mean of its four neighbours. The NPS ROI must be wider than the disc (plus its blur), or the grid sum under-samples W.
/// </summary>
public static class Detectability
{
    /// <summary>
    /// NPW d′ of a disc of <paramref name="diameterMm"/> mm and contrast <paramref name="contrast"/> (the NPS's value units, e.g. HU)
    /// against <paramref name="nps"/>, blurred by <paramref name="ttfAtLpPerCm"/> (radial frequency in lp/cm → transfer; pass
    /// <c>ttf.At</c> of a <see cref="MtfCurve"/>, or <c>_ =&gt; 1.0</c> for an unblurred disc). Dimensionless.
    /// </summary>
    public static double NpwDisc(NoisePowerSpectrum nps, Func<double, double> ttfAtLpPerCm, double diameterMm, double contrast)
    {
        ArgumentNullException.ThrowIfNull(nps);
        ArgumentNullException.ThrowIfNull(ttfAtLpPerCm);
        if (!(diameterMm > 0)) throw new ArgumentOutOfRangeException(nameof(diameterMm), "The disc diameter must be positive (mm).");
        int n = nps.Size;
        double stepPerMm = 1.0 / (n * nps.PixelMm), area = stepPerMm * stepPerMm, radius = diameterMm / 2.0;
        double signal = 0, noise = 0;
        for (int row = 0; row < n; row++)
        {
            int v = Fourier2D.Signed(row, n);
            for (int col = 0; col < n; col++)
            {
                int u = Fourier2D.Signed(col, n);
                double rho = Math.Sqrt((double)u * u + (double)v * v) * stepPerMm;
                double w = contrast * BesselJ1.DiscTransform(radius, rho);
                double t = ttfAtLpPerCm(rho * Fourier2D.MmPerCm);
                double wt2 = w * w * t * t;
                double p = row == 0 && col == 0 ? DcEstimate(nps) : nps.ValueAt(row, col);
                signal += wt2;
                noise += wt2 * p;
            }
        }
        signal *= area;
        noise *= area;
        if (!(noise > 0)) throw new ArgumentException("The NPS has no power where the disc has signal.", nameof(nps));
        return signal / Math.Sqrt(noise);
    }

    /// <summary>The mean of the four samples next to the zero frequency.</summary>
    private static double DcEstimate(NoisePowerSpectrum nps)
    {
        int last = nps.Size - 1;
        return (nps.ValueAt(0, 1) + nps.ValueAt(0, last) + nps.ValueAt(1, 0) + nps.ValueAt(last, 0)) / 4.0;
    }
}
