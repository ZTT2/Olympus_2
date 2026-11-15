namespace Olympus.Simulation.Numerics;

/// <summary>In-place radix-2 complex FFT on split real/imaginary double arrays; lengths must be powers of two.</summary>
public static class Fft
{
    /// <summary>True when <paramref name="n"/> is a positive power of two.</summary>
    public static bool IsPowerOfTwo(int n) => n > 0 && (n & (n - 1)) == 0;

    /// <summary>
    /// Forward transform X[k] = sum x[j] exp(-2 pi i jk/n), or the inverse (positive exponent, scaled by 1/n) when
    /// <paramref name="inverse"/> is true. Throws <see cref="ArgumentException"/> if lengths differ or are not a power of two.
    /// </summary>
    public static void Transform(Span<double> re, Span<double> im, bool inverse = false)
    {
        int n = re.Length;
        if (im.Length != n)
            throw new ArgumentException("Real and imaginary arrays must have the same length.");
        if (!IsPowerOfTwo(n))
            throw new ArgumentException($"FFT length must be a power of two, got {n}.", nameof(re));
        if (n == 1)
            return;

        BitReverse(re, im);

        // Twiddle table w[k] = exp(-+ 2 pi i k/n), k < n/2, evaluated directly (not by recurrence) for accuracy.
        double sign = inverse ? 1.0 : -1.0;
        var cos = new double[n / 2];
        var sin = new double[n / 2];
        for (int k = 0; k < cos.Length; k++)
        {
            double angle = sign * Math.Tau * k / n;
            cos[k] = Math.Cos(angle);
            sin[k] = Math.Sin(angle);
        }

        for (int len = 2; len <= n; len <<= 1)
        {
            int half = len >> 1, step = n / len;
            for (int i = 0; i < n; i += len)
            {
                for (int k = 0; k < half; k++)
                {
                    int u = i + k, v = u + half;
                    double wr = cos[k * step], wi = sin[k * step];
                    double tr = re[v] * wr - im[v] * wi;
                    double ti = re[v] * wi + im[v] * wr;
                    re[v] = re[u] - tr;
                    im[v] = im[u] - ti;
                    re[u] += tr;
                    im[u] += ti;
                }
            }
        }

        if (inverse)
        {
            double scale = 1.0 / n;
            for (int i = 0; i < n; i++)
            {
                re[i] *= scale;
                im[i] *= scale;
            }
        }
    }

    /// <summary>Forward FFT of a real signal; writes the full n-bin spectrum (conjugate-symmetric) into re/im.</summary>
    public static void ForwardReal(ReadOnlySpan<double> signal, Span<double> re, Span<double> im)
    {
        if (re.Length != signal.Length || im.Length != signal.Length)
            throw new ArgumentException("Output arrays must match the signal length.");
        signal.CopyTo(re);
        im.Clear();
        Transform(re, im);
    }

    /// <summary>Inverse FFT of a conjugate-symmetric spectrum; writes the real signal (imaginary residue is dropped). Inputs are not modified.</summary>
    public static void InverseReal(ReadOnlySpan<double> re, ReadOnlySpan<double> im, Span<double> signal)
    {
        if (im.Length != re.Length || signal.Length != re.Length)
            throw new ArgumentException("Spectrum and output arrays must have the same length.");
        var r = re.ToArray();
        var i = im.ToArray();
        Transform(r, i, inverse: true);
        r.CopyTo(signal);
    }

    private static void BitReverse(Span<double> re, Span<double> im)
    {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1)
                j ^= bit;
            j ^= bit;
            if (i < j)
            {
                (re[i], re[j]) = (re[j], re[i]);
                (im[i], im[j]) = (im[j], im[i]);
            }
        }
    }
}
