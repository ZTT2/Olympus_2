using System.Globalization;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.1a (explicit): image noise of the ACR uniformity module (module 3) through the full pipeline, Realistic geometry (512²,
/// 1000 views, 5 × 5 sub-rays) with the quadrature spectrum (for speed; it changes no noise), scatter off. Noise-only images are the
/// noisy reconstruction minus the noise-free one. (1) Scaling: SD ∝ 1/√mAs over 50–400 mAs and 1/√(slice) over 1.25–10 mm within ±3 %
/// (electronic noise off, a different seed per setting, ≥ 2,200 pixels per ROI taken 4 pixels apart, i.e. about one noise correlation
/// length, in each of 4 slices). (2) Absolute SD at 120 kV, 110 mAs, 5 mm, Standard kernel in a central ROI, beside the user's 4.6 HU,
/// and the SD ratios to 120 kV at 80/100/140 kV beside the user's 2.04/1.39/0.89 (informational; electronic noise on). Report:
/// %TEMP%/olympus-noise-report.txt.
/// </summary>
public class NoisePhysicsTests
{
    private static readonly double[] SlicesZMm = [70.0, 74.0, 86.0, 90.0]; // module 3, clear of the beads at z = 80
    private const double LatticeRoiRadiusMm = 70.0;
    private const int LatticeStep = 4;
    private const double CentreRoiRadiusMm = 20.0;
    private const double ScalingTolerance = 0.03;
    private const int MinimumLatticePixels = 2200;

    private static readonly SimulationRecipe Recipe = SimulationRecipe.Realistic with { UseSpectralQuadrature = true, Scatter = Olympus.Simulation.Compute.ScatterModel.Off };

    private static CtAcquisitionRequest Request(double kv, double mAs, double sliceMm, ulong seed, bool noise, bool electronic) => new()
    {
        Phantom = BuiltInDefinitions.Phantoms.Get("acr-ct-464@1"),
        Unit = Unit,
        Kv = kv,
        MAs = mAs,
        SliceZMm = SlicesZMm,
        SliceThicknessMm = sliceMm,
        Recipe = Recipe with { QuantumNoise = noise },
        Kernel = FbpKernel.Standard,
        Seed = seed,
        Detector = electronic ? EnergyIntegratingDetector.GenericGos : EnergyIntegratingDetector.GenericGos with { ElectronicNoiseSigmaCounts = 0.0 },
    };

    /// <summary>Noise-only image (noisy − noise-free), HU, all slices.</summary>
    private static float[] NoiseImage(CtAcquisitionPipeline pipeline, CtAcquisitionRequest noisy, CancellationToken ct)
    {
        float[] a = pipeline.Run(noisy, null, ct).Volume.Hu;
        float[] b = pipeline.Run(noisy with { Recipe = noisy.Recipe with { QuantumNoise = false } }, null, ct).Volume.Hu;
        return a.Select((v, i) => v - b[i]).ToArray();
    }

    private static (double Sd, int PerSlice) Sd(float[] img, ReconstructionGrid grid, double radiusMm, int step)
    {
        var v = new List<double>();
        int m = grid.Matrix, perSlice = 0;
        for (int s = 0; s < SlicesZMm.Length; s++)
        {
            int n = 0;
            for (int row = 0; row < m; row += step)
                for (int col = 0; col < m; col += step)
                {
                    double x = grid.X(col), y = grid.Y(row);
                    if (x * x + y * y >= radiusMm * radiusMm) continue;
                    v.Add(img[((long)s * m + row) * m + col]);
                    n++;
                }
            perSlice = n;
        }
        double mean = v.Average();
        return (Math.Sqrt(v.Sum(x => (x - mean) * (x - mean)) / (v.Count - 1)), perSlice);
    }

    [Fact(Explicit = true)]
    public void Noise_scales_with_mas_and_slice_thickness_and_is_reported_against_the_users_scans()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        var pipeline = new CtAcquisitionPipeline(ComputeResolver.Resolve(ComputeOptions.Default), new InMemoryStageCache());
        var grid = ReconstructionGrid.ForFieldOfView(Recipe.Matrix, Fbp.DefaultFieldOfViewMm);
        CultureInfo c = CultureInfo.InvariantCulture;
        var lines = new List<string> { string.Create(c, $"ACR module 3 (z {string.Join("/", SlicesZMm)} mm), Realistic geometry + quadrature, Standard kernel") };
        var failures = new List<string>();

        // (1) scaling, electronic noise off
        (double MAs, double Slice)[] settings = [(50, 5), (100, 5), (200, 5), (400, 5), (100, 1.25), (100, 2.5), (100, 10)];
        var sd = new Dictionary<(double, double), double>();
        ulong seed = 100;
        foreach (var (mAs, slice) in settings)
        {
            (double s, int perSlice) = Sd(NoiseImage(pipeline, Request(120, mAs, slice, seed++, true, false), ct), grid, LatticeRoiRadiusMm, LatticeStep);
            sd[(mAs, slice)] = s;
            if (perSlice < MinimumLatticePixels) failures.Add($"only {perSlice} lattice pixels per slice");
            lines.Add(string.Create(c, $"120 kV {mAs} mAs {slice} mm: SD {s:F3} HU ({perSlice} lattice pixels/slice x {SlicesZMm.Length} slices)"));
        }
        double reference = sd[(100, 5)];
        foreach (var (mAs, slice) in settings)
        {
            double expected = reference * Math.Sqrt(100.0 * 5.0 / (mAs * slice)), ratio = sd[(mAs, slice)] / expected;
            string line = string.Create(c, $"  {mAs} mAs {slice} mm: SD / (SD(100 mAs, 5 mm)·√(500/(mAs·mm))) = {ratio:F4}");
            lines.Add(line);
            if (Math.Abs(ratio - 1.0) > ScalingTolerance) failures.Add(line);
        }

        // (2) absolute SD and kV ratios at 110 mAs, 5 mm, electronic noise on
        var byKv = new Dictionary<double, double>();
        foreach (double kv in new[] { 80.0, 100.0, 120.0, 140.0 })
        {
            float[] img = NoiseImage(pipeline, Request(kv, 110, 5, 7, true, true), ct);
            byKv[kv] = Sd(img, grid, CentreRoiRadiusMm, 1).Sd;
            lines.Add(string.Create(c, $"{kv} kV 110 mAs 5 mm: centre ROI (r {CentreRoiRadiusMm} mm) SD {byKv[kv]:F2} HU; lattice r {LatticeRoiRadiusMm} mm SD {Sd(img, grid, LatticeRoiRadiusMm, LatticeStep).Sd:F2} HU"));
        }
        lines.Add(string.Create(c, $"Absolute SD at 120 kV, 110 mAs, 5 mm, Standard: {byKv[120]:F2} HU (user's go.Top Br40f: 4.6 HU; informational)"));
        (double Kv, double User)[] userRatios = [(80, 9.4 / 4.6), (100, 6.4 / 4.6), (140, 4.1 / 4.6)];
        foreach (var (kv, user) in userRatios)
        {
            double ratio = byKv[kv] / byKv[120];
            lines.Add(string.Create(c, $"SD({kv})/SD(120) = {ratio:F3} vs user {user:F3} ({100 * (ratio / user - 1):+0.0;-0.0} %; Phase 5 target within 20 %)"));
        }
        CtBeam beam = CtBeam.ForUnit(Unit, 120);
        lines.Add(string.Create(c, $"Tube output (SpekPy, after 2.5 mm Al + 0.1 mm Cu, before the bowtie): {TubeOutput.AirKermaMilliGrayPerMasAt1m(beam.BeforeBowtie):F4} mGy/mAs at 1 m; central ray after the bowtie {TubeOutput.AirKermaMilliGrayPerMasAt1m(beam.AtIsocentre):F4}"));
        File.WriteAllLines(Path.Combine(Path.GetTempPath(), "olympus-noise-report.txt"), lines);
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }
}
