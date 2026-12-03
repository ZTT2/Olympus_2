using Olympus.Simulation.Compute;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Physics.Radiography;

/// <summary>
/// Traces every pixel ray of a planar radiograph (source to pixel centre) through a compiled phantom and hands the per-material
/// density-weighted chord lengths to a callback. Overlaps are resolved as in the CT projector (D161): regions are visited in winning
/// order and each keeps only the part of its intervals not already covered. To keep the cost per ray down, each region's bounding box is
/// projected onto the panel once and the panel is cut into square tiles; a pixel only tests the regions whose shadow covers its tile.
/// </summary>
public sealed class RadiographTracer : IRadiographTracer
{
    /// <summary>Edge of a culling tile, pixels.</summary>
    public const int TilePixels = 32;

    private readonly TracedRegion[] _regions;
    private readonly string[] _materialKeys;

    /// <summary>A tracer for <paramref name="phantom"/> (already placed in the scanner frame).</summary>
    public RadiographTracer(CompiledPhantom phantom)
    {
        ArgumentNullException.ThrowIfNull(phantom);
        var keys = new List<string>();
        int IndexOf(string key)
        {
            int i = keys.IndexOf(key);
            if (i >= 0) return i;
            keys.Add(key);
            return keys.Count - 1;
        }
        _regions = phantom.ByPriority.Select(r =>
        {
            RasterLabel label = phantom.Labels[r.Label];
            return new TracedRegion(r.Solid, r.Bounds, IndexOf(label.MaterialKey), label.DensityScale);
        }).ToArray();
        _materialKeys = keys.ToArray();
        WorldMaterialKey = phantom.Labels[0].MaterialKey;
    }

    /// <summary>The materials met, in the index order of the callback's spans (the world material is not among them).</summary>
    public IReadOnlyList<string> MaterialKeys => _materialKeys;

    /// <summary>The world material (between the regions).</summary>
    public string WorldMaterialKey { get; }

    /// <summary>
    /// Called once per pixel, possibly from several threads at once: the pixel index (row · columns + column), the path length from
    /// source to pixel (mm), the length inside regions (mm), and per material (in <see cref="MaterialKeys"/> order) the plain and the
    /// density-weighted chord lengths (mm). The spans are only valid during the call.
    /// </summary>
    public delegate void PixelSink(int pixel, double pathMm, double coveredMm, ReadOnlySpan<double> lengthMm, ReadOnlySpan<double> weightedMm);

    /// <summary>Traces every pixel of <paramref name="geometry"/>; returns the number of region tests made (for timing reports).</summary>
    public long TraceAll(ProjectionGeometry geometry, PixelSink sink, int maxDegreeOfParallelism = 0, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(sink);
        geometry.Validate();
        int tilesX = (geometry.Columns + TilePixels - 1) / TilePixels;
        int tilesY = (geometry.Rows + TilePixels - 1) / TilePixels;
        List<int>[] tileRegions = BuildTileLists(geometry, tilesX, tilesY);
        long tests = 0;
        Parallel.For(0, tilesX * tilesY, ParallelLimits.Options(maxDegreeOfParallelism, cancellationToken),
            () => (Scratch: new Scratch(_materialKeys.Length), Tests: 0L),
            (tile, _, local) =>
            {
                int tx = tile % tilesX, ty = tile / tilesX;
                TracedRegion[] candidates = tileRegions[tile].Select(i => _regions[i]).ToArray();
                int c1 = Math.Min(geometry.Columns, (tx + 1) * TilePixels), r1 = Math.Min(geometry.Rows, (ty + 1) * TilePixels);
                for (int row = ty * TilePixels; row < r1; row++)
                    for (int col = tx * TilePixels; col < c1; col++)
                    {
                        Vec3 to = geometry.PixelCentre(col, row);
                        Vec3 d = to - geometry.Source;
                        double length = d.Length;
                        var ray = new Ray(geometry.Source, d * (1.0 / length));
                        double covered = Trace(ray, length, candidates, local.Scratch);
                        local.Tests += candidates.Length;
                        sink(row * geometry.Columns + col, length, covered, local.Scratch.Length, local.Scratch.Weighted);
                    }
                return local;
            },
            local => Interlocked.Add(ref tests, local.Tests));
        return tests;
    }

    /// <summary>Per tile, the indices (winning order) of the regions whose projected bounding box overlaps it.</summary>
    private List<int>[] BuildTileLists(ProjectionGeometry g, int tilesX, int tilesY)
    {
        var lists = new List<int>[tilesX * tilesY];
        for (int t = 0; t < lists.Length; t++) lists[t] = [];
        for (int i = 0; i < _regions.Length; i++)
        {
            Box3 b = _regions[i].Bounds;
            if (b.IsEmpty) continue;
            double cMin = double.PositiveInfinity, cMax = double.NegativeInfinity, rMin = double.PositiveInfinity, rMax = double.NegativeInfinity;
            bool whole = false;
            for (int k = 0; k < 8 && !whole; k++)
            {
                var corner = new Vec3((k & 1) == 0 ? b.Min.X : b.Max.X, (k & 2) == 0 ? b.Min.Y : b.Max.Y, (k & 4) == 0 ? b.Min.Z : b.Max.Z);
                if (g.ProjectToPixels(corner) is not { } p) { whole = true; break; }
                cMin = Math.Min(cMin, p.Column); cMax = Math.Max(cMax, p.Column);
                rMin = Math.Min(rMin, p.Row); rMax = Math.Max(rMax, p.Row);
            }
            // A box reaching behind the source shadows an unbounded area: keep it everywhere (never happens for a patient between source and panel).
            int tx0 = whole ? 0 : Math.Max(0, (int)Math.Floor((cMin - 0.5) / TilePixels));
            int tx1 = whole ? tilesX - 1 : Math.Min(tilesX - 1, (int)Math.Floor((cMax + 0.5) / TilePixels));
            int ty0 = whole ? 0 : Math.Max(0, (int)Math.Floor((rMin - 0.5) / TilePixels));
            int ty1 = whole ? tilesY - 1 : Math.Min(tilesY - 1, (int)Math.Floor((rMax + 0.5) / TilePixels));
            for (int ty = ty0; ty <= ty1; ty++)
                for (int tx = tx0; tx <= tx1; tx++)
                    lists[ty * tilesX + tx].Add(i);
        }
        return lists;
    }

    /// <summary>Fills the scratch lengths for the segment [0, <paramref name="lengthMm"/>]; returns the length covered by regions (mm).</summary>
    private static double Trace(in Ray ray, double lengthMm, TracedRegion[] regions, Scratch s)
    {
        Array.Clear(s.Length);
        Array.Clear(s.Weighted);
        s.Covered.Clear();
        double covered = 0.0;
        foreach (TracedRegion r in regions)
        {
            if (!SegmentHitsBox(ray, lengthMm, r.Bounds)) continue;
            s.Hits.Clear();
            r.Solid.Intersect(ray, s.Hits);
            s.Clipped.Clear();
            foreach (Interval i in s.Hits)
            {
                double lo = Math.Max(i.TEnter, 0.0), hi = Math.Min(i.TExit, lengthMm);
                if (hi > lo) s.Clipped.Add(new Interval(lo, hi));
            }
            if (s.Clipped.Count == 0) continue;
            s.Fresh.Clear();
            IntervalOps.Difference(s.Clipped, s.Covered, s.Fresh);
            double fresh = 0.0;
            foreach (Interval i in s.Fresh) fresh += i.Length;
            if (fresh > 0.0)
            {
                s.Length[r.Material] += fresh;
                s.Weighted[r.Material] += fresh * r.DensityScale;
                covered += fresh;
            }
            s.Merged.Clear();
            IntervalOps.Union(s.Covered, s.Clipped, s.Merged);
            (s.Covered, s.Merged) = (s.Merged, s.Covered);
        }
        return covered;
    }

    private static bool SegmentHitsBox(in Ray ray, double lengthMm, Box3 box)
    {
        double lo = 0.0, hi = lengthMm;
        return Slab(ray.Origin.X, ray.Direction.X, box.Min.X, box.Max.X, ref lo, ref hi)
            && Slab(ray.Origin.Y, ray.Direction.Y, box.Min.Y, box.Max.Y, ref lo, ref hi)
            && Slab(ray.Origin.Z, ray.Direction.Z, box.Min.Z, box.Max.Z, ref lo, ref hi);
    }

    private static bool Slab(double o, double d, double min, double max, ref double lo, ref double hi)
    {
        if (d == 0.0) return o >= min && o <= max;
        double t0 = (min - o) / d, t1 = (max - o) / d;
        if (t0 > t1) (t0, t1) = (t1, t0);
        lo = Math.Max(lo, t0);
        hi = Math.Min(hi, t1);
        return hi >= lo;
    }

    private sealed record TracedRegion(ISolid Solid, Box3 Bounds, int Material, double DensityScale);

    /// <summary>Per-thread scratch buffers.</summary>
    private sealed class Scratch(int materials)
    {
        public readonly double[] Length = new double[materials];
        public readonly double[] Weighted = new double[materials];
        public List<Interval> Hits = [];
        public List<Interval> Clipped = [];
        public List<Interval> Covered = [];
        public List<Interval> Fresh = [];
        public List<Interval> Merged = [];
    }
}
