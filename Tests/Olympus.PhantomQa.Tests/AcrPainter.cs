using Olympus.PhantomQa;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.BuiltIns;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Raster;
using Olympus.Simulation.Truth;

namespace Olympus.PhantomQa.Tests;

/// <summary>
/// Paints the ACR CT phantom (with the real phantom's 70 mm bar ring) at a known pose as a noise-free or noisy HU volume: every pixel
/// centre takes its region's spectrum-estimate CT number at 120 kV, air outside. No simulation run, so the locator's geometry is
/// tested exactly.
/// </summary>
internal static class AcrPainter
{
    /// <summary>The real phantom's bar-pattern ring radius (measured on the user's scans), mm.</summary>
    public const double RealBarRingMm = 70.0;

    public static readonly PhantomDefinition Phantom = AcrCt464.Build(AcrCt464Options.Default with { BarRingRadiusMm = RealBarRingMm });

    /// <summary>A 180° turn about y: the phantom end over end.</summary>
    public static readonly Transform3 EndOverEnd = new(-1, 0, 0, 0, 1, 0, 0, 0, -1, Vec3.Zero);

    public static Transform3 Pose(double x = 0, double y = 0, double z = 0, double rotationDeg = 0, bool reversed = false)
    {
        var t = new PhantomPlacement(x, y, z, rotationDeg, PatientOrientation.HeadFirst).ToTransform();
        return reversed ? t * EndOverEnd : t;
    }

    public static IReadOnlyList<double> Range(double from, double to, double step) =>
        Enumerable.Range(0, (int)Math.Round((to - from) / step) + 1).Select(i => from + i * step).ToArray();

    public static CtImageVolume Paint(Transform3 pose, IReadOnlyList<double> z, int size = 256, double spacingMm = 0.85, double noiseSd = 0,
        double sliceMm = 5, int seed = 7)
    {
        var compiled = CompiledPhantom.Compile(Phantom, pose);
        var hu = new float[compiled.Labels.Count + 1];
        hu[0] = -1000;
        foreach (var label in compiled.Labels.Where(l => l.Label != 0))
            hu[label.Label] = (float)GroundTruth.SpectrumEstimateHu(Phantom, PhantomMaterialLibrary.BuiltIn, label.RegionId, 120);
        double first = -(size - 1) / 2.0 * spacingMm;
        var values = new float[z.Count * size * size];
        Parallel.For(0, z.Count, s =>
        {
            var random = new Random(seed + s);
            for (int row = 0; row < size; row++)
                for (int col = 0; col < size; col++)
                {
                    float v = hu[compiled.LabelAt(new Vec3(first + col * spacingMm, first + row * spacingMm, z[s]))];
                    if (noiseSd > 0) v += (float)(noiseSd * Gaussian(random));
                    values[(s * size + row) * size + col] = v;
                }
        });
        return new CtImageVolume
        {
            Columns = size, Rows = size, PixelSpacingMm = spacingMm, SliceThicknessMm = sliceMm, FirstPixelCentreMm = (first, first),
            SliceCentresZMm = z.ToArray(), Hu = values, Method = "FBP", Kernel = "Standard",
        };
    }

    /// <summary>The volume as a viewer series, its slices in reverse z order (so the analyzer must sort) and numbered from 0.</summary>
    public static QaSeries Series(CtImageVolume v, bool tilted = false)
    {
        int plane = v.Rows * v.Columns;
        var slices = Enumerable.Range(0, v.SliceCentresZMm.Count).Reverse().Select((s, viewer) => new QaSlice(
            v.Hu.AsSpan(s * plane, plane).ToArray(), v.Rows, v.Columns, v.PixelSpacingMm, v.PixelSpacingMm,
            [v.FirstPixelCentreMm.X, v.FirstPixelCentreMm.Y, v.SliceCentresZMm[s]], [1, 0, 0, 0, 1, 0], viewer)).ToList();
        var attributes = new Dictionary<string, string>
        {
            [QaAttributes.SliceThicknessMm] = v.SliceThicknessMm.ToString(System.Globalization.CultureInfo.InvariantCulture),
            [QaAttributes.GantryTiltDeg] = tilted ? "5" : "0",
        };
        return new QaSeries("CT", "HU", slices, attributes);
    }

    private static double Gaussian(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());
}
