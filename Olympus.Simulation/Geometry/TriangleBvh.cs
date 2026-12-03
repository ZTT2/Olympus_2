namespace Olympus.Simulation.Geometry;

/// <summary>One crossing of a ray with a closed mesh: distance along the ray, and whether the ray enters (true) or leaves there.</summary>
public readonly record struct MeshHit(double T, bool Entering);

/// <summary>One piece of a mesh cross-section: the cut through one triangle, with that triangle's outward normal (not unit).</summary>
public readonly record struct SectionSegment(Vec3 A, Vec3 B, Vec3 Outward);

/// <summary>
/// A bounding-volume hierarchy over the triangles of one closed, outward-wound mesh (binned surface-area heuristic, at most
/// <see cref="LeafSize"/> triangles per leaf). Immutable after building, so one instance serves every placement and every thread.
/// </summary>
public sealed class TriangleBvh
{
    /// <summary>Most triangles in a leaf.</summary>
    public const int LeafSize = 4;

    private const int Bins = 12;

    private readonly float[] _v;          // vertex xyz
    private readonly int[] _t;            // triangle vertex indices, reordered so each leaf's triangles are contiguous
    private readonly float[] _box;        // per node: min xyz, max xyz
    private readonly int[] _first;        // per node: right child (inner; the left child is node + 1) or first triangle (leaf)
    private readonly int[] _count;        // per node: 0 for an inner node, else the number of triangles

    private TriangleBvh(float[] v, int[] t, float[] box, int[] first, int[] count)
    {
        _v = v;
        _t = t;
        _box = box;
        _first = first;
        _count = count;
    }

    /// <summary>Number of triangles.</summary>
    public int TriangleCount => _t.Length / 3;

    /// <summary>Local-frame bounds of the mesh (empty when it has no triangles).</summary>
    public Box3 Bounds => _count.Length == 0 ? Box3.Empty
        : new Box3(new Vec3(_box[0], _box[1], _box[2]), new Vec3(_box[3], _box[4], _box[5]));

    /// <summary>Builds the hierarchy of a mesh given as xyz vertex coordinates and counter-clockwise (seen from outside) triangles.</summary>
    public static TriangleBvh Build(float[] vertices, int[] triangles)
    {
        ArgumentNullException.ThrowIfNull(vertices);
        ArgumentNullException.ThrowIfNull(triangles);
        if (vertices.Length % 3 != 0 || triangles.Length % 3 != 0)
            throw new ArgumentException("Vertices and triangles come in threes.");
        int n = triangles.Length / 3;
        var order = new int[n];
        var centroid = new float[3 * n];
        var tmin = new float[3 * n];
        var tmax = new float[3 * n];
        for (int i = 0; i < n; i++)
        {
            order[i] = i;
            for (int a = 0; a < 3; a++)
            {
                float p = vertices[3 * triangles[3 * i] + a], q = vertices[3 * triangles[3 * i + 1] + a], r = vertices[3 * triangles[3 * i + 2] + a];
                tmin[3 * i + a] = Math.Min(p, Math.Min(q, r));
                tmax[3 * i + a] = Math.Max(p, Math.Max(q, r));
                centroid[3 * i + a] = (tmin[3 * i + a] + tmax[3 * i + a]) * 0.5f;
            }
        }
        var box = new List<float>();
        var first = new List<int>();
        var count = new List<int>();
        if (n > 0) BuildNode(0, n, order, centroid, tmin, tmax, box, first, count);
        var t = new int[triangles.Length];
        for (int i = 0; i < n; i++)
            for (int k = 0; k < 3; k++) t[3 * i + k] = triangles[3 * order[i] + k];
        return new TriangleBvh((float[])vertices.Clone(), t, box.ToArray(), first.ToArray(), count.ToArray());
    }

    private static int BuildNode(int lo, int hi, int[] order, float[] c, float[] tmin, float[] tmax, List<float> box, List<int> first, List<int> count)
    {
        int node = first.Count;
        first.Add(0);
        count.Add(0);
        float[] b = [float.MaxValue, float.MaxValue, float.MaxValue, float.MinValue, float.MinValue, float.MinValue];
        float[] cb = [float.MaxValue, float.MaxValue, float.MaxValue, float.MinValue, float.MinValue, float.MinValue];
        for (int i = lo; i < hi; i++)
            for (int a = 0; a < 3; a++)
            {
                int k = 3 * order[i] + a;
                b[a] = Math.Min(b[a], tmin[k]);
                b[a + 3] = Math.Max(b[a + 3], tmax[k]);
                cb[a] = Math.Min(cb[a], c[k]);
                cb[a + 3] = Math.Max(cb[a + 3], c[k]);
            }
        box.AddRange(b);
        int n = hi - lo;
        int split = n > LeafSize ? SahSplit(lo, hi, order, c, tmin, tmax, cb, b) : -1;
        if (split < 0)
        {
            first[node] = lo;
            count[node] = n;
            return node;
        }
        BuildNode(lo, split, order, c, tmin, tmax, box, first, count);          // left child: node + 1 (depth-first numbering)
        first[node] = BuildNode(split, hi, order, c, tmin, tmax, box, first, count);
        return node;
    }

    /// <summary>Partitions [lo, hi) at the cheapest binned SAH plane and returns the split index; −1 when a leaf is cheaper.</summary>
    private static int SahSplit(int lo, int hi, int[] order, float[] c, float[] tmin, float[] tmax, float[] cb, float[] nodeBox)
    {
        double bestCost = double.MaxValue;
        int bestAxis = -1, bestBin = -1;
        Span<int> cnt = stackalloc int[Bins];
        Span<float> bb = stackalloc float[Bins * 6];
        for (int axis = 0; axis < 3; axis++)
        {
            float extent = cb[axis + 3] - cb[axis];
            if (!(extent > 0)) continue;
            cnt.Clear();
            for (int i = 0; i < Bins; i++)
            {
                bb[6 * i] = bb[6 * i + 1] = bb[6 * i + 2] = float.MaxValue;
                bb[6 * i + 3] = bb[6 * i + 4] = bb[6 * i + 5] = float.MinValue;
            }
            for (int i = lo; i < hi; i++)
            {
                int t = order[i];
                int bin = Math.Min(Bins - 1, (int)((c[3 * t + axis] - cb[axis]) / extent * Bins));
                cnt[bin]++;
                for (int a = 0; a < 3; a++)
                {
                    bb[6 * bin + a] = Math.Min(bb[6 * bin + a], tmin[3 * t + a]);
                    bb[6 * bin + 3 + a] = Math.Max(bb[6 * bin + 3 + a], tmax[3 * t + a]);
                }
            }
            for (int s = 1; s < Bins; s++)
            {
                double cost = SideCost(bb, cnt, 0, s) + SideCost(bb, cnt, s, Bins);
                if (cost < bestCost) { bestCost = cost; bestAxis = axis; bestBin = s; }
            }
        }
        if (bestAxis < 0 || bestCost >= (hi - lo) * NodeArea(nodeBox)) // no plane beats a leaf
            return hi - lo <= 4 * LeafSize ? -1 : Median(lo, hi, order, c, cb);
        float ext = cb[bestAxis + 3] - cb[bestAxis];
        int mid = lo;
        for (int i = lo; i < hi; i++)
        {
            int bin = Math.Min(Bins - 1, (int)((c[3 * order[i] + bestAxis] - cb[bestAxis]) / ext * Bins));
            if (bin < bestBin) (order[i], order[mid]) = (order[mid], order[i]);
            if (bin < bestBin) mid++;
        }
        return mid == lo || mid == hi ? Median(lo, hi, order, c, cb) : mid;
    }

    private static int Median(int lo, int hi, int[] order, float[] c, float[] cb)
    {
        int axis = 0;
        for (int a = 1; a < 3; a++) if (cb[a + 3] - cb[a] > cb[axis + 3] - cb[axis]) axis = a;
        if (!(cb[axis + 3] - cb[axis] > 0)) return hi - lo > 64 ? (lo + hi) / 2 : -1; // all centroids coincide
        Array.Sort(order, lo, hi - lo, Comparer<int>.Create((x, y) => c[3 * x + axis].CompareTo(c[3 * y + axis])));
        return (lo + hi) / 2;
    }

    private static double SideCost(ReadOnlySpan<float> bb, ReadOnlySpan<int> cnt, int from, int to)
    {
        int n = 0;
        float x0 = float.MaxValue, y0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue, z1 = float.MinValue;
        for (int i = from; i < to; i++)
        {
            if (cnt[i] == 0) continue;
            n += cnt[i];
            x0 = Math.Min(x0, bb[6 * i]); y0 = Math.Min(y0, bb[6 * i + 1]); z0 = Math.Min(z0, bb[6 * i + 2]);
            x1 = Math.Max(x1, bb[6 * i + 3]); y1 = Math.Max(y1, bb[6 * i + 4]); z1 = Math.Max(z1, bb[6 * i + 5]);
        }
        if (n == 0) return 0;
        double dx = x1 - x0, dy = y1 - y0, dz = z1 - z0;
        return n * (dx * dy + dy * dz + dz * dx);
    }

    private static double NodeArea(float[] b)
    {
        double dx = b[3] - b[0], dy = b[4] - b[1], dz = b[5] - b[2];
        return dx * dy + dy * dz + dz * dx;
    }

    /// <summary>
    /// Appends every crossing of the ray's whole line (t may be negative) with the mesh to <paramref name="hits"/>, unsorted. A ray
    /// through a shared edge or vertex may report it once per triangle; <see cref="MeshSolid"/> resolves that by counting.
    /// </summary>
    public void Intersect(in Ray ray, List<MeshHit> hits)
    {
        if (_count.Length == 0) return;
        double ox = ray.Origin.X, oy = ray.Origin.Y, oz = ray.Origin.Z;
        double dx = ray.Direction.X, dy = ray.Direction.Y, dz = ray.Direction.Z;
        double ix = 1.0 / dx, iy = 1.0 / dy, iz = 1.0 / dz;
        Span<int> stack = stackalloc int[64];
        int sp = 0;
        stack[sp++] = 0;
        while (sp > 0)
        {
            int node = stack[--sp];
            if (!LineHitsBox(node, ox, oy, oz, ix, iy, iz)) continue;
            int count = _count[node];
            if (count == 0)
            {
                if (sp + 2 > stack.Length) throw new InvalidOperationException("Mesh hierarchy too deep.");
                stack[sp++] = _first[node];
                stack[sp++] = node + 1;
                continue;
            }
            for (int k = _first[node], end = k + count; k < end; k++)
                HitTriangle(k, ox, oy, oz, dx, dy, dz, hits);
        }
    }

    /// <summary>
    /// The cross-section of the mesh by the plane n·p = <paramref name="offset"/> (local frame, <paramref name="normal"/> unit), as
    /// segments with their outward triangle normals. A vertex on the plane counts as above it (n·p ≥ offset), so a closed mesh gives
    /// closed outlines with no doubled or missing pieces; each crossing point is interpolated from the edge's lower-index vertex, so
    /// the two triangles sharing an edge put it at exactly the same place.
    /// </summary>
    public void Section(Vec3 normal, double offset, List<SectionSegment> into)
    {
        if (_count.Length == 0) return;
        Span<int> stack = stackalloc int[64];
        int sp = 0;
        stack[sp++] = 0;
        while (sp > 0)
        {
            int node = stack[--sp];
            if (!PlaneMeetsBox(node, normal, offset)) continue;
            int count = _count[node];
            if (count == 0)
            {
                if (sp + 2 > stack.Length) throw new InvalidOperationException("Mesh hierarchy too deep.");
                stack[sp++] = _first[node];
                stack[sp++] = node + 1;
                continue;
            }
            for (int k = _first[node], end = k + count; k < end; k++)
                SectionTriangle(k, normal, offset, into);
        }
    }

    private bool PlaneMeetsBox(int node, Vec3 n, double offset)
    {
        int b = 6 * node;
        double centre = n.X * (_box[b] + _box[b + 3]) * 0.5 + n.Y * (_box[b + 1] + _box[b + 4]) * 0.5 + n.Z * (_box[b + 2] + _box[b + 5]) * 0.5;
        double reach = Math.Abs(n.X) * (_box[b + 3] - _box[b]) * 0.5 + Math.Abs(n.Y) * (_box[b + 4] - _box[b + 1]) * 0.5
                     + Math.Abs(n.Z) * (_box[b + 5] - _box[b + 2]) * 0.5;
        return Math.Abs(centre - offset) <= reach;
    }

    private void SectionTriangle(int k, Vec3 n, double offset, List<SectionSegment> into)
    {
        Span<int> idx = stackalloc int[3];
        idx[0] = _t[3 * k]; idx[1] = _t[3 * k + 1]; idx[2] = _t[3 * k + 2];
        Span<double> d = stackalloc double[3];
        int above = 0;
        for (int i = 0; i < 3; i++)
        {
            int v = 3 * idx[i];
            d[i] = n.X * _v[v] + n.Y * _v[v + 1] + n.Z * _v[v + 2] - offset;
            if (d[i] >= 0) above++;
        }
        if (above is 0 or 3) return;
        Span<Vec3> cut = stackalloc Vec3[2];
        int m = 0;
        for (int i = 0; i < 3; i++)
        {
            int j = (i + 1) % 3;
            if ((d[i] >= 0) == (d[j] >= 0)) continue;
            // From the lower-index vertex, so the neighbour sharing this edge computes the identical point.
            (int a, int b, double da, double db) = idx[i] < idx[j] ? (idx[i], idx[j], d[i], d[j]) : (idx[j], idx[i], d[j], d[i]);
            double f = da / (da - db);
            int va = 3 * a, vb = 3 * b;
            cut[m++] = new Vec3(_v[va] + f * (_v[vb] - _v[va]), _v[va + 1] + f * (_v[vb + 1] - _v[va + 1]), _v[va + 2] + f * (_v[vb + 2] - _v[va + 2]));
        }
        int p0 = 3 * idx[0], p1 = 3 * idx[1], p2 = 3 * idx[2];
        var e1 = new Vec3(_v[p1] - _v[p0], _v[p1 + 1] - _v[p0 + 1], _v[p1 + 2] - _v[p0 + 2]);
        var e2 = new Vec3(_v[p2] - _v[p0], _v[p2 + 1] - _v[p0 + 1], _v[p2 + 2] - _v[p0 + 2]);
        Vec3 outward = e1.Cross(e2);
        into.Add(new SectionSegment(cut[0], cut[1], outward));
    }

    private bool LineHitsBox(int node, double ox, double oy, double oz, double ix, double iy, double iz)
    {
        int b = 6 * node;
        double t1 = (_box[b] - ox) * ix, t2 = (_box[b + 3] - ox) * ix;
        double tmin = Math.Min(t1, t2), tmax = Math.Max(t1, t2);
        t1 = (_box[b + 1] - oy) * iy; t2 = (_box[b + 4] - oy) * iy;
        tmin = Math.Max(tmin, Math.Min(t1, t2)); tmax = Math.Min(tmax, Math.Max(t1, t2));
        t1 = (_box[b + 2] - oz) * iz; t2 = (_box[b + 5] - oz) * iz;
        tmin = Math.Max(tmin, Math.Min(t1, t2)); tmax = Math.Min(tmax, Math.Max(t1, t2));
        return tmax >= tmin || double.IsNaN(tmin) || double.IsNaN(tmax); // NaN: the ray lies in a slab plane; test the triangles
    }

    private void HitTriangle(int k, double ox, double oy, double oz, double dx, double dy, double dz, List<MeshHit> hits)
    {
        int a = 3 * _t[3 * k], b = 3 * _t[3 * k + 1], c = 3 * _t[3 * k + 2];
        double ax = _v[a], ay = _v[a + 1], az = _v[a + 2];
        double e1x = _v[b] - ax, e1y = _v[b + 1] - ay, e1z = _v[b + 2] - az;
        double e2x = _v[c] - ax, e2y = _v[c + 1] - ay, e2z = _v[c + 2] - az;
        // Möller–Trumbore, both faces, in double precision.
        double px = dy * e2z - dz * e2y, py = dz * e2x - dx * e2z, pz = dx * e2y - dy * e2x;
        double det = e1x * px + e1y * py + e1z * pz;
        if (Math.Abs(det) < 1e-12) return;
        double inv = 1.0 / det;
        double sx = ox - ax, sy = oy - ay, sz = oz - az;
        double u = (sx * px + sy * py + sz * pz) * inv;
        if (u < 0.0 || u > 1.0) return;
        double qx = sy * e1z - sz * e1y, qy = sz * e1x - sx * e1z, qz = sx * e1y - sy * e1x;
        double v = (dx * qx + dy * qy + dz * qz) * inv;
        if (v < 0.0 || u + v > 1.0) return;
        double t = (e2x * qx + e2y * qy + e2z * qz) * inv;
        // det = (d × e2)·e1 = −d·(e1 × e2): positive when the ray runs against the outward normal, i.e. enters.
        hits.Add(new MeshHit(t, det > 0));
    }
}
