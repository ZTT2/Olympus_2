using System.Diagnostics;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 3.8 end to end: a real Preview run of the ACR phantom at 120 kV; insert HU within ±15 HU of the reference-spectrum HU
/// (<see cref="CtNumberReference"/>), the bone mimic within <see cref="BoneToleranceHu"/>: with only the water beam-hardening correction it
/// read about 130 HU low (rays through it cross 150–200 mm of the phantom, the reference assumes 100 mm of water); the two-pass bone
/// correction (step 5.3c, on in Preview: about 0.2 s per run) brings it to about −11 HU, and 20 HU leaves a margin for the noise.
/// Wall times (cold: empty cache; warm: only mAs changed) and per-stage times go to
/// %TEMP%/olympus-preview-report.txt.
/// </summary>
public class PipelinePreviewTests
{
    private const double Kv = 120.0;
    private const double ToleranceHu = 15.0;
    private const double RoiMm = 6.0;
    private const double BoneToleranceHu = 20.0;
    private const double ExtraHardeningWaterMm = 100.0; // the reference's 100 mm plus this: the hardening of a ray through the phantom centre

    /// <summary>Where the primary stage's time goes (a second, already-JIT-compiled pass of each piece).</summary>
    private static string Breakdown(CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        CtBeam beam = CtBeam.ForUnit(Unit, Kv);
        ProjectorSpectrum full = ProjectorSpectrum.EnergyIntegrating(beam);
        double tBeam = sw.Elapsed.TotalMilliseconds;
        ProjectorSpectrum reduced = SpectralQuadrature.Reduce(full);
        double tQuad = sw.Elapsed.TotalMilliseconds - tBeam;
        FanBeamGeometry g = UnitGeometry(SimulationRecipe.Preview.Views);
        var phantom = Raster.CompiledPhantom.Compile(BuiltInDefinitions.Phantoms.Get("acr-ct-464@1"), PhantomPlacement.Default);
        double t0 = sw.Elapsed.TotalMilliseconds;
        var proj = new AnalyticProjector(phantom, PhantomMaterialLibrary.BuiltIn, g, reduced, new ProjectorOptions { DetectorSubRays = 3, FocalSpotSubRays = 3 });
        double tCtor = sw.Elapsed.TotalMilliseconds - t0;
        proj.Project([0.0], ct);
        double tProj = sw.Elapsed.TotalMilliseconds - t0 - tCtor;
        return FormattableString.Invariant(
            $"Breakdown: beam + 1 keV channel spectra {tBeam:F0} ms, quadrature {tQuad:F0} ms (nodes {reduced.MaxEnergiesPerChannel} max), projector set-up {tCtor:F0} ms, projection {tProj:F0} ms ({tProj / g.ViewsPerRotation:F2} ms/view)");
    }

    [Fact]
    public void Preview_of_the_acr_phantom_gives_reference_spectrum_hu()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        var pipeline = new CtAcquisitionPipeline(ComputeResolver.Resolve(ComputeOptions.Default), new InMemoryStageCache());
        var request = new CtAcquisitionRequest
        {
            Phantom = BuiltInDefinitions.Phantoms.Get("acr-ct-464@1"),
            Unit = Unit,
            Kv = Kv,
            MAs = 200,
            Recipe = SimulationRecipe.Preview,
            Kernel = FbpKernel.Standard,
            Seed = 3,
        };
        var stageTimes = new Dictionary<string, double>();
        var clock = Stopwatch.StartNew();
        double start = 0.0;
        var progress = new SyncProgress<PipelineProgress>(p =>
        {
            if (p.Fraction == 0.0) start = clock.Elapsed.TotalMilliseconds;
            else if (p.Fraction == 1.0) stageTimes[p.Stage] = clock.Elapsed.TotalMilliseconds - start;
        });
        var cold = Stopwatch.StartNew();
        CtAcquisitionResult result = pipeline.Run(request, progress, ct);
        cold.Stop();
        var warm = Stopwatch.StartNew();
        pipeline.Run(request with { MAs = 100 }, null, ct);
        warm.Stop();

        CtImageVolume v = result.Volume;
        Assert.Equal(256, v.Columns);
        var grid = ReconstructionGrid.ForFieldOfView(v.Columns, Fbp.DefaultFieldOfViewMm);
        (string Name, string Material, double X, double Y)[] inserts =
        [
            ("polyethylene", "ldpe", -44.3, -44.3), ("bone", "acr-bone-mimic", 44.3, -44.3), ("acrylic", "pmma", -44.3, 44.3),
            ("air", "air-dry", 44.3, 44.3), ("water", "solid-water-ct", -62.649661, 0.0),
        ];
        var lines = new List<string>
        {
            FormattableString.Invariant($"Preview, ACR module 1, {Kv} kV, 200 mAs, Standard, {Environment.ProcessorCount} cores: cold {cold.Elapsed.TotalMilliseconds:F0} ms, warm (mAs changed) {warm.Elapsed.TotalMilliseconds:F0} ms"),
            "Stages (cold): " + string.Join(", ", stageTimes.Select(p => FormattableString.Invariant($"{p.Key} {p.Value:F0} ms"))),
        };
        var failures = new List<string>();
        foreach ((string name, string material, double x, double y) in inserts)
        {
            double hu = RoiMean(v.Hu, grid, x, y, RoiMm);
            PhantomMaterial m = PhantomMaterialLibrary.BuiltIn.Resolve(material);
            double reference = CtNumberReference.Hu(m, Kv);
            double hardened = CtNumberReference.Hu(m, CtNumberReference.Spectrum(Kv).Filter(BuiltInMaterials.Water, ExtraHardeningWaterMm));
            string line = FormattableString.Invariant(
                $"{name}: {hu:F1} HU, reference {reference:F1} HU, diff {hu - reference:F1} (reference spectrum after 200 mm water instead of 100: {hardened:F1} HU)");
            lines.Add(line);
            if (Math.Abs(hu - reference) > (name == "bone" ? BoneToleranceHu : ToleranceHu)) failures.Add(line);
        }
        lines.Add(Breakdown(ct));
        lines.Add(result.Fingerprint.ToJson());
        File.WriteAllLines(Path.Combine(Path.GetTempPath(), "olympus-preview-report.txt"), lines);
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }
}
