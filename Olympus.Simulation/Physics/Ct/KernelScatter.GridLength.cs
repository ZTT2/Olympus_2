using Olympus.Simulation.Geometry;
using Olympus.Simulation.Physics.Transport;

namespace Olympus.Simulation.Physics.Ct;

public static partial class KernelScatter
{
    /// <summary>
    /// <see cref="ObjectExtent(Raster.CompiledPhantom, Materials.PhantomMaterialLibrary)"/> for a transport grid already placed with the
    /// field centre at z = 0 (a voxel phantom's, <see cref="TransportGrid.FromCtVoxels"/>): the same five z lines, step, reach and bins,
    /// with each voxel's total density relative to water.
    /// </summary>
    public static (double BelowMm, double AboveMm) ObjectExtent(TransportGrid placed)
    {
        ArgumentNullException.ThrowIfNull(placed);
        (double X, double Y)[] lines = [(0, 0), (LengthLineOffsetMm, 0), (-LengthLineOffsetMm, 0), (0, LengthLineOffsetMm), (0, -LengthLineOffsetMm)];
        int steps = (int)Math.Round(ScatterReachMm / LengthSampleStepMm);
        double below = 0.0, above = 0.0;
        foreach ((double x, double y) in lines)
            for (int k = 0; k < steps; k++)
            {
                double z = (k + 0.5) * LengthSampleStepMm;
                above += placed.VoxelDensity(placed.VoxelAt(new Vec3(x, y, z))) / WaterDensity * LengthSampleStepMm;
                below += placed.VoxelDensity(placed.VoxelAt(new Vec3(x, y, -z))) / WaterDensity * LengthSampleStepMm;
            }
        double lo = Bin(Math.Min(below, above) / lines.Length), hi = Bin(Math.Max(below, above) / lines.Length);
        return lo + hi > 0 ? (lo, hi) : (0.0, LengthBinMm);
    }
}
