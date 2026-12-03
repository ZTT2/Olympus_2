using Olympus.Simulation.Numerics;
using Olympus.Simulation.Physics.Ct.ReconKernels;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// Ramp filtering of parallel projections by FFT. The filter is the band-limited Ram-Lak kernel sampled exactly in the spatial domain,
/// h[0] = 1/(4Δs²), h[n] = −1/(π²n²Δs²) for odd n, 0 for even n ≠ 0 (Kak and Slaney, Principles of Computerized Tomographic Imaging,
/// eq. 3.61), placed circularly in a buffer of at least twice the row length (a power of two) and transformed; its spectrum is then
/// multiplied by the kernel's window. Sampling h rather than using |ω| in frequency keeps the right DC gain (no offset or cupping) and
/// the zero padding avoids wrap-around. Output q = Δs·(h ∗ p), in 1/mm for dimensionless p. Rows run in parallel; each row's result
/// depends only on that row.
/// </summary>
public static class RampFilter
{
    /// <summary>Zero-padding factor: the FFT length is at least this many times the row length.</summary>
    public const int PaddingFactor = 2;

    /// <summary>The padded FFT length for <paramref name="bins"/> samples.</summary>
    public static int PaddedLength(int bins)
    {
        int n = 1;
        while (n < PaddingFactor * bins) n <<= 1;
        return n;
    }

    /// <summary>The real frequency response Δs·H(f)·W(f) on the padded FFT grid (length <see cref="PaddedLength"/>).</summary>
    public static double[] Response(int bins, double binSpacingMm, IKernelWindow kernel)
    {
        ArgumentNullException.ThrowIfNull(kernel);
        int n = PaddedLength(bins);
        var h = new double[n];
        double ds2 = binSpacingMm * binSpacingMm;
        h[0] = 1.0 / (4.0 * ds2);
        for (int k = 1; k < n / 2; k += 2)
        {
            double v = -1.0 / (Math.PI * Math.PI * k * k * ds2);
            h[k] = v;
            h[n - k] = v;
        }
        var re = new double[n];
        var im = new double[n];
        Fft.ForwardReal(h, re, im);
        double nyquist = 0.5 / binSpacingMm;
        var response = new double[n];
        for (int k = 0; k < n; k++)
        {
            double f = Math.Min(k, n - k) / (n * binSpacingMm);
            response[k] = binSpacingMm * re[k] * kernel.WindowGain(f, nyquist);
        }
        return response;
    }

    /// <summary>
    /// Filters every view of <paramref name="projections"/> with <paramref name="kernel"/>; returns a new sinogram (1/mm). With
    /// <paramref name="upsampling"/> &gt; 1 (D185) the filtered views come out on bins <paramref name="upsampling"/> times finer, same first
    /// bin, interpolated band-limited (the filtered spectrum zero-padded before the inverse transform): a linear backprojector then reads
    /// between samples that already follow the band-limited profile, so its fraction-dependent smoothing no longer draws fine fringes.
    /// </summary>
    public static ParallelSinogram Apply(ParallelSinogram projections, IKernelWindow kernel, int maxThreads = 0, CancellationToken cancellationToken = default,
        int upsampling = 1)
    {
        ArgumentNullException.ThrowIfNull(projections);
        if (upsampling < 1) throw new ArgumentOutOfRangeException(nameof(upsampling), upsampling, "Upsampling must be at least 1.");
        if (upsampling > 1) return ApplyUpsampled(projections, kernel, upsampling, maxThreads, cancellationToken);
        int bins = projections.Bins, n = PaddedLength(bins);
        double[] response = Response(bins, projections.BinSpacingMm, kernel);
        ParallelSinogram output = projections.EmptyLike();
        int rows = projections.RowZMm.Count * projections.Views;
        var po = Compute.ParallelLimits.Options(maxThreads, cancellationToken);
        Parallel.For(0, rows, po,
            () => (Signal: new double[n], Re: new double[n], Im: new double[n]),
            (rv, _, buf) =>
            {
                long start = (long)rv * bins;
                Array.Clear(buf.Signal);
                for (int i = 0; i < bins; i++) buf.Signal[i] = projections.Values[start + i];
                Fft.ForwardReal(buf.Signal, buf.Re, buf.Im);
                for (int k = 0; k < n; k++) { buf.Re[k] *= response[k]; buf.Im[k] *= response[k]; }
                Fft.InverseReal(buf.Re, buf.Im, buf.Signal);
                for (int i = 0; i < bins; i++) output.Values[start + i] = (float)buf.Signal[i];
                return buf;
            },
            _ => { });
        return output;
    }

    private static ParallelSinogram ApplyUpsampled(ParallelSinogram projections, IKernelWindow kernel, int up, int maxThreads, CancellationToken cancellationToken)
    {
        int bins = projections.Bins, n = PaddedLength(bins), big = n * up, outBins = (bins - 1) * up + 1;
        if (!Numerics.Fft.IsPowerOfTwo(up)) throw new ArgumentOutOfRangeException(nameof(up), up, "Upsampling must be a power of two.");
        double[] response = Response(bins, projections.BinSpacingMm, kernel);
        var output = new ParallelSinogram(projections.RowZMm, projections.Views, outBins, projections.BinSpacingMm / up, projections.FirstAngleRad);
        int rows = projections.RowZMm.Count * projections.Views;
        var po = Compute.ParallelLimits.Options(maxThreads, cancellationToken);
        Parallel.For(0, rows, po,
            () => (Signal: new double[n], Re: new double[n], Im: new double[n], BigRe: new double[big], BigIm: new double[big], Out: new double[big]),
            (rv, _, buf) =>
            {
                long start = (long)rv * bins, dst = (long)rv * outBins;
                Array.Clear(buf.Signal);
                for (int i = 0; i < bins; i++) buf.Signal[i] = projections.Values[start + i];
                Fft.ForwardReal(buf.Signal, buf.Re, buf.Im);
                Array.Clear(buf.BigRe);
                Array.Clear(buf.BigIm);
                int half = n / 2;
                for (int k = 0; k < half; k++)
                {
                    buf.BigRe[k] = buf.Re[k] * response[k];
                    buf.BigIm[k] = buf.Im[k] * response[k];
                }
                for (int k = half + 1; k < n; k++)
                {
                    buf.BigRe[k + big - n] = buf.Re[k] * response[k];
                    buf.BigIm[k + big - n] = buf.Im[k] * response[k];
                }
                // the Nyquist bin of the short transform is shared between the two sides of the long one
                buf.BigRe[half] = 0.5 * buf.Re[half] * response[half];
                buf.BigRe[big - half] = buf.BigRe[half];
                Fft.InverseReal(buf.BigRe, buf.BigIm, buf.Out);
                for (int i = 0; i < outBins; i++) output.Values[dst + i] = (float)(buf.Out[i] * up);
                return buf;
            },
            _ => { });
        return output;
    }
}
