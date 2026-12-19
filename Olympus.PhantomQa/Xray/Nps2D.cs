using Olympus.Simulation.Numerics;

namespace Olympus.PhantomQa.Xray;

/// <summary>
/// The 2D noise power spectrum of a flat field (IEC 62220-1-1 / AAPM TG-150 method): square ROIs of <see cref="N"/> pixels tiled in the
/// exposed field with half an ROI of overlap, each with its second-order polynomial surface subtracted (the slow heel and vignetting
/// trend), NPS(u, v) = Δx·Δy / N² · ⟨|FFT|²⟩ over the ROIs, in value² · mm². Normalised, NNPS = NPS ÷ mean². Stored unshifted: the
/// zero frequency at (0, 0), frequency index k at k·<see cref="DuLpPerMm"/> along a row (u) and k·<see cref="DvLpPerMm"/> down a column (v).
/// </summary>
internal sealed class Nps2D
{
    /// <summary>Bins either side of an axis a cut averages (IEC 62220-1: 7), the axis itself left out.</summary>
    public const int CutHalfWidth = 7;

    private Nps2D(int n, double dx, double dy, double[] values, int roiCount, double mean)
    {
        N = n;
        Dx = dx;
        Dy = dy;
        Values = values;
        RoiCount = roiCount;
        Mean = mean;
    }

    public int N { get; }
    public double Dx { get; }
    public double Dy { get; }
    public double[] Values { get; }
    public int RoiCount { get; }

    /// <summary>The mean of the ROIs' means (the signal the normalisation uses), in the image's values.</summary>
    public double Mean { get; }

    public double DuLpPerMm => 1.0 / (N * Dx);
    public double DvLpPerMm => 1.0 / (N * Dy);
    public double NyquistXLpPerMm => 0.5 / Dx;
    public double NyquistYLpPerMm => 0.5 / Dy;

    /// <summary>The largest power of two ≤ <paramref name="preferred"/> that fits <paramref name="rows"/> × <paramref name="cols"/> (0 when under 32).</summary>
    public static int RoiSizeFor(int rows, int cols, int preferred = 256)
    {
        int n = preferred;
        while (n >= 32 && n > Math.Min(rows, cols)) n /= 2;
        return n >= 32 ? n : 0;
    }

    /// <summary>
    /// Measures the NPS of the rows <paramref name="top"/>–<paramref name="bottom"/> and columns <paramref name="left"/>–<paramref name="right"/>
    /// (inclusive) of <paramref name="values"/> (<paramref name="cols"/> wide). Null when not even one ROI of <paramref name="n"/> pixels fits.
    /// </summary>
    public static Nps2D? Measure(float[] values, int cols, double dx, double dy, int top, int left, int bottom, int right, int n,
        CancellationToken cancellationToken = default)
    {
        int h = bottom - top + 1, w = right - left + 1;
        if (n < 8 || !Fft.IsPowerOfTwo(n) || h < n || w < n) return null;
        int step = n / 2;
        var acc = new double[n * n];
        var re = new double[n * n];
        var im = new double[n * n];
        var inverse = TrendInverse(n);
        int count = 0;
        double meanSum = 0;
        var rhs = new double[6];
        var coeff = new double[6];
        for (int r0 = top; r0 + n <= bottom + 1; r0 += step)
            for (int c0 = left; c0 + n <= right + 1; c0 += step)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Array.Clear(rhs);
                double sum = 0;
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        double v = values[(r0 + y) * cols + c0 + x];
                        re[y * n + x] = v;
                        sum += v;
                        double px = Coord(x, n), py = Coord(y, n);
                        rhs[0] += v;
                        rhs[1] += v * px;
                        rhs[2] += v * py;
                        rhs[3] += v * px * px;
                        rhs[4] += v * px * py;
                        rhs[5] += v * py * py;
                    }
                for (int i = 0; i < 6; i++)
                {
                    double c = 0;
                    for (int j = 0; j < 6; j++) c += inverse[i, j] * rhs[j];
                    coeff[i] = c;
                }
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        double px = Coord(x, n), py = Coord(y, n);
                        re[y * n + x] -= coeff[0] + coeff[1] * px + coeff[2] * py + coeff[3] * px * px + coeff[4] * px * py + coeff[5] * py * py;
                    }
                Array.Clear(im);
                Forward2D(re, im, n);
                for (int i = 0; i < acc.Length; i++) acc[i] += re[i] * re[i] + im[i] * im[i];
                meanSum += sum / (n * n);
                count++;
            }
        if (count == 0) return null;
        double scale = dx * dy / ((double)n * n * count);
        for (int i = 0; i < acc.Length; i++) acc[i] *= scale;
        return new Nps2D(n, dx, dy, acc, count, meanSum / count);
    }

    /// <summary>NNPS (mm²) along the horizontal (u) axis: the mean of rows ±1…±<see cref="CutHalfWidth"/> from the axis, bins 0…N/2.</summary>
    public double[] CutU() => Cut(true);

    /// <summary>NNPS (mm²) along the vertical (v) axis.</summary>
    public double[] CutV() => Cut(false);

    private double[] Cut(bool alongU)
    {
        var cut = new double[N / 2 + 1];
        double norm = Mean * Mean;
        for (int k = 0; k <= N / 2; k++)
        {
            double sum = 0;
            for (int j = 1; j <= CutHalfWidth; j++)
            {
                int a = j, b = N - j;
                sum += alongU ? Values[a * N + k] + Values[b * N + k] : Values[k * N + a] + Values[k * N + b];
            }
            cut[k] = sum / (2 * CutHalfWidth) / norm;
        }
        return cut;
    }

    /// <summary>The value of <paramref name="cut"/> at <paramref name="lpPerMm"/> (linear between bins); NaN beyond the last bin.</summary>
    public static double At(double[] cut, double stepLpPerMm, double lpPerMm)
    {
        double pos = lpPerMm / stepLpPerMm;
        int i = (int)Math.Floor(pos);
        if (i < 0 || i + 1 >= cut.Length) return i + 1 == cut.Length && Math.Abs(pos - i) < 1e-9 ? cut[i] : double.NaN;
        double t = pos - i;
        return cut[i] * (1 - t) + cut[i + 1] * t;
    }

    private static double Coord(int i, int n) => (i - (n - 1) / 2.0) / (n / 2.0);

    /// <summary>The inverse of the polynomial basis' normal matrix over an n × n grid (the same for every ROI).</summary>
    private static double[,] TrendInverse(int n)
    {
        var a = new double[6, 12];
        var basis = new double[6];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                double px = Coord(x, n), py = Coord(y, n);
                basis[0] = 1;
                basis[1] = px;
                basis[2] = py;
                basis[3] = px * px;
                basis[4] = px * py;
                basis[5] = py * py;
                for (int i = 0; i < 6; i++)
                    for (int j = 0; j < 6; j++) a[i, j] += basis[i] * basis[j];
            }
        for (int i = 0; i < 6; i++) a[i, 6 + i] = 1;
        for (int col = 0; col < 6; col++)
        {
            int pivot = col;
            for (int r = col + 1; r < 6; r++) if (Math.Abs(a[r, col]) > Math.Abs(a[pivot, col])) pivot = r;
            if (pivot != col)
                for (int c = 0; c < 12; c++) (a[col, c], a[pivot, c]) = (a[pivot, c], a[col, c]);
            double d = a[col, col];
            for (int c = 0; c < 12; c++) a[col, c] /= d;
            for (int r = 0; r < 6; r++)
            {
                if (r == col) continue;
                double f = a[r, col];
                if (f == 0) continue;
                for (int c = 0; c < 12; c++) a[r, c] -= f * a[col, c];
            }
        }
        var inv = new double[6, 6];
        for (int i = 0; i < 6; i++)
            for (int j = 0; j < 6; j++) inv[i, j] = a[i, 6 + j];
        return inv;
    }

    private static void Forward2D(double[] re, double[] im, int n)
    {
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
}
