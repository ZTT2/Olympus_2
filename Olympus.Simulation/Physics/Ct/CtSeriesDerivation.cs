using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// A plane to reformat an axial volume onto (D255): the image's row direction (along a row, increasing column) and column direction (down
/// a column, increasing row), unit vectors in the scanner frame (DICOM patient LPS: +x left, +y posterior, +z superior), and the slice
/// normal (row × column) along which the slices step.
/// </summary>
public sealed record ReformatPlane(string Name, Vec3 RowDirection, Vec3 ColumnDirection)
{
    /// <summary>Coronal: patient left on the image's right, head at the top; slices step from anterior to posterior.</summary>
    public static ReformatPlane Coronal { get; } = new("coronal", new Vec3(1, 0, 0), new Vec3(0, 0, -1));

    /// <summary>Sagittal: anterior on the image's left, head at the top; slices step from the patient's left to right.</summary>
    public static ReformatPlane Sagittal { get; } = new("sagittal", new Vec3(0, 1, 0), new Vec3(0, 0, -1));

    /// <summary>The slice normal (row × column direction).</summary>
    public Vec3 Normal => Cross(RowDirection, ColumnDirection);

    /// <summary>
    /// An oblique plane: <paramref name="basis"/> tilted by <paramref name="aboutRowDeg"/> about its row direction (the image's horizontal
    /// axis: a coronal plane tilted forward or back) and then <paramref name="aboutColumnDeg"/> about its column direction.
    /// </summary>
    public static ReformatPlane Oblique(ReformatPlane basis, double aboutRowDeg, double aboutColumnDeg = 0.0)
    {
        ArgumentNullException.ThrowIfNull(basis);
        Vec3 row = basis.RowDirection, col = basis.ColumnDirection;
        col = Rotate(col, row, aboutRowDeg);
        row = Rotate(row, col, aboutColumnDeg);
        return new ReformatPlane(FormattableString.Invariant($"oblique {basis.Name} {aboutRowDeg:0.#}/{aboutColumnDeg:0.#} deg"), Unit(row), Unit(col));
    }

    private static Vec3 Cross(Vec3 a, Vec3 b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    private static Vec3 Unit(Vec3 v)
    {
        double n = Math.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z);
        return new Vec3(v.X / n, v.Y / n, v.Z / n);
    }

    /// <summary><paramref name="v"/> rotated by <paramref name="deg"/> about the unit <paramref name="axis"/> (Rodrigues).</summary>
    private static Vec3 Rotate(Vec3 v, Vec3 axis, double deg)
    {
        double a = deg * Math.PI / 180.0, c = Math.Cos(a), s = Math.Sin(a);
        Vec3 k = Unit(axis), kxv = Cross(k, v);
        double kv = k.X * v.X + k.Y * v.Y + k.Z * v.Z;
        return new Vec3(v.X * c + kxv.X * s + k.X * kv * (1 - c), v.Y * c + kxv.Y * s + k.Y * kv * (1 - c), v.Z * c + kxv.Z * s + k.Z * kv * (1 - c));
    }
}

/// <summary>
/// A reformatted series (D255): pixel data as a <see cref="CtImageVolume"/> (its <see cref="CtImageVolume.SliceCentresZMm"/> hold each
/// slice's position along the plane's normal, mm, and its first-pixel fields are unused) and the plane's geometry: each slice's
/// first-pixel centre in the scanner frame and the row and column directions.
/// </summary>
public sealed record CtReformat(CtImageVolume Images, ReformatPlane Plane, IReadOnlyList<Vec3> FirstPixelCentresMm);

/// <summary>
/// Series made from one thin axial acquisition, as a scanner makes them (D255): thicker axial slices (<see cref="Thicker"/>) and
/// multiplanar reformats (<see cref="Reformat"/>). Image-domain operations on reconstructed HU: FBP is linear, so a thick slice averaged
/// from thin ones has the noise and partial volume of a thick slice reconstructed from the same detector rows.
/// </summary>
public static class CtSeriesDerivation
{
    /// <summary>How far a slice of <paramref name="thicknessMm"/> reaches along z (±1.25 FWHM): a thin scan must cover the thick series' range this much beyond each end.</summary>
    public static double ProfileReachMm(double thicknessMm, double fwhmRatio = 1.05) => 1.25 * fwhmRatio * thicknessMm;

    private static readonly double FwhmToSigma = 1.0 / (2.0 * Math.Sqrt(2.0 * Math.Log(2.0)));

    /// <summary>
    /// Axial slices of <paramref name="thicknessMm"/> every <paramref name="spacingMm"/> from <paramref name="thin"/> (contiguous, evenly
    /// spaced, each with a Gaussian slice profile of FWHM <paramref name="fwhmRatio"/> × its thickness, as the recipes' profile): each is the
    /// Gaussian-weighted mean of the thin slices whose profile, convolved with the thin one, gives FWHM <paramref name="fwhmRatio"/> ×
    /// <paramref name="thicknessMm"/>; slices whose profile would run off the thin stack are not made. The thin volume itself when the
    /// thickness and spacing are its own.
    /// </summary>
    public static CtImageVolume Thicker(CtImageVolume thin, double thicknessMm, double spacingMm, double fwhmRatio = 1.05)
    {
        ArgumentNullException.ThrowIfNull(thin);
        if (!(thicknessMm > 0) || !(spacingMm > 0)) throw new ArgumentOutOfRangeException(nameof(thicknessMm), "Thickness and spacing must be positive.");
        IReadOnlyList<double> z = thin.SliceCentresZMm;
        if (z.Count < 2) throw new ArgumentException("The thin series needs at least two slices.", nameof(thin));
        double dz = (z[^1] - z[0]) / (z.Count - 1);
        if (Math.Abs(thicknessMm - thin.SliceThicknessMm) < 1e-9 && Math.Abs(spacingMm - Math.Abs(dz)) < 1e-9) return thin;
        if (thicknessMm < thin.SliceThicknessMm - 1e-9) throw new ArgumentOutOfRangeException(nameof(thicknessMm), "A series cannot be thinner than its acquisition.");
        double sigma = Math.Sqrt(Math.Max(0.0, Math.Pow(fwhmRatio * thicknessMm, 2) - Math.Pow(fwhmRatio * thin.SliceThicknessMm, 2))) * FwhmToSigma;
        double reach = Math.Max(ProfileReachMm(thicknessMm, fwhmRatio), Math.Abs(dz)), lo = Math.Min(z[0], z[^1]), hi = Math.Max(z[0], z[^1]);
        // only slices whose whole profile lies on the thin stack (a cut-off profile would weight one side): scan the thin series that much wider
        double first = lo + reach, last = hi - reach;
        if (last < first) throw new ArgumentException("The thin series is too short for this thickness.", nameof(thin));
        int count = Math.Max(1, (int)Math.Floor((last - first) / spacingMm + 1e-9) + 1);
        double start = (first + last) / 2 - (count - 1) * spacingMm / 2;
        int pixels = thin.Columns * thin.Rows;
        var centres = new double[count];
        var hu = new float[(long)count * pixels];
        Parallel.For(0, count, s =>
        {
            double c = start + s * spacingMm;
            centres[s] = c;
            var taps = new List<(int Slice, double Weight)>();
            for (int k = 0; k < z.Count; k++)
            {
                double d = z[k] - c;
                if (Math.Abs(d) > reach) continue;
                taps.Add((k, sigma <= 1e-9 ? (Math.Abs(d) < Math.Abs(dz) / 2 + 1e-9 ? 1.0 : 0.0) : Math.Exp(-0.5 * d * d / (sigma * sigma))));
            }
            double sum = taps.Sum(t => t.Weight);
            if (sum <= 0) { int nearest = Enumerable.Range(0, z.Count).MinBy(k => Math.Abs(z[k] - c)); taps = [(nearest, 1.0)]; sum = 1.0; }
            long o = (long)s * pixels;
            foreach ((int k, double w) in taps)
            {
                if (w == 0) continue;
                float f = (float)(w / sum);
                long src = (long)k * pixels;
                for (int i = 0; i < pixels; i++) hu[o + i] += f * thin.Hu[src + i];
            }
        });
        return thin with { SliceThicknessMm = thicknessMm, SliceCentresZMm = centres, Hu = hu };
    }

    /// <summary>
    /// <paramref name="axial"/> reformatted onto <paramref name="plane"/>: slices <paramref name="thicknessMm"/> thick (a slab mean along the
    /// normal, sampled every half thin slice or finer) every <paramref name="spacingMm"/>, pixels at the axial pixel spacing, covering the
    /// axial volume's box; trilinear sampling (linear between axial slices), air (−1000 HU) outside the volume. The plane passes through the
    /// volume's centre; slices step along the normal.
    /// </summary>
    public static CtReformat Reformat(CtImageVolume axial, ReformatPlane plane, double thicknessMm, double spacingMm)
    {
        ArgumentNullException.ThrowIfNull(axial);
        ArgumentNullException.ThrowIfNull(plane);
        if (!(thicknessMm > 0) || !(spacingMm > 0)) throw new ArgumentOutOfRangeException(nameof(thicknessMm), "Thickness and spacing must be positive.");
        IReadOnlyList<double> zs = axial.SliceCentresZMm;
        if (zs.Count < 2) throw new ArgumentException("A reformat needs at least two axial slices.", nameof(axial));
        double ps = axial.PixelSpacingMm, dz = (zs[^1] - zs[0]) / (zs.Count - 1);
        (double x0, double y0) = axial.FirstPixelCentreMm;
        double x1 = x0 + (axial.Columns - 1) * ps, y1 = y0 + (axial.Rows - 1) * ps, z0 = Math.Min(zs[0], zs[^1]), z1 = Math.Max(zs[0], zs[^1]);
        var centre = new Vec3((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2);
        Vec3 u = plane.RowDirection, v = plane.ColumnDirection, n = plane.Normal;
        // the box's extent along each direction, from its eight corners
        (double Min, double Max) Extent(Vec3 d)
        {
            double mn = double.MaxValue, mx = double.MinValue;
            foreach (double x in new[] { x0, x1 }) foreach (double y in new[] { y0, y1 }) foreach (double zz in new[] { z0, z1 })
                    {
                        double t = (x - centre.X) * d.X + (y - centre.Y) * d.Y + (zz - centre.Z) * d.Z;
                        mn = Math.Min(mn, t); mx = Math.Max(mx, t);
                    }
            return (mn, mx);
        }
        (double uLo, double uHi) = Extent(u);
        (double vLo, double vHi) = Extent(v);
        (double nLo, double nHi) = Extent(n);
        int columns = Math.Max(12, (int)Math.Floor((uHi - uLo) / ps) + 1), rows = Math.Max(12, (int)Math.Floor((vHi - vLo) / ps) + 1);
        int slices = Math.Max(1, (int)Math.Floor((nHi - nLo - thicknessMm) / spacingMm + 1e-9) + 1);
        double nStart = (nLo + nHi) / 2 - (slices - 1) * spacingMm / 2;
        double step = Math.Min(Math.Abs(dz) / 2, thicknessMm);
        int taps = Math.Max(1, (int)Math.Round(thicknessMm / step));
        double[] offsets = [.. Enumerable.Range(0, taps).Select(k => thicknessMm * ((k + 0.5) / taps - 0.5))];
        var hu = new float[(long)slices * rows * columns];
        var positions = new Vec3[slices];
        var along = new double[slices];
        Parallel.For(0, slices * rows, sr =>
        {
            int s = sr / rows, r = sr % rows;
            double nc = nStart + s * spacingMm;
            for (int c = 0; c < columns; c++)
            {
                double a = uLo + c * ps, b = vLo + r * ps, sum = 0;
                foreach (double o in offsets)
                {
                    double t = nc + o;
                    sum += Sample(axial, centre.X + a * u.X + b * v.X + t * n.X, centre.Y + a * u.Y + b * v.Y + t * n.Y, centre.Z + a * u.Z + b * v.Z + t * n.Z, x0, y0, ps, dz);
                }
                hu[((long)s * rows + r) * columns + c] = (float)(sum / offsets.Length);
            }
            if (r == 0)
            {
                along[s] = nc;
                positions[s] = new Vec3(centre.X + uLo * u.X + vLo * v.X + nc * n.X, centre.Y + uLo * u.Y + vLo * v.Y + nc * n.Y, centre.Z + uLo * u.Z + vLo * v.Z + nc * n.Z);
            }
        });
        var images = new CtImageVolume
        {
            Columns = columns, Rows = rows, PixelSpacingMm = ps, SliceThicknessMm = thicknessMm, FirstPixelCentreMm = (0, 0), SliceCentresZMm = along,
            Hu = hu, Method = axial.Method, Kernel = axial.Kernel,
        };
        return new CtReformat(images, plane, positions);
    }

    /// <summary>Trilinear HU at scanner-frame (x, y, z) of <paramref name="v"/>; −1000 outside.</summary>
    private static double Sample(CtImageVolume v, double x, double y, double z, double x0, double y0, double ps, double dz)
    {
        double fx = (x - x0) / ps, fy = (y - y0) / ps, fz = (z - v.SliceCentresZMm[0]) / dz;
        int i = (int)Math.Floor(fx), j = (int)Math.Floor(fy), k = (int)Math.Floor(fz);
        if (i < 0 || j < 0 || k < 0 || i > v.Columns - 1 || j > v.Rows - 1 || k > v.SliceCount - 1) return -1000.0;
        // on the last column, row or slice the upper neighbour is the same one
        int i1 = Math.Min(i + 1, v.Columns - 1), j1 = Math.Min(j + 1, v.Rows - 1), k1 = Math.Min(k + 1, v.SliceCount - 1);
        double ax = fx - i, ay = fy - j, az = fz - k;
        double Lerp2(int kk) =>
            (1 - ay) * ((1 - ax) * v.At(kk, j, i) + ax * v.At(kk, j, i1)) + ay * ((1 - ax) * v.At(kk, j1, i) + ax * v.At(kk, j1, i1));
        return (1 - az) * Lerp2(k) + az * Lerp2(k1);
    }
}
