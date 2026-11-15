using System.Diagnostics;
using System.Globalization;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Steps 5.3 and 5.3c (explicit), noise and scatter off. 5.3: the per-channel water correction leaves a 200 mm water cylinder flat,
/// centre to edge ≤ 1 HU, with the Realistic recipe (1 keV spectrum). 5.3c: with the two-pass bone correction the ACR bone mimic
/// reads inside the acr-ct-2017 range (+850 to +970 HU) at 120 kV and within 20 HU of its reference-spectrum value, and its kV trend
/// follows the user's go.Top sweep (1268.5 / 1065.3 / 947.1 / 867.3 HU at 80/100/120/140 kV) within ±3 %. Report:
/// %TEMP%/olympus-bhc-report.txt.
/// </summary>
public class BeamHardeningPhysicsTests
{
    private const double CentreRoiMm = 10.0;
    private const double EdgeRoiMm = 8.0;
    private const double EdgeRadiusMm = 85.0;
    private const double FlatnessToleranceHu = 1.0;
    private const double InsertRoiMm = 8.75; // the user's ROI (digest F §2)
    private const double AcrBoneMinHu = 850.0, AcrBoneMaxHu = 970.0;
    private const double ReferenceToleranceHu = 20.0;
    private const double TrendTolerance = 0.03;
    private const double BoneXMm = 44.3, BoneYMm = -44.3;

    private static readonly (double Kv, double Measured)[] UserBone = [(80, 1268.5), (100, 1065.3), (120, 947.1), (140, 867.3)];

    private static string Report => Path.Combine(Path.GetTempPath(), "olympus-bhc-report.txt");

    private static CtAcquisitionRequest Request(string phantom, double kv, SimulationRecipe recipe) => new()
    {
        Phantom = BuiltInDefinitions.Phantoms.Get(phantom),
        Unit = Unit,
        Kv = kv,
        MAs = 110,
        Recipe = recipe with { QuantumNoise = false, Scatter = Olympus.Simulation.Compute.ScatterModel.Off },
        Kernel = FbpKernel.Standard,
    };

    [Fact(Explicit = true)]
    public void Water_correction_leaves_a_200_mm_water_cylinder_flat_to_1_hu()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        var pipeline = new CtAcquisitionPipeline(ComputeResolver.Resolve(ComputeOptions.Default));
        var lines = new List<string>();
        var failures = new List<string>();
        foreach (double kv in new[] { 80.0, 120.0, 140.0 })
        {
            CtImageVolume v = pipeline.Run(Request("water-200@1", kv, SimulationRecipe.Realistic), null, ct).Volume;
            var grid = ReconstructionGrid.ForFieldOfView(v.Columns, v.FieldOfViewMm);
            double centre = RoiMean(v.Hu, grid, 0, 0, CentreRoiMm);
            double[] edges = Enumerable.Range(0, 4).Select(k => RoiMean(v.Hu, grid, EdgeRadiusMm * Math.Cos(k * Math.PI / 2), EdgeRadiusMm * Math.Sin(k * Math.PI / 2), EdgeRoiMm)).ToArray();
            double worst = edges.Max(e => Math.Abs(e - centre));
            string line = string.Create(CultureInfo.InvariantCulture,
                $"water-200, {kv} kV, Realistic: centre {centre:F2} HU, edges {string.Join(" / ", edges.Select(e => e.ToString("F2", CultureInfo.InvariantCulture)))} HU, worst |edge - centre| {worst:F2} HU");
            lines.Add(line);
            if (worst > FlatnessToleranceHu) failures.Add(line);
        }
        File.AppendAllLines(Report, lines);
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    [Fact(Explicit = true)]
    public void Bone_correction_brings_the_acr_bone_mimic_to_its_reference_and_the_users_kv_trend()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        var pipeline = new CtAcquisitionPipeline(ComputeResolver.Resolve(ComputeOptions.Default));
        CultureInfo c = CultureInfo.InvariantCulture;
        PhantomMaterial mimic = PhantomMaterialLibrary.BuiltIn.Resolve("acr-bone-mimic");
        var lines = new List<string> { "ACR module 1 bone mimic (ROI r 8.75 mm), noise and scatter off, Standard kernel" };
        var failures = new List<string>();
        double Bone(double kv, SimulationRecipe recipe)
        {
            CtImageVolume v = pipeline.Run(Request("acr-ct-464@1", kv, recipe), null, ct).Volume;
            return RoiMean(v.Hu, ReconstructionGrid.ForFieldOfView(v.Columns, v.FieldOfViewMm), BoneXMm, BoneYMm, InsertRoiMm);
        }
        SimulationRecipe quadrature = SimulationRecipe.Realistic with { UseSpectralQuadrature = true };
        foreach (var (kv, measured) in UserBone)
        {
            double withBone = Bone(kv, quadrature), waterOnly = Bone(kv, quadrature with { BoneBeamHardeningCorrection = false });
            double reference = CtNumberReference.Hu(mimic, kv);
            string line = string.Create(c,
                $"{kv} kV (Realistic + quadrature): bone {withBone:F1} HU (water-only {waterOnly:F1}), reference {reference:F1}, user {measured:F1} ({100 * (withBone / measured - 1):+0.0;-0.0} %)");
            lines.Add(line);
            if (Math.Abs(withBone / measured - 1.0) > TrendTolerance) failures.Add(line);
        }
        double full = Bone(120, SimulationRecipe.Realistic with { UseSpectralQuadrature = false });
        double ref120 = CtNumberReference.Hu(mimic, 120);
        string fullLine = string.Create(c, $"120 kV (Realistic, 1 keV spectrum): bone {full:F1} HU, reference {ref120:F1} (diff {full - ref120:+0.0;-0.0}), acr-ct-2017 range {AcrBoneMinHu}-{AcrBoneMaxHu}");
        lines.Add(fullLine);
        if (full < AcrBoneMinHu || full > AcrBoneMaxHu || Math.Abs(full - ref120) > ReferenceToleranceHu) failures.Add(fullLine);
        File.AppendAllLines(Report, lines);
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    [Fact(Explicit = true)]
    public void Report_the_preview_cost_of_the_bone_correction()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        var pipeline = new CtAcquisitionPipeline(ComputeResolver.Resolve(ComputeOptions.Default), new InMemoryStageCache());
        CtAcquisitionRequest on = Request("acr-ct-464@1", 120, SimulationRecipe.Preview) with { Recipe = SimulationRecipe.Preview }; // noise on
        CtAcquisitionRequest off = on with { Recipe = on.Recipe with { BoneBeamHardeningCorrection = false } };
        pipeline.Run(on, null, ct); // warm: primary, calibration and both corrections cached
        pipeline.Run(off, null, ct);
        double Best(CtAcquisitionRequest r)
        {
            double best = double.MaxValue;
            for (int i = 0; i < 5; i++)
            {
                var sw = Stopwatch.StartNew();
                pipeline.Run(r with { MAs = 100 + i }, null, ct); // a new mAs: noise and reconstruction rerun
                best = Math.Min(best, sw.Elapsed.TotalMilliseconds);
            }
            return best;
        }
        double tOn = Best(on), tOff = Best(off);
        File.AppendAllLines(Report, [string.Create(CultureInfo.InvariantCulture,
            $"Preview warm run (noise + reconstruction), {Environment.ProcessorCount} cores: bone correction on {tOn:F0} ms, off {tOff:F0} ms, cost {tOn - tOff:F0} ms")]);
    }
}
