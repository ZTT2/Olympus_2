namespace Olympus.Simulation.Geometry;

/// <summary>
/// A closed, outward-wound triangle mesh as a solid (anatomy structures, D161). Intervals come from the signed crossings along the
/// ray: entering raises the depth, leaving lowers it, and the line is inside while the depth is above zero, so a ray through an
/// edge shared by two triangles (reported twice) still gives the right intervals. The hierarchy is shared; only the placement
/// differs per instance.
/// </summary>
public sealed class MeshSolid : ISolid, IAxialSectionable
{
    // A direction no mesh edge is likely to lie along, for the point-inside test.
    private static readonly Vec3 ProbeDirection = new Vec3(1.0, 0.0012345, 0.0007071).Normalized();

    [ThreadStatic] private static List<MeshHit>? _hits;

    private readonly TriangleBvh _bvh;
    private readonly Placement _place;
    private readonly Box3 _localBounds;

    /// <summary>Places <paramref name="bvh"/> (local frame) in the world with <paramref name="localToWorld"/>.</summary>
    public MeshSolid(TriangleBvh bvh, Transform3? localToWorld = null)
    {
        ArgumentNullException.ThrowIfNull(bvh);
        _bvh = bvh;
        _place = new Placement(localToWorld ?? Transform3.Identity);
        _localBounds = bvh.Bounds;
    }

    /// <inheritdoc />
    public Box3 Bounds => _localBounds.IsEmpty ? Box3.Empty : _place.WorldBounds(_localBounds.Min, _localBounds.Max);

    /// <inheritdoc />
    public bool Contains(Vec3 p)
    {
        Vec3 l = _place.ToLocal(p);
        if (!_localBounds.Contains(l)) return false;
        List<MeshHit> hits = Scratch();
        _bvh.Intersect(new Ray(l, ProbeDirection), hits);
        int net = 0;
        foreach (MeshHit h in hits)
            if (h.T > 0) net += h.Entering ? -1 : 1;  // from inside, a ray leaves once more than it enters
        return net > 0;
    }

    /// <inheritdoc />
    public void Intersect(in Ray ray, List<Interval> into)
    {
        List<MeshHit> hits = Scratch();
        _bvh.Intersect(_place.ToLocal(ray), hits);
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

    /// <inheritdoc />
    public ISolid? SectionAtZ(double zMm)
    {
        Box3 b = Bounds;
        return b.IsEmpty || zMm < b.Min.Z || zMm > b.Max.Z ? null : MeshSection.Build(_bvh, _place, zMm);
    }

    private static List<MeshHit> Scratch()
    {
        List<MeshHit> hits = _hits ??= new List<MeshHit>(64);
        hits.Clear();
        return hits;
    }
}
