using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.BuiltIns;
using Olympus.Simulation.Raster;
using Olympus.Simulation.Truth;

namespace Olympus.PhantomQa.Ct;

/// <summary>
/// A noise-free ACR CT phantom at a known pose, as a CT-number function of the patient frame: every point takes its region's
/// spectrum-estimate CT number at 120 kV, air outside. The bar ring is the real phantom's (measured on the user's scans), so the
/// locator meets what it meets on a scanner. For tests, checks and synthetic demonstration series; never a measured image.
/// </summary>
public static class AcrCt464Synthetic
{
    /// <summary>The real phantom's bar-pattern ring radius, mm (the built-in model assumes 50 mm).</summary>
    public const double RealBarRingMm = 70.0;

    public static PhantomDefinition Phantom { get; } = AcrCt464.Build(AcrCt464Options.Default with { BarRingRadiusMm = RealBarRingMm });

    /// <summary>A 180° turn about y: the phantom end over end.</summary>
    public static Transform3 EndOverEnd { get; } = new(-1, 0, 0, 0, 1, 0, 0, 0, -1, Vec3.Zero);

    /// <summary>The phantom-to-patient transform of an offset (mm), a rotation about z (degrees) and, optionally, end over end.</summary>
    public static Transform3 Pose(double x = 0, double y = 0, double z = 0, double rotationDeg = 0, bool reversed = false)
    {
        var t = new PhantomPlacement(x, y, z, rotationDeg, PatientOrientation.HeadFirst).ToTransform();
        return reversed ? t * EndOverEnd : t;
    }

    /// <summary>The CT number (HU) at patient (x, y, z) mm of the phantom at <paramref name="pose"/>; safe to call from several threads.</summary>
    public static Func<double, double, double, double> Hu(Transform3 pose)
    {
        var compiled = CompiledPhantom.Compile(Phantom, pose);
        var hu = new double[compiled.Labels.Count + 1];
        hu[0] = -1000;
        foreach (var label in compiled.Labels.Where(l => l.Label != 0))
            hu[label.Label] = GroundTruth.SpectrumEstimateHu(Phantom, PhantomMaterialLibrary.BuiltIn, label.RegionId, 120);
        return (x, y, z) => hu[compiled.LabelAt(new Vec3(x, y, z))];
    }
}
