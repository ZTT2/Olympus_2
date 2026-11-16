namespace Olympus.Simulation.Physics.Ct;

public static partial class KernelScatter
{
    /// <summary>Transmissions below this are treated as this when taking the log, so an opaque ray has a finite thickness.</summary>
    private const double MinTransmission = 1e-12;

    /// <summary>
    /// The scatter-to-blank ratio per coarse bin of one view from the primary transmission per coarse bin (index row bin · Bins1 +
    /// channel bin), with the amplitude of the view's object size (its largest water-equivalent thickness). See the type for the model.
    /// </summary>
    public static double[] EstimateView(ScatterKernelTable table, ReadOnlySpan<double> primaryTransmission) =>
        EstimateView(table, primaryTransmission, table.AmplitudeFor(MaxWaterEquivalentMm(table, primaryTransmission)));

    /// <summary>The largest water-equivalent thickness (mm) over the coarse bins of one view (the object's size for <see cref="ScatterKernelTable.AmplitudeFor"/>).</summary>
    public static double MaxWaterEquivalentMm(ScatterKernelTable table, ReadOnlySpan<double> primaryTransmission)
    {
        ArgumentNullException.ThrowIfNull(table);
        double max = 0.0;
        for (int b = 0; b < primaryTransmission.Length; b++)
            max = Math.Max(max, table.WaterEquivalentMm(b % table.Bins1, -Math.Log(Math.Clamp(primaryTransmission[b], MinTransmission, 1.0))));
        return max;
    }

    /// <summary>As <see cref="EstimateView(ScatterKernelTable, ReadOnlySpan{double})"/> with amplitude factor <paramref name="amplitude"/>.</summary>
    internal static double[] EstimateView(ScatterKernelTable table, ReadOnlySpan<double> primaryTransmission, double amplitude)
    {
        ArgumentNullException.ThrowIfNull(table);
        int n1 = table.Bins1, n2 = table.Bins2, n = n1 * n2;
        if (primaryTransmission.Length != n) throw new ArgumentException($"Expected {n} coarse bins.", nameof(primaryTransmission));
        var lo = new int[n];
        var hi = new int[n];
        var f = new double[n];
        var weight = new double[n];
        for (int b = 0; b < n; b++)
        {
            double p = -Math.Log(Math.Clamp(primaryTransmission[b], MinTransmission, 1.0));
            double wet = table.WaterEquivalentMm(b % n1, p);
            if (!(wet > 0) || !(table.Blank[b] > 0)) continue;
            (lo[b], hi[b], f[b]) = table.Bracket(wet);
            weight[b] = table.Blank[b];
        }
        var s = new double[n];
        int w1 = table.Width1;
        Parallel.For(0, n, b =>
        {
            int c = b % n1, r = b / n1;
            double sum = 0.0;
            for (int src = 0; src < n; src++)
            {
                if (weight[src] == 0.0) continue;
                int idx = (r - src / n1 + n2 - 1) * w1 + c - src % n1 + n1 - 1;
                sum += weight[src] * ((1 - f[src]) * table.Kernels[lo[src]][idx] + f[src] * table.Kernels[hi[src]][idx]);
            }
            s[b] = table.Blank[b] > 0 ? amplitude * sum / table.Blank[b] : 0.0;
        });
        return s;
    }

    /// <summary>
    /// Mean transmission exp(−p) of <paramref name="sinogram"/> per coarse bin of view <paramref name="view"/>: channels grouped by the
    /// table's channels per bin, sinogram rows by rows / Bins2 (the sinogram's rows must be a multiple of the table's row bins).
    /// </summary>
    public static double[] CoarseTransmission(ScatterKernelTable table, Sinogram sinogram, int view)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(sinogram);
        int rows = sinogram.RowZMm.Count, n1 = table.Bins1, n2 = table.Bins2, nc = sinogram.Channels, cpb = table.ChannelsPerBin;
        if (rows % n2 != 0 || Transport.CoarseBins.Count(nc, cpb) != n1)
            throw new ArgumentException($"The sinogram ({rows} rows × {nc} channels) does not map onto {n2} × {n1} coarse bins.", nameof(sinogram));
        int rpb = rows / n2;
        var t = new double[n1 * n2];
        for (int r = 0; r < n2; r++)
            for (int c = 0; c < n1; c++)
            {
                (int first, int length) = Transport.CoarseBins.Range(c, nc, cpb);
                double sum = 0.0;
                for (int rr = r * rpb; rr < (r + 1) * rpb; rr++)
                    for (int cc = first; cc < first + length; cc++)
                        sum += Math.Exp(-sinogram[rr, view, cc]);
                t[r * n1 + c] = sum / (rpb * length);
            }
        return t;
    }

    /// <summary>
    /// Bilinear interpolation of a coarse map (row bin · Bins1 + channel bin) to sinogram row <paramref name="row"/> of
    /// <paramref name="rows"/> and every channel, held at the edges.
    /// </summary>
    public static void InterpolateRow(ScatterKernelTable table, ReadOnlySpan<double> coarse, int row, int rows, Span<double> channels)
    {
        ArgumentNullException.ThrowIfNull(table);
        int n1 = table.Bins1, n2 = table.Bins2, cpb = table.ChannelsPerBin;
        double rpb = (double)rows / n2;
        (int r0, int r1, double fr) = Axis((row + 0.5) / rpb - 0.5, n2);
        for (int ch = 0; ch < channels.Length; ch++)
        {
            (int c0, int c1, double fc) = Axis(Transport.CoarseBins.Coordinate(ch + 0.5, channels.Length, cpb), n1);
            channels[ch] = (1 - fr) * ((1 - fc) * coarse[r0 * n1 + c0] + fc * coarse[r0 * n1 + c1])
                           + fr * ((1 - fc) * coarse[r1 * n1 + c0] + fc * coarse[r1 * n1 + c1]);
        }
    }

    private static (int Lo, int Hi, double F) Axis(double x, int n)
    {
        if (x <= 0) return (0, 0, 0.0);
        if (x >= n - 1) return (n - 1, n - 1, 0.0);
        int lo = (int)Math.Floor(x);
        return (lo, lo + 1, x - lo);
    }
}
