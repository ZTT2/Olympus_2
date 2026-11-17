namespace Olympus.Simulation.Geometry;

/// <summary>
/// Ellipsoid with semi-axes (mm) along its local x, y, z. The centre is given in the local frame; the optional
/// transform then places the whole solid in the world (world = transform(local + centre)). A non-positive semi-axis makes it empty.
/// </summary>
public sealed class Ellipsoid : ISolid
{
    private readonly Vec3 _semi;
    private readonly Placement _place;
    private readonly bool _valid;

    /// <summary>Creates an ellipsoid; <paramref name="semiAxesMm"/> are the half-extents along local x, y, z.</summary>
    public Ellipsoid(Vec3 centre, Vec3 semiAxesMm, Transform3? transform = null)
    {
        _semi = semiAxesMm;
        _place = new Placement((transform ?? Transform3.Identity) * Transform3.FromTranslation(centre));
        _valid = SolidMath.IsPositive(semiAxesMm.X) && SolidMath.IsPositive(semiAxesMm.Y) && SolidMath.IsPositive(semiAxesMm.Z);
    }

    /// <inheritdoc />
    public Box3 Bounds => _valid ? _place.WorldBounds(-_semi, _semi) : Box3.Empty;

    /// <summary>Semi-axes (mm) and the local-to-world placement of the centre (for the GPU scene).</summary>
    internal (Vec3 SemiAxesMm, Transform3 LocalToWorld) Shape => (_semi, _place.LocalToWorld);

    /// <inheritdoc />
    public bool Contains(Vec3 p)
    {
        if (!_valid) return false;
        Vec3 l = _place.ToLocal(p);
        double x = l.X / _semi.X, y = l.Y / _semi.Y, z = l.Z / _semi.Z;
        return x * x + y * y + z * z <= 1.0;
    }

    /// <inheritdoc />
    public void Intersect(in Ray ray, List<Interval> into)
    {
        if (!_valid) return;
        Ray r = _place.ToLocal(ray);
        // Scale to the unit sphere: |o' + t d'|^2 = 1 with o' = o/semi, d' = d/semi (t is preserved by the scaling).
        var o = new Vec3(r.Origin.X / _semi.X, r.Origin.Y / _semi.Y, r.Origin.Z / _semi.Z);
        var d = new Vec3(r.Direction.X / _semi.X, r.Direction.Y / _semi.Y, r.Direction.Z / _semi.Z);
        double a = d.Dot(d), b = o.Dot(d), c = o.Dot(o) - 1.0;
        SolidMath.AddQuadraticChord(a, b, c, double.NegativeInfinity, double.PositiveInfinity, into);
    }
}

/// <summary>Finite elliptic cylinder along local z: semi-axes a (x) and b (y), half-length h (all mm). Any non-positive size makes it empty.</summary>
public sealed class EllipticCylinder : ISolid
{
    private readonly double _a, _b, _h;
    private readonly Placement _place;
    private readonly bool _valid;

    /// <summary>Creates a cylinder centred on the local origin, then placed by <paramref name="transform"/>.</summary>
    public EllipticCylinder(double semiAxisAMm, double semiAxisBMm, double halfLengthMm, Transform3? transform = null)
    {
        _a = semiAxisAMm; _b = semiAxisBMm; _h = halfLengthMm;
        _place = new Placement(transform ?? Transform3.Identity);
        _valid = SolidMath.IsPositive(_a) && SolidMath.IsPositive(_b) && SolidMath.IsPositive(_h);
    }

    /// <inheritdoc />
    public Box3 Bounds => _valid ? _place.WorldBounds(new Vec3(-_a, -_b, -_h), new Vec3(_a, _b, _h)) : Box3.Empty;

    /// <summary>Semi-axes a, b and half-length (mm) and the local-to-world placement (for the GPU scene).</summary>
    internal (Vec3 SizeMm, Transform3 LocalToWorld) Shape => (new Vec3(_a, _b, _h), _place.LocalToWorld);

    /// <inheritdoc />
    public bool Contains(Vec3 p)
    {
        if (!_valid) return false;
        Vec3 l = _place.ToLocal(p);
        double x = l.X / _a, y = l.Y / _b;
        return x * x + y * y <= 1.0 && Math.Abs(l.Z) <= _h;
    }

    /// <inheritdoc />
    public void Intersect(in Ray ray, List<Interval> into)
    {
        if (!_valid) return;
        Ray r = _place.ToLocal(ray);
        if (!SolidMath.Slab(r.Origin.Z, r.Direction.Z, _h, out double zLo, out double zHi)) return;
        double ox = r.Origin.X / _a, oy = r.Origin.Y / _b, dx = r.Direction.X / _a, dy = r.Direction.Y / _b;
        double qa = dx * dx + dy * dy, qb = ox * dx + oy * dy, qc = ox * ox + oy * oy - 1.0;
        if (qa > 0.0)
        {
            SolidMath.AddQuadraticChord(qa, qb, qc, zLo, zHi, into);
        }
        else if (qc <= 0.0 && zHi > zLo && double.IsFinite(zHi - zLo)) // a zero direction gives an infinite range: no chord
        {
            into.Add(new Interval(zLo, zHi)); // parallel to the axis and inside the elliptical section
        }
    }
}

/// <summary>Box with half-sizes (mm) along local x, y, z. Any non-positive half-size makes it empty.</summary>
public sealed class Box : ISolid
{
    private readonly Vec3 _half;
    private readonly Placement _place;
    private readonly bool _valid;

    /// <summary>Creates a box centred on the local origin, then placed by <paramref name="transform"/>.</summary>
    public Box(Vec3 halfSizesMm, Transform3? transform = null)
    {
        _half = halfSizesMm;
        _place = new Placement(transform ?? Transform3.Identity);
        _valid = SolidMath.IsPositive(_half.X) && SolidMath.IsPositive(_half.Y) && SolidMath.IsPositive(_half.Z);
    }

    /// <inheritdoc />
    public Box3 Bounds => _valid ? _place.WorldBounds(-_half, _half) : Box3.Empty;

    /// <summary>Half-sizes (mm) and the local-to-world placement (for the GPU scene).</summary>
    internal (Vec3 HalfSizesMm, Transform3 LocalToWorld) Shape => (_half, _place.LocalToWorld);

    /// <inheritdoc />
    public bool Contains(Vec3 p)
    {
        if (!_valid) return false;
        Vec3 l = _place.ToLocal(p);
        return Math.Abs(l.X) <= _half.X && Math.Abs(l.Y) <= _half.Y && Math.Abs(l.Z) <= _half.Z;
    }

    /// <inheritdoc />
    public void Intersect(in Ray ray, List<Interval> into)
    {
        if (!_valid) return;
        Ray r = _place.ToLocal(ray);
        if (!SolidMath.Slab(r.Origin.X, r.Direction.X, _half.X, out double lo, out double hi)) return;
        if (!SolidMath.Slab(r.Origin.Y, r.Direction.Y, _half.Y, out double lo2, out double hi2)) return;
        if (!SolidMath.Slab(r.Origin.Z, r.Direction.Z, _half.Z, out double lo3, out double hi3)) return;
        lo = Math.Max(lo, Math.Max(lo2, lo3));
        hi = Math.Min(hi, Math.Min(hi2, hi3));
        if (hi > lo && double.IsFinite(hi - lo)) into.Add(new Interval(lo, hi)); // a zero direction gives an infinite range: no chord
    }
}

/// <summary>Shared slab and quadratic helpers for the primitive solids.</summary>
internal static class SolidMath
{
    /// <summary>True for a finite, strictly positive size.</summary>
    public static bool IsPositive(double v) => v > 0.0 && double.IsFinite(v);

    /// <summary>
    /// Parameter range where |o + t d| &lt;= half along one axis. Returns false when the range is empty
    /// (d == 0 and the origin is outside); otherwise lo/hi may be infinite (d == 0 and inside).
    /// </summary>
    public static bool Slab(double o, double d, double half, out double lo, out double hi)
    {
        if (d == 0.0)
        {
            lo = double.NegativeInfinity;
            hi = double.PositiveInfinity;
            return Math.Abs(o) <= half;
        }
        double t0 = (-half - o) / d, t1 = (half - o) / d;
        lo = Math.Min(t0, t1);
        hi = Math.Max(t0, t1);
        return true;
    }

    /// <summary>
    /// Solves a t^2 + 2 b t + c = 0 (note the 2b form) and adds the interval between the roots clipped to [clipLo, clipHi],
    /// only if it has positive length. No interval for a tangent (zero discriminant), a miss, or a = 0.
    /// </summary>
    public static void AddQuadraticChord(double a, double b, double c, double clipLo, double clipHi, List<Interval> into)
    {
        double disc = b * b - a * c;
        if (!(a > 0.0) || !(disc > 0.0)) return; // the negated forms also reject NaN
        double s = Math.Sqrt(disc);
        double lo = Math.Max((-b - s) / a, clipLo);
        double hi = Math.Min((-b + s) / a, clipHi);
        if (hi > lo) into.Add(new Interval(lo, hi));
    }
}
