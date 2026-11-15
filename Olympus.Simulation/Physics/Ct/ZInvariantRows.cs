using System.Text;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// Detector rows that cut the same z-invariant cross-section of a synthetic phantom share one noise-free sinogram (plan §2.4: "one
/// noise-free sinogram per z-invariant module"). Every ray of a row lies in the plane z = const (no cone angle in v1), so a row's
/// projections depend only on which solids its plane cuts and their cross-sections there. A solid is a z-prism when it is a box or a
/// cylinder whose placed axis is the scanner z axis and whose local x and y stay in the scanner's xy plane (rotations about z, the
/// patient-frame flips): its cross-section is the same for every plane between its z faces and the exact intersection code never mixes
/// z into x and y, so the projections are bit-identical. Two rows share when their planes cut exactly the same z-prisms (leaves of the
/// regions' CSG trees) and nothing else; a row that cuts a non-prism leaf (ellipsoid, sphere, a tilted wire) or lies within
/// <see cref="FaceMarginMm"/> of a prism's z face is cast on its own. The ACR modules are z-invariant except near the wire ramps, BBs
/// and beads.
/// </summary>
public static class ZInvariantRows
{
    /// <summary>Rows this close to a z-prism's end face are cast on their own (the face test's rounding), mm.</summary>
    public const double FaceMarginMm = 1e-6;

    /// <summary>Tolerance of |e_z·z| = 1 for a prism's axis (rounding of the rotation's diagonal).</summary>
    private const double AxisTolerance = 1e-12;

    private sealed record Leaf(bool Prism, double ZMinMm, double ZMaxMm);

    /// <summary>
    /// For each row of <paramref name="rowsZMm"/>, the index of the first row with the same cross-section (itself when it is the first
    /// or must be cast on its own) for <paramref name="phantom"/> placed by <paramref name="placement"/>.
    /// </summary>
    public static int[] Representatives(PhantomDefinition phantom, PhantomPlacement placement, IReadOnlyList<double> rowsZMm)
    {
        ArgumentNullException.ThrowIfNull(phantom);
        ArgumentNullException.ThrowIfNull(placement);
        ArgumentNullException.ThrowIfNull(rowsZMm);
        Transform3 place = placement.ToTransform();
        var leaves = new List<Leaf>();
        foreach (PhantomRegion r in phantom.AllRegions) Collect(r.Solid, place, leaves);
        var result = new int[rowsZMm.Count];
        var first = new Dictionary<string, int>(StringComparer.Ordinal);
        var signature = new StringBuilder();
        for (int row = 0; row < rowsZMm.Count; row++)
        {
            double z = rowsZMm[row];
            signature.Clear();
            bool alone = false;
            for (int l = 0; l < leaves.Count && !alone; l++)
            {
                Leaf leaf = leaves[l];
                if (z < leaf.ZMinMm - FaceMarginMm || z > leaf.ZMaxMm + FaceMarginMm) continue; // not cut
                alone = !leaf.Prism || Math.Abs(z - leaf.ZMinMm) <= FaceMarginMm || Math.Abs(z - leaf.ZMaxMm) <= FaceMarginMm;
                signature.Append(l).Append(',');
            }
            string key = signature.ToString();
            if (alone) result[row] = row;
            else if (first.TryGetValue(key, out int earlier)) result[row] = earlier;
            else first[key] = result[row] = row;
        }
        return result;
    }

    /// <summary>The leaves of <paramref name="spec"/> placed by <paramref name="parent"/>, as <see cref="SolidSpec.Build(Transform3)"/> composes them.</summary>
    private static void Collect(SolidSpec spec, Transform3 parent, List<Leaf> into)
    {
        Transform3 toWorld = parent * (spec.Transform?.ToTransform() ?? Transform3.Identity);
        switch (spec)
        {
            case UnionSpec u: Collect(u.Left, toWorld, into); Collect(u.Right, toWorld, into); break;
            case IntersectionSpec i: Collect(i.Left, toWorld, into); Collect(i.Right, toWorld, into); break;
            case DifferenceSpec d: Collect(d.Left, toWorld, into); Collect(d.Right, toWorld, into); break;
            case BoxSpec b: into.Add(Prism(toWorld, b.SizeMm.Z / 2.0, spec)); break;
            case CylinderSpec c: into.Add(Prism(toWorld, c.LengthMm / 2.0, spec)); break;
            default: into.Add(NotPrism(spec.Build(parent))); break;
        }
    }

    /// <summary>A box or cylinder of half-length <paramref name="halfZMm"/> along its local z: a prism when its axis maps onto ±z exactly.</summary>
    private static Leaf Prism(Transform3 toWorld, double halfZMm, SolidSpec spec)
    {
        Vec3 ez = toWorld.TransformVector(new Vec3(0, 0, 1)), ex = toWorld.TransformVector(new Vec3(1, 0, 0)), ey = toWorld.TransformVector(new Vec3(0, 1, 0));
        // exact zeros: z never enters the local x and y, nor x and y the local z (a rotation about z leaves 1 − 1e-16 on the diagonal, harmless)
        bool axisAlongZ = ez.X == 0.0 && ez.Y == 0.0 && ex.Z == 0.0 && ey.Z == 0.0 && Math.Abs(Math.Abs(ez.Z) - 1.0) < AxisTolerance;
        if (!axisAlongZ) return NotPrism(BoundsOf(toWorld, spec));
        double zc = toWorld.Translation.Z;
        return new Leaf(true, zc - halfZMm, zc + halfZMm);
    }

    private static Box3 BoundsOf(Transform3 toWorld, SolidSpec spec) => spec switch
    {
        BoxSpec b => new Box(b.SizeMm * 0.5, toWorld).Bounds,
        CylinderSpec c => new EllipticCylinder(c.RadiusXMm, c.RadiusYMm, c.LengthMm * 0.5, toWorld).Bounds,
        _ => throw new ArgumentOutOfRangeException(nameof(spec)),
    };

    private static Leaf NotPrism(ISolid solid) => NotPrism(solid.Bounds);

    private static Leaf NotPrism(Box3 bounds) =>
        bounds.IsEmpty ? new Leaf(true, double.PositiveInfinity, double.NegativeInfinity) : new Leaf(false, bounds.Min.Z, bounds.Max.Z);
}
