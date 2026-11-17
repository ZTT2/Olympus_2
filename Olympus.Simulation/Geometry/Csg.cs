namespace Olympus.Simulation.Geometry;

/// <summary>Exact set operations on sorted, disjoint interval lists (the form <see cref="ISolid.Intersect"/> produces).</summary>
public static class IntervalOps
{
    /// <summary>Appends the union of a and b (touching or overlapping intervals merge) to <paramref name="into"/>.</summary>
    public static void Union(List<Interval> a, List<Interval> b, List<Interval> into)
    {
        int start = into.Count, i = 0, j = 0;
        while (i < a.Count || j < b.Count)
        {
            Interval next = j >= b.Count || (i < a.Count && a[i].TEnter <= b[j].TEnter) ? a[i++] : b[j++];
            if (into.Count > start && next.TEnter <= into[^1].TExit)
            {
                Interval last = into[^1];
                into[^1] = new Interval(last.TEnter, Math.Max(last.TExit, next.TExit));
            }
            else
            {
                into.Add(next);
            }
        }
    }

    /// <summary>Appends the intersection of a and b to <paramref name="into"/>.</summary>
    public static void Intersection(List<Interval> a, List<Interval> b, List<Interval> into)
    {
        int i = 0, j = 0;
        while (i < a.Count && j < b.Count)
        {
            double lo = Math.Max(a[i].TEnter, b[j].TEnter), hi = Math.Min(a[i].TExit, b[j].TExit);
            if (hi > lo) into.Add(new Interval(lo, hi));
            if (a[i].TExit < b[j].TExit) i++; else j++;
        }
    }

    /// <summary>Appends a minus b to <paramref name="into"/>.</summary>
    public static void Difference(List<Interval> a, List<Interval> b, List<Interval> into)
    {
        foreach (Interval ia in a)
        {
            double cur = ia.TEnter;
            foreach (Interval ib in b)
            {
                if (ib.TExit <= cur) continue;
                if (ib.TEnter >= ia.TExit) break;
                if (ib.TEnter > cur) into.Add(new Interval(cur, ib.TEnter));
                cur = Math.Max(cur, ib.TExit);
            }
            if (ia.TExit > cur) into.Add(new Interval(cur, ia.TExit));
        }
    }
}

/// <summary>Union of two solids.</summary>
public sealed class Union(ISolid left, ISolid right) : ISolid
{
    /// <summary>The two operands (for the GPU scene).</summary>
    internal (ISolid Left, ISolid Right) Operands => (left, right);

    /// <inheritdoc />
    public Box3 Bounds => left.Bounds.Union(right.Bounds);

    /// <inheritdoc />
    public bool Contains(Vec3 p) => left.Contains(p) || right.Contains(p);

    /// <inheritdoc />
    public void Intersect(in Ray ray, List<Interval> into)
    {
        var a = new List<Interval>();
        var b = new List<Interval>();
        left.Intersect(ray, a);
        right.Intersect(ray, b);
        IntervalOps.Union(a, b, into);
    }
}

/// <summary>Intersection (common part) of two solids.</summary>
public sealed class Intersection(ISolid left, ISolid right) : ISolid
{
    /// <summary>The two operands (for the GPU scene).</summary>
    internal (ISolid Left, ISolid Right) Operands => (left, right);

    /// <inheritdoc />
    public Box3 Bounds => left.Bounds.Intersect(right.Bounds);

    /// <inheritdoc />
    public bool Contains(Vec3 p) => left.Contains(p) && right.Contains(p);

    /// <inheritdoc />
    public void Intersect(in Ray ray, List<Interval> into)
    {
        var a = new List<Interval>();
        var b = new List<Interval>();
        left.Intersect(ray, a);
        right.Intersect(ray, b);
        IntervalOps.Intersection(a, b, into);
    }
}

/// <summary>Left solid with the right solid removed.</summary>
public sealed class Difference(ISolid left, ISolid right) : ISolid
{
    /// <summary>The two operands (for the GPU scene).</summary>
    internal (ISolid Left, ISolid Right) Operands => (left, right);

    /// <inheritdoc />
    public Box3 Bounds => left.Bounds;

    /// <inheritdoc />
    public bool Contains(Vec3 p) => left.Contains(p) && !right.Contains(p);

    /// <inheritdoc />
    public void Intersect(in Ray ray, List<Interval> into)
    {
        var a = new List<Interval>();
        var b = new List<Interval>();
        left.Intersect(ray, a);
        right.Intersect(ray, b);
        IntervalOps.Difference(a, b, into);
    }
}
