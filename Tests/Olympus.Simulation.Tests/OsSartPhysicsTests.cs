using System.Globalization;
using System.Diagnostics;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus.Simulation.Raster;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.5 acceptance (explicit). (1) The ACR phantom projected monoenergetically at 70 keV (1000 views, 3 × 3 sub-rays), OS-SART onto
/// 512² over 250 mm, HU-calibrated on the water cylinder reconstructed the same way: uniform insert ROIs within <see cref="InsertToleranceHu"/>
/// of 1000·(μ − μ_w)/(μ_w − μ_air) and the data residual ‖Ax − b‖ falling at every iteration (TV off). (2) Noise and resolution: a water
/// cylinder at 120 kV, 110 mAs, 5 mm (Realistic geometry, scatter off, one noise realisation shared by every method) reconstructed
/// with FBP Standard and with OS-SART with and without TV; the SD in a central 40 mm radius ROI beside the system MTF (50 % and 10 %
/// points) of the same method measured on a noise-free 40 mm radius edge, at 100 % contrast and at 30 HU contrast (TV is nonlinear).
/// Reports: %TEMP%/olympus-ossart-acr-report.txt and olympus-ossart-noise-report.txt.
/// </summary>
public class OsSartPhysicsTests
{
    private const double Kev = 70.0;
    private const double InsertRoiMm = 6.0, InsertToleranceHu = 1.0;
    private const double NoiseRoiMm = 40.0;
    private const double LowContrastDensity = 0.03; // 30 HU against air
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// OS-SART with TV at the resolution of FBP Standard (see the noise report): 20 × 12, λ 1, weight 0.1; the high-contrast edge MTF 50 %
    /// is then 3.37 lp/cm (FBP 3.30) and the 30 HU edge's 2.81 lp/cm (FBP 3.29). A weight of 0.25 halves the noise but costs more low-contrast resolution.
    /// </summary>
    internal static readonly OsSartSettings TvSettings = new(Subsets: 20, Iterations: 12, Relaxation: 1.0, TvWeight: 0.1, TvSteps: 5, NonNegative: true);

    private static string F(double v) => v.ToString("F3", CultureInfo.InvariantCulture);

    [Fact(Explicit = true)]
    public void Acr_inserts_reconstruct_to_their_monoenergetic_hu_and_the_residual_falls()
    {
        FanBeamGeometry g = UnitGeometry(1000);
        var options = new ProjectorOptions { DetectorSubRays = 3, FocalSpotSubRays = 3 };
        ProjectorSpectrum mono = ProjectorSpectrum.Monoenergetic(Kev, g.Channels);
        var grid = ReconstructionGrid.ForFieldOfView(512, Fbp.DefaultFieldOfViewMm);
        Sinogram Sino(string key) => new AnalyticProjector(CompiledPhantom.Compile(BuiltInDefinitions.Phantoms.Get(key), PhantomPlacement.Default),
            PhantomMaterialLibrary.BuiltIn, g, mono, options).Project([0.0], Ct);
        Sinogram water = Sino("water-200@1"), acr = Sino("acr-ct-464@1");
        double Mu(string key) => MaterialMixing.LinearAttenuationPerCm(PhantomMaterialLibrary.BuiltIn.Resolve(key), Kev);
        double muW = Mu("water"), muAir = Mu("air-dry");
        (string Name, string Material, double X, double Y)[] inserts =
        [
            ("polyethylene", "ldpe", -44.3, -44.3), ("bone", "acr-bone-mimic", 44.3, -44.3), ("acrylic", "pmma", -44.3, 44.3),
            ("air", "air-dry", 44.3, 44.3), ("water", "solid-water-ct", -62.649661, 0.0),
        ];
        var lines = new List<string>();
        var failures = new List<string>();
        foreach (OsSartSettings s in new[] { new OsSartSettings(20, 10, 1.0), new OsSartSettings(20, 20, 1.0) })
        {
            var clock = Stopwatch.StartNew();
            HuCalibration cal = HuCalibration.Measure(OsSart.ReconstructMu(water, g, grid, s, cancellationToken: Ct), grid);
            var residuals = new List<double>();
            float[] mu = OsSart.ReconstructMu(acr, g, grid, s, cancellationToken: Ct, residuals: residuals);
            lines.Add($"{s.KeyText()}: {clock.Elapsed.TotalSeconds:F1} s; residual {residuals[0]:E4} -> {residuals[^1]:E4}; monotonic {residuals.Zip(residuals.Skip(1)).All(p => p.Second < p.First)}; curve {string.Join(" ", residuals.Select(r => r.ToString("E3", CultureInfo.InvariantCulture)))}");
            if (!residuals.Zip(residuals.Skip(1)).All(p => p.Second < p.First)) failures.Add(s.KeyText() + ": residual not monotonic");
            foreach ((string name, string material, double x, double y) in inserts)
            {
                double hu = cal.ToHu(RoiMean(mu, grid, x, y, InsertRoiMm)), expected = 1000.0 * (Mu(material) - muW) / (muW - muAir);
                lines.Add($"  {name}: {hu:F2} HU, expected {expected:F2}, diff {hu - expected:F2}");
                if (s.Iterations == 20 && Math.Abs(hu - expected) > InsertToleranceHu) failures.Add($"{name}: diff {hu - expected:F2} HU");
            }
        }
        File.WriteAllLines(Path.Combine(Path.GetTempPath(), "olympus-ossart-acr-report.txt"), lines);
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    private static double RoiSd(float[] hu, ReconstructionGrid grid, double radiusMm)
    {
        var v = new List<double>();
        for (int r = 0; r < grid.Matrix; r++)
            for (int c = 0; c < grid.Matrix; c++)
                if (Math.Sqrt(grid.X(c) * grid.X(c) + grid.Y(r) * grid.Y(r)) < radiusMm) v.Add(hu[r * grid.Matrix + c]);
        return Math.Sqrt(v.Variance());
    }

    private sealed record Method(string Name, ReconstructionMethod Kind, OsSartSettings? Settings);

    /// <summary>Noisy pipeline SD plus the noise-free edge MTF (high and 30 HU contrast) of one method.</summary>
    private static string Evaluate(Method m, CtAcquisitionPipeline pipeline, FanBeamGeometry g, Sinogram highEdge, Sinogram lowEdge, ReconstructionGrid grid, out double mtf50, out double sd)
    {
        SimulationRecipe recipe = (SimulationRecipe.Realistic with { Scatter = Olympus.Simulation.Compute.ScatterModel.Off, Method = m.Kind, OsSart = m.Settings ?? OsSartSettings.Default });
        var request = new CtAcquisitionRequest
        {
            Phantom = BuiltInDefinitions.Phantoms.Get("water-200@1"), Unit = Unit, Kv = 120, MAs = 110, SliceThicknessMm = 5.0, Recipe = recipe,
            Kernel = FbpKernel.Standard, Seed = 11,
        };
        CtAcquisitionResult result = pipeline.Run(request, null, Ct);
        sd = RoiSd(result.Volume.Hu, ReconstructionGrid.ForFieldOfView(result.Volume.Columns, request.FieldOfViewMm), NoiseRoiMm);
        float[] Recon(Sinogram s) => m.Kind == ReconstructionMethod.Fbp
            ? Fbp.ReconstructMu(s, g, FbpKernel.Standard, grid, cancellationToken: Ct)
            : OsSart.ReconstructMu(s, g, grid, m.Settings!, cancellationToken: Ct);
        EdgeMtf high = EdgeMtf.Measure(Recon(highEdge), grid), low = EdgeMtf.Measure(Recon(lowEdge), grid);
        mtf50 = high.FrequencyAt(0.5);
        return $"{m.Name}: noise SD {sd:F2} HU; high-contrast edge MTF 50 % at {F(mtf50)}, 10 % at {F(high.FrequencyAt(0.1))} lp/cm; 30 HU edge MTF 50 % at {F(low.FrequencyAt(0.5))}, 10 % at {F(low.FrequencyAt(0.1))} lp/cm";
    }

    private static (CtAcquisitionPipeline Pipeline, FanBeamGeometry G, Sinogram High, Sinogram Low, ReconstructionGrid Grid) Setup()
    {
        FanBeamGeometry g = UnitGeometry(1000);
        return (new CtAcquisitionPipeline(ComputeResolver.Resolve(ComputeOptions.Default), new InMemoryStageCache()), g,
            EdgeMtf.Sinogram(g, Ct), EdgeMtf.Sinogram(g, Ct, densityScale: LowContrastDensity), ReconstructionGrid.ForFieldOfView(512, Fbp.DefaultFieldOfViewMm));
    }

    [Fact(Explicit = true)]
    public void Report_noise_and_resolution_by_method()
    {
        var (pipeline, g, high, low, grid) = Setup();
        Method[] methods =
        [
            new("FBP Standard", ReconstructionMethod.Fbp, null),
            new("OS-SART 20x12 l1", ReconstructionMethod.OsSart, new OsSartSettings(20, 12, 1.0)),
            new("OS-SART 20x12 l1 TV0.1", ReconstructionMethod.OsSart, new OsSartSettings(20, 12, 1.0, 0.1, 5, true)),
            new("OS-SART 20x12 l1 TV0.25", ReconstructionMethod.OsSart, new OsSartSettings(20, 12, 1.0, 0.25, 5, true)),
            new("OS-SART 20x14 l1 TV0.25", ReconstructionMethod.OsSart, new OsSartSettings(20, 14, 1.0, 0.25, 5, true)),
            new("OS-SART 20x12 l1 TV0.25x2", ReconstructionMethod.OsSart, new OsSartSettings(20, 12, 1.0, 0.25, 2, true)),
        ];
        var lines = methods.Select(m => Evaluate(m, pipeline, g, high, low, grid, out _, out _)).ToList();
        File.WriteAllLines(Path.Combine(Path.GetTempPath(), "olympus-ossart-noise-report.txt"), lines);
    }

    [Fact(Explicit = true)]
    public void Os_sart_with_tv_has_lower_noise_than_fbp_standard_at_matched_resolution()
    {
        var (pipeline, g, high, low, grid) = Setup();
        string fbp = Evaluate(new("FBP Standard", ReconstructionMethod.Fbp, null), pipeline, g, high, low, grid, out double fbpMtf50, out double fbpSd);
        string tv = Evaluate(new("OS-SART + TV", ReconstructionMethod.OsSart, TvSettings), pipeline, g, high, low, grid, out double tvMtf50, out double tvSd);
        File.WriteAllLines(Path.Combine(Path.GetTempPath(), "olympus-ossart-tv-vs-fbp.txt"), [fbp, tv]);
        Assert.True(tvMtf50 >= 0.95 * fbpMtf50, $"OS-SART+TV MTF50 {tvMtf50:F2} is not at least 95 % of FBP's {fbpMtf50:F2} lp/cm");
        Assert.True(tvSd < fbpSd, $"OS-SART+TV SD {tvSd:F2} HU is not below FBP {fbpSd:F2} HU");
    }
}
