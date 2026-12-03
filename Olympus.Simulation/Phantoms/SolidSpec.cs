using System.Text.Json.Serialization;
using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Phantoms;

/// <summary>
/// Rigid placement of a solid spec, as axis-angle: rotate by <see cref="RotationDeg"/> degrees (right-hand rule) about
/// <see cref="RotationAxis"/> through the solid's local origin, then translate by <see cref="TranslationMm"/>.
/// </summary>
public sealed record TransformSpec(Vec3 TranslationMm, Vec3 RotationAxis, double RotationDeg)
{
    /// <summary>Degrees to radians.</summary>
    public const double DegToRad = Math.PI / 180.0;

    /// <summary>A pure translation (mm).</summary>
    public static TransformSpec At(double xMm, double yMm, double zMm) => new(new Vec3(xMm, yMm, zMm), new Vec3(0, 0, 1), 0.0);

    /// <summary>Rotation about +z by <paramref name="deg"/> degrees, then translation (mm).</summary>
    public static TransformSpec RotZ(double deg, double xMm, double yMm, double zMm) => new(new Vec3(xMm, yMm, zMm), new Vec3(0, 0, 1), deg);

    /// <summary>The transform; throws when a non-zero rotation has a zero axis.</summary>
    public Transform3 ToTransform()
    {
        if (RotationDeg == 0.0) return Transform3.FromTranslation(TranslationMm);
        if (!(RotationAxis.Length > 0.0)) throw new InvalidOperationException("A rotation needs a non-zero axis.");
        return Transform3.FromAxisAngle(RotationAxis, RotationDeg * DegToRad, TranslationMm);
    }
}

/// <summary>
/// Serialisable description of a solid; <see cref="Build(Transform3)"/> makes the <see cref="ISolid"/>. Its own optional
/// <see cref="Transform"/> applies first, then the parent transform (a CSG node passes its frame down to its children).
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(BoxSpec), "box")]
[JsonDerivedType(typeof(CylinderSpec), "cylinder")]
[JsonDerivedType(typeof(EllipsoidSpec), "ellipsoid")]
[JsonDerivedType(typeof(SphereSpec), "sphere")]
[JsonDerivedType(typeof(UnionSpec), "union")]
[JsonDerivedType(typeof(IntersectionSpec), "intersection")]
[JsonDerivedType(typeof(DifferenceSpec), "difference")]
[JsonDerivedType(typeof(MeshSpec), "mesh")]
public abstract record SolidSpec
{
    /// <summary>Placement in the parent frame; null means identity.</summary>
    public TransformSpec? Transform { get; init; }

    /// <summary>Builds the solid in the phantom frame.</summary>
    public ISolid Build() => Build(Transform3.Identity);

    /// <summary>Builds the solid placed by <paramref name="parent"/> (e.g. a phantom placement).</summary>
    public ISolid Build(Transform3 parent) => BuildIn(parent * (Transform?.ToTransform() ?? Transform3.Identity));

    /// <summary>Builds the solid with its full local-to-world transform.</summary>
    protected abstract ISolid BuildIn(Transform3 toWorld);
}

/// <summary>Box with full edge lengths (mm) along local x, y, z, centred on the local origin.</summary>
public sealed record BoxSpec(Vec3 SizeMm) : SolidSpec
{
    /// <inheritdoc />
    protected override ISolid BuildIn(Transform3 toWorld) => new Box(SizeMm * 0.5, toWorld);
}

/// <summary>Elliptic cylinder along local z, centred on the local origin: radii along x and y and full length (mm).</summary>
public sealed record CylinderSpec(double RadiusXMm, double RadiusYMm, double LengthMm) : SolidSpec
{
    /// <summary>A circular cylinder of <paramref name="diameterMm"/> and <paramref name="lengthMm"/> placed by <paramref name="transform"/>.</summary>
    public static CylinderSpec Circular(double diameterMm, double lengthMm, TransformSpec? transform = null) =>
        new(diameterMm * 0.5, diameterMm * 0.5, lengthMm) { Transform = transform };

    /// <inheritdoc />
    protected override ISolid BuildIn(Transform3 toWorld) => new EllipticCylinder(RadiusXMm, RadiusYMm, LengthMm * 0.5, toWorld);
}

/// <summary>Ellipsoid with semi-axes (mm) along local x, y, z, centred on the local origin.</summary>
public sealed record EllipsoidSpec(Vec3 SemiAxesMm) : SolidSpec
{
    /// <inheritdoc />
    protected override ISolid BuildIn(Transform3 toWorld) => new Ellipsoid(Vec3.Zero, SemiAxesMm, toWorld);
}

/// <summary>Sphere of <see cref="RadiusMm"/>, centred on the local origin.</summary>
public sealed record SphereSpec(double RadiusMm) : SolidSpec
{
    /// <inheritdoc />
    protected override ISolid BuildIn(Transform3 toWorld) => new Ellipsoid(Vec3.Zero, new Vec3(RadiusMm, RadiusMm, RadiusMm), toWorld);
}

/// <summary>Union of two solid specs (both in this node's frame).</summary>
public sealed record UnionSpec(SolidSpec Left, SolidSpec Right) : SolidSpec
{
    /// <inheritdoc />
    protected override ISolid BuildIn(Transform3 toWorld) => new Union(Left.Build(toWorld), Right.Build(toWorld));
}

/// <summary>Intersection of two solid specs (both in this node's frame).</summary>
public sealed record IntersectionSpec(SolidSpec Left, SolidSpec Right) : SolidSpec
{
    /// <inheritdoc />
    protected override ISolid BuildIn(Transform3 toWorld) => new Intersection(Left.Build(toWorld), Right.Build(toWorld));
}

/// <summary>Left solid spec with the right one removed (both in this node's frame).</summary>
public sealed record DifferenceSpec(SolidSpec Left, SolidSpec Right) : SolidSpec
{
    /// <inheritdoc />
    protected override ISolid BuildIn(Transform3 toWorld) => new Difference(Left.Build(toWorld), Right.Build(toWorld));
}

/// <summary>
/// A structure of an anatomical phantom as a solid: mesh <see cref="Structure"/> (index) of <see cref="Anatomy"/> (<c>key@version</c>,
/// <see cref="Olympus.Simulation.Phantoms.Anatomy.AnatomicalPhantoms"/>). The mesh itself is not stored in the definition; it comes from the versioned anatomy.
/// </summary>
public sealed record MeshSpec(string Anatomy, int Structure) : SolidSpec
{
    /// <inheritdoc />
    protected override ISolid BuildIn(Transform3 toWorld)
    {
        var anatomy = Phantoms.Anatomy.AnatomicalPhantoms.Get(Anatomy);
        if ((uint)Structure >= (uint)anatomy.Structures.Count)
            throw new ArgumentOutOfRangeException(nameof(Structure), Structure, $"{Anatomy} has {anatomy.Structures.Count} structures.");
        return new MeshSolid(anatomy.Structures[Structure].Bvh, toWorld * LpsToPhantom);
    }

    /// <summary>Anatomy is stored in DICOM patient LPS (+y posterior); the phantom frame has +y anterior, and placement flips y back
    /// to LPS. So the mesh is mirrored in y here (orthogonal, so <see cref="Transform3.Inverse"/> holds; ray entry and exit are
    /// unchanged because the mesh is traced in its own frame).</summary>
    public static readonly Transform3 LpsToPhantom = new(1, 0, 0, 0, -1, 0, 0, 0, 1, Vec3.Zero);
}
