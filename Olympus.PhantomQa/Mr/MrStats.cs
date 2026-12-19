namespace Olympus.PhantomQa.Mr;

/// <summary>Mean, sample SD and pixel count of a region.</summary>
public readonly record struct RegionStats(double Mean, double Sd, int Count);

/// <summary>
/// Region statistics and the noise constants of magnitude MR images shared by the readout analyses (coil elements, RF screen, fBIRN).
/// The background of a magnitude image, where there is no signal, is Rayleigh distributed: with σ the SD of the noise in each of the
/// real and imaginary channels, the mean is σ·√(π/2) = 1.2533 σ and the SD is σ·√((4−π)/2) = 0.655 σ (Henkelman 1985; NEMA MS 1-2008).
/// </summary>
public static class MrStats
{
    /// <summary>The SD of a Rayleigh background over σ: √((4−π)/2) = 0.6551 (the 0.655 of NEMA MS 1 and the ACR MRI guidance).</summary>
    public static readonly double RayleighSdOverSigma = Math.Sqrt((4 - Math.PI) / 2);

    /// <summary>The mean of a Rayleigh background over σ: √(π/2) = 1.2533.</summary>
    public static readonly double RayleighMeanOverSigma = Math.Sqrt(Math.PI / 2);

    /// <summary>The mean over the SD of a Rayleigh background (1.913): a background that reads far from it holds signal, ghosts or processing.</summary>
    public static readonly double RayleighMeanOverSd = RayleighMeanOverSigma / RayleighSdOverSigma;

    /// <summary>σ of the underlying Gaussian noise from the SD of a Rayleigh background: SD / 0.655.</summary>
    public static double SigmaFromRayleighSd(double backgroundSd) => backgroundSd / RayleighSdOverSigma;

    /// <summary>The pixels of the ellipse about (col, row) with semi-axes (<paramref name="radiusCols"/>, <paramref name="radiusRows"/>) pixels.</summary>
    public static RegionStats Disc(float[] v, int rows, int cols, double col, double row, double radiusCols, double radiusRows)
    {
        double sum = 0, sum2 = 0;
        int n = 0;
        int r0 = Math.Max(0, (int)Math.Ceiling(row - radiusRows)), r1 = Math.Min(rows - 1, (int)Math.Floor(row + radiusRows));
        int c0 = Math.Max(0, (int)Math.Ceiling(col - radiusCols)), c1 = Math.Min(cols - 1, (int)Math.Floor(col + radiusCols));
        for (int r = r0; r <= r1; r++)
            for (int c = c0; c <= c1; c++)
            {
                double dx = (c - col) / radiusCols, dy = (r - row) / radiusRows;
                if (dx * dx + dy * dy > 1) continue;
                double x = v[r * cols + c];
                sum += x;
                sum2 += x * x;
                n++;
            }
        return Finish(sum, sum2, n);
    }

    /// <summary>The pixels of rows [r0, r1) and columns [c0, c1).</summary>
    public static RegionStats Rect(float[] v, int cols, int r0, int r1, int c0, int c1)
    {
        double sum = 0, sum2 = 0;
        int n = 0;
        for (int r = r0; r < r1; r++)
            for (int c = c0; c < c1; c++)
            {
                double x = v[r * cols + c];
                sum += x;
                sum2 += x * x;
                n++;
            }
        return Finish(sum, sum2, n);
    }

    private static RegionStats Finish(double sum, double sum2, int n)
    {
        if (n == 0) return new RegionStats(double.NaN, double.NaN, 0);
        double mean = sum / n;
        return new RegionStats(mean, n > 1 ? Math.Sqrt(Math.Max(0, (sum2 - n * mean * mean) / (n - 1))) : 0, n);
    }

    /// <summary>The mean over a (2h+1) × (2h+1) window at every pixel whose window lies inside the image (NaN elsewhere), by a summed-area table.</summary>
    public static float[] BoxMean(float[] v, int rows, int cols, int half)
    {
        var sum = new double[(rows + 1) * (cols + 1)];
        for (int r = 0; r < rows; r++)
        {
            double run = 0;
            for (int c = 0; c < cols; c++)
            {
                run += v[r * cols + c];
                sum[(r + 1) * (cols + 1) + c + 1] = sum[r * (cols + 1) + c + 1] + run;
            }
        }
        var result = new float[rows * cols];
        Array.Fill(result, float.NaN);
        double area = (2 * half + 1) * (2 * half + 1);
        for (int r = half; r < rows - half; r++)
            for (int c = half; c < cols - half; c++)
            {
                int r0 = r - half, r1 = r + half + 1, c0 = c - half, c1 = c + half + 1;
                result[r * cols + c] = (float)((sum[r1 * (cols + 1) + c1] - sum[r0 * (cols + 1) + c1] - sum[r1 * (cols + 1) + c0] + sum[r0 * (cols + 1) + c0]) / area);
            }
        return result;
    }

    /// <summary>
    /// The noise σ of a magnitude image from its background: the four corner squares (about a tenth of the image across) whose mean over SD
    /// is near the Rayleigh value (1.91; 1.6 to 2.3 accepted) are pooled, SD² averaged, and the pooled SD divided by 0.655. When no corner
    /// passes, all four are used and <paramref name="clean"/> is false (the corners hold signal or processing: the SNR is then low-biased).
    /// </summary>
    public static double BackgroundSigma(float[] v, int rows, int cols, out bool clean, out int corners)
    {
        int side = Math.Max(6, Math.Min(rows, cols) / 10), margin = 1;
        var regions = new List<RegionStats>
        {
            Rect(v, cols, margin, margin + side, margin, margin + side),
            Rect(v, cols, margin, margin + side, cols - margin - side, cols - margin),
            Rect(v, cols, rows - margin - side, rows - margin, margin, margin + side),
            Rect(v, cols, rows - margin - side, rows - margin, cols - margin - side, cols - margin),
        };
        var ok = regions.Where(r => r.Count > 8 && r.Sd > 0 && r.Mean / r.Sd is > 1.6 and < 2.3).ToList();
        clean = ok.Count > 0;
        corners = clean ? ok.Count : regions.Count;
        var used = clean ? ok : regions;
        double variance = used.Average(r => r.Sd * r.Sd);
        return SigmaFromRayleighSd(Math.Sqrt(variance));
    }
}
