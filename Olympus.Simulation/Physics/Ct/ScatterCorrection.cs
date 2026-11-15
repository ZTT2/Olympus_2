namespace Olympus.Simulation.Physics.Ct;

/// <summary>Scatter correction settings. On by default, as on real scanners; off is the teaching case (scatter left in the projections).</summary>
public sealed record ScatterCorrectionOptions
{
    /// <summary>Apply the correction (default true).</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Fixed-point iterations: the kernel estimate needs the primary, which is the measurement minus the estimate.</summary>
    public int Iterations { get; init; } = 3;

    /// <summary>Estimate every this many views and interpolate linearly in angle between them (scatter varies slowly with angle).</summary>
    public int ViewStride { get; init; } = 8;

    /// <summary>The corrected intensity is at least this fraction of the measured one, so it stays positive and the log finite.</summary>
    public double MinCorrectedFraction { get; init; } = 0.01;

    /// <summary>At most this many threads (≤ 0 = all cores).</summary>
    public int MaxDegreeOfParallelism { get; init; }
}

/// <summary>
/// Kernel scatter correction before the log: per sample I_c = max(I − ŝ, f·I) with I = exp(−p) the measured intensity relative to the
/// blank, ŝ the kernel scatter estimate (<see cref="KernelScatter"/>) interpolated from the coarse bins, f =
/// <see cref="ScatterCorrectionOptions.MinCorrectedFraction"/>; the corrected projection is −ln I_c. The estimate is iterated: start from
/// the measured transmission per coarse bin T, then t ← max(T − ŝ(t), f·T).
/// </summary>
public static class ScatterCorrection
{
    /// <summary>The corrected copy of <paramref name="measured"/> (a plain copy when disabled).</summary>
    public static Sinogram Apply(Sinogram measured, ScatterKernelTable table, ScatterCorrectionOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(measured);
        ArgumentNullException.ThrowIfNull(table);
        ScatterCorrectionOptions o = options ?? new ScatterCorrectionOptions();
        Sinogram result = measured.Clone();
        if (!o.Enabled) return result;
        if (o.Iterations < 1 || o.ViewStride < 1 || !(o.MinCorrectedFraction > 0 && o.MinCorrectedFraction < 1))
            throw new ArgumentOutOfRangeException(nameof(options), "Iterations and stride must be positive and the minimum fraction in (0, 1).");
        int views = measured.Views, rows = measured.RowZMm.Count, nc = measured.Channels;
        int[] estimated = Enumerable.Range(0, (views + o.ViewStride - 1) / o.ViewStride).Select(i => i * o.ViewStride).ToArray();
        var coarse = new double[estimated.Length][];
        var po = new ParallelOptions
        {
            MaxDegreeOfParallelism = o.MaxDegreeOfParallelism > 0 ? o.MaxDegreeOfParallelism : Environment.ProcessorCount,
            CancellationToken = cancellationToken,
        };
        for (int i = 0; i < estimated.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            coarse[i] = EstimateScatter(table, KernelScatter.CoarseTransmission(table, measured, estimated[i]), o);
        }
        Parallel.For(0, views, po, view =>
        {
            int k0 = view / o.ViewStride, k1 = (k0 + 1) % estimated.Length;
            int v0 = estimated[k0], v1 = k1 == 0 ? views : estimated[k1];
            double fv = v1 > v0 ? (double)(view - v0) / (v1 - v0) : 0.0;
            var a = new double[nc];
            var b = new double[nc];
            for (int row = 0; row < rows; row++)
            {
                KernelScatter.InterpolateRow(table, coarse[k0], row, rows, a);
                KernelScatter.InterpolateRow(table, coarse[k1], row, rows, b);
                for (int ch = 0; ch < nc; ch++)
                {
                    long idx = measured.Index(row, view, ch);
                    double intensity = Math.Exp(-measured.Values[idx]);
                    double s = (1 - fv) * a[ch] + fv * b[ch];
                    result.Values[idx] = (float)-Math.Log(Math.Max(intensity - s, o.MinCorrectedFraction * intensity));
                }
            }
        });
        return result;
    }

    /// <summary>The iterated kernel scatter estimate (scatter-to-blank per coarse bin) for the measured coarse transmission <paramref name="measured"/>.</summary>
    public static double[] EstimateScatter(ScatterKernelTable table, double[] measured, ScatterCorrectionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(measured);
        ScatterCorrectionOptions o = options ?? new ScatterCorrectionOptions();
        double[] t = (double[])measured.Clone(), s = new double[measured.Length];
        for (int it = 0; it < o.Iterations; it++)
        {
            s = KernelScatter.EstimateView(table, t);
            for (int b = 0; b < t.Length; b++) t[b] = Math.Max(measured[b] - s[b], o.MinCorrectedFraction * measured[b]);
        }
        return s;
    }

    /// <summary>
    /// Adds scatter to primary projections: p' = −ln(exp(−p) + s) with <paramref name="scatterToBlank"/> in <see cref="Sinogram"/> layout
    /// (e.g. <c>CtScatterResult.Interpolate</c>).
    /// </summary>
    public static Sinogram AddScatter(Sinogram primary, ReadOnlySpan<float> scatterToBlank)
    {
        ArgumentNullException.ThrowIfNull(primary);
        if (scatterToBlank.Length != primary.Values.Length) throw new ArgumentException("The scatter map must match the sinogram.", nameof(scatterToBlank));
        Sinogram result = primary.Clone();
        for (int i = 0; i < result.Values.Length; i++)
            result.Values[i] = (float)-Math.Log(Math.Exp(-primary.Values[i]) + Math.Max(0f, scatterToBlank[i]));
        return result;
    }
}
