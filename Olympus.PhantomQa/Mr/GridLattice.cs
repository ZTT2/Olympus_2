namespace Olympus.PhantomQa.Mr;

/// <summary>
/// One matched control point: its lattice index (i, j, k), where it was found and where the phantom's nominal grid puts it (patient
/// frame, mm), and its distance from the DSV centre. The distortion is found − nominal.
/// </summary>
public sealed record GridPoint(int I, int J, int K, double[] Found, double[] Nominal, double RadiusMm)
{
    public double Dx => Found[0] - Nominal[0];
    public double Dy => Found[1] - Nominal[1];
    public double Dz => Found[2] - Nominal[2];
    public double Magnitude => Math.Sqrt(Dx * Dx + Dy * Dy + Dz * Dz);
}

/// <summary>
/// The nominal grid fitted to the found control points: the matched points, the lattice origin (node 0, 0, 0) and rotation, the DSV
/// centre, the markers left unmatched and the lattice index range of the matched points.
/// </summary>
public sealed record GridFit(IReadOnlyList<GridPoint> Points, double[] Origin, double[,] Rotation, double RotationDeg, double[] Centre,
    int Unmatched, (int I0, int I1, int J0, int J1, int K0, int K1) Range, int FitPoints);

/// <summary>
/// Matches found control points to a nominal grid of known spacing (B4.05). From the marker nearest the DSV centre the lattice is
/// grown outwards, inner points first: each neighbour is looked for one spacing on from its matched neighbour's found position (so a
/// smooth distortion that grows towards the edge is followed), within 0.35 of a spacing. The nominal grid (origin and rotation, a
/// rigid fit, Horn's quaternion method) is then fitted to the matched points within the fit radius of the centre, where the gradient
/// non-linearity is smallest, and the growth runs once more along the fitted axes. Each point's distortion is its found position minus
/// its nominal one. This is the usual practice for MR-simulation geometric QA (AAPM TG-284; the distortion is relative to the best
/// rigid placement of the central region, so a phantom set up a little off isocentre or turned does not read as distortion).
/// </summary>
internal static class GridLattice
{
    /// <summary>A neighbour is looked for within this fraction of the spacing of where it is expected.</summary>
    public const double MatchTolerance = 0.35;

    /// <summary>At least this many matched points are needed.</summary>
    public const int MinPoints = 8;

    /// <param name="markers">The found control points.</param>
    /// <param name="spacingMm">The phantom's nominal grid spacing.</param>
    /// <param name="isocentre">True: the DSV centre is the scanner isocentre (the patient frame's origin); false: the centre of the phantom's grid.</param>
    /// <param name="fitRadiusMm">Points within this of the centre place the nominal grid.</param>
    /// <param name="extentMm">The phantom's grid extent per axis (x, y, z), centred on the phantom; 0 on an axis: no limit.</param>
    public static GridFit Match(IReadOnlyList<GridMarker> markers, double spacingMm, bool isocentre, double fitRadiusMm, double[] extentMm)
    {
        ArgumentNullException.ThrowIfNull(markers);
        if (markers.Count < MinPoints) throw new PhantomAnalysisException($"Only {markers.Count} grid points were found: at least {MinPoints} are needed. Check the grid spacing and whether the markers are bright or dark.");
        var positions = markers.Select(m => m.Position).ToList();
        double[] start = isocentre ? [0, 0, 0] : Mean(positions);
        int seed = Nearest(positions, start);
        var rotation = Identity();
        var assigned = Grow(positions, spacingMm, seed, rotation);
        var (origin, rot, used) = Fit(assigned, positions, spacingMm, positions[seed], fitRadiusMm);
        // grow again along the fitted axes, then place the nominal grid around the DSV centre
        assigned = Grow(positions, spacingMm, seed, rot);
        var centre = Centre(assigned, origin, rot, spacingMm, isocentre);
        (origin, rot, used) = Fit(assigned, positions, spacingMm, centre, fitRadiusMm);
        centre = Centre(assigned, origin, rot, spacingMm, isocentre);

        var points = new List<GridPoint>();
        var (ri0, ri1, rj0, rj1, rk0, rk1) = IndexRange(assigned.Keys);
        double[] mid = Nominal(origin, rot, spacingMm, (ri0 + ri1) / 2.0, (rj0 + rj1) / 2.0, (rk0 + rk1) / 2.0);
        foreach (var ((i, j, k), m) in assigned)
        {
            var nominal = Nominal(origin, rot, spacingMm, i, j, k);
            if (Outside(nominal, mid, extentMm, spacingMm)) continue;
            points.Add(new GridPoint(i, j, k, positions[m], nominal, MrStack.Norm(MrStack.Sub(nominal, centre))));
        }
        if (points.Count < MinPoints) throw new PhantomAnalysisException($"Only {points.Count} grid points fit the phantom's grid: at least {MinPoints} are needed. Check the grid spacing and extent.");
        double angle = Math.Acos(Math.Clamp((rot[0, 0] + rot[1, 1] + rot[2, 2] - 1) / 2, -1, 1)) * 180 / Math.PI;
        var range = IndexRange(points.Select(p => (p.I, p.J, p.K)));
        return new GridFit(points.OrderBy(p => p.K).ThenBy(p => p.J).ThenBy(p => p.I).ToList(), origin, rot, angle, centre,
            markers.Count - points.Count, range, used);
    }

    /// <summary>Grows the lattice from <paramref name="seed"/>: lattice index → marker index.</summary>
    private static Dictionary<(int, int, int), int> Grow(List<double[]> positions, double s, int seed, double[,] rot)
    {
        var cells = new Dictionary<(int, int, int), List<int>>();
        for (int m = 0; m < positions.Count; m++)
        {
            var key = Cell(positions[m], s);
            if (!cells.TryGetValue(key, out var list)) cells[key] = list = [];
            list.Add(m);
        }
        var taken = new bool[positions.Count];
        var assigned = new Dictionary<(int, int, int), int> { [(0, 0, 0)] = seed };
        taken[seed] = true;
        var queue = new PriorityQueue<(int I, int J, int K), double>();
        queue.Enqueue((0, 0, 0), 0);
        (int, int, int)[] steps = [(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)];
        double tol = MatchTolerance * s;
        while (queue.TryDequeue(out var node, out _))
        {
            var from = positions[assigned[node]];
            foreach (var (di, dj, dk) in steps)
            {
                var next = (node.I + di, node.J + dj, node.K + dk);
                if (assigned.ContainsKey(next)) continue;
                double[] expected =
                [
                    from[0] + s * (rot[0, 0] * di + rot[0, 1] * dj + rot[0, 2] * dk),
                    from[1] + s * (rot[1, 0] * di + rot[1, 1] * dj + rot[1, 2] * dk),
                    from[2] + s * (rot[2, 0] * di + rot[2, 1] * dj + rot[2, 2] * dk),
                ];
                int best = -1;
                double bestDistance = tol;
                var (cx, cy, cz) = Cell(expected, s);
                for (int x = cx - 1; x <= cx + 1; x++)
                    for (int y = cy - 1; y <= cy + 1; y++)
                        for (int z = cz - 1; z <= cz + 1; z++)
                        {
                            if (!cells.TryGetValue((x, y, z), out var list)) continue;
                            foreach (int m in list)
                            {
                                if (taken[m]) continue;
                                double d = MrStack.Norm(MrStack.Sub(positions[m], expected));
                                if (d < bestDistance) (best, bestDistance) = (m, d);
                            }
                        }
                if (best < 0) continue;
                taken[best] = true;
                assigned[next] = best;
                queue.Enqueue(next, Math.Sqrt((double)next.Item1 * next.Item1 + (double)next.Item2 * next.Item2 + (double)next.Item3 * next.Item3));
            }
        }
        return assigned;
    }

    /// <summary>
    /// The rigid placement of the nominal grid: the points within <paramref name="radius"/> of <paramref name="around"/> (at least 8, else
    /// the nearest 8), their lattice offsets s·(i, j, k) rotated and moved onto the found positions in the least-squares sense.
    /// </summary>
    private static (double[] Origin, double[,] Rotation, int Used) Fit(Dictionary<(int, int, int), int> assigned, List<double[]> positions, double s,
        double[] around, double radius)
    {
        var pairs = assigned.Select(a => (Lattice: new[] { s * a.Key.Item1, s * a.Key.Item2, s * a.Key.Item3 }, Found: positions[a.Value])).ToList();
        var inner = pairs.Where(p => MrStack.Norm(MrStack.Sub(p.Found, around)) <= radius).ToList();
        if (inner.Count < MinPoints) inner = pairs.OrderBy(p => MrStack.Norm(MrStack.Sub(p.Found, around))).Take(MinPoints).ToList();
        var a = Mean(inner.Select(p => p.Lattice).ToList());
        var b = Mean(inner.Select(p => p.Found).ToList());
        var h = new double[3, 3];
        foreach (var (lattice, found) in inner)
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 3; c++) h[r, c] += (lattice[r] - a[r]) * (found[c] - b[c]);
        var rot = HornRotation(h);
        // origin: b = origin + R·a
        double[] origin = [b[0] - Row(rot, 0, a), b[1] - Row(rot, 1, a), b[2] - Row(rot, 2, a)];
        return (origin, rot, inner.Count);
    }

    /// <summary>The DSV centre: the isocentre, or the nominal position of the middle of the matched lattice.</summary>
    private static double[] Centre(Dictionary<(int, int, int), int> assigned, double[] origin, double[,] rot, double s, bool isocentre)
    {
        if (isocentre) return [0, 0, 0];
        var (i0, i1, j0, j1, k0, k1) = IndexRange(assigned.Keys);
        return Nominal(origin, rot, s, (i0 + i1) / 2.0, (j0 + j1) / 2.0, (k0 + k1) / 2.0);
    }

    /// <summary>A node outside the phantom's extent (centred on the middle of the matched lattice, half a spacing of slack).</summary>
    private static bool Outside(double[] nominal, double[] mid, double[] extent, double s)
    {
        for (int a = 0; a < 3; a++)
            if (extent[a] > 0 && Math.Abs(nominal[a] - mid[a]) > extent[a] / 2 + s / 2) return true;
        return false;
    }

    internal static double[] Nominal(double[] origin, double[,] rot, double s, double i, double j, double k) =>
    [
        origin[0] + s * (rot[0, 0] * i + rot[0, 1] * j + rot[0, 2] * k),
        origin[1] + s * (rot[1, 0] * i + rot[1, 1] * j + rot[1, 2] * k),
        origin[2] + s * (rot[2, 0] * i + rot[2, 1] * j + rot[2, 2] * k),
    ];

    private static (int, int, int, int, int, int) IndexRange(IEnumerable<(int I, int J, int K)> keys)
    {
        int i0 = int.MaxValue, i1 = int.MinValue, j0 = int.MaxValue, j1 = int.MinValue, k0 = int.MaxValue, k1 = int.MinValue;
        foreach (var (i, j, k) in keys)
        {
            i0 = Math.Min(i0, i); i1 = Math.Max(i1, i); j0 = Math.Min(j0, j); j1 = Math.Max(j1, j); k0 = Math.Min(k0, k); k1 = Math.Max(k1, k);
        }
        return (i0, i1, j0, j1, k0, k1);
    }

    private static (int, int, int) Cell(double[] p, double s) => ((int)Math.Floor(p[0] / s), (int)Math.Floor(p[1] / s), (int)Math.Floor(p[2] / s));

    private static int Nearest(List<double[]> positions, double[] to)
    {
        int best = 0;
        double bestD = double.MaxValue;
        for (int m = 0; m < positions.Count; m++)
        {
            double d = MrStack.Norm(MrStack.Sub(positions[m], to));
            if (d < bestD) (best, bestD) = (m, d);
        }
        return best;
    }

    private static double[] Mean(IReadOnlyList<double[]> points)
    {
        double[] m = [0, 0, 0];
        foreach (var p in points)
            for (int a = 0; a < 3; a++) m[a] += p[a] / points.Count;
        return m;
    }

    private static double Row(double[,] r, int row, double[] v) => r[row, 0] * v[0] + r[row, 1] * v[1] + r[row, 2] * v[2];

    private static double[,] Identity() => new double[,] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };

    /// <summary>
    /// The rotation R that best maps centred points a onto centred points b (b ≈ R·a), from their cross-covariance
    /// H = Σ a·bᵀ by Horn's unit-quaternion method (J. Opt. Soc. Am. A 4, 629, 1987): the eigenvector of the largest eigenvalue of the
    /// symmetric 4 × 4 matrix built from H.
    /// </summary>
    internal static double[,] HornRotation(double[,] h)
    {
        double sxx = h[0, 0], sxy = h[0, 1], sxz = h[0, 2], syx = h[1, 0], syy = h[1, 1], syz = h[1, 2], szx = h[2, 0], szy = h[2, 1], szz = h[2, 2];
        var n = new double[,]
        {
            { sxx + syy + szz, syz - szy, szx - sxz, sxy - syx },
            { syz - szy, sxx - syy - szz, sxy + syx, szx + sxz },
            { szx - sxz, sxy + syx, -sxx + syy - szz, syz + szy },
            { sxy - syx, szx + sxz, syz + szy, -sxx - syy + szz },
        };
        var (values, vectors) = Jacobi(n);
        int top = 0;
        for (int i = 1; i < 4; i++) if (values[i] > values[top]) top = i;
        double q0 = vectors[0, top], qx = vectors[1, top], qy = vectors[2, top], qz = vectors[3, top];
        double norm = Math.Sqrt(q0 * q0 + qx * qx + qy * qy + qz * qz);
        if (!(norm > 0)) return Identity();
        q0 /= norm; qx /= norm; qy /= norm; qz /= norm;
        return new double[,]
        {
            { q0 * q0 + qx * qx - qy * qy - qz * qz, 2 * (qx * qy - q0 * qz), 2 * (qx * qz + q0 * qy) },
            { 2 * (qy * qx + q0 * qz), q0 * q0 - qx * qx + qy * qy - qz * qz, 2 * (qy * qz - q0 * qx) },
            { 2 * (qz * qx - q0 * qy), 2 * (qz * qy + q0 * qx), q0 * q0 - qx * qx - qy * qy + qz * qz },
        };
    }

    /// <summary>Eigenvalues and eigenvectors (columns) of a small symmetric matrix by cyclic Jacobi rotations.</summary>
    internal static (double[] Values, double[,] Vectors) Jacobi(double[,] input)
    {
        int n = input.GetLength(0);
        var a = (double[,])input.Clone();
        var v = new double[n, n];
        for (int i = 0; i < n; i++) v[i, i] = 1;
        for (int sweep = 0; sweep < 100; sweep++)
        {
            double off = 0;
            for (int p = 0; p < n; p++)
                for (int q = p + 1; q < n; q++) off += a[p, q] * a[p, q];
            if (off < 1e-30) break;
            for (int p = 0; p < n; p++)
                for (int q = p + 1; q < n; q++)
                {
                    if (Math.Abs(a[p, q]) < 1e-300) continue;
                    double theta = (a[q, q] - a[p, p]) / (2 * a[p, q]);
                    double t = Math.Sign(theta) / (Math.Abs(theta) + Math.Sqrt(theta * theta + 1));
                    if (theta == 0) t = 1;
                    double c = 1 / Math.Sqrt(t * t + 1), s = t * c;
                    for (int k = 0; k < n; k++)
                    {
                        double akp = a[k, p], akq = a[k, q];
                        a[k, p] = c * akp - s * akq;
                        a[k, q] = s * akp + c * akq;
                    }
                    for (int k = 0; k < n; k++)
                    {
                        double apk = a[p, k], aqk = a[q, k];
                        a[p, k] = c * apk - s * aqk;
                        a[q, k] = s * apk + c * aqk;
                    }
                    for (int k = 0; k < n; k++)
                    {
                        double vkp = v[k, p], vkq = v[k, q];
                        v[k, p] = c * vkp - s * vkq;
                        v[k, q] = s * vkp + c * vkq;
                    }
                }
        }
        var values = new double[n];
        for (int i = 0; i < n; i++) values[i] = a[i, i];
        return (values, v);
    }
}
