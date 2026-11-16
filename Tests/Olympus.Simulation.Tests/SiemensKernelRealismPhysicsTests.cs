using System.Globalization;
using System.Text.Json;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Pipeline;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.7d1 (explicit, physics tier): Siemens-style kernels against the user's scanners, with the numbers of
/// <c>Fixtures/simulation/real-kernel-targets.json</c> (technical values only). It also holds the Phase 5 "Verified when" rows for the
/// Siemens-style kernels (the generic Standard and Bone keep theirs in <see cref="Phase5ValidationPhysicsTests"/>):
/// <list type="bullet">
/// <item><b>Br38 inside the Siemens constancy band</b>, measured twice on <c>generic-ct-64@1</c> with the Realistic recipe: the
/// calibration's own noise-free 0.1 mm wire and, independently of the calibrator, the projected edge of a 40 mm water cylinder
/// (<see cref="EdgeMtf"/>, the method the generic Standard kernel was fitted with). <b>Independent:</b> ρ10 against the user's
/// Definition AS (5.71 ± 3 %, FBP). <b>Calibration replay</b> (its own test, named so): ρ50 3.31 ± 3 % (η passes through it).</item>
/// <item><b>Head noise ratios</b> (replay: η_H was fitted to them by least squares): Hr60/Hr40 3.9 ± 25 % and Hr56/Hr40 2.58 ± 25 % at
/// equal kV and mAs (100 kV, 196 mAs, 3 mm), noise SD of the noisy-minus-noise-free difference in a 40 mm radius ROI at the centre of ACR
/// 464 module 3 (Realistic recipe with scatter off: scatter adds no kernel dependence). The go.Top series are iterative: Hr40 and Hr60 at
/// strength 3, Hr56 at strength 2, so the Hr56 ratio is taken FBP-equivalent, 3.0 × 0.67/0.78 (the SAFIRE-style noise factors). The Hr56
/// target scaled from the raw go.Top numbers with the model's own 100/120 kV noise ratio and those factors is reported beside it.</item>
/// <item><b>Limiting resolution</b> with the Rose-type rule of <see cref="Phase5ValidationPhysicsTests"/> (bar–gap amplitude ≥ 3 × the
/// module-3 pixel noise SD, not aliased): ≥ 6 lp/cm with Br40 on the Adult Abdomen preset (120 kV, 200 mAs, 5 mm) and ≥ 8 lp/cm with
/// Bl60 on the High-Resolution Chest preset (140 kV, 150 mAs, 1 mm; the ACR asks 8 lp/cm on that protocol), Realistic recipe with Monte
/// Carlo scatter, 210 mm display field.</item>
/// </list>
/// Every number goes to %TEMP%/olympus-kernel-realism-report.txt (appended).
/// </summary>
public partial class SiemensKernelRealismPhysicsTests
{
    private const double ModuleThreeZMm = 80.0, BarsZMm = 119.0, NoiseRoiRadiusMm = 40.0;

    /// <summary>The module-3 centre ROI of the bar checks' noise SD: 400 mm², as in <see cref="Phase5ValidationPhysicsTests"/>.</summary>
    private static readonly double BarNoiseRoiMm = Math.Sqrt(400.0 / Math.PI);

    private static readonly string ReportPath = Path.Combine(Path.GetTempPath(), "olympus-kernel-realism-report.txt");
    private static readonly Lock ReportGate = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static void Report(string line)
    {
        lock (ReportGate) File.AppendAllText(ReportPath, line + Environment.NewLine);
    }

    private static string F(double v, string format = "0.000") => v.ToString(format, CultureInfo.InvariantCulture);

    private static string Pct(double ratio) => F(100 * (ratio - 1), "+0.0;-0.0") + " %";

    private static (double Lo, double Hi) Pair(JsonElement e) => (e[0].GetDouble(), e[1].GetDouble());

    /// <summary>The unit's modelled blur with the Realistic recipe's views and sub-rays.</summary>
    private static SystemMtf RealisticSystem()
    {
        SimulationRecipe r = SimulationRecipe.Realistic;
        FanBeamGeometry u = FanBeamGeometry.FromUnit(Unit);
        var g = new FanBeamGeometry(u.SourceToIsocentreMm, u.SourceToDetectorMm, u.Channels, u.ChannelPitchRad, u.QuarterDetectorOffset, r.Views,
            u.FocalSpotFwhmMm, u.DetectorApertureMm);
        return SystemMtf.For(g, r.DetectorSubRays, r.FocalSpotSubRays);
    }

    /// <summary>The kernel calibrated to <paramref name="system"/> (wire check included) and its projected-edge ρ50 and ρ10.</summary>
    private static (KernelCalibration Calibration, double EdgeRho50, double EdgeRho10) Measured(string name, SystemMtf system)
    {
        KernelCalibration c = KernelCalibrator.Calibrate(SiemensStyleKernel.Parse(name), system, cancellationToken: Ct);
        Sinogram edge = EdgeMtf.Sinogram(system.Geometry, Ct,
            new ProjectorOptions { DetectorSubRays = system.DetectorSubRays, FocalSpotSubRays = system.FocalSpotSubRays });
        var grid = ReconstructionGrid.ForFieldOfView(512, Fbp.DefaultFieldOfViewMm);
        EdgeMtf m = EdgeMtf.Measure(Fbp.ReconstructMu(edge, system.Geometry, c, grid, cancellationToken: Ct), grid);
        return (c, m.FrequencyAt(SiemensStyleTarget.HalfLevel), m.FrequencyAt(SiemensStyleTarget.TenthLevel));
    }

    /// <summary>
    /// Noise SD (HU) of each kernel: the noisy-minus-noise-free difference image in the 40 mm radius ROI at the centre of ACR 464 module 3,
    /// Realistic recipe with scatter off; the acquisition is shared by every kernel (only the reconstruction differs).
    /// </summary>
    private static Dictionary<string, double> NoiseSd(double kv, double mAs, double sliceMm, params string[] kernels)
    {
        SimulationRecipe noisy = SimulationRecipe.Realistic with { Scatter = ScatterModel.Off };
        var sd = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (string name in kernels)
        {
            SiemensStyleKernel k = SiemensStyleKernel.Parse(name);
            CtImageVolume a = Phase5ValidationPhysicsTests.Run(Phase5ValidationPhysicsTests.Request(kv, [ModuleThreeZMm], noisy, mAs, k, sliceMm: sliceMm));
            CtImageVolume b = Phase5ValidationPhysicsTests.Run(Phase5ValidationPhysicsTests.Request(kv, [ModuleThreeZMm], noisy with { QuantumNoise = false }, mAs, k, sliceMm: sliceMm));
            sd[name] = Phase5ValidationPhysicsTests.DifferenceSd(a, b, ModuleThreeZMm, NoiseRoiRadiusMm);
        }
        return sd;
    }

    private static bool Within(double value, double target, double relativeTolerance) => Math.Abs(value / target - 1.0) <= relativeTolerance;

    [Fact(Explicit = true)]
    public void Br38_is_inside_the_siemens_constancy_band_and_its_rho10_matches_the_definition_as()
    {
        using JsonDocument targets = OlderKernelMappingTests.Targets();
        JsonElement root = targets.RootElement, constancy = root.GetProperty("definitionAsConstancy");
        (double lo50, double hi50) = Pair(constancy.GetProperty("mtf50LpPerCm").GetProperty("siemensBand"));
        (double lo10, double hi10) = Pair(constancy.GetProperty("mtf10LpPerCm").GetProperty("siemensBand"));
        JsonElement independent = root.GetProperty("independent");
        double rho10 = independent.GetProperty("br38Rho10LpPerCm").GetDouble(), tol10 = independent.GetProperty("relativeTolerance").GetDouble();

        (KernelCalibration c, double edge50, double edge10) = Measured("Br38f", RealisticSystem());
        var failures = new List<string>();
        Report($"== Br38 on generic-ct-64@1, Realistic: {KernelCalibrator.Describe(c)} ==");
        foreach ((string how, double m50, double m10) in new[] { ("wire", c.WireRho50LpPerCm, c.WireRho10LpPerCm), ("projected edge", edge50, edge10) })
        {
            bool band = m50 >= lo50 && m50 <= hi50 && m10 >= lo10 && m10 <= hi10, ind = Within(m10, rho10, tol10);
            Report($"  {how}: rho50 {F(m50)} (Siemens band {lo50}-{hi50}), rho10 {F(m10)} (band {lo10}-{hi10}; independent: Definition AS {rho10} {Pct(m10 / rho10)}, "
                + $"tol ±{F(100 * tol10, "0")} % {(ind ? "PASS" : "FAIL")}); constancy band {(band ? "PASS" : "FAIL")}");
            if (!band) failures.Add($"{how}: {F(m50)}/{F(m10)} outside the Siemens constancy band");
            if (!ind) failures.Add($"{how}: rho10 {F(m10)} vs Definition AS {rho10}");
        }
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    /// <summary>Replay, not validation: η passes through Br38 = 3.31 lp/cm by construction, so this guards against drift only.</summary>
    [Fact(Explicit = true)]
    public void Br38_rho50_replays_the_definition_as_point_eta_was_fitted_through()
    {
        using JsonDocument targets = OlderKernelMappingTests.Targets();
        JsonElement replay = targets.RootElement.GetProperty("calibrationReplay");
        double rho50 = replay.GetProperty("br38Rho50LpPerCm").GetDouble(), tol50 = replay.GetProperty("rho50RelativeTolerance").GetDouble();
        (KernelCalibration c, double edge50, _) = Measured("Br38f", RealisticSystem());
        var failures = new List<string>();
        foreach ((string how, double m50) in new[] { ("wire", c.WireRho50LpPerCm), ("projected edge", edge50) })
        {
            bool rep = Within(m50, rho50, tol50);
            Report($"  Br38 replay ({how}): rho50 {F(m50)} vs {rho50} {Pct(m50 / rho50)}, tol ±{F(100 * tol50, "0")} % {(rep ? "PASS" : "FAIL")}");
            if (!rep) failures.Add($"{how}: rho50 {F(m50)} vs {rho50}");
        }
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    [Fact(Explicit = true)]
    public void Head_kernel_noise_ratios_replay_the_go_top_within_25_percent()
    {
        using JsonDocument targets = OlderKernelMappingTests.Targets();
        JsonElement replay = targets.RootElement.GetProperty("calibrationReplay");
        double r60 = replay.GetProperty("hr60OverHr40").GetDouble(), r56 = replay.GetProperty("hr56OverHr40").GetDouble();
        double tol = replay.GetProperty("ratioRelativeTolerance").GetDouble();
        var series = targets.RootElement.GetProperty("goTopHead").GetProperty("series").EnumerateArray().ToDictionary(e => e.GetProperty("kernel").GetString()!);
        JsonElement hr40 = series["Hr40f"], hr56 = series["Hr56f"];
        double kv = hr40.GetProperty("kv").GetDouble(), mAs = hr40.GetProperty("mAs").GetDouble(), slice = hr40.GetProperty("sliceMm").GetDouble();

        Dictionary<string, double> sd = NoiseSd(kv, mAs, slice, "Hr40f", "Hr56f", "Hr60f");
        double kv56 = hr56.GetProperty("kv").GetDouble(), mAs56 = hr56.GetProperty("mAs").GetDouble();
        double sdHr40AtKv56 = NoiseSd(kv56, mAs, slice, "Hr40f")["Hr40f"];
        double kvRatio = sd["Hr40f"] / sdHr40AtKv56; // σ(100 kV)/σ(120 kV) at equal mAs, the model's own
        // FBP-equivalent: each iterative SD over its strength's SAFIRE-style noise factor (Hr56 at strength 2, Hr40 at 3)
        JsonElement factors = replay.GetProperty("iterativeNoiseFactorByStrength");
        double Factor(JsonElement s) => factors.GetProperty(s.GetProperty("strength").GetInt32().ToString(CultureInfo.InvariantCulture)).GetDouble();
        double scaled56 = hr56.GetProperty("centreSdHu").GetDouble() / hr40.GetProperty("centreSdHu").GetDouble() * Math.Sqrt(mAs56 / mAs) * kvRatio
            * Factor(hr40) / Factor(hr56);
        Assert.Equal(Factor(hr40), Factor(series["Hr60f"])); // Hr60/Hr40 at one strength: no correction
        double m60 = sd["Hr60f"] / sd["Hr40f"], m56 = sd["Hr56f"] / sd["Hr40f"];
        bool ok60 = Within(m60, r60, tol), ok56 = Within(m56, r56, tol);
        Report($"== Head noise ratios, ACR module 3 centre r {NoiseRoiRadiusMm} mm, {F(kv, "0")} kV, {F(mAs, "0")} mAs, {F(slice, "0")} mm, Realistic, scatter off ==");
        Report($"  SD Hr40 {F(sd["Hr40f"], "0.00")}, Hr56 {F(sd["Hr56f"], "0.00")}, Hr60 {F(sd["Hr60f"], "0.00")} HU; Hr40 at {F(kv56, "0")} kV {F(sdHr40AtKv56, "0.00")} HU (model kV ratio {F(kvRatio)})");
        Report($"  Hr60/Hr40 {F(m60)} vs {r60} ({Pct(m60 / r60)}, tol ±{F(100 * tol, "0")} %) {(ok60 ? "PASS" : "FAIL")}");
        Report($"  Hr56/Hr40 {F(m56)} vs {r56} ({Pct(m56 / r56)}, tol ±{F(100 * tol, "0")} %) {(ok56 ? "PASS" : "FAIL")}; raw go.Top centre SDs scaled with the model's kV ratio and the strength factors give {F(scaled56)} ({Pct(m56 / scaled56)})");
        Assert.True(ok60 && ok56, $"Hr60/Hr40 {F(m60)} (target {r60}), Hr56/Hr40 {F(m56)} (target {r56})");
    }

    [Fact(Explicit = true)]
    public void Br40_on_adult_abdomen_and_Bl60_on_hr_chest_reach_the_acr_limiting_resolution()
    {
        var failures = new List<string>();
        foreach ((string preset, double kv, double mAs, double slice, string kernel, double need) in new[]
                 {
                     ("Adult Abdomen", 120.0, 200.0, 5.0, "Br40f", 6.0),
                     ("High-Resolution Chest", 140.0, 150.0, 1.0, "Bl60f", 8.0),
                 })
        {
            CtImageVolume v = Phase5ValidationPhysicsTests.Run(Phase5ValidationPhysicsTests.Request(kv, [ModuleThreeZMm, BarsZMm], SimulationRecipe.Realistic, mAs,
                SiemensStyleKernel.Parse(kernel), sliceMm: slice));
            double noise = Phase5ValidationPhysicsTests.Roi(v, ModuleThreeZMm, 0, 0, BarNoiseRoiMm).Sd;
            var bars = Phase5ValidationPhysicsTests.Bars(v, BarsZMm, noise);
            double limit = Phase5ValidationPhysicsTests.Limiting(bars);
            Report($"== {preset} ({F(kv, "0")} kV, {F(mAs, "0")} mAs, {F(slice, "0")} mm, {kernel}-style, Realistic, DFOV 210 mm): noise SD {F(noise, "0.0")} HU, "
                + $"visible at bar-gap >= {F(Phase5ValidationPhysicsTests.RoseFactor * noise, "0.0")} HU ==");
            Report("  " + string.Join(", ", bars.Select(b => $"{F(b.LpPerCm, "0")}: {F(b.AmplitudeHu, "0")} HU @ {F(b.MeasuredLpPerCm, "0.00")}{(b.Visible ? "" : b.Aliased ? " aliased" : " low")}"))
                + $" -> limiting {F(limit, "0")} lp/cm (>= {F(need, "0")}) {(limit >= need ? "PASS" : "FAIL")}");
            if (limit < need) failures.Add($"{preset} {kernel}: limiting resolution {limit} lp/cm");
        }
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }
}
