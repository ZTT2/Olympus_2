using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Compute;

/// <summary>The convex primitive solids the GPU ray caster intersects (each gives a ray at most one interval).</summary>
public enum RayCastPrimitiveKind
{
    /// <summary>Ellipsoid: semi-axes along local x, y, z (mm).</summary>
    Ellipsoid,

    /// <summary>Finite elliptic cylinder along local z: semi-axes a (x), b (y) and half-length (mm).</summary>
    Cylinder,

    /// <summary>Box: half-sizes along local x, y, z (mm).</summary>
    Box,
}

/// <summary>A CSG operation of the GPU ray caster (as <see cref="Union"/>, <see cref="Intersection"/> and <see cref="Difference"/>).</summary>
public enum RayCastOperation
{
    /// <summary>Left or right.</summary>
    Union,

    /// <summary>Left and right.</summary>
    Intersection,

    /// <summary>Left and not right.</summary>
    Difference,
}

/// <summary>A solid of a region for the GPU ray caster: a primitive or a CSG node.</summary>
public abstract record RayCastSolid;

/// <summary>
/// A primitive placed by <paramref name="LocalToWorld"/> (rigid; the primitive's centre is the local origin) with sizes
/// <paramref name="SizeMm"/> as <see cref="RayCastPrimitiveKind"/> describes; a non-positive size makes it empty, as on the CPU.
/// </summary>
public sealed record RayCastPrimitive(RayCastPrimitiveKind Kind, Transform3 LocalToWorld, Vec3 SizeMm) : RayCastSolid;

/// <summary>A CSG node over two solids.</summary>
public sealed record RayCastNode(RayCastOperation Operation, RayCastSolid Left, RayCastSolid Right) : RayCastSolid;

/// <summary>A phantom region for the GPU: its solid in the scanner frame, world bounds (mm), material and density scale.</summary>
public sealed record RayCastRegion(RayCastSolid Solid, Box3 Bounds, string MaterialKey, double DensityScale);

/// <summary>
/// A placed synthetic phantom as the GPU ray caster sees it (step 7.2): the regions in winning order (as
/// <see cref="Raster.CompiledPhantom"/> keeps them: priority descending, the later declared first on a tie) and the world material.
/// It must describe the same solids the CPU analytic projector traces.
/// </summary>
public sealed record RayCastScene(IReadOnlyList<RayCastRegion> Regions, string WorldMaterialKey);
