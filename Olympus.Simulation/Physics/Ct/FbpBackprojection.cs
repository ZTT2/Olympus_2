namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// The axial reconstruction grid in the scanner frame (mm): <see cref="Matrix"/> × <see cref="Matrix"/> pixels of
/// <see cref="PixelSpacingMm"/>, centred on (<see cref="CentreXMm"/>, <see cref="CentreYMm"/>); columns run along +x and rows along +y,
/// as in <see cref="CtImageVolume"/>.
/// </summary>
public sealed record ReconstructionGrid(int Matrix, double PixelSpacingMm, double CentreXMm = 0.0, double CentreYMm = 0.0)
{
    /// <summary>A grid of <paramref name="matrix"/> pixels across a display field of view of <paramref name="fieldOfViewMm"/>, centred at the isocentre.</summary>
    public static ReconstructionGrid ForFieldOfView(int matrix, double fieldOfViewMm) => new(matrix, fieldOfViewMm / matrix);

    /// <summary>Scanner-frame x of column <paramref name="column"/>'s centre, mm.</summary>
    public double X(int column) => CentreXMm + (column - (Matrix - 1) / 2.0) * PixelSpacingMm;

    /// <summary>Scanner-frame y of row <paramref name="row"/>'s centre, mm.</summary>
    public double Y(int row) => CentreYMm + (row - (Matrix - 1) / 2.0) * PixelSpacingMm;

    /// <summary>Display field of view, mm.</summary>
    public double FieldOfViewMm => Matrix * PixelSpacingMm;
}

/// <summary>
/// Pixel-driven backprojection of filtered full-turn parallel projections: f(x, y) = (π/N_θ)·Σ_j q_j(x cos θ_j + y sin θ_j) (the ½ for
/// the double coverage of a full turn times Δθ = 2π/N_θ), with linear interpolation between bins and zero outside the measured s range.
/// Per view the bin coordinate of pixel (row, column) is u0 + row·du_row + column·du_col (precomputed view tables). Rows run in
/// parallel; each pixel is summed by one thread over the views in order, so the result is the same for any thread count.
/// </summary>
public static class PixelDrivenBackprojection
{
    /// <summary>Image rows per parallel work item (fixed chunks).</summary>
    public const int RowsPerChunk = 8;

    /// <summary>Backprojects every row (slice) of <paramref name="filtered"/> onto <paramref name="grid"/>; values per slice, row, column (1/mm).</summary>
    public static float[] Backproject(ParallelSinogram filtered, ReconstructionGrid grid, int maxThreads = 0, IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filtered);
        ArgumentNullException.ThrowIfNull(grid);
        int views = filtered.Views, bins = filtered.Bins, m = grid.Matrix, slices = filtered.RowZMm.Count;
        var u0 = new double[views];
        var duCol = new double[views];
        var duRow = new double[views];
        double x0 = grid.X(0), y0 = grid.Y(0), s0 = filtered.FirstBinMm, ds = filtered.BinSpacingMm;
        for (int j = 0; j < views; j++)
        {
            double c = Math.Cos(filtered.AngleRad(j)), s = Math.Sin(filtered.AngleRad(j));
            u0[j] = (x0 * c + y0 * s - s0) / ds;
            duCol[j] = grid.PixelSpacingMm * c / ds;
            duRow[j] = grid.PixelSpacingMm * s / ds;
        }
        double scale = Math.PI / views;
        var image = new float[(long)slices * m * m];
        int chunksPerSlice = (m + RowsPerChunk - 1) / RowsPerChunk, chunks = slices * chunksPerSlice, done = 0;
        var po = new ParallelOptions { MaxDegreeOfParallelism = maxThreads > 0 ? maxThreads : Environment.ProcessorCount, CancellationToken = cancellationToken };
        Parallel.For(0, chunks, po, chunk =>
        {
            int slice = chunk / chunksPerSlice, r0 = chunk % chunksPerSlice * RowsPerChunk, r1 = Math.Min(r0 + RowsPerChunk, m);
            var acc = new double[m];
            for (int row = r0; row < r1; row++)
            {
                po.CancellationToken.ThrowIfCancellationRequested();
                Array.Clear(acc);
                for (int j = 0; j < views; j++)
                {
                    long q0 = filtered.Index(slice, j, 0);
                    double u = u0[j] + row * duRow[j], du = duCol[j];
                    for (int col = 0; col < m; col++, u += du)
                    {
                        double fl = Math.Floor(u);
                        int i = (int)fl;
                        if ((uint)i >= (uint)(bins - 1)) continue;
                        double f = u - fl;
                        float a = filtered.Values[q0 + i], b = filtered.Values[q0 + i + 1];
                        acc[col] += a + f * (b - a);
                    }
                }
                long dst = ((long)slice * m + row) * m;
                for (int col = 0; col < m; col++) image[dst + col] = (float)(acc[col] * scale);
            }
            progress?.Report((double)Interlocked.Increment(ref done) / chunks);
        });
        return image;
    }
}
