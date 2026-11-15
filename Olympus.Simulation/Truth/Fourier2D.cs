using Olympus.Simulation.Numerics;

namespace Olympus.Simulation.Truth;

/// <summary>One radial average of a 2D spectrum: per ring, the mean radius of its samples (lp/cm), their mean value and how many there were.</summary>
public sealed class RadialSpectrum
{
    internal RadialSpectrum(double[] frequenciesLpPerCm, double[] values, int[] counts)
    {
        FrequenciesLpPerCm = frequenciesLpPerCm;
        Values = values;
        Counts = counts;
    }

    /// <summary>Mean radial frequency of each ring's samples, lp/cm, ascending.</summary>
    public IReadOnlyList<double> FrequenciesLpPerCm { get; }

    /// <summary>Mean value of each ring's samples (the spectrum's own units).</summary>
    public IReadOnlyList<double> Values { get; }

    /// <summary>How many 2D samples (times ROIs, for an ensemble) were averaged into each ring.</summary>
    public IReadOnlyList<int> Counts { get; }
}

/// <summary>Square 2D FFTs (row-major, power-of-two side) and ring averages over their frequency grid, shared by the MTF and NPS tools.</summary>
internal static class Fourier2D
{
    /// <summary>Millimetres per centimetre: spatial frequencies are cycles/mm inside and lp/cm in every public result.</summary>
    public const double MmPerCm = 10.0;

    /// <summary>In-place forward 2D transform of the n×n arrays (rows, then columns).</summary>
    public static void Forward(double[] re, double[] im, int n)
    {
        if (re.Length != n * n || im.Length != n * n) throw new ArgumentException("The arrays must hold n×n values.", nameof(re));
        for (int row = 0; row < n; row++) Fft.Transform(re.AsSpan(row * n, n), im.AsSpan(row * n, n));
        var cr = new double[n];
        var ci = new double[n];
        for (int col = 0; col < n; col++)
        {
            for (int row = 0; row < n; row++)
            {
                cr[row] = re[row * n + col];
                ci[row] = im[row * n + col];
            }
            Fft.Transform(cr, ci);
            for (int row = 0; row < n; row++)
            {
                re[row * n + col] = cr[row];
                im[row * n + col] = ci[row];
            }
        }
    }

    /// <summary>In-place inverse 2D transform (scaled by 1/n²).</summary>
    public static void Inverse(double[] re, double[] im, int n)
    {
        // Conjugate, forward transform, conjugate and scale: avoids a second code path.
        for (int k = 0; k < im.Length; k++) im[k] = -im[k];
        Forward(re, im, n);
        double scale = 1.0 / ((double)n * n);
        for (int k = 0; k < re.Length; k++)
        {
            re[k] *= scale;
            im[k] = -im[k] * scale;
        }
    }

    /// <summary>The signed frequency index of DFT bin <paramref name="k"/> of an <paramref name="n"/>-point transform (−n/2 … n/2 − 1).</summary>
    public static int Signed(int k, int n) => k < n / 2 ? k : k - n;

    /// <summary>The smallest power of two ≥ <paramref name="n"/>.</summary>
    public static int NextPowerOfTwo(int n)
    {
        int p = 1;
        while (p < n) p <<= 1;
        return p;
    }

    /// <summary>
    /// Ring average of an n×n spectrum (DFT order) with grid step <paramref name="stepPerMm"/> (cycles/mm): ring k holds the samples whose
    /// radius rounds to k steps. Rings up to <paramref name="maxRing"/> are kept when they hold a sample; the zero-frequency sample is
    /// left out when <paramref name="includeDc"/> is false. Each ring's frequency is the mean radius of its samples, so a smooth spectrum
    /// is not biased by the ring's width. <paramref name="ensembleSize"/> multiplies the reported counts (ROIs averaged per sample).
    /// </summary>
    public static RadialSpectrum RingAverage(double[] spectrum, int n, double stepPerMm, int maxRing, bool includeDc, int ensembleSize = 1)
    {
        var sumF = new double[maxRing + 1];
        var sumV = new double[maxRing + 1];
        var count = new int[maxRing + 1];
        for (int row = 0; row < n; row++)
        {
            int v = Signed(row, n);
            for (int col = 0; col < n; col++)
            {
                int u = Signed(col, n);
                if (u == 0 && v == 0 && !includeDc) continue;
                double r = Math.Sqrt((double)u * u + (double)v * v);
                int ring = (int)Math.Round(r);
                if (ring > maxRing) continue;
                sumF[ring] += r;
                sumV[ring] += spectrum[row * n + col];
                count[ring]++;
            }
        }
        var f = new List<double>();
        var val = new List<double>();
        var c = new List<int>();
        for (int ring = 0; ring <= maxRing; ring++)
        {
            if (count[ring] == 0) continue;
            f.Add(sumF[ring] / count[ring] * stepPerMm * MmPerCm);
            val.Add(sumV[ring] / count[ring]);
            c.Add(count[ring] * ensembleSize);
        }
        return new RadialSpectrum([.. f], [.. val], [.. c]);
    }
}

/// <summary>The Bessel function of the first kind of order one (Abramowitz and Stegun 9.4.4 and 9.4.6; absolute error below 10⁻⁷).</summary>
internal static class BesselJ1
{
    /// <summary>The boundary between the polynomial (|x| ≤ 3) and asymptotic (|x| &gt; 3) forms of A&amp;S 9.4.4 / 9.4.6.</summary>
    private const double Split = 3.0;

    /// <summary>Below this argument 2J₁(x)/x is replaced by its series 1 − x²/8 (error below 10⁻¹²).</summary>
    private const double SmallArgument = 1e-4;

    /// <summary>J₁(<paramref name="x"/>).</summary>
    public static double Of(double x)
    {
        double ax = Math.Abs(x);
        if (ax <= Split)
        {
            double t = x / Split * (x / Split);
            // A&S 9.4.4: x⁻¹ J1(x) = 1/2 − 0.56249985 t + 0.21093573 t² − … with t = (x/3)², |ε| < 1.3e-8.
            double s = 0.5 + t * (-0.56249985 + t * (0.21093573 + t * (-0.03954289 + t * (0.00443319 + t * (-0.00031761 + t * 0.00001109)))));
            return x * s;
        }
        double y = Split / ax;
        // A&S 9.4.6: J1(x) = x^(-1/2) f1 cos θ1, |ε(f1)| < 4e-8, |ε(θ1)| < 9e-8.
        double f1 = 0.79788456 + y * (0.00000156 + y * (0.01659667 + y * (0.00017105 + y * (-0.00249511 + y * (0.00113653 + y * -0.00020033)))));
        double theta = ax - 2.35619449 + y * (0.12499612 + y * (0.00005650 + y * (-0.00637879 + y * (0.00074348 + y * (0.00079824 + y * -0.00029166)))));
        double value = f1 * Math.Cos(theta) / Math.Sqrt(ax);
        return x < 0 ? -value : value;
    }

    /// <summary>2J₁(x)/x, the radial transfer of a uniform disc (1 at x = 0).</summary>
    public static double Jinc(double x) => Math.Abs(x) < SmallArgument ? 1.0 - x * x / 8.0 : 2.0 * Of(x) / x;

    /// <summary>The 2D Fourier transform of a uniform disc of unit height and radius <paramref name="radiusMm"/> at radial frequency <paramref name="cyclesPerMm"/>: πR² · 2J₁(2πRρ)/(2πRρ), mm².</summary>
    public static double DiscTransform(double radiusMm, double cyclesPerMm) =>
        Math.PI * radiusMm * radiusMm * Jinc(2.0 * Math.PI * radiusMm * cyclesPerMm);
}
