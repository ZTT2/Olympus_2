namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// Forward projection of reconstructed image slices along the nominal fan rays of a <see cref="FanBeamGeometry"/> (focal-spot centre to
/// channel centre, in the slice plane): Joseph's method (P. M. Joseph, IEEE Trans. Med. Imaging 1 (1982) 192), i.e. one sample per
/// image column (or row, whichever the ray crosses faster) with linear interpolation along the other axis, each weighted by the pixel
/// spacing over the ray's direction cosine. Values are image value × mm. Only the bounding box of the non-zero pixels of each slice is
/// traversed, so a sparse image (e.g. segmented bone) projects quickly. Views run in parallel; every value is computed by one thread.
/// </summary>
public static class ImageForwardProjector
{
    /// <summary>
    /// The line integrals (value·mm) of <paramref name="image"/> (slices of <paramref name="grid"/>, laid out slice, row, column) along
    /// every view and channel of <paramref name="geometry"/>, one sinogram row per slice at <paramref name="rowZMm"/>.
    /// </summary>
    public static Sinogram Project(float[] image, ReconstructionGrid grid, FanBeamGeometry geometry, IReadOnlyList<double> rowZMm, int maxThreads = 0,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(rowZMm);
        int m = grid.Matrix;
        if (image.LongLength != (long)rowZMm.Count * m * m) throw new ArgumentException("The image does not match the grid and the rows.", nameof(image));
        var sino = new Sinogram(rowZMm, geometry.ViewsPerRotation, geometry.Channels);
        var boxes = Enumerable.Range(0, rowZMm.Count).Select(s => Bounds(image, m, s)).ToArray();
        var po = new ParallelOptions { MaxDegreeOfParallelism = maxThreads > 0 ? maxThreads : Environment.ProcessorCount, CancellationToken = cancellationToken };
        Parallel.For(0, rowZMm.Count * geometry.ViewsPerRotation, po, rv =>
        {
            int slice = rv / geometry.ViewsPerRotation, view = rv % geometry.ViewsPerRotation;
            if (boxes[slice] is not { } box) return;
            long dst = sino.Index(slice, view, 0), offset = (long)slice * m * m;
            for (int c = 0; c < geometry.Channels; c++)
            {
                var from = geometry.SourcePosition(view, 0.0);
                var to = geometry.DetectorPoint(view, geometry.ChannelAngleRad(c), 0.0);
                sino.Values[dst + c] = (float)Ray(image, offset, grid, box, from.X, from.Y, to.X - from.X, to.Y - from.Y);
            }
        });
        return sino;
    }

    /// <summary>Joseph line integral from (sx, sy) along (dx, dy) through the pixels of <paramref name="box"/> (inclusive, with a one-pixel margin).</summary>
    private static double Ray(float[] img, long offset, ReconstructionGrid grid, (int C0, int C1, int R0, int R1) box, double sx, double sy, double dx, double dy)
    {
        int m = grid.Matrix;
        double ps = grid.PixelSpacingMm, x0 = grid.X(0), y0 = grid.Y(0), len = Math.Sqrt(dx * dx + dy * dy);
        double sum = 0.0;
        if (Math.Abs(dx) >= Math.Abs(dy))
        {
            double slope = dy / dx, weight = ps * len / Math.Abs(dx);
            for (int col = box.C0; col <= box.C1; col++)
            {
                double y = sy + (grid.X(col) - sx) * slope, v = (y - y0) / ps;
                int i = (int)Math.Floor(v);
                if (i < box.R0 - 1 || i > box.R1) continue;
                double f = v - i;
                double a = i >= 0 && i < m ? img[offset + (long)i * m + col] : 0.0, b = i + 1 >= 0 && i + 1 < m ? img[offset + (long)(i + 1) * m + col] : 0.0;
                sum += a + f * (b - a);
            }
            return sum * weight;
        }
        else
        {
            double slope = dx / dy, weight = ps * len / Math.Abs(dy);
            for (int row = box.R0; row <= box.R1; row++)
            {
                double x = sx + (grid.Y(row) - sy) * slope, u = (x - x0) / ps;
                int j = (int)Math.Floor(u);
                if (j < box.C0 - 1 || j > box.C1) continue;
                double f = u - j;
                long r = offset + (long)row * m;
                double a = j >= 0 && j < m ? img[r + j] : 0.0, b = j + 1 >= 0 && j + 1 < m ? img[r + j + 1] : 0.0;
                sum += a + f * (b - a);
            }
            return sum * weight;
        }
    }

    /// <summary>Columns and rows (inclusive) holding the non-zero pixels of slice <paramref name="slice"/>, or null when there are none.</summary>
    private static (int C0, int C1, int R0, int R1)? Bounds(float[] img, int m, int slice)
    {
        int c0 = m, c1 = -1, r0 = m, r1 = -1;
        long offset = (long)slice * m * m;
        for (int row = 0; row < m; row++)
            for (int col = 0; col < m; col++)
            {
                if (img[offset + (long)row * m + col] == 0f) continue;
                c0 = Math.Min(c0, col);
                c1 = Math.Max(c1, col);
                r0 = Math.Min(r0, row);
                r1 = Math.Max(r1, row);
            }
        return c1 < 0 ? null : (c0, c1, r0, r1);
    }
}
