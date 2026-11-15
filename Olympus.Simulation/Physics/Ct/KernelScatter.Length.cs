using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Physics.Ct;

public static partial class KernelScatter
{
    /// <summary>
    /// Farthest material from the field centre along z that the kernels model, mm: scatter generated in the collimated field and
    /// scattered again this far out barely returns to the detector (the previous fixed 300 mm cylinders were ±150 mm).
    /// </summary>
    public const double ScatterReachMm = 150.0;

    /// <summary>Bin of the object lengths below and above the field centre, mm (one kernel table per bin pair).</summary>
    public const double LengthBinMm = 20.0;

    /// <summary>Step of the z-line sampling of <see cref="ObjectExtent"/>, mm.</summary>
    private const double LengthSampleStepMm = 1.0;

    /// <summary>In-plane offset of the four off-axis z lines of <see cref="ObjectExtent"/>, mm (inside any phantom large enough to scatter).</summary>
    private const double LengthLineOffsetMm = 25.0;

    /// <summary>Density of water, g/cm³ (the reference of the water-equivalent length).</summary>
    private static double WaterDensity => BuiltInMaterials.Water.DensityGPerCm3.Value;

    /// <summary>
    /// The water-equivalent length of <paramref name="placed"/> (placed with the field centre at z = 0) below and above the field
    /// centre, mm, for the kernel and calibration cylinders (<see cref="ScatterKernelSpec.ObjectBelowMm"/>): along five lines parallel
    /// to z (the axis and four lines <see cref="LengthLineOffsetMm"/> off it) the mass density of the regions (the world medium
    /// excluded) relative to water is integrated from the centre out to ±<see cref="ScatterReachMm"/>, averaged over the lines and
    /// rounded to <see cref="LengthBinMm"/>. Kernels are symmetric in ±z, so the pair is returned shorter side first (a mirrored object
    /// shares a table); at least one bin in total.
    /// </summary>
    public static (double BelowMm, double AboveMm) ObjectExtent(CompiledPhantom placed, PhantomMaterialLibrary materials)
    {
        ArgumentNullException.ThrowIfNull(placed);
        ArgumentNullException.ThrowIfNull(materials);
        double[] relative = placed.Labels.Select(l => l.Label == 0 ? 0.0 : materials.Resolve(l.MaterialKey).DensityGPerCm3.Value * l.DensityScale / WaterDensity)
            .ToArray();
        (double X, double Y)[] lines = [(0, 0), (LengthLineOffsetMm, 0), (-LengthLineOffsetMm, 0), (0, LengthLineOffsetMm), (0, -LengthLineOffsetMm)];
        int steps = (int)Math.Round(ScatterReachMm / LengthSampleStepMm);
        double below = 0.0, above = 0.0;
        foreach ((double x, double y) in lines)
            for (int k = 0; k < steps; k++)
            {
                double z = (k + 0.5) * LengthSampleStepMm;
                above += relative[placed.LabelAt(new Vec3(x, y, z))] * LengthSampleStepMm;
                below += relative[placed.LabelAt(new Vec3(x, y, -z))] * LengthSampleStepMm;
            }
        double lo = Bin(Math.Min(below, above) / lines.Length), hi = Bin(Math.Max(below, above) / lines.Length);
        return lo + hi > 0 ? (lo, hi) : (0.0, LengthBinMm);
    }

    private static double Bin(double mm) => Math.Min(ScatterReachMm, Math.Round(mm / LengthBinMm, MidpointRounding.AwayFromZero) * LengthBinMm);
}
