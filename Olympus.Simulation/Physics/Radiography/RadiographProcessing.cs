using Olympus.Simulation.Compute;

namespace Olympus.Simulation.Physics.Radiography;

/// <summary>
/// Settings of the for-presentation processing. Vendors' processing is proprietary; these defaults are generic, chosen to give a
/// conventional-looking radiograph, not to match any product: log, large-kernel equalisation (dynamic range compression), unsharp-mask
/// edge enhancement, a window from the image's own percentiles, inverted so attenuating structures are bright.
/// </summary>
/// <param name="EqualisationSigmaMm">Gaussian σ of the equalisation's low-pass, mm.</param>
/// <param name="EqualisationStrength">Fraction of the low-pass removed (0 = none).</param>
/// <param name="EdgeSigmaMm">Gaussian σ of the unsharp mask, mm.</param>
/// <param name="EdgeGain">Gain on the high-pass added back (0 = none).</param>
/// <param name="LowPercentile">Percentile of the anatomy mapped to white.</param>
/// <param name="HighPercentile">Percentile of the anatomy mapped to black.</param>
public sealed record ProcessingSettings(double EqualisationSigmaMm = 25, double EqualisationStrength = 0.5, double EdgeSigmaMm = 1.5,
    double EdgeGain = 1.0, double LowPercentile = 0.5, double HighPercentile = 99.0)
{
    /// <summary>The generic defaults.</summary>
    public static ProcessingSettings Default { get; } = new();
}

/// <summary>Turns a for-processing (linear receptor kerma) radiograph into the for-presentation image (12-bit, MONOCHROME2).</summary>
public static class RadiographProcessing
{
    /// <summary>Largest stored value of the for-presentation image (12 bits).</summary>
    public const int MaxPresentationValue = 4095;

    /// <summary>Scale of the for-processing pixel values: receptor kerma in µGy × this (16-bit, so 1 unit = 10 nGy; saturates at 655 µGy).</summary>
    public const double ForProcessingUnitsPerMicroGray = 100.0;

    /// <summary>The for-processing pixel values (16-bit, linear in receptor kerma).</summary>
    public static ushort[] ForProcessing(float[] kermaMicroGray) =>
        kermaMicroGray.Select(k => (ushort)Math.Clamp(Math.Round(k * ForProcessingUnitsPerMicroGray), 0, ushort.MaxValue)).ToArray();

    /// <summary>
    /// The for-presentation image of <paramref name="kermaMicroGray"/>: <paramref name="anatomy"/> (optional, per pixel) marks the pixels the
    /// window is computed from (e.g. behind the patient, not the open field).
    /// </summary>
    public static ushort[] ForPresentation(float[] kermaMicroGray, int columns, int rows, double pitchMm, ProcessingSettings settings,
        bool[]? anatomy = null, int maxDegreeOfParallelism = 0, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(kermaMicroGray);
        ArgumentNullException.ThrowIfNull(settings);
        int n = columns * rows;
        ParallelOptions po = ParallelLimits.Options(maxDegreeOfParallelism, cancellationToken);
        double floor = 1e-4;
        var log = new float[n];
        Parallel.For(0, n, po, i => log[i] = (float)Math.Log(Math.Max(floor, kermaMicroGray[i])));

        float[] low = GaussianBlur(log, columns, rows, settings.EqualisationSigmaMm / pitchMm, po);
        float[] fine = GaussianBlur(log, columns, rows, settings.EdgeSigmaMm / pitchMm, po);
        var p = new float[n];
        Parallel.For(0, n, po, i =>
        {
            double v = log[i] - settings.EqualisationStrength * low[i];
            v += settings.EdgeGain * (log[i] - fine[i]);
            p[i] = (float)v;
        });

        var sample = new List<float>();
        int step = Math.Max(1, n / 200_000);
        for (int i = 0; i < n; i += step) if (anatomy is null || anatomy[i]) sample.Add(p[i]);
        if (sample.Count < 16) for (int i = 0; i < n; i += step) sample.Add(p[i]);
        sample.Sort();
        double lo = Percentile(sample, settings.LowPercentile), hi = Percentile(sample, settings.HighPercentile);
        if (!(hi > lo)) hi = lo + 1;
        var output = new ushort[n];
        Parallel.For(0, n, po, i =>
        {
            double t = (hi - p[i]) / (hi - lo); // inverted: little kerma (bone, mediastinum) is bright
            output[i] = (ushort)Math.Clamp(Math.Round(t * MaxPresentationValue), 0, MaxPresentationValue);
        });
        return output;
    }

    private static double Percentile(List<float> sorted, double pct)
    {
        double x = Math.Clamp(pct / 100.0, 0, 1) * (sorted.Count - 1);
        int i = (int)x;
        return i + 1 < sorted.Count ? sorted[i] + (x - i) * (sorted[i + 1] - sorted[i]) : sorted[i];
    }

    /// <summary>Gaussian blur of σ <paramref name="sigmaPixels"/> as three passes of a box filter each way (edges clamped).</summary>
    internal static float[] GaussianBlur(float[] a, int columns, int rows, double sigmaPixels, ParallelOptions po)
    {
        if (sigmaPixels < 0.3) return (float[])a.Clone();
        // Three boxes of width w have variance 3·(w² − 1)/12 = σ².
        int r = Math.Max(1, (int)Math.Round((Math.Sqrt(4.0 * sigmaPixels * sigmaPixels + 1.0) - 1.0) / 2.0));
        float[] x = a;
        for (int pass = 0; pass < 3; pass++)
        {
            x = BoxRows(x, columns, rows, r, po);
            x = BoxColumns(x, columns, rows, r, po);
        }
        return x;
    }

    private static float[] BoxRows(float[] a, int columns, int rows, int r, ParallelOptions po)
    {
        var o = new float[a.Length];
        Parallel.For(0, rows, po, row =>
        {
            int b = row * columns;
            double sum = 0.0;
            for (int k = -r; k <= r; k++) sum += a[b + Math.Clamp(k, 0, columns - 1)];
            for (int c = 0; c < columns; c++)
            {
                o[b + c] = (float)(sum / (2 * r + 1));
                sum += a[b + Math.Min(columns - 1, c + r + 1)] - a[b + Math.Max(0, c - r)];
            }
        });
        return o;
    }

    private static float[] BoxColumns(float[] a, int columns, int rows, int r, ParallelOptions po)
    {
        var o = new float[a.Length];
        Parallel.For(0, columns, po, c =>
        {
            double sum = 0.0;
            for (int k = -r; k <= r; k++) sum += a[Math.Clamp(k, 0, rows - 1) * columns + c];
            for (int row = 0; row < rows; row++)
            {
                o[row * columns + c] = (float)(sum / (2 * r + 1));
                sum += a[Math.Min(rows - 1, row + r + 1) * columns + c] - a[Math.Max(0, row - r) * columns + c];
            }
        });
        return o;
    }
}
