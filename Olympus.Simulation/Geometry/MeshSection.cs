namespace Olympus.Simulation.Geometry;

/// <summary>A solid that can hand the projector a cheaper stand-in for rays lying in one axial plane (D161).</summary>
public interface IAxialSectionable
{
    /// <summary>
    /// A solid that gives the same intervals as this one for every ray lying in the plane z = <paramref name="zMm"/> (world frame), or
    /// null when the plane misses the solid. Not valid for any other ray.
    /// </summary>
    ISolid? SectionAtZ(double zMm);
}

/// <summary>
/// The outline of a closed mesh in one axial plane, for rays lying in that plane (the CT projector has no cone angle, so a detector
/// row's rays all do). A ray in the plane crosses the mesh exactly where it crosses the outline, so the intervals equal the mesh's,
/// but only a few hundred 2-D segments are tested instead of a 3-D triangle hierarchy. Segments are half-open (end point excluded)
/// and run head to tail around each outline, so a ray through a joint counts it once. Built per detector row and thrown away.
/// </summary>
public sealed class MeshSection : ISolid
{
    private const int LeafSize = 4;
    private const double HalfThicknessMm = 1e-3;

    // Per segment: x0, y0, x1, y1 (head to tail), outward normal nx, ny.
    private readonly double[] _seg;
    // Per node: min x, min y, max x, max y; children / leaves as in TriangleBvh (left = node + 1).
    private readonly double[] _box;
    private readonly int[] _first;
    private readonly int[] _count;
    private readonly double _z;

    [ThreadStatic] private static List<MeshHit>? _hits;

    private MeshSection(double[] seg, double[] box, int[] first, int[] count, double z, Box3 bounds)
    {
        _seg = seg; _box = box; _first = first; _count = count; _z = z;
        Bounds = bounds;
    }

    /// <summary>The number of segments in the outline.</summary>
    public int SegmentCount => _seg.Length / 6;

    /// <inheritdoc />
    public Box3 Bounds { get; }

    /// <summary>
    /// The section of <paramref name="bvh"/> (placed by <paramref name="place"/>) by the world plane z = <paramref name="zMm"/>; null
    /// when the plane misses it. The placement must be orthogonal (rotation, mirror and translation).
    /// </summary>
    internal static MeshSection? Build(TriangleBvh bvh, Placement place, double zMm)
    {
        ArgumentNullException.ThrowIfNull(bvh);
        Transform3 toWorld = place.LocalToWorld;
        Transform3 toLocal = toWorld.Inverse();
        // World plane z = zMm in the local frame: normal R^T e_z, offset n·(local point of the plane).
        Vec3 n = toLocal.TransformVector(new Vec3(0, 0, 1)).Normalized();
        double offset = n.Dot(toLocal.TransformPoint(new Vec3(0, 0, zMm)));
        var cuts = new List<SectionSegment>();
        bvh.Section(n, offset, cuts);
        if (cuts.Count == 0) return null;

        var seg = new double[6 * cuts.Count];
        double minX = double.PositiveInfinity, minY = double.PositiveInfinity, maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
        for (int i = 0; i < cuts.Count; i++)
        {
            Vec3 a = toWorld.TransformPoint(cuts[i].A), b = toWorld.TransformPoint(cuts[i].B);
            Vec3 o = toWorld.TransformVector(cuts[i].Outward); // orthogonal: an outward normal stays outward, mirror or not
            // Head to tail around the outline: the outward normal on the right of the direction of travel.
            if ((b.X - a.X) * o.Y - (b.Y - a.Y) * o.X > 0) (a, b) = (b, a);
            int s = 6 * i;
            seg[s] = a.X; seg[s + 1] = a.Y; seg[s + 2] = b.X; seg[s + 3] = b.Y; seg[s + 4] = o.X; seg[s + 5] = o.Y;
            minX = Math.Min(minX, Math.Min(a.X, b.X)); maxX = Math.Max(maxX, Math.Max(a.X, b.X));
            minY = Math.Min(minY, Math.Min(a.Y, b.Y)); maxY = Math.Max(maxY, Math.Max(a.Y, b.Y));
        }
        var bounds = new Box3(new Vec3(minX, minY, zMm - HalfThicknessMm), new Vec3(maxX, maxY, zMm + HalfThicknessMm));
        return Hierarchy(seg, zMm, bounds);
    }

    private static MeshSection Hierarchy(double[] seg, double z, Box3 bounds)
    {
        int n = seg.Length / 6;
        int[] order = Enumerable.Range(0, n).ToArray();
        var cx = new double[n];
        var cy = new double[n];
        for (int i = 0; i < n; i++) { cx[i] = (seg[6 * i] + seg[6 * i + 2]) * 0.5; cy[i] = (seg[6 * i + 1] + seg[6 * i + 3]) * 0.5; }
        var box = new List<double>();
        var first = new List<int>();
        var count = new List<int>();
        void Node(int lo, int hi)
        {
            int node = count.Count;
            double x0 = double.PositiveInfinity, y0 = double.PositiveInfinity, x1 = double.NegativeInfinity, y1 = double.NegativeInfinity;
            for (int k = lo; k < hi; k++)
            {
                int s = 6 * order[k];
                x0 = Math.Min(x0, Math.Min(seg[s], seg[s + 2])); x1 = Math.Max(x1, Math.Max(seg[s], seg[s + 2]));
                y0 = Math.Min(y0, Math.Min(seg[s + 1], seg[s + 3])); y1 = Math.Max(y1, Math.Max(seg[s + 1], seg[s + 3]));
            }
            box.AddRange([x0, y0, x1, y1]);
            first.Add(lo);
            count.Add(hi - lo);
            if (hi - lo <= LeafSize) return;
            double[] key = x1 - x0 >= y1 - y0 ? cx : cy;
            Array.Sort(order, lo, hi - lo, Comparer<int>.Create((a, b) => key[a].CompareTo(key[b])));
            int mid = (lo + hi) / 2;
            count[node] = 0;
            Node(lo, mid);
            first[node] = count.Count;
            Node(mid, hi);
        }
        Node(0, n);
        // Reorder the segments so each leaf's are contiguous (first[] of a leaf indexes into the reordered array).
        var sorted = new double[seg.Length];
        for (int k = 0; k < n; k++) Array.Copy(seg, 6 * order[k], sorted, 6 * k, 6);
        return new MeshSection(sorted, box.ToArray(), first.ToArray(), count.ToArray(), z, bounds);
    }

    /// <inheritdoc />
    public bool Contains(Vec3 p)
    {
        if (Math.Abs(p.Z - _z) > HalfThicknessMm) return false;
        List<MeshHit> hits = Scratch();
        Crossings(p.X, p.Y, 1.0, 0.0012345, hits);
        int net = 0;
        foreach (MeshHit h in hits)
            if (h.T > 0) net += h.Entering ? -1 : 1;
        return net > 0;
    }

    /// <inheritdoc />
    public void Intersect(in Ray ray, List<Interval> into)
    {
        List<MeshHit> hits = Scratch();
        Crossings(ray.Origin.X, ray.Origin.Y, ray.Direction.X, ray.Direction.Y, hits);
        if (hits.Count < 2) return;
        hits.Sort(static (a, b) => a.T.CompareTo(b.T));
        int depth = 0;
        double start = 0;
        foreach (MeshHit h in hits)
        {
            if (h.Entering)
            {
                if (depth++ == 0) start = h.T;
            }
            else if (depth > 0 && --depth == 0 && h.T > start)
            {
                into.Add(new Interval(start, h.T));
            }
        }
    }

    /// <summary>Every crossing of the line (o + t d, 2-D) with the outline, any t.</summary>
    private void Crossings(double ox, double oy, double dx, double dy, List<MeshHit> hits)
    {
        Span<int> stack = stackalloc int[64];
        int sp = 0;
        stack[sp++] = 0;
        while (sp > 0)
        {
            int node = stack[--sp];
            if (!LineMeetsBox(node, ox, oy, dx, dy)) continue;
            int count = _count[node];
            if (count == 0)
            {
                if (sp + 2 > stack.Length) throw new InvalidOperationException("Section hierarchy too deep.");
                stack[sp++] = _first[node];
                stack[sp++] = node + 1;
                continue;
            }
            for (int k = _first[node], end = k + count; k < end; k++)
            {
                int s = 6 * k;
                double ex = _seg[s + 2] - _seg[s], ey = _seg[s + 3] - _seg[s + 1];
                double den = dx * ey - dy * ex;           // cross(d, e)
                if (Math.Abs(den) < 1e-15) continue;      // parallel: grazing, measure zero
                double wx = _seg[s] - ox, wy = _seg[s + 1] - oy;
                double u = (wx * dy - wy * dx) / den;     // position along the segment (half-open)
                if (u < 0.0 || u >= 1.0) continue;
                double t = (wx * ey - wy * ex) / den;     // position along the line
                hits.Add(new MeshHit(t, dx * _seg[s + 4] + dy * _seg[s + 5] < 0));
            }
        }
    }

    private bool LineMeetsBox(int node, double ox, double oy, double dx, double dy)
    {
        // The infinite line meets the box when the box corners are not all on one side of it.
        int b = 4 * node;
        double s0 = dx * (_box[b + 1] - oy) - dy * (_box[b] - ox);
        double s1 = dx * (_box[b + 1] - oy) - dy * (_box[b + 2] - ox);
        double s2 = dx * (_box[b + 3] - oy) - dy * (_box[b] - ox);
        double s3 = dx * (_box[b + 3] - oy) - dy * (_box[b + 2] - ox);
        return !((s0 > 0 && s1 > 0 && s2 > 0 && s3 > 0) || (s0 < 0 && s1 < 0 && s2 < 0 && s3 < 0));
    }

    private static List<MeshHit> Scratch()
    {
        List<MeshHit> hits = _hits ??= new List<MeshHit>(32);
        hits.Clear();
        return hits;
    }
}
