namespace Olympus.Simulation.Truth;

/// <summary>A modulation transfer function sampled at ascending frequencies (lp/cm), 1 at 0 lp/cm; linear between samples.</summary>
public sealed class MtfCurve
{
    private readonly double[] _f;
    private readonly double[] _v;

    /// <summary>A curve through (<paramref name="frequenciesLpPerCm"/>, <paramref name="values"/>); frequencies must be ascending.</summary>
    public MtfCurve(IReadOnlyList<double> frequenciesLpPerCm, IReadOnlyList<double> values)
    {
        ArgumentNullException.ThrowIfNull(frequenciesLpPerCm);
        ArgumentNullException.ThrowIfNull(values);
        if (frequenciesLpPerCm.Count == 0 || frequenciesLpPerCm.Count != values.Count)
            throw new ArgumentException("An MTF needs at least one frequency and one value per frequency.", nameof(values));
        for (int k = 1; k < frequenciesLpPerCm.Count; k++)
            if (!(frequenciesLpPerCm[k] > frequenciesLpPerCm[k - 1])) throw new ArgumentException("Frequencies must be ascending.", nameof(frequenciesLpPerCm));
        _f = [.. frequenciesLpPerCm];
        _v = [.. values];
    }

    /// <summary>The sample frequencies, lp/cm.</summary>
    public IReadOnlyList<double> FrequenciesLpPerCm => _f;

    /// <summary>The MTF at each sample frequency.</summary>
    public IReadOnlyList<double> Values => _v;

    /// <summary>The MTF at <paramref name="lpPerCm"/>, linear between samples and held at the end values outside them.</summary>
    public double At(double lpPerCm)
    {
        if (lpPerCm <= _f[0]) return _v[0];
        if (lpPerCm >= _f[^1]) return _v[^1];
        int hi = Array.BinarySearch(_f, lpPerCm);
        if (hi >= 0) return _v[hi];
        hi = ~hi;
        int lo = hi - 1;
        return _v[lo] + (_v[hi] - _v[lo]) * (lpPerCm - _f[lo]) / (_f[hi] - _f[lo]);
    }

    /// <summary>The lowest frequency (lp/cm, linear between samples) at which the MTF falls to <paramref name="level"/> (0.5 gives ρ50); NaN if it never does.</summary>
    public double FrequencyAt(double level)
    {
        for (int k = 1; k < _f.Length; k++)
            if (_v[k] <= level && _v[k - 1] > level) return _f[k - 1] + (_v[k - 1] - level) / (_v[k - 1] - _v[k]) * (_f[k] - _f[k - 1]);
        return double.NaN;
    }
}

/// <summary>An edge spread function's over- and undershoot as fractions of its step (0.10 = 10 %); NaN when the step is zero.</summary>
public sealed record EdgeOvershoot(double Overshoot, double Undershoot);

/// <summary>A rod's circular-edge measurement: the oversampled radial ESF (distance from the edge, mm, negative inside), its task transfer function and over/undershoot.</summary>
public sealed record CircularEdge(IReadOnlyList<double> DistancesMm, IReadOnlyList<double> Esf, MtfCurve Ttf, EdgeOvershoot Overshoot);

/// <summary>
/// Resolution measurements on reconstructed images, AAPM TG-233 style (pure functions over row-major float pixel arrays with square
/// pixels of a given size in mm; every frequency in lp/cm):
/// <list type="bullet">
/// <item>the <b>wire MTF</b> (<see cref="Wire"/>): the radially averaged modulus of the 2D FFT of a wire's or bead's point spread function,
/// zero-padded so the frequency axis is oversampled;</item>
/// <item>the <b>circular-edge task transfer function</b> of a rod (<see cref="RodEdge"/>): pixels of one or more images (ensemble) binned by
/// their distance from the rod's edge into an oversampled ESF, differentiated to an LSF (tail-tapered) and Fourier-transformed;</item>
/// <item>the ESF's <b>overshoot</b> and undershoot (<see cref="Overshoot"/>).</item>
/// </list>
/// </summary>
public static class Mtf
{
    /// <summary>Default zero-padding of the wire ROI before its FFT (4× finer frequency samples than the ROI alone gives).</summary>
    public const int DefaultZeroPadFactor = 4;

    /// <summary>Default half-range of the rod ESF either side of the edge, mm: covers the LSF tails of clinical kernels (≲ 2 mm) and leaves plateaus for the overshoot.</summary>
    public const double DefaultEdgeHalfRangeMm = 5.0;

    /// <summary>Default ESF bin width as a fraction of the pixel size: TG-233's circular-edge method oversamples the ESF about ten times.</summary>
    public const double DefaultBinFractionOfPixel = 0.1;

    /// <summary>Default frequency step of the task transfer function, lp/cm.</summary>
    public const double DefaultTtfStepLpPerCm = 0.05;

    /// <summary>The background of a wire ROI of radius r is the mean of the pixels between r and this many times r.</summary>
    public const double WireBackgroundOuterFactor = 1.5;

    /// <summary>The wire-size correction (dividing by the wire's own disc transfer) stops where that transfer falls below this; the curve ends there.</summary>
    public const double MinWireTransfer = 0.1;

    /// <summary>The ESF reaches at most this fraction of the rod radius inside the rod (near the centre the rings hold too few pixels).</summary>
    public const double MaxInsideFractionOfRadius = 0.9;

    /// <summary>The ESF's plateaus (for the overshoot) are its outer quarter on each side.</summary>
    public const double PlateauFraction = 0.25;

    /// <summary>
    /// The LSF is tapered to 0 by a half-cosine over this outer fraction of the range on each side (a Tukey window): it suppresses the
    /// noise in the tails without narrowing the LSF's core, which a full Hann window would do on a small rod's short range.
    /// </summary>
    public const double LsfTaperFraction = 0.5;

    /// <summary>
    /// The MTF of a wire or bead centred at (<paramref name="centreColumn"/>, <paramref name="centreRow"/>) (pixel indices, may be
    /// fractional) in a noise-free or low-noise image: the background (mean between <paramref name="roiRadiusMm"/> and
    /// <see cref="WireBackgroundOuterFactor"/> × it) is subtracted, pixels inside the ROI radius form the PSF, which is zero-padded
    /// <paramref name="zeroPadFactor"/>× and Fourier-transformed; the modulus, normalised to 1 at 0, is ring-averaged. When
    /// <paramref name="wireDiameterMm"/> &gt; 0 the curve is divided by the wire's own transfer 2J₁(πdf)/(πdf) and ends where that falls
    /// below <see cref="MinWireTransfer"/>. Frequencies run to the corner of the 2D band (√2 × the pixel Nyquist), lp/cm.
    /// </summary>
    public static MtfCurve Wire(ReadOnlySpan<float> image, int columns, double pixelMm, double centreColumn, double centreRow, double roiRadiusMm,
        double wireDiameterMm = 0.0, int zeroPadFactor = DefaultZeroPadFactor)
    {
        int rows = CheckImage(image.Length, columns, pixelMm, nameof(image));
        if (!(roiRadiusMm >= 2.0 * pixelMm)) throw new ArgumentOutOfRangeException(nameof(roiRadiusMm), "The ROI radius must be at least two pixels.");
        if (zeroPadFactor < 1 || (zeroPadFactor & (zeroPadFactor - 1)) != 0) throw new ArgumentOutOfRangeException(nameof(zeroPadFactor), "Zero padding must be a power of two.");
        if (wireDiameterMm < 0) throw new ArgumentOutOfRangeException(nameof(wireDiameterMm));

        double rPx = roiRadiusMm / pixelMm, outerPx = WireBackgroundOuterFactor * rPx;
        int reach = (int)Math.Ceiling(outerPx);
        int rc = (int)Math.Round(centreRow), cc = (int)Math.Round(centreColumn);
        double bgSum = 0;
        int bgCount = 0;
        for (int row = Math.Max(0, rc - reach); row <= Math.Min(rows - 1, rc + reach); row++)
            for (int col = Math.Max(0, cc - reach); col <= Math.Min(columns - 1, cc + reach); col++)
            {
                double d = Math.Sqrt((row - centreRow) * (row - centreRow) + (col - centreColumn) * (col - centreColumn));
                if (d < rPx || d > outerPx) continue;
                bgSum += image[row * columns + col];
                bgCount++;
            }
        if (bgCount == 0) throw new ArgumentException("The wire's background ring lies outside the image.", nameof(image));
        double background = bgSum / bgCount;

        int half = (int)Math.Ceiling(rPx);
        int n = Fourier2D.NextPowerOfTwo(2 * half + 1) * zeroPadFactor;
        var re = new double[n * n];
        var im = new double[n * n];
        for (int row = Math.Max(0, rc - half); row <= Math.Min(rows - 1, rc + half); row++)
            for (int col = Math.Max(0, cc - half); col <= Math.Min(columns - 1, cc + half); col++)
            {
                double d = Math.Sqrt((row - centreRow) * (row - centreRow) + (col - centreColumn) * (col - centreColumn));
                if (d >= rPx) continue;
                int i = ((row - rc) % n + n) % n, j = ((col - cc) % n + n) % n;
                re[i * n + j] = image[row * columns + col] - background;
            }
        Fourier2D.Forward(re, im, n);
        var modulus = new double[n * n];
        for (int k = 0; k < modulus.Length; k++) modulus[k] = Math.Sqrt(re[k] * re[k] + im[k] * im[k]);
        double dc = modulus[0];
        if (!(dc > 0) || !double.IsFinite(dc)) throw new ArgumentException("The wire has no signal above its background.", nameof(image));
        for (int k = 0; k < modulus.Length; k++) modulus[k] /= dc;

        int maxRing = (int)Math.Ceiling(Math.Sqrt(2.0) * n / 2);
        RadialSpectrum radial = Fourier2D.RingAverage(modulus, n, 1.0 / (n * pixelMm), maxRing, includeDc: true);
        var f = new List<double>();
        var v = new List<double>();
        for (int k = 0; k < radial.FrequenciesLpPerCm.Count; k++)
        {
            double lpPerCm = radial.FrequenciesLpPerCm[k];
            double wire = wireDiameterMm > 0 ? BesselJ1.Jinc(Math.PI * wireDiameterMm * lpPerCm / Fourier2D.MmPerCm) : 1.0;
            if (wire < MinWireTransfer) break;
            f.Add(lpPerCm);
            v.Add(radial.Values[k] / wire);
        }
        return new MtfCurve(f, v);
    }

    /// <summary>
    /// The circular-edge task transfer function of a rod of radius <paramref name="radiusMm"/> centred at (<paramref name="centreColumn"/>,
    /// <paramref name="centreRow"/>) (pixel indices, fractional allowed) over an ensemble of images on the same grid (the same slice of
    /// several realisations, or several slices): every pixel within ± <paramref name="halfRangeMm"/> of the edge (at most
    /// <see cref="MaxInsideFractionOfRadius"/> × the radius inside) is binned by its distance from the edge in bins of
    /// <paramref name="binFractionOfPixel"/> × the pixel; empty bins are interpolated; the ESF's derivative, tapered over the outer
    /// <see cref="LsfTaperFraction"/> of the range, is the LSF, whose Fourier modulus normalised to 1 at 0 is the TTF, sampled every
    /// <paramref name="stepLpPerCm"/> lp/cm to √2 × the pixel Nyquist. The rod may be brighter or darker than its background.
    /// <para>
    /// Curvature: the radial derivative of a blurred disc at radius ρ is √(R/ρ) × the straight-edge LSF to first order in blur/R
    /// (stationary phase over the circle), so the derivative is multiplied by √(ρ/R). Without it a 6 mm rod blurred by σ = 0.5 mm is off
    /// by about 4 % where the MTF is 0.1; with it the method agrees with the wire MTF on rods down to 6 mm (<c>MtfTests</c>).
    /// </para>
    /// </summary>
    public static CircularEdge RodEdge(IReadOnlyList<float[]> images, int columns, double pixelMm, double centreColumn, double centreRow, double radiusMm,
        double halfRangeMm = DefaultEdgeHalfRangeMm, double binFractionOfPixel = DefaultBinFractionOfPixel, double stepLpPerCm = DefaultTtfStepLpPerCm)
    {
        ArgumentNullException.ThrowIfNull(images);
        if (images.Count == 0) throw new ArgumentException("At least one image is needed.", nameof(images));
        int rows = CheckImage(images[0].Length, columns, pixelMm, nameof(images));
        if (images.Any(i => i is null || i.Length != images[0].Length)) throw new ArgumentException("Every image must have the same size.", nameof(images));
        if (!(radiusMm > 0)) throw new ArgumentOutOfRangeException(nameof(radiusMm));
        if (!(binFractionOfPixel > 0) || !(stepLpPerCm > 0)) throw new ArgumentOutOfRangeException(nameof(binFractionOfPixel));
        double h = Math.Min(halfRangeMm, MaxInsideFractionOfRadius * radiusMm);
        double bin = binFractionOfPixel * pixelMm;
        int nb = (int)Math.Round(2.0 * h / bin);
        if (nb < 4) throw new ArgumentOutOfRangeException(nameof(halfRangeMm), "The ESF range must span several bins.");
        bin = 2.0 * h / nb;

        var sum = new double[nb];
        var count = new int[nb];
        int reach = (int)Math.Ceiling((radiusMm + h) / pixelMm) + 1;
        int rc = (int)Math.Round(centreRow), cc = (int)Math.Round(centreColumn);
        for (int row = Math.Max(0, rc - reach); row <= Math.Min(rows - 1, rc + reach); row++)
            for (int col = Math.Max(0, cc - reach); col <= Math.Min(columns - 1, cc + reach); col++)
            {
                double dy = (row - centreRow) * pixelMm, dx = (col - centreColumn) * pixelMm;
                double d = Math.Sqrt(dx * dx + dy * dy) - radiusMm; // > 0 outside the rod
                int k = (int)Math.Floor((d + h) / bin);
                if (k < 0 || k >= nb) continue;
                foreach (float[] image in images) sum[k] += image[row * columns + col];
                count[k] += images.Count;
            }
        double[] esf = FillEmptyBins(sum, count);
        var distances = new double[nb];
        for (int k = 0; k < nb; k++) distances[k] = -h + (k + 0.5) * bin;

        var lsf = new double[nb - 1];
        var at = new double[nb - 1];
        for (int k = 0; k < nb - 1; k++)
        {
            at[k] = -h + (k + 1) * bin;
            double curvature = Math.Sqrt((radiusMm + at[k]) / radiusMm);
            lsf[k] = (esf[k + 1] - esf[k]) / bin * curvature * TukeyWindow(at[k] / h);
        }
        double dc = Math.Abs(lsf.Sum());
        if (!(dc > 0)) throw new ArgumentException("The rod has no contrast against its background.", nameof(images));
        double maxPerMm = Math.Sqrt(2.0) / (2.0 * pixelMm);
        int nf = (int)Math.Floor(maxPerMm * Fourier2D.MmPerCm / stepLpPerCm) + 1;
        var freqs = new double[nf];
        var ttf = new double[nf];
        for (int j = 0; j < nf; j++)
        {
            freqs[j] = j * stepLpPerCm;
            double fPerMm = freqs[j] / Fourier2D.MmPerCm, re = 0, im = 0;
            for (int k = 0; k < lsf.Length; k++)
            {
                double phase = 2.0 * Math.PI * fPerMm * at[k];
                re += lsf[k] * Math.Cos(phase);
                im += lsf[k] * Math.Sin(phase);
            }
            ttf[j] = Math.Sqrt(re * re + im * im) / dc;
        }
        return new CircularEdge(distances, esf, new MtfCurve(freqs, ttf), Overshoot(esf));
    }

    /// <summary>The circular-edge TTF of one image (see the ensemble overload).</summary>
    public static CircularEdge RodEdge(float[] image, int columns, double pixelMm, double centreColumn, double centreRow, double radiusMm,
        double halfRangeMm = DefaultEdgeHalfRangeMm, double binFractionOfPixel = DefaultBinFractionOfPixel, double stepLpPerCm = DefaultTtfStepLpPerCm) =>
        RodEdge([image], columns, pixelMm, centreColumn, centreRow, radiusMm, halfRangeMm, binFractionOfPixel, stepLpPerCm);

    /// <summary>
    /// Over- and undershoot of an edge spread function sampled across the edge: the plateaus are the means of its outer
    /// <see cref="PlateauFraction"/> on each side; the overshoot is how far its maximum rises above the higher plateau and the undershoot
    /// how far its minimum falls below the lower one, each as a fraction of the step between the plateaus (0 when there is none).
    /// </summary>
    public static EdgeOvershoot Overshoot(IReadOnlyList<double> esf)
    {
        ArgumentNullException.ThrowIfNull(esf);
        int m = (int)Math.Floor(esf.Count * PlateauFraction);
        if (m < 1) throw new ArgumentException("The ESF is too short to have plateaus.", nameof(esf));
        double a = 0, b = 0;
        for (int k = 0; k < m; k++)
        {
            a += esf[k];
            b += esf[esf.Count - 1 - k];
        }
        a /= m;
        b /= m;
        double high = Math.Max(a, b), low = Math.Min(a, b), step = high - low;
        if (!(step > 0)) return new EdgeOvershoot(double.NaN, double.NaN);
        return new EdgeOvershoot(Math.Max(0.0, (esf.Max() - high) / step), Math.Max(0.0, (low - esf.Min()) / step));
    }

    /// <summary>Tukey window on u ∈ [−1, 1]: 1 for |u| ≤ 1 − <see cref="LsfTaperFraction"/>, a half-cosine to 0 at |u| = 1.</summary>
    private static double TukeyWindow(double u)
    {
        double flat = 1.0 - LsfTaperFraction, a = Math.Abs(u);
        if (a <= flat) return 1.0;
        if (a >= 1.0) return 0.0;
        return 0.5 * (1.0 + Math.Cos(Math.PI * (a - flat) / LsfTaperFraction));
    }

    internal static int CheckImage(int length, int columns, double pixelMm, string name)
    {
        if (columns <= 0 || length == 0 || length % columns != 0) throw new ArgumentException("The pixel count must be a positive multiple of the column count.", name);
        if (!(pixelMm > 0)) throw new ArgumentOutOfRangeException(nameof(pixelMm), "The pixel size must be positive (mm).");
        return length / columns;
    }

    /// <summary>Bin means; an empty bin takes the linear interpolation of its nearest filled neighbours (the nearest one at the ends).</summary>
    internal static double[] FillEmptyBins(double[] sum, int[] count)
    {
        int n = sum.Length;
        var esf = new double[n];
        for (int k = 0; k < n; k++) esf[k] = count[k] > 0 ? sum[k] / count[k] : double.NaN;
        if (esf.All(double.IsNaN)) throw new ArgumentException("No pixel lies within the ESF range of the edge.");
        for (int k = 0; k < n; k++)
        {
            if (!double.IsNaN(esf[k])) continue;
            int lo = k, hi = k;
            while (lo >= 0 && count[lo] == 0) lo--;
            while (hi < n && count[hi] == 0) hi++;
            esf[k] = lo < 0 ? sum[hi] / count[hi]
                : hi >= n ? sum[lo] / count[lo]
                : sum[lo] / count[lo] + (sum[hi] / count[hi] - sum[lo] / count[lo]) * (k - lo) / (hi - lo);
        }
        return esf;
    }
}
