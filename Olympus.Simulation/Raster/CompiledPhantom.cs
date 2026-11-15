using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms;

namespace Olympus.Simulation.Raster;

/// <summary>One label of a voxel grid: label 0 is the world (outside every region), label n is the n-th region in declaration order.</summary>
public sealed record RasterLabel(ushort Label, string RegionId, string MaterialKey, double DensityScale, double? MinFeatureMm);

/// <summary>A region ready for point queries: its solid in the scanner frame, cached bounds and priority rank.</summary>
internal sealed record CompiledRegion(ushort Label, ISolid Solid, Box3 Bounds, float DensityScale, double MinFeatureMm);

/// <summary>
/// A synthetic phantom with its placement applied, ready for rasterising: solids are built once and kept in winning order
/// (priority descending; on a tie the region declared later wins).
/// </summary>
public sealed class CompiledPhantom
{
    private CompiledPhantom(IReadOnlyList<RasterLabel> labels, CompiledRegion[] byPriority)
    {
        Labels = labels;
        ByPriority = byPriority;
    }

    /// <summary>Label table; index = label.</summary>
    public IReadOnlyList<RasterLabel> Labels { get; }

    /// <summary>Regions in winning order.</summary>
    internal CompiledRegion[] ByPriority { get; }

    /// <summary>Compiles <paramref name="phantom"/> placed by <paramref name="placement"/> (phantom frame to scanner frame).</summary>
    public static CompiledPhantom Compile(PhantomDefinition phantom, Transform3 placement)
    {
        ArgumentNullException.ThrowIfNull(phantom);
        phantom.Validate();
        var regions = phantom.AllRegions.ToList();
        if (regions.Count >= ushort.MaxValue) throw new ArgumentException($"A voxel grid holds at most {ushort.MaxValue - 1} regions.", nameof(phantom));
        var labels = new List<RasterLabel> { new(0, "", phantom.WorldMaterialKey, 1.0, null) };
        var compiled = new List<(int Priority, int Order, CompiledRegion Region)>();
        for (int n = 0; n < regions.Count; n++)
        {
            PhantomRegion r = regions[n];
            var label = (ushort)(n + 1);
            labels.Add(new RasterLabel(label, r.Id, r.MaterialKey, r.EffectiveDensityScale, r.MinFeatureMm));
            ISolid solid = r.Solid.Build(placement);
            compiled.Add((r.Priority, n, new CompiledRegion(label, solid, solid.Bounds, (float)r.EffectiveDensityScale,
                r.MinFeatureMm ?? double.PositiveInfinity)));
        }
        CompiledRegion[] order = compiled.OrderByDescending(c => c.Priority).ThenByDescending(c => c.Order).Select(c => c.Region).ToArray();
        return new CompiledPhantom(labels, order);
    }

    /// <summary>Compiles <paramref name="phantom"/> with a study placement.</summary>
    public static CompiledPhantom Compile(PhantomDefinition phantom, PhantomPlacement placement) => Compile(phantom, placement.ToTransform());

    /// <summary>Label of the winning region at <paramref name="p"/> (0 outside every region).</summary>
    public ushort LabelAt(Vec3 p) => LabelAt(p, ByPriority);

    /// <summary>Label at <paramref name="p"/> among <paramref name="candidates"/> (already in winning order).</summary>
    internal static ushort LabelAt(Vec3 p, ReadOnlySpan<CompiledRegion> candidates)
    {
        foreach (CompiledRegion r in candidates)
            if (r.Bounds.Contains(p) && r.Solid.Contains(p)) return r.Label;
        return 0;
    }
}
