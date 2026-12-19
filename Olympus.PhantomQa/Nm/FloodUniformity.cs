namespace Olympus.PhantomQa.Nm;

/// <summary>
/// The choices of a flood analysis, all editable: the pixel size to rebin to, how the field edge is found, the CFOV's share of the UFOV,
/// the differential window and the count density the NEMA specification asks for. The defaults follow NEMA NU 1 (2007 and later; verify
/// against the edition your vendor or accreditor uses): 6.4 mm pixels (±30 %), 9-point smoothing, the CFOV at 75 % of each UFOV
/// dimension, a 5-pixel differential window, at least 10 000 counts per pixel.
/// </summary>
public sealed record FloodSettings(double TargetPixelMm = 6.4, double EdgeFraction = 0.75, double CfovFraction = 0.75, int DifferentialWindow = 5,
    double MinCountsPerPixel = 10000)
{
    public static FloodSettings Default { get; } = new();
}

/// <summary>One field's NEMA uniformity: integral, the worst differential along rows (X) and along columns (Y), and where they are.</summary>
public sealed record FloodFieldResult(double IntegralPercent, double XPercent, double YPercent, int Pixels, double MinValue, double MaxValue)
{
    /// <summary>The larger of the X and Y differential uniformity.</summary>
    public double DifferentialPercent => Math.Max(XPercent, YPercent);
}

/// <summary>The measurement of a flood: the rebinned grid, both fields and the count density.</summary>
public sealed record FloodResult(int Bin, double PixelMm, int Rows, int Columns, int UfovTop, int UfovBottom, int UfovLeft, int UfovRight,
    FloodFieldResult Ufov, FloodFieldResult Cfov, double CountsPerPixel, string? Warning);

/// <summary>
/// The NEMA NU 1 flood uniformity arithmetic (integral and differential uniformity of the UFOV and CFOV) on a count image: rebin to
/// about 6.4 mm, build the UFOV mask (pixels at or above the edge fraction of the central mean, then a one-pixel 4-neighbour erosion), smooth with the 9-point kernel (1 2 1 / 2 4 2 / 1 2 1), then (max − min) ÷ (max + min) over the field
/// and over every run of 5 pixels in each row and column.
/// </summary>
public static class FloodUniformity
{
    /// <summary>The rebin factor: the whole number of detector pixels nearest the target size, at least 1.</summary>
    public static int BinFor(double pixelMm, double targetMm) => pixelMm > 0 && targetMm > 0 ? Math.Max(1, (int)Math.Round(targetMm / pixelMm)) : 1;

    public static FloodResult Measure(float[] values, int rows, int columns, double pixelMm, FloodSettings settings)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(settings);
        int bin = BinFor(pixelMm, settings.TargetPixelMm);
        int br = rows / bin, bc = columns / bin;
        if (br < 8 || bc < 8) throw new PhantomAnalysisException("The image is too small to measure: it needs at least 8 × 8 pixels after rebinning to about 6.4 mm.");
        var binned = new double[br * bc];
        for (int r = 0; r < br * bin; r++)
            for (int c = 0; c < bc * bin; c++)
            {
                double v = values[r * columns + c];
                binned[r / bin * bc + c / bin] += double.IsFinite(v) ? v : 0;
            }
        double centre = Mean(binned, bc, br * 2 / 5, bc * 2 / 5, br * 3 / 5, bc * 3 / 5);
        if (!(centre > 0)) throw new PhantomAnalysisException("The image has no counts in its centre: it is not a flood.");
        // the UFOV is a per-pixel mask (NEMA NU 1): every pixel at or above the edge fraction of the central mean, then each pixel with an excluded
        // 4-neighbour (or on the image border) is excluded too, a one-pixel erosion. A round field gives a round mask; the box below only bounds it.
        var mask = UfovMask(binned, br, bc, settings.EdgeFraction * centre);
        int top = br, bottom = -1, left = bc, right = -1;
        for (int r = 0; r < br; r++)
            for (int c = 0; c < bc; c++)
                if (mask[r * bc + c])
                {
                    top = Math.Min(top, r); bottom = Math.Max(bottom, r); left = Math.Min(left, c); right = Math.Max(right, c);
                }
        if (bottom - top < 6 || right - left < 6) throw new PhantomAnalysisException("No flooded field was found: the image is not a uniform flood.");
        var smooth = Smooth(binned, br, bc, mask);
        var ufov = Field(smooth, mask, bc, top, bottom, left, right, settings.DifferentialWindow);
        // the CFOV: 75 % of the UFOV's linear dimensions, centred on the UFOV, again only the masked pixels
        int h = bottom - top + 1, w = right - left + 1;
        int ch = Math.Max(settings.DifferentialWindow, (int)Math.Round(h * settings.CfovFraction)), cw = Math.Max(settings.DifferentialWindow, (int)Math.Round(w * settings.CfovFraction));
        int ct = top + (h - ch) / 2, cl = left + (w - cw) / 2;
        var cfov = Field(smooth, mask, bc, ct, Math.Min(bottom, ct + ch - 1), cl, Math.Min(right, cl + cw - 1), settings.DifferentialWindow);
        double counts = MaskedMean(binned, mask);
        string? warning = counts < settings.MinCountsPerPixel
            ? NmAttributes.F($"{counts:0} counts per pixel (after rebinning to {bin * pixelMm:0.0} mm) is below the {settings.MinCountsPerPixel:0} NEMA NU 1 asks for: Poisson noise adds to the uniformity, so the result is not comparable with the NEMA specification. A daily low-count flood is for trending, not for the specification.")
            : null;
        if (pixelMm * bin > settings.TargetPixelMm * 1.3 || pixelMm * bin < settings.TargetPixelMm * 0.7)
            warning = (warning is null ? string.Empty : warning + " ") + NmAttributes.F($"The pixels are {pixelMm * bin:0.0} mm after rebinning, outside 6.4 mm ± 30 %: the percentages differ from NEMA's.");
        return new FloodResult(bin, pixelMm * bin, br, bc, top, bottom, left, right, ufov, cfov, counts, warning);
    }

    private static double Mean(double[] a, int cols, int r0, int c0, int r1, int c1)
    {
        double sum = 0;
        int n = 0;
        for (int r = Math.Max(0, r0); r <= r1; r++)
            for (int c = Math.Max(0, c0); c <= c1; c++)
            {
                sum += a[r * cols + c];
                n++;
            }
        return n == 0 ? 0 : sum / n;
    }

    /// <summary>The UFOV mask: pixels at or above <paramref name="threshold"/>, minus every pixel with an excluded 4-neighbour (outside the image counts as excluded).</summary>
    internal static bool[] UfovMask(double[] a, int rows, int cols, double threshold)
    {
        var above = new bool[a.Length];
        for (int i = 0; i < a.Length; i++) above[i] = a[i] >= threshold;
        var o = new bool[a.Length];
        for (int r = 1; r < rows - 1; r++)
            for (int c = 1; c < cols - 1; c++)
            {
                int i = r * cols + c;
                o[i] = above[i] && above[i - 1] && above[i + 1] && above[i - cols] && above[i + cols];
            }
        return o;
    }

    private static double MaskedMean(double[] a, bool[] mask)
    {
        double sum = 0;
        int n = 0;
        for (int i = 0; i < a.Length; i++)
            if (mask[i]) { sum += a[i]; n++; }
        return n == 0 ? 0 : sum / n;
    }

    /// <summary>The 9-point weighted smoothing at each masked pixel; a neighbour outside the mask is left out and the weights renormalised.</summary>
    internal static double[] Smooth(double[] a, int rows, int cols, bool[] mask)
    {
        var o = new double[a.Length];
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                if (!mask[r * cols + c]) continue;
                double sum = 0, weight = 0;
                for (int dr = -1; dr <= 1; dr++)
                    for (int dc = -1; dc <= 1; dc++)
                    {
                        int rr = r + dr, cc = c + dc;
                        if (rr < 0 || rr >= rows || cc < 0 || cc >= cols || !mask[rr * cols + cc]) continue;
                        double wt = (dr == 0 ? 2 : 1) * (dc == 0 ? 2 : 1);
                        sum += wt * a[rr * cols + cc];
                        weight += wt;
                    }
                o[r * cols + c] = sum / weight;
            }
        return o;
    }

    private static double Nonuniformity(double min, double max) => max + min > 0 ? (max - min) / (max + min) * 100 : 0;

    private static FloodFieldResult Field(double[] s, bool[] mask, int cols, int top, int bottom, int left, int right, int window)
    {
        double min = double.MaxValue, max = double.MinValue;
        int n = 0;
        for (int r = top; r <= bottom; r++)
            for (int c = left; c <= right; c++)
            {
                if (!mask[r * cols + c]) continue;
                min = Math.Min(min, s[r * cols + c]);
                max = Math.Max(max, s[r * cols + c]);
                n++;
            }
        if (n == 0) return new FloodFieldResult(0, 0, 0, 0, 0, 0);
        double x = 0, y = 0;
        // a differential window is 5 contiguous masked pixels
        for (int r = top; r <= bottom; r++)
            for (int c = left; c + window - 1 <= right; c++)
            {
                double lo = double.MaxValue, hi = double.MinValue;
                bool whole = true;
                for (int k = 0; k < window && whole; k++)
                {
                    whole = mask[r * cols + c + k];
                    lo = Math.Min(lo, s[r * cols + c + k]);
                    hi = Math.Max(hi, s[r * cols + c + k]);
                }
                if (whole) x = Math.Max(x, Nonuniformity(lo, hi));
            }
        for (int c = left; c <= right; c++)
            for (int r = top; r + window - 1 <= bottom; r++)
            {
                double lo = double.MaxValue, hi = double.MinValue;
                bool whole = true;
                for (int k = 0; k < window && whole; k++)
                {
                    whole = mask[(r + k) * cols + c];
                    lo = Math.Min(lo, s[(r + k) * cols + c]);
                    hi = Math.Max(hi, s[(r + k) * cols + c]);
                }
                if (whole) y = Math.Max(y, Nonuniformity(lo, hi));
            }
        return new FloodFieldResult(Nonuniformity(min, max), x, y, n, min, max);
    }
}
