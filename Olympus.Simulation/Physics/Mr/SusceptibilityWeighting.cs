using System.Numerics;

namespace Olympus.Simulation.Physics.Mr;

/// <summary>
/// Susceptibility-weighted imaging post-processing of a complex gradient-echo image (Haacke et al., Magn Reson Med
/// 2004;52:612-618): the phase is high-pass filtered by dividing the image by a low-pass copy of itself (the central part of
/// k-space under a Hann window), a phase mask f(φ) = (π + φ)/π for phase of the paramagnetic sign (1 otherwise) is made, and the
/// magnitude is multiplied by f raised to <c>power</c> (4 in Haacke's paper). Which sign of phase is paramagnetic depends on the
/// scanner's handedness; <c>paramagneticPhaseNegative</c> chooses it. Minimum intensity projection over slabs is a separate step.
/// </summary>
public static class SusceptibilityWeighting
{
    /// <summary>The high-pass filtered phase in (−π, π] of a <paramref name="columns"/> × <paramref name="rows"/> complex image.</summary>
    public static double[] HighPassPhase(ReadOnlySpan<Complex> image, int columns, int rows, double lowPassFraction = 0.125)
    {
        if (columns < 2 || rows < 2 || image.Length != columns * rows) throw new ArgumentException("The image must be columns × rows, both at least 2.", nameof(image));
        if (!(lowPassFraction > 0 && lowPassFraction <= 1)) throw new ArgumentOutOfRangeException(nameof(lowPassFraction), lowPassFraction, "The low-pass fraction must be in (0, 1].");
        Complex[] lowPass = LowPass(image.ToArray(), columns, rows, lowPassFraction);
        var phase = new double[image.Length];
        for (int i = 0; i < phase.Length; i++)
        {
            Complex q = lowPass[i] == Complex.Zero ? Complex.Zero : image[i] / lowPass[i];
            phase[i] = q == Complex.Zero ? 0 : q.Phase;
        }
        return phase;
    }

    /// <summary>The SWI magnitude: |image|·f(φ)^power with φ the high-pass phase.</summary>
    public static double[] Weighted(ReadOnlySpan<Complex> image, int columns, int rows, int power = 4, bool paramagneticPhaseNegative = true, double lowPassFraction = 0.125)
    {
        if (power < 1) throw new ArgumentOutOfRangeException(nameof(power), power, "The mask power must be at least 1.");
        double[] phase = HighPassPhase(image, columns, rows, lowPassFraction);
        var swi = new double[image.Length];
        for (int i = 0; i < swi.Length; i++)
        {
            double phi = paramagneticPhaseNegative ? phase[i] : -phase[i];
            double mask = phi < 0 ? (Math.PI + phi) / Math.PI : 1.0;
            swi[i] = image[i].Magnitude * Math.Pow(mask, power);
        }
        return swi;
    }

    private static Complex[] LowPass(Complex[] image, int columns, int rows, double fraction)
    {
        // Centred DFT convention as in MrAcquisition: pixel j at j − M/2, k line p at p − M/2.
        Complex[] k = Dft2(image, columns, rows, inverse: false);
        double halfX = Math.Max(1, fraction * columns / 2), halfY = Math.Max(1, fraction * rows / 2);
        for (int p = 0; p < rows; p++)
        {
            double ky = (p - rows / 2) / halfY;
            for (int q = 0; q < columns; q++)
            {
                double kx = (q - columns / 2) / halfX;
                double w = Math.Abs(kx) >= 1 || Math.Abs(ky) >= 1 ? 0 : 0.25 * (1 + Math.Cos(Math.PI * kx)) * (1 + Math.Cos(Math.PI * ky));
                k[p * columns + q] *= w;
            }
        }
        return Dft2(k, columns, rows, inverse: true);
    }

    private static Complex[] Dft2(Complex[] data, int columns, int rows, bool inverse)
    {
        double sign = inverse ? 1 : -1;
        Complex[] Table(int n)
        {
            var t = new Complex[n * n];
            for (int a = 0; a < n; a++)
                for (int b = 0; b < n; b++)
                    t[a * n + b] = Complex.FromPolarCoordinates(1, sign * 2 * Math.PI * (a - n / 2) * (double)(b - n / 2) / n);
            return t;
        }
        Complex[] tx = Table(columns), ty = Table(rows);
        var rowsDone = new Complex[data.Length];
        Parallel.For(0, rows, r =>
        {
            for (int a = 0; a < columns; a++)
            {
                Complex s = Complex.Zero;
                for (int b = 0; b < columns; b++) s += data[r * columns + b] * tx[a * columns + b];
                rowsDone[r * columns + a] = inverse ? s / columns : s;
            }
        });
        var result = new Complex[data.Length];
        Parallel.For(0, columns, c =>
        {
            for (int a = 0; a < rows; a++)
            {
                Complex s = Complex.Zero;
                for (int b = 0; b < rows; b++) s += rowsDone[b * columns + c] * ty[a * rows + b];
                result[a * columns + c] = inverse ? s / rows : s;
            }
        });
        return result;
    }
}
