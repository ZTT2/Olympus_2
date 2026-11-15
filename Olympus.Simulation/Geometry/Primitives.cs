namespace Olympus.Simulation.Geometry;

/// <summary>A 3-vector in double precision; lengths in millimetres unless stated otherwise.</summary>
public readonly record struct Vec3(double X, double Y, double Z)
{
    /// <summary>The zero vector.</summary>
    public static Vec3 Zero => new(0, 0, 0);

    public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Vec3 operator -(Vec3 a) => new(-a.X, -a.Y, -a.Z);
    public static Vec3 operator *(Vec3 a, double s) => new(a.X * s, a.Y * s, a.Z * s);
    public static Vec3 operator *(double s, Vec3 a) => a * s;

    /// <summary>Dot product.</summary>
    public double Dot(Vec3 o) => X * o.X + Y * o.Y + Z * o.Z;

    /// <summary>Cross product.</summary>
    public Vec3 Cross(Vec3 o) => new(Y * o.Z - Z * o.Y, Z * o.X - X * o.Z, X * o.Y - Y * o.X);

    /// <summary>Euclidean length.</summary>
    public double Length => Math.Sqrt(Dot(this));

    /// <summary>Unit vector in the same direction; the zero vector stays zero (never NaN).</summary>
    public Vec3 Normalized()
    {
        double len = Length;
        return len > 0.0 ? this * (1.0 / len) : Zero;
    }
}

/// <summary>A ray with an origin and a UNIT direction (the caller normalises); parameter t is distance in mm.</summary>
public readonly record struct Ray(Vec3 Origin, Vec3 Direction)
{
    /// <summary>Point at distance <paramref name="t"/> along the ray.</summary>
    public Vec3 At(double t) => Origin + Direction * t;
}

/// <summary>A segment [TEnter, TExit] of a ray's line (t may be negative; consumers clip to t &gt;= 0).</summary>
public readonly record struct Interval(double TEnter, double TExit)
{
    /// <summary>The empty interval (TExit &lt; TEnter).</summary>
    public static Interval Empty => new(double.PositiveInfinity, double.NegativeInfinity);

    /// <summary>True when the interval contains no points.</summary>
    public bool IsEmpty => TExit < TEnter;

    /// <summary>Length in mm; zero for an empty interval.</summary>
    public double Length => IsEmpty ? 0.0 : TExit - TEnter;
}

/// <summary>Axis-aligned bounding box in mm.</summary>
public readonly record struct Box3(Vec3 Min, Vec3 Max)
{
    /// <summary>A box containing nothing (Min &gt; Max).</summary>
    public static Box3 Empty => new(new Vec3(double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity),
        new Vec3(double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity));

    /// <summary>True when the box contains no points.</summary>
    public bool IsEmpty => Min.X > Max.X || Min.Y > Max.Y || Min.Z > Max.Z;

    /// <summary>Smallest box containing both boxes.</summary>
    public Box3 Union(Box3 o) => IsEmpty ? o : o.IsEmpty ? this : new Box3(
        new Vec3(Math.Min(Min.X, o.Min.X), Math.Min(Min.Y, o.Min.Y), Math.Min(Min.Z, o.Min.Z)),
        new Vec3(Math.Max(Max.X, o.Max.X), Math.Max(Max.Y, o.Max.Y), Math.Max(Max.Z, o.Max.Z)));

    /// <summary>Overlap of two boxes (empty when disjoint).</summary>
    public Box3 Intersect(Box3 o)
    {
        var r = new Box3(
            new Vec3(Math.Max(Min.X, o.Min.X), Math.Max(Min.Y, o.Min.Y), Math.Max(Min.Z, o.Min.Z)),
            new Vec3(Math.Min(Max.X, o.Max.X), Math.Min(Max.Y, o.Max.Y), Math.Min(Max.Z, o.Max.Z)));
        return r.IsEmpty ? Empty : r;
    }

    /// <summary>True when the point lies inside or on the box.</summary>
    public bool Contains(Vec3 p) =>
        p.X >= Min.X && p.X <= Max.X && p.Y >= Min.Y && p.Y <= Max.Y && p.Z >= Min.Z && p.Z <= Max.Z;
}

/// <summary>A solid that reports where a ray's line is inside it, as sorted, disjoint, non-empty intervals.</summary>
public interface ISolid
{
    /// <summary>Appends this solid's intervals along the ray's whole line (t may be negative) to <paramref name="into"/>; never NaN, never zero-length.</summary>
    void Intersect(in Ray ray, List<Interval> into);

    /// <summary>True when the point is inside or on the solid.</summary>
    bool Contains(Vec3 p);

    /// <summary>Axis-aligned bounds in world space (empty for a degenerate solid).</summary>
    Box3 Bounds { get; }
}
