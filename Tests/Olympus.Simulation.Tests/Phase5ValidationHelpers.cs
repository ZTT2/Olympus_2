using System.Globalization;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Pipeline;
using Olympus.Simulation.Truth;

namespace Olympus.Simulation.Tests;

/// <summary>Shared set-up and image measurements of <see cref="Phase5ValidationPhysicsTests"/> (the internal ones are also used by <see cref="SiemensKernelRealismPhysicsTests"/>).</summary>
public partial class Phase5ValidationPhysicsTests
{
    private static readonly string Report = Path.Combine(Path.GetTempPath(), "olympus-phase5-report.txt");
    private static readonly PhantomDefinition Acr = BuiltInDefinitions.Phantoms.Get("acr-ct-464@1");

    /// <summary>Kernel tables on disk, so a re-run does not regenerate them (about two minutes per kV).</summary>
    private static readonly IScatterKernelCache Kernels = new DirectoryScatterKernelCache(Path.Combine(Path.GetTempPath(), "olympus-scatter-kernels-p5"));

    /// <summary>One pipeline and stage cache for the whole class: runs that share a primary (same kV and slices) reuse it.</summary>
    private static readonly CtAcquisitionPipeline Shared = new(ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0) { ScatterKernels = Kernels }),
        new InMemoryStageCache());

    private static readonly CultureInfo C = CultureInfo.InvariantCulture;

    private static void Log(string line) => File.AppendAllLines(Report, [line]);

    private static string F(double v, string format = "F1") => v.ToString(format, C);

    /// <summary>The reference: noise-free, scatter-free polyenergetic Realistic reconstruction with the ideal water correction (and the bone correction).</summary>
    private static SimulationRecipe ReferenceRecipe => SimulationRecipe.Realistic with { Scatter = ScatterModel.Off, QuantumNoise = false };

    internal static CtAcquisitionRequest Request(double kv, double[] slicesZMm, SimulationRecipe recipe, double mAs = PresetMAs, IReconKernel? kernel = null, ulong seed = 1,
        double sliceMm = PresetSliceMm, double fieldOfViewMm = PresetFovMm) => new()
    {
        Phantom = Acr,
        Unit = CtTestHelpers.Unit,
        Kv = kv,
        MAs = mAs,
        SliceZMm = slicesZMm,
        SliceThicknessMm = sliceMm,
        Recipe = recipe,
        Kernel = kernel ?? FbpKernel.Standard,
        FieldOfViewMm = fieldOfViewMm,
        Seed = seed,
    };

    internal static CtImageVolume Run(CtAcquisitionRequest r, out SimulationFingerprint fingerprint)
    {
        CtAcquisitionResult result = Shared.Run(r, null, TestContext.Current.CancellationToken);
        fingerprint = result.Fingerprint;
        return result.Volume;
    }

    internal static CtImageVolume Run(CtAcquisitionRequest r) => Run(r, out _);

    private static int SliceAt(CtImageVolume v, double z) => CtImageMeasure.SliceAt(v, z);

    /// <summary>Mean and SD of the pixels of slice z whose centre lies within <paramref name="radiusMm"/> of (x, y) (<see cref="CtImageMeasure.Roi"/>).</summary>
    internal static (double Mean, double Sd) Roi(CtImageVolume v, double z, double x, double y, double radiusMm)
    {
        RoiReading r = CtImageMeasure.Roi(v, SliceAt(v, z), x, y, radiusMm);
        Assert.True(r.Pixels > 1, "empty ROI");
        return (r.MeanHu, r.SdHu);
    }

    /// <summary>SD of the pixel-wise difference <paramref name="a"/> − <paramref name="b"/> within <paramref name="radiusMm"/> of the centre of slice z (<see cref="CtImageMeasure.DifferenceSd"/>).</summary>
    internal static double DifferenceSd(CtImageVolume a, CtImageVolume b, double z, double radiusMm) =>
        CtImageMeasure.DifferenceSd(a, SliceAt(a, z), b, SliceAt(b, z), 0, 0, radiusMm);

    /// <summary>Bilinear sample of slice z at (x, y) mm.</summary>
    private static double Sample(CtImageVolume v, double z, double x, double y) => CtImageMeasure.Sample(v, SliceAt(v, z), x, y);

    private static double X(CtImageVolume v, int col) => CtImageMeasure.X(v, col);

    private static double Y(CtImageVolume v, int row) => CtImageMeasure.Y(v, row);

    /// <summary>The scanner-frame (x, y) of a region's own translation (the default placement flips y).</summary>
    private static (double X, double Y) Centre(string regionId)
    {
        PhantomRegion r = Acr.AllRegions.Single(x => x.Id == regionId);
        Vec3 t = r.Solid.Transform!.TranslationMm;
        return (t.X, -t.Y);
    }

    /// <summary>Module-1 inserts: name, scanner-frame centre, acr-ct-2017 range (digest A, ACR 2017 manual p74), and whether water-like (±3 HU against the reference).</summary>
    private static readonly (string Name, double X, double Y, double Lo, double Hi, bool WaterLike)[] Inserts =
    [
        ("polyethylene", -AcrOffset, -AcrOffset, -107, -84, true), ("bone", AcrOffset, -AcrOffset, 850, 970, false),
        ("acrylic", -AcrOffset, AcrOffset, 110, 135, true), ("air", AcrOffset, AcrOffset, -1005, -970, false),
        ("water", -AcrOffset * Math.Sqrt(2.0), 0.0, -7, 7, true),
    ];

    private const double AcrOffset = Olympus.Simulation.Phantoms.BuiltIns.AcrCt464.InsertOffsetMm;

    /// <summary>ROI radius in the 25 mm inserts: 200 mm² (ACR 2004 testing instructions §5.2, digest A).</summary>
    private static readonly double InsertRoiMm = Math.Sqrt(200.0 / Math.PI);

    /// <summary>Insert means (HU) of slice z.</summary>
    private static Dictionary<string, double> InsertMeans(CtImageVolume v, double z) =>
        Inserts.ToDictionary(i => i.Name, i => Roi(v, z, i.X, i.Y, InsertRoiMm).Mean);

    private static string Describe(Dictionary<string, double> hu) => string.Join(", ", hu.Select(p => $"{p.Key} {F(p.Value)}"));

    /// <summary>
    /// ACR uniformity: 400 mm² ROIs at the centre and at 12, 3, 6, 9 o'clock one ROI diameter in from the 100 mm edge (digest A);
    /// returns the centre mean and the four edge-minus-centre differences.
    /// </summary>
    private static (double Centre, double[] EdgeMinusCentre) Uniformity(CtImageVolume v, double z)
    {
        double r = Math.Sqrt(400.0 / Math.PI), at = 100.0 - 2 * r;
        double centre = Roi(v, z, 0, 0, r).Mean;
        double[] edges = new[] { (0.0, -at), (at, 0.0), (0.0, at), (-at, 0.0) }.Select(p => Roi(v, z, p.Item1, p.Item2, r).Mean - centre).ToArray();
        return (centre, edges);
    }

    internal const double RoseFactor = BarPatternMeasure.RoseFactor;

    /// <summary>Per bar pattern of slice z (<see cref="BarPatternMeasure"/>); <paramref name="noiseSdHu"/> is the pixel noise SD of a uniform region of the same image.</summary>
    internal static List<BarVisibility> Bars(CtImageVolume v, double z, double noiseSdHu) =>
        BarPatternMeasure.Measure(v, SliceAt(v, z), BarPatternMeasure.Locate(Acr, Olympus.Simulation.Phantoms.PhantomPlacement.Default), noiseSdHu).ToList();

    /// <summary>Limiting resolution (<see cref="BarPatternMeasure.Limiting"/>), lp/cm.</summary>
    internal static double Limiting(List<BarVisibility> bars) => BarPatternMeasure.Limiting(bars);

    /// <summary>
    /// Slice width from a wire ramp (ACR 2004 §5.9): each wire's brightness is the mean over ±1.5 mm along it at its in-plane position
    /// minus the local background (±6–8 mm beside the ramp); wires at least half as bright as the brightest wires (mean of the top three)
    /// are counted; width = count × the ramp's 0.5 mm z step.
    /// </summary>
    private static (double WidthMm, int Count) SliceWidth(CtImageVolume v, double z, string ramp)
    {
        SliceWidthReading r = SliceWidthMeasure.Measure(v, SliceAt(v, z), Acr, Olympus.Simulation.Phantoms.PhantomPlacement.Default, ramp);
        return (r.WidthMm, r.WireCount);
    }
}
