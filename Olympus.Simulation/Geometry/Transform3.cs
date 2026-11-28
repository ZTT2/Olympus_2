namespace Olympus.Simulation.Geometry;

/// <summary>Rigid transform p' = R p + t (R orthogonal, row-major: a rotation, or a rotation with a reflection for the patient-frame flips).</summary>
public readonly struct Transform3
{
    private readonly double _m00, _m01, _m02, _m10, _m11, _m12, _m20, _m21, _m22;

    /// <summary>Translation part (mm).</summary>
    public Vec3 Translation { get; }

    /// <summary>Builds a transform from a row-major orthogonal matrix and a translation; the caller guarantees R is orthogonal (Rᵀ = R⁻¹).</summary>
    public Transform3(double m00, double m01, double m02, double m10, double m11, double m12,
        double m20, double m21, double m22, Vec3 translation)
    {
        _m00 = m00; _m01 = m01; _m02 = m02;
        _m10 = m10; _m11 = m11; _m12 = m12;
        _m20 = m20; _m21 = m21; _m22 = m22;
        Translation = translation;
    }

    /// <summary>The identity transform.</summary>
    public static Transform3 Identity => new(1, 0, 0, 0, 1, 0, 0, 0, 1, Vec3.Zero);

    /// <summary>A pure translation.</summary>
    public static Transform3 FromTranslation(Vec3 t) => new(1, 0, 0, 0, 1, 0, 0, 0, 1, t);

    /// <summary>Rotation by <paramref name="angleRad"/> about <paramref name="axis"/> (Rodrigues), then translation. Throws for a zero or non-finite axis.</summary>
    public static Transform3 FromAxisAngle(Vec3 axis, double angleRad, Vec3 translation = default)
    {
        if (!(axis.Length > 0.0 && double.IsFinite(axis.Length))) throw new ArgumentException("A rotation needs a non-zero, finite axis.", nameof(axis));
        Vec3 k = axis.Normalized();
        double c = Math.Cos(angleRad), s = Math.Sin(angleRad), v = 1.0 - c;
        return new Transform3(
            c + k.X * k.X * v, k.X * k.Y * v - k.Z * s, k.X * k.Z * v + k.Y * s,
            k.Y * k.X * v + k.Z * s, c + k.Y * k.Y * v, k.Y * k.Z * v - k.X * s,
            k.Z * k.X * v - k.Y * s, k.Z * k.Y * v + k.X * s, c + k.Z * k.Z * v,
            translation);
    }

    /// <summary>Applies rotation and translation to a point.</summary>
    public Vec3 TransformPoint(Vec3 p) => TransformVector(p) + Translation;

    /// <summary>Applies the rotation only (for directions).</summary>
    public Vec3 TransformVector(Vec3 v) => new(
        _m00 * v.X + _m01 * v.Y + _m02 * v.Z,
        _m10 * v.X + _m11 * v.Y + _m12 * v.Z,
        _m20 * v.X + _m21 * v.Y + _m22 * v.Z);

    /// <summary>The inverse transform (R transposed, -R^T t).</summary>
    public Transform3 Inverse()
    {
        var rt = new Transform3(_m00, _m10, _m20, _m01, _m11, _m21, _m02, _m12, _m22, Vec3.Zero);
        return new Transform3(_m00, _m10, _m20, _m01, _m11, _m21, _m02, _m12, _m22, -rt.TransformVector(Translation));
    }

    /// <summary>Composition: (a * b) applies b first, then a.</summary>
    public static Transform3 operator *(Transform3 a, Transform3 b) => new(
        a._m00 * b._m00 + a._m01 * b._m10 + a._m02 * b._m20,
        a._m00 * b._m01 + a._m01 * b._m11 + a._m02 * b._m21,
        a._m00 * b._m02 + a._m01 * b._m12 + a._m02 * b._m22,
        a._m10 * b._m00 + a._m11 * b._m10 + a._m12 * b._m20,
        a._m10 * b._m01 + a._m11 * b._m11 + a._m12 * b._m21,
        a._m10 * b._m02 + a._m11 * b._m12 + a._m12 * b._m22,
        a._m20 * b._m00 + a._m21 * b._m10 + a._m22 * b._m20,
        a._m20 * b._m01 + a._m21 * b._m11 + a._m22 * b._m21,
        a._m20 * b._m02 + a._m21 * b._m12 + a._m22 * b._m22,
        a.TransformPoint(b.Translation));
}

/// <summary>A solid's rigid placement (local frame to world) with its cached inverse; shared by the primitive solids.</summary>
internal readonly struct Placement
{
    private readonly Transform3 _toWorld;
    private readonly Transform3 _toLocal;

    public Placement(Transform3 localToWorld)
    {
        _toWorld = localToWorld;
        _toLocal = localToWorld.Inverse();
    }

    /// <summary>The local-to-world transform (read by the GPU ray caster's scene, <c>RayCastScene.Of</c>).</summary>
    public Transform3 LocalToWorld => _toWorld;

    /// <summary>The ray in the solid's local frame; the transform is rigid, so t is unchanged and the direction stays unit.</summary>
    public Ray ToLocal(in Ray ray) => new(_toLocal.TransformPoint(ray.Origin), _toLocal.TransformVector(ray.Direction));

    public Vec3 ToLocal(Vec3 worldPoint) => _toLocal.TransformPoint(worldPoint);

    /// <summary>World-space bounds of a local-frame box (bounds of its eight transformed corners).</summary>
    public Box3 WorldBounds(Vec3 localMin, Vec3 localMax)
    {
        Box3 result = Box3.Empty;
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vec3((i & 1) == 0 ? localMin.X : localMax.X,
                (i & 2) == 0 ? localMin.Y : localMax.Y, (i & 4) == 0 ? localMin.Z : localMax.Z);
            Vec3 w = _toWorld.TransformPoint(corner);
            result = result.Union(new Box3(w, w));
        }
        return result;
    }
}
