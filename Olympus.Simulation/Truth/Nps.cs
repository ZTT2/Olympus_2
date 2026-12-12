namespace Olympus.Simulation.Truth;

/// <summary>A square noise ROI by its first (top-left) pixel; its side is the NPS's ROI size.</summary>
public sealed record PixelRoi(int FirstRow, int FirstColumn);

/// <summary>What each NPS ROI loses before its FFT: its mean, a fitted plane, or a fitted second-order surface (slow trends such as cupping).</summary>
public enum NpsDetrend
{
    /// <summary>Only the ROI's mean (noise-only images).</summary>
    Mean = 0,

    /// <summary>A least-squares plane a + b·x + c·y.</summary>
    Plane = 1,

    /// <summary>A least-squares second-order surface a + b·x + c·y + d·x² + e·xy + f·y².</summary>
    Quadratic = 2,
}

/// <summary>
/// A 2D noise power spectrum, ensemble-averaged over ROIs, in the image's value units squared times mm² (HU²·mm² for HU images), on the
/// ROI's DFT grid (row = v, column = u, DFT order: index k is frequency k·step for k &lt; size/2 and (k − size)·step above). Its integral over
/// the whole band (in (1/mm)²) is the pixel variance. The ring average leaves out the zero frequency (removed with each ROI's mean).
/// </summary>
public sealed class NoisePowerSpectrum
{
    private readonly double[] _values;

    internal NoisePowerSpectrum(double[] values, int size, double pixelMm, int roiCount)
    {
        _values = values;
        Size = size;
        PixelMm = pixelMm;
        RoiCount = roiCount;
        Radial = Fourier2D.RingAverage(values, size, 1.0 / (size * pixelMm), size / 2, includeDc: false, roiCount);
        (PeakLpPerCm, MeanLpPerCm) = PeakAndMean(Radial);
    }

    /// <summary>ROI side, pixels (a power of two).</summary>
    public int Size { get; }

    /// <summary>Pixel size, mm.</summary>
    public double PixelMm { get; }

    /// <summary>How many ROIs (over all images) were averaged.</summary>
    public int RoiCount { get; }

    /// <summary>Frequency step of the 2D grid, lp/cm.</summary>
    public double StepLpPerCm => Fourier2D.MmPerCm / (Size * PixelMm);

    /// <summary>The pixel Nyquist frequency, lp/cm.</summary>
    public double NyquistLpPerCm => Fourier2D.MmPerCm / (2.0 * PixelMm);

    /// <summary>Ring average to the pixel Nyquist (zero frequency left out); <see cref="RadialSpectrum.Counts"/> counts 2D samples × ROIs.</summary>
    public RadialSpectrum Radial { get; }

    /// <summary>Frequency of the radial NPS's maximum, lp/cm (refined by a parabola through the neighbouring rings).</summary>
    public double PeakLpPerCm { get; }

    /// <summary>Mean frequency of the radial NPS, ∫ f·NPS(f) df / ∫ NPS(f) df from 0 to the Nyquist (TG-233's f_av; trapezoids over the rings), lp/cm.</summary>
    public double MeanLpPerCm { get; }

    /// <summary>The NPS at DFT-order grid index (<paramref name="row"/>, <paramref name="column"/>), value²·mm².</summary>
    public double ValueAt(int row, int column) => _values[row * Size + column];

    /// <summary>
    /// The NPS integrated over the 2D samples whose radial frequency is ≤ <paramref name="maxLpPerCm"/> (all of them by default, which
    /// gives the pixel variance), value².
    /// </summary>
    public double Integral(double maxLpPerCm = double.PositiveInfinity)
    {
        double step = 1.0 / (Size * PixelMm), area = step * step, max2 = maxLpPerCm / Fourier2D.MmPerCm / step;
        max2 = double.IsPositiveInfinity(max2) ? double.PositiveInfinity : max2 * max2;
        double sum = 0;
        for (int row = 0; row < Size; row++)
        {
            int v = Fourier2D.Signed(row, Size);
            for (int col = 0; col < Size; col++)
            {
                int u = Fourier2D.Signed(col, Size);
                if ((double)u * u + (double)v * v <= max2) sum += _values[row * Size + col];
            }
        }
        return sum * area;
    }

    /// <summary>The fraction of the noise variance above radial frequency <paramref name="lpPerCm"/> (0–1).</summary>
    public double FractionAbove(double lpPerCm)
    {
        double total = Integral();
        return total > 0 ? 1.0 - Integral(lpPerCm) / total : double.NaN;
    }

    private static (double Peak, double Mean) PeakAndMean(RadialSpectrum radial)
    {
        IReadOnlyList<double> f = radial.FrequenciesLpPerCm, v = radial.Values;
        if (f.Count == 0) return (double.NaN, double.NaN);
        int best = 0;
        for (int k = 1; k < v.Count; k++)
            if (v[k] > v[best]) best = k;
        double peak = f[best];
        if (best > 0 && best < v.Count - 1)
        {
            // Vertex of the parabola through the three rings around the maximum.
            double x0 = f[best - 1], x1 = f[best], x2 = f[best + 1], y0 = v[best - 1], y1 = v[best], y2 = v[best + 1];
            double den = (x0 - x1) * (x0 - x2) * (x1 - x2);
            double a = (x2 * (y1 - y0) + x1 * (y0 - y2) + x0 * (y2 - y1)) / den;
            double b = (x2 * x2 * (y0 - y1) + x1 * x1 * (y2 - y0) + x0 * x0 * (y1 - y2)) / den;
            if (a < 0) peak = Math.Clamp(-b / (2.0 * a), x0, x2);
        }
        // Trapezoids from 0 lp/cm, holding the first ring's value at 0 (the zero-frequency sample went with each ROI's mean); summing
        // the rings alone would put the band's start half a ring too high.
        double num = 0, sum = 0, prevF = 0, prevV = v[0];
        for (int k = 0; k < f.Count; k++)
        {
            double df = f[k] - prevF;
            num += 0.5 * (prevF * prevV + f[k] * v[k]) * df;
            sum += 0.5 * (prevV + v[k]) * df;
            (prevF, prevV) = (f[k], v[k]);
        }
        return (peak, sum > 0 ? num / sum : double.NaN);
    }
}

/// <summary>
/// Noise power spectra from noise-only images, AAPM TG-233 style: the difference of two reconstructions that differ only in their noise
/// seed, divided by √2 (<see cref="NoiseOnly"/>), cut into square ROIs (<see cref="Tiles"/>), each ROI's mean removed, and
/// NPS(u, v) = Δx·Δy / (N·N) · ⟨|DFT(ROI)|²⟩ averaged over every ROI of every image (<see cref="Measure"/>).
/// </summary>
public static class Nps
{
    /// <summary>(<paramref name="a"/> − <paramref name="b"/>) / √2: the noise of one realisation without the image's structure, when a and b differ only in their noise seed.</summary>
    public static float[] NoiseOnly(float[] a, float[] b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        if (a.Length != b.Length) throw new ArgumentException("The two images must have the same size.", nameof(b));
        var d = new float[a.Length];
        double scale = 1.0 / Math.Sqrt(2.0);
        for (int k = 0; k < a.Length; k++) d[k] = (float)((a[k] - (double)b[k]) * scale);
        return d;
    }

    /// <summary>Non-overlapping <paramref name="roiSize"/>² ROIs tiling a <paramref name="rows"/> × <paramref name="columns"/> image from its top-left corner.</summary>
    public static IReadOnlyList<PixelRoi> Tiles(int rows, int columns, int roiSize)
    {
        if (roiSize <= 0) throw new ArgumentOutOfRangeException(nameof(roiSize));
        var rois = new List<PixelRoi>();
        for (int r = 0; r + roiSize <= rows; r += roiSize)
            for (int c = 0; c + roiSize <= columns; c += roiSize)
                rois.Add(new PixelRoi(r, c));
        return rois;
    }

    /// <summary>
    /// The ensemble 2D NPS of <paramref name="noiseImages"/> (noise-only, row-major, <paramref name="columns"/> wide, square pixels of
    /// <paramref name="pixelMm"/> mm) over the same <paramref name="rois"/> of every image; <paramref name="roiSize"/> must be a power of two.
    /// Each ROI loses its mean, or the plane or second-order surface fitted to it (<paramref name="detrend"/>), before its FFT.
    /// </summary>
    public static NoisePowerSpectrum Measure(IReadOnlyList<float[]> noiseImages, int columns, double pixelMm, int roiSize, IReadOnlyList<PixelRoi> rois,
        NpsDetrend detrend = NpsDetrend.Mean)
    {
        ArgumentNullException.ThrowIfNull(noiseImages);
        ArgumentNullException.ThrowIfNull(rois);
        if (noiseImages.Count == 0 || rois.Count == 0) throw new ArgumentException("At least one image and one ROI are needed.", nameof(noiseImages));
        if (roiSize < 2 || (roiSize & (roiSize - 1)) != 0) throw new ArgumentOutOfRangeException(nameof(roiSize), "The ROI size must be a power of two.");
        if (!(pixelMm > 0)) throw new ArgumentOutOfRangeException(nameof(pixelMm), "The pixel size must be positive (mm).");
        int length = noiseImages[0].Length;
        if (columns <= 0 || length % columns != 0) throw new ArgumentException("The pixel count must be a multiple of the column count.", nameof(columns));
        int rows = length / columns;
        if (noiseImages.Any(i => i is null || i.Length != length)) throw new ArgumentException("Every image must have the same size.", nameof(noiseImages));
        foreach (PixelRoi roi in rois)
            if (roi.FirstRow < 0 || roi.FirstColumn < 0 || roi.FirstRow + roiSize > rows || roi.FirstColumn + roiSize > columns)
                throw new ArgumentException($"ROI at ({roi.FirstRow}, {roi.FirstColumn}) does not fit in the image.", nameof(rois));

        int n = roiSize, cells = n * n;
        var power = new double[cells];
        var re = new double[cells];
        var im = new double[cells];
        foreach (float[] image in noiseImages)
            foreach (PixelRoi roi in rois)
            {
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < n; j++)
                        re[i * n + j] = image[(roi.FirstRow + i) * columns + roi.FirstColumn + j];
                RemoveTrend(re, n, detrend);
                Array.Clear(im);
                Fourier2D.Forward(re, im, n);
                for (int k = 0; k < cells; k++) power[k] += re[k] * re[k] + im[k] * im[k];
            }
        int m = noiseImages.Count * rois.Count;
        double scale = pixelMm * pixelMm / cells / m;
        for (int k = 0; k < cells; k++) power[k] *= scale;
        return new NoisePowerSpectrum(power, n, pixelMm, m);
    }

    /// <summary>Subtracts from the n×n ROI (row-major) its mean, or its least-squares plane or second-order surface.</summary>
    internal static void RemoveTrend(double[] roi, int n, NpsDetrend detrend)
    {
        int cells = n * n;
        if (detrend == NpsDetrend.Mean)
        {
            double mean = roi.Sum() / cells;
            for (int k = 0; k < cells; k++) roi[k] -= mean;
            return;
        }
        int terms = detrend == NpsDetrend.Plane ? 3 : 6;
        var basis = new double[terms];
        var normal = new double[terms, terms];
        var rhs = new double[terms];
        double centre = (n - 1) / 2.0, scale = Math.Max(1.0, centre);
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                Basis(basis, (j - centre) / scale, (i - centre) / scale);
                double v = roi[i * n + j];
                for (int p = 0; p < terms; p++)
                {
                    rhs[p] += basis[p] * v;
                    for (int q = 0; q < terms; q++) normal[p, q] += basis[p] * basis[q];
                }
            }
        double[] coefficients = Solve(normal, rhs);
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                Basis(basis, (j - centre) / scale, (i - centre) / scale);
                double fit = 0;
                for (int p = 0; p < terms; p++) fit += coefficients[p] * basis[p];
                roi[i * n + j] -= fit;
            }
    }

    private static void Basis(double[] b, double x, double y)
    {
        b[0] = 1.0;
        b[1] = x;
        b[2] = y;
        if (b.Length < 6) return;
        b[3] = x * x;
        b[4] = x * y;
        b[5] = y * y;
    }

    /// <summary>Gaussian elimination with partial pivoting of the small normal equations; a singular direction gets a zero coefficient.</summary>
    private static double[] Solve(double[,] a, double[] b)
    {
        int m = b.Length;
        var x = (double[])b.Clone();
        for (int col = 0; col < m; col++)
        {
            int pivot = col;
            for (int r = col + 1; r < m; r++)
                if (Math.Abs(a[r, col]) > Math.Abs(a[pivot, col])) pivot = r;
            if (pivot != col)
            {
                for (int c = 0; c < m; c++) (a[col, c], a[pivot, c]) = (a[pivot, c], a[col, c]);
                (x[col], x[pivot]) = (x[pivot], x[col]);
            }
            double d = a[col, col];
            if (Math.Abs(d) < 1e-12) continue;
            for (int r = col + 1; r < m; r++)
            {
                double factor = a[r, col] / d;
                for (int c = col; c < m; c++) a[r, c] -= factor * a[col, c];
                x[r] -= factor * x[col];
            }
        }
        for (int r = m - 1; r >= 0; r--)
        {
            double s = x[r];
            for (int c = r + 1; c < m; c++) s -= a[r, c] * x[c];
            x[r] = Math.Abs(a[r, r]) < 1e-12 ? 0.0 : s / a[r, r];
        }
        return x;
    }
}
