using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>Ray tracing of the analytic projector: priority resolution of overlapping regions along one ray segment.</summary>
public sealed partial class AnalyticProjector
{
    /// <summary>
    /// Fills the scratch lengths for the segment [0, <paramref name="lengthMm"/>]: regions are visited in winning order; each keeps only
    /// the part of its intervals not already covered by a higher-priority region. Returns the total length covered by regions (mm).
    /// </summary>
    private static double Trace(in Ray ray, double lengthMm, ProjectedRegion[] regions, Scratch s)
    {
        Array.Clear(s.Length);
        Array.Clear(s.Weighted);
        s.Covered.Clear();
        double covered = 0.0;
        foreach (ProjectedRegion r in regions)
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

    /// <summary>True when the segment [0, <paramref name="lengthMm"/>] of the ray meets the box (slab test).</summary>
    private static bool SegmentHitsBox(in Ray ray, double lengthMm, Box3 box)
    {
        if (box.IsEmpty) return false;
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
}
