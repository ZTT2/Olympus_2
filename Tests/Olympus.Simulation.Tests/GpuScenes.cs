using Olympus.Simulation.Compute;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Tests;

/// <summary>
/// The GPU ray caster's scene of a synthetic phantom, built from its solid specs exactly as <see cref="CompiledPhantom.Compile(PhantomDefinition, Transform3)"/>
/// and <see cref="SolidSpec.Build(Transform3)"/> place them (regions in winning order: priority descending, the later declared first
/// on a tie). Test-side: the production scene of a <see cref="CompiledPhantom"/> needs read access to the compiled solids' sizes and
/// placements, which the library does not expose yet (step 7.2 report).
/// </summary>
internal static class GpuScenes
{
    /// <summary>The scene of <paramref name="phantom"/> placed by <paramref name="placement"/>.</summary>
    public static RayCastScene Of(PhantomDefinition phantom, Transform3 placement)
    {
        var regions = phantom.AllRegions.Select((r, order) => (r, order)).OrderByDescending(x => x.r.Priority).ThenByDescending(x => x.order)
            .Select(x => new RayCastRegion(Solid(x.r.Solid, placement), x.r.Solid.Build(placement).Bounds, x.r.MaterialKey, x.r.EffectiveDensityScale))
            .ToList();
        return new RayCastScene(regions, phantom.WorldMaterialKey);
    }

    /// <summary>A scene source that knows exactly one compiled phantom.</summary>
    public static Func<CompiledPhantom, RayCastScene?> For(CompiledPhantom compiled, RayCastScene scene) => c => ReferenceEquals(c, compiled) ? scene : null;

    private static RayCastSolid Solid(SolidSpec spec, Transform3 parent)
    {
        Transform3 t = parent * (spec.Transform?.ToTransform() ?? Transform3.Identity);
        return spec switch
        {
            BoxSpec b => new RayCastPrimitive(RayCastPrimitiveKind.Box, t, b.SizeMm * 0.5),
            CylinderSpec c => new RayCastPrimitive(RayCastPrimitiveKind.Cylinder, t, new Vec3(c.RadiusXMm, c.RadiusYMm, c.LengthMm * 0.5)),
            EllipsoidSpec e => new RayCastPrimitive(RayCastPrimitiveKind.Ellipsoid, t, e.SemiAxesMm),
            SphereSpec s => new RayCastPrimitive(RayCastPrimitiveKind.Ellipsoid, t, new Vec3(s.RadiusMm, s.RadiusMm, s.RadiusMm)),
            UnionSpec u => new RayCastNode(RayCastOperation.Union, Solid(u.Left, t), Solid(u.Right, t)),
            IntersectionSpec i => new RayCastNode(RayCastOperation.Intersection, Solid(i.Left, t), Solid(i.Right, t)),
            DifferenceSpec d => new RayCastNode(RayCastOperation.Difference, Solid(d.Left, t), Solid(d.Right, t)),
            _ => throw new ArgumentException($"Unknown solid spec {spec.GetType().Name}.", nameof(spec)),
        };
    }
}
