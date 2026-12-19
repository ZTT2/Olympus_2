namespace Olympus.PhantomQa.Mr;

/// <summary>
/// The images of an MR series as one volume in the patient frame (B4.05): parallel slices of one grid, sorted along their normal,
/// each image's position kept so a point between two slices is placed by interpolation. Voxel (i, j, k) is column i, row j of slice k:
/// position = P_k + i·Δcol·u + j·Δrow·v, with u and v the row and column direction cosines of Image Orientation (Patient).
/// </summary>
internal sealed class MrStack
{
    /// <summary>Two images whose positions along the normal are closer than this are the same slice, mm.</summary>
    public const double SameSliceToleranceMm = 0.01;

    public int Nx { get; }
    public int Ny { get; }
    public int Nz { get; }

    /// <summary>The values, slice by slice, row by row.</summary>
    public float[] Values { get; }

    /// <summary>The column spacing (along <see cref="U"/>) and row spacing (along <see cref="V"/>), mm.</summary>
    public double Dx { get; }
    public double Dy { get; }

    /// <summary>The median distance between neighbouring slices, mm.</summary>
    public double Dz { get; }

    /// <summary>The row direction, the column direction and the slice normal (u × v), unit vectors in the patient frame.</summary>
    public double[] U { get; }
    public double[] V { get; }
    public double[] N { get; }

    /// <summary>Image Position (Patient) of each slice, in stack order.</summary>
    public IReadOnlyList<double[]> Positions { get; }

    private MrStack(int nx, int ny, float[] values, double dx, double dy, double[] u, double[] v, IReadOnlyList<double[]> positions)
    {
        Nx = nx;
        Ny = ny;
        Nz = positions.Count;
        Values = values;
        Dx = dx;
        Dy = dy;
        U = u;
        V = v;
        N = Cross(u, v);
        Positions = positions;
        var steps = new List<double>();
        for (int k = 1; k < positions.Count; k++) steps.Add(Math.Abs(Dot(Sub(positions[k], positions[k - 1]), N)));
        steps.Sort();
        Dz = steps.Count == 0 ? Math.Max(dx, dy) : steps[steps.Count / 2];
    }

    /// <summary>Null when <paramref name="series"/> can be stacked (at least 3 parallel images of one grid), otherwise why not.</summary>
    public static string? Check(QaSeries series, int minSlices = 3)
    {
        ArgumentNullException.ThrowIfNull(series);
        if (series.Slices.Count == 0) return "The series holds no images.";
        var first = series.Slices[0];
        if (first.Orientation.Length < 6 || first.PositionMm.Length < 3) return "The images carry no position or orientation (Image Position and Orientation (Patient)).";
        foreach (var s in series.Slices)
        {
            if (s.Rows != first.Rows || s.Columns != first.Columns || Math.Abs(s.RowSpacingMm - first.RowSpacingMm) > 1e-3
                || Math.Abs(s.ColumnSpacingMm - first.ColumnSpacingMm) > 1e-3)
                return "The images of this series do not share one grid (size or pixel spacing).";
            if (s.Orientation.Length < 6 || s.PositionMm.Length < 3) return "The images carry no position or orientation (Image Position and Orientation (Patient)).";
            if (Math.Abs(Dot(Take(s.Orientation, 0), Take(first.Orientation, 0))) < 0.9999 || Math.Abs(Dot(Take(s.Orientation, 3), Take(first.Orientation, 3))) < 0.9999)
                return "The images of this series are not parallel: the distortion map needs one stack of parallel slices (a 3D acquisition).";
        }
        int distinct = Distinct(series).Count;
        if (distinct < minSlices) return $"The distortion map needs a stack of at least {minSlices} slices through the grid phantom (a 3D acquisition); this series has {distinct}.";
        return null;
    }

    /// <summary>The stack of <paramref name="series"/>; one image per position.</summary>
    /// <exception cref="PhantomAnalysisException">The series cannot be stacked (<see cref="Check"/>).</exception>
    public static MrStack From(QaSeries series)
    {
        if (Check(series) is { } reason) throw new PhantomAnalysisException(reason);
        var sorted = Distinct(series);
        var first = sorted[0];
        int n = first.Rows * first.Columns;
        var values = new float[sorted.Count * n];
        for (int k = 0; k < sorted.Count; k++) sorted[k].Values.AsSpan(0, n).CopyTo(values.AsSpan(k * n, n));
        var u = Normalised(Take(first.Orientation, 0));
        var v = Normalised(Take(first.Orientation, 3));
        return new MrStack(first.Columns, first.Rows, values, first.ColumnSpacingMm, first.RowSpacingMm, u, v, sorted.Select(s => s.PositionMm.Take(3).ToArray()).ToList());
    }

    /// <summary>A stack from raw values (tests and the stack itself).</summary>
    internal static MrStack Of(int nx, int ny, float[] values, double dx, double dy, double[] u, double[] v, IReadOnlyList<double[]> positions) =>
        new(nx, ny, values, dx, dy, u, v, positions);

    /// <summary>The slices sorted along the normal, one per position (the last-read image of a position is dropped).</summary>
    private static List<QaSlice> Distinct(QaSeries series)
    {
        var first = series.Slices[0];
        var normal = Cross(Take(first.Orientation, 0), Take(first.Orientation, 3));
        var sorted = new List<QaSlice>();
        foreach (var s in series.Slices.OrderBy(s => Dot(s.PositionMm, normal)).ThenBy(s => s.ViewerIndex))
            if (sorted.Count == 0 || Math.Abs(Dot(Sub(s.PositionMm, sorted[^1].PositionMm), normal)) > SameSliceToleranceMm) sorted.Add(s);
        return sorted;
    }

    /// <summary>The patient-frame position of the (fractional) voxel (i, j, k); k between two slices is interpolated.</summary>
    public double[] At(double i, double j, double k)
    {
        k = Math.Clamp(k, 0, Nz - 1);
        int k0 = (int)Math.Floor(k), k1 = Math.Min(Nz - 1, k0 + 1);
        double f = k - k0;
        var p = new double[3];
        for (int a = 0; a < 3; a++)
            p[a] = Positions[k0][a] * (1 - f) + Positions[k1][a] * f + i * Dx * U[a] + j * Dy * V[a];
        return p;
    }

    /// <summary>The index of voxel (i, j, k) in <see cref="Values"/>.</summary>
    public int Index(int i, int j, int k) => (k * Ny + j) * Nx + i;

    internal static double Dot(IReadOnlyList<double> a, IReadOnlyList<double> b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
    internal static double[] Sub(IReadOnlyList<double> a, IReadOnlyList<double> b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
    internal static double[] Cross(IReadOnlyList<double> a, IReadOnlyList<double> b) =>
        [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
    internal static double Norm(IReadOnlyList<double> a) => Math.Sqrt(Dot(a, a));

    private static double[] Take(double[] o, int from) => [o[from], o[from + 1], o[from + 2]];

    private static double[] Normalised(double[] a)
    {
        double n = Norm(a);
        return n > 0 ? [a[0] / n, a[1] / n, a[2] / n] : a;
    }
}
