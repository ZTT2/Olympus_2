namespace Olympus.Simulation.Truth;

/// <summary>
/// A slanted-edge measurement: the presampled MTF, the edge's angle from the pixel grid (degrees, signed), whether the edge runs along the
/// image columns (a vertical edge: the signal changes from column to column), and the oversampled ESF (distance from the edge, mm) with
/// its over/undershoot.
/// </summary>
public sealed record SlantedEdgeMeasurement(MtfCurve Mtf, double AngleDegrees, bool EdgeAlongColumns, IReadOnlyList<double> DistancesMm,
    IReadOnlyList<double> Esf, EdgeOvershoot Overshoot);

/// <summary>
/// The presampled MTF of a straight edge tilted a few degrees from the pixel grid, ISO 12233 / IEC 62220-1 style (pure; square pixels of a
/// given size in mm; frequencies in lp/cm like <see cref="Mtf"/>):
/// <list type="number">
/// <item>the edge's position on each line across it is the centroid of the line's derivative (a second pass weights it with a Hamming
/// window centred on the first fit), and a straight line is fitted through the positions;</item>
/// <item>every ROI pixel is projected onto the edge normal and binned at 1/<c>oversampling</c> of a pixel into the ESF;</item>
/// <item>the ESF's central difference, Hann-windowed about its centroid, is the LSF; the modulus of its Fourier transform, normalised to 1
/// at 0 and divided by the central difference's own transfer sin(2πfΔ)/(2πfΔ), is the MTF, sampled to 1/pixel (twice the Nyquist).</item>
/// </list>
/// Both the simulated detectors and real images (the DICOM Viewer) use it.
/// </summary>
public static class SlantedEdge
{
    /// <summary>Default ESF bins per pixel (ISO 12233: 4).</summary>
    public const int DefaultOversampling = 4;

    /// <summary>Default number of frequency steps from 0 to 1/pixel when no step is given.</summary>
    public const int DefaultFrequencySteps = 200;

    /// <summary>The fewest pixels the ESF must reach on each side of the edge.</summary>
    public const double MinHalfRangePixels = 4.0;

    /// <summary>
    /// The slanted-edge MTF of the edge inside the ROI of <paramref name="roiRows"/> × <paramref name="roiColumns"/> pixels whose top-left
    /// pixel is (<paramref name="firstRow"/>, <paramref name="firstColumn"/>). The edge may be closer to vertical or to horizontal and
    /// rise or fall; it must cross the whole ROI. <paramref name="stepLpPerCm"/> ≤ 0 picks 1/<see cref="DefaultFrequencySteps"/> of 1/pixel.
    /// Throws <see cref="ArgumentException"/> when the ROI does not fit, has no edge, or the edge lies too close to a side.
    /// </summary>
    public static SlantedEdgeMeasurement Measure(ReadOnlySpan<float> image, int columns, double pixelMm, int firstRow, int firstColumn,
        int roiRows, int roiColumns, int oversampling = DefaultOversampling, double stepLpPerCm = 0)
    {
        int rows = Mtf.CheckImage(image.Length, columns, pixelMm, nameof(image));
        if (firstRow < 0 || firstColumn < 0 || roiRows < 3 || roiColumns < 3 || firstRow + roiRows > rows || firstColumn + roiColumns > columns)
            throw new ArgumentException("The edge ROI must lie inside the image and be at least 3 × 3 pixels.", nameof(roiRows));
        if (oversampling < 1) throw new ArgumentOutOfRangeException(nameof(oversampling));

        bool alongColumns = AcrossRows(image, columns, firstRow, firstColumn, roiRows, roiColumns);
        // Lines cross the edge: rows of the ROI for a vertical edge, columns for a horizontal one.
        int lines = alongColumns ? roiRows : roiColumns, length = alongColumns ? roiColumns : roiRows;
        var a = new double[lines * length];
        for (int l = 0; l < lines; l++)
            for (int p = 0; p < length; p++)
                a[l * length + p] = alongColumns
                    ? image[(firstRow + l) * columns + firstColumn + p]
                    : image[(firstRow + p) * columns + firstColumn + l];

        (double intercept, double slope) = FitEdge(a, lines, length);
        double cos = 1.0 / Math.Sqrt(1.0 + slope * slope);
        double angle = Math.Atan(slope) * 180.0 / Math.PI;

        // The ESF range every line covers on both sides of the edge, in pixels along the normal.
        double half = double.PositiveInfinity;
        for (int l = 0; l < lines; l++)
        {
            double e = intercept + slope * l;
            half = Math.Min(half, Math.Min(e, length - 1 - e) * cos);
        }
        if (!(half >= MinHalfRangePixels))
            throw new ArgumentException($"The edge lies too close to a side of the ROI (it needs {MinHalfRangePixels:0} pixels on each side).", nameof(roiRows));

        int nb = (int)Math.Floor(2.0 * half * oversampling);
        double bin = 2.0 * half / nb; // pixels
        var sum = new double[nb];
        var count = new int[nb];
        for (int l = 0; l < lines; l++)
        {
            double e = intercept + slope * l;
            for (int p = 0; p < length; p++)
            {
                int k = (int)Math.Floor(((p - e) * cos + half) / bin);
                if (k < 0 || k >= nb) continue;
                sum[k] += a[l * length + p];
                count[k]++;
            }
        }
        double[] esf = Mtf.FillEmptyBins(sum, count);
        double binMm = bin * pixelMm;
        var distances = new double[nb];
        for (int k = 0; k < nb; k++) distances[k] = (-half + (k + 0.5) * bin) * pixelMm;

        // LSF: central difference at the inner bins, Hann-windowed about its centroid.
        int nl = nb - 2;
        var lsf = new double[nl];
        var at = new double[nl];
        for (int k = 0; k < nl; k++)
        {
            lsf[k] = (esf[k + 2] - esf[k]) / (2.0 * binMm);
            at[k] = distances[k + 1];
        }
        double total = lsf.Sum();
        if (!(Math.Abs(total) > 0) || !double.IsFinite(total)) throw new ArgumentException("The ROI holds no edge (no contrast across it).", nameof(image));
        double centre = 0;
        for (int k = 0; k < nl; k++) centre += lsf[k] * at[k];
        centre /= total;
        double reach = Math.Min(centre - at[0], at[^1] - centre);
        if (!(reach > 0)) reach = Math.Max(centre - at[0], at[^1] - centre);
        for (int k = 0; k < nl; k++)
        {
            double u = (at[k] - centre) / reach;
            lsf[k] *= Math.Abs(u) >= 1.0 ? 0.0 : 0.5 * (1.0 + Math.Cos(Math.PI * u));
        }
        double dc = Math.Abs(lsf.Sum());
        if (!(dc > 0)) throw new ArgumentException("The ROI holds no edge (no contrast across it).", nameof(image));

        double maxPerMm = 1.0 / pixelMm;
        double step = stepLpPerCm > 0 ? stepLpPerCm : maxPerMm * Fourier2D.MmPerCm / DefaultFrequencySteps;
        int nf = (int)Math.Floor(maxPerMm * Fourier2D.MmPerCm / step + 1e-9) + 1;
        var freqs = new double[nf];
        var mtf = new double[nf];
        for (int j = 0; j < nf; j++)
        {
            freqs[j] = j * step;
            double fPerMm = freqs[j] / Fourier2D.MmPerCm, re = 0, im = 0;
            for (int k = 0; k < nl; k++)
            {
                double phase = 2.0 * Math.PI * fPerMm * at[k];
                re += lsf[k] * Math.Cos(phase);
                im += lsf[k] * Math.Sin(phase);
            }
            double x = 2.0 * Math.PI * fPerMm * binMm;
            double difference = x < 1e-9 ? 1.0 : Math.Sin(x) / x;
            mtf[j] = Math.Sqrt(re * re + im * im) / dc / difference;
        }
        return new SlantedEdgeMeasurement(new MtfCurve(freqs, mtf), angle, alongColumns, distances, esf, Mtf.Overshoot(esf));
    }

    /// <summary>True when the signal changes more from column to column (a vertical edge) than from row to row.</summary>
    private static bool AcrossRows(ReadOnlySpan<float> image, int columns, int firstRow, int firstColumn, int roiRows, int roiColumns)
    {
        var colMeans = new double[roiColumns];
        var rowMeans = new double[roiRows];
        for (int r = 0; r < roiRows; r++)
            for (int c = 0; c < roiColumns; c++)
            {
                double v = image[(firstRow + r) * columns + firstColumn + c];
                colMeans[c] += v / roiRows;
                rowMeans[r] += v / roiColumns;
            }
        return colMeans.Max() - colMeans.Min() >= rowMeans.Max() - rowMeans.Min();
    }

    /// <summary>
    /// The edge as position = intercept + slope × line (pixels along each line): the derivative centroid of each line, fitted by least
    /// squares; a second pass recomputes each centroid under a Hamming window centred on the first fit (it ignores noise far from the edge).
    /// </summary>
    private static (double Intercept, double Slope) FitEdge(double[] a, int lines, int length)
    {
        double sign = 0;
        for (int l = 0; l < lines; l++) sign += a[l * length + length - 1] - a[l * length];
        sign = sign >= 0 ? 1.0 : -1.0;

        (double intercept, double slope) fit = (double.NaN, 0.0);
        for (int pass = 0; pass < 2; pass++)
        {
            var positions = new List<(double Line, double Position)>();
            for (int l = 0; l < lines; l++)
            {
                double expected = pass == 0 ? double.NaN : fit.intercept + fit.slope * l;
                double sw = 0, swp = 0;
                for (int p = 1; p < length - 1; p++)
                {
                    double d = sign * (a[l * length + p + 1] - a[l * length + p - 1]);
                    if (pass == 1)
                    {
                        double u = (p - expected) / (length / 2.0);
                        d *= Math.Abs(u) >= 1.0 ? 0.08 : 0.54 + 0.46 * Math.Cos(Math.PI * u);
                    }
                    sw += d;
                    swp += d * p;
                }
                if (sw > 0) positions.Add((l, swp / sw));
            }
            if (positions.Count < 2) throw new ArgumentException("The ROI holds no edge (no contrast across it).", nameof(a));
            fit = LineFit(positions);
        }
        return fit;
    }

    private static (double Intercept, double Slope) LineFit(List<(double X, double Y)> points)
    {
        double n = points.Count, sx = 0, sy = 0, sxx = 0, sxy = 0;
        foreach ((double x, double y) in points)
        {
            sx += x;
            sy += y;
            sxx += x * x;
            sxy += x * y;
        }
        double den = n * sxx - sx * sx;
        double slope = den > 0 ? (n * sxy - sx * sy) / den : 0.0;
        return ((sy - slope * sx) / n, slope);
    }
}
