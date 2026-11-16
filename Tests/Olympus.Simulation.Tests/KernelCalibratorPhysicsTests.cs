using System.Diagnostics;
using System.Globalization;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Pipeline;
using Olympus.Simulation.Truth;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.7c2 (explicit, physics tier): Siemens-style kernels calibrated per simulated unit. The wire ρ50 is the calibration's own
/// noise-free 0.1 mm wire (continuous aperture and focal spot, 3 mm off the axis, <see cref="KernelCalibrator.WireSinogram"/>): it checks
/// the calibration against its own M_sys. The independent check is the edge of <see cref="EdgeMtf"/>'s 40 mm-radius water cylinder,
/// projected by the analytic projector with the recipe's own views and sub-rays, reconstructed with the calibrated filter and measured as
/// the Br38f calibration was (<c>FbpKernelCalibrationPhysicsTests</c>): asserted with the cylinder off the axis (its edges cross the bins at
/// every phase over the views, as most objects' do), reported centred (every view samples the edge at the same phase, which adds the bins'
/// aliases coherently: +2 to +4 % on ρ50). Noise is white Gaussian noise on the fan sinogram through the real rebinner, filter and
/// backprojector on a 0.25 mm grid (Nyquist 20 lp/cm), measured with <see cref="Nps"/>. Every number goes to
/// %TEMP%/olympus-kernel-calibration-report.txt.
/// </summary>
public class KernelCalibratorPhysicsTests
{
    private const double WireRelTolerance = 0.01;
    private const double EdgeRelTolerance = 0.03;

    /// <summary>The off-axis edge cylinder's centre, mm (12.8 mm from the axis in no special direction).</summary>
    private const double OffCentreEdgeXMm = -11.7, OffCentreEdgeYMm = 5.3;

    /// <summary>Slack on the ρ10 cap for the bisection and the scans' 0.005 lp/cm step, lp/cm.</summary>
    private const double CapSlackLpPerCm = 1e-3;
    private const double MaxNoiseFractionAbove = 0.05;
    private const double MinFineNoiseMeanShift = 1.05;
    private const double EditedApertureMm = 1.2;
    private const int NoiseMatrix = 256, NoiseRoi = 64, NoiseImages = 8;
    private const double NoisePixelMm = 0.25;
    private static readonly string ReportPath = Path.Combine(Path.GetTempPath(), "olympus-kernel-calibration-report.txt");
    private static readonly Lock ReportGate = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static void Report(string line)
    {
        lock (ReportGate) File.AppendAllText(ReportPath, line + Environment.NewLine);
    }

    private static string F(double v, string format = "0.000") => v.ToString(format, CultureInfo.InvariantCulture);

    private static SimulationRecipe RecipeNamed(string name) => name == "Preview" ? SimulationRecipe.Preview : SimulationRecipe.Realistic;

    private static SimulatedUnitDefinition WithAperture(double? apertureMm)
    {
        CtUnitParameters ct = Unit.Ct!;
        return Unit with { Ct = ct with { Detector = ct.Detector with { ApertureMm = apertureMm } } };
    }

    private static FanBeamGeometry GeometryOf(SimulatedUnitDefinition unit, int views)
    {
        FanBeamGeometry u = FanBeamGeometry.FromUnit(unit);
        return new FanBeamGeometry(u.SourceToIsocentreMm, u.SourceToDetectorMm, u.Channels, u.ChannelPitchRad, u.QuarterDetectorOffset, views,
            u.FocalSpotFwhmMm, u.DetectorApertureMm);
    }

    private static SystemMtf SystemOf(SimulatedUnitDefinition unit, SimulationRecipe recipe) =>
        SystemMtf.For(GeometryOf(unit, recipe.Views), recipe.DetectorSubRays, recipe.FocalSpotSubRays);

    /// <summary>The fan sinogram of <see cref="EdgeMtf"/>'s 40 mm water cylinder through the analytic projector with the recipe's sub-rays.</summary>
    private static Sinogram EdgeSinogram(SystemMtf system) => EdgeMtf.Sinogram(system.Geometry, Ct,
        new ProjectorOptions { DetectorSubRays = system.DetectorSubRays, FocalSpotSubRays = system.FocalSpotSubRays });

    /// <summary>ρ50 and ρ10 of the projected edge reconstructed with <paramref name="window"/> (the Br38f calibration's method, independent of the calibrator).</summary>
    private static (double Rho50, double Rho10) EdgeRho(Sinogram edge, SystemMtf system, IKernelWindow window)
    {
        var grid = ReconstructionGrid.ForFieldOfView(512, Fbp.DefaultFieldOfViewMm);
        EdgeMtf m = EdgeMtf.Measure(Fbp.ReconstructMu(edge, system.Geometry, window, grid, cancellationToken: Ct), grid);
        return (m.FrequencyAt(SiemensStyleTarget.HalfLevel), m.FrequencyAt(SiemensStyleTarget.TenthLevel));
    }

    private static KernelCalibration Calibrated(string name, SystemMtf system, out double seconds)
    {
        var clock = Stopwatch.StartNew();
        KernelCalibration c = KernelCalibrator.Calibrate(SiemensStyleKernel.Parse(name), system, cancellationToken: Ct);
        seconds = clock.Elapsed.TotalSeconds;
        return c;
    }

    [Theory(Explicit = true)]
    [InlineData("Preview")]
    [InlineData("Realistic")]
    public void Wire_rho50_is_within_one_percent_of_the_target_on_the_generic_unit(string recipe)
    {
        SystemMtf system = SystemOf(Unit, RecipeNamed(recipe));
        Sinogram edge = EdgeSinogram(system);
        var failures = new List<string>();
        foreach (string name in new[] { "Br32", "Br38", "Br40", "Br48", "Br56", "Br64", "Bf32", "Bf40", "Bf44", "Bv40", "Bv56", "Bl57", "Bl60", "Bl64", "Hr40", "Hr56", "Hr60", "Hf40", "Hv40", "Qr40", "Qr56" })
        {
            KernelCalibration c = Calibrated(name, system, out double seconds);
            (double rho50, double rho10) = EdgeRho(edge, system, c);
            double err = c.WireRho50LpPerCm / c.AimRho50LpPerCm - 1.0, edgeErr = rho50 / c.AimRho50LpPerCm - 1.0;
            Report($"{recipe} {KernelCalibrator.Describe(c)}; wire {F(100 * err, "+0.00;-0.00")} %; projected edge {F(rho50)}/{F(rho10)} ({F(100 * edgeErr, "+0.00;-0.00")} %), target rho10 {F(c.TargetRho10LpPerCm)}, first use {F(seconds, "0.00")} s");
            if (c.Limited) failures.Add($"{name} limited");
            if (!(Math.Abs(err) <= WireRelTolerance)) failures.Add($"{name}: wire rho50 {F(c.WireRho50LpPerCm)} vs target {F(c.AimRho50LpPerCm)} ({F(100 * err, "0.00")} %)");
        }
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    [Theory(Explicit = true)]
    [InlineData("Preview")]
    [InlineData("Realistic")]
    public void Limited_kernels_run_at_the_reached_target_on_the_generic_unit_and_a_1_2_mm_aperture(string recipe)
    {
        var failures = new List<string>();
        foreach ((SimulatedUnitDefinition unit, string unitName, string name) in new[]
                 {
                     (Unit, "generic", "Br69"), (Unit, "generic", "Qr69"),
                     (WithAperture(EditedApertureMm), "aperture 1.2 mm", "Br60"), (WithAperture(EditedApertureMm), "aperture 1.2 mm", "Hr60"),
                 })
        {
            SystemMtf system = SystemOf(unit, RecipeNamed(recipe));
            KernelCalibration c = Calibrated(name, system, out double seconds);
            (double rho50, double rho10) = EdgeRho(EdgeSinogram(system), system, c);
            double err = c.WireRho50LpPerCm / c.AimRho50LpPerCm - 1.0;
            Report($"{recipe} {unitName} {KernelCalibrator.Describe(c)}; wire {F(100 * err, "+0.00;-0.00")} %; projected edge {F(rho50)}/{F(rho10)}; note \"{c.LimitedNote}\"; first use {F(seconds, "0.00")} s");
            if (!c.Limited) failures.Add($"{unitName} {name} not limited");
            if (!(c.AimRho50LpPerCm < c.TargetRho50LpPerCm)) failures.Add($"{unitName} {name}: aim {F(c.AimRho50LpPerCm)} not below target");
            if (!(Math.Abs(err) <= WireRelTolerance)) failures.Add($"{unitName} {name}: wire rho50 {F(c.WireRho50LpPerCm)} vs reached {F(c.AimRho50LpPerCm)} ({F(100 * err, "0.00")} %)");
            if (c.LimitedNote is not { } note || !note.StartsWith($"{name} limited to MTF50 ", StringComparison.Ordinal) || note.Any(ch => ch > '~'))
                failures.Add($"{unitName} {name}: note '{c.LimitedNote}'");
        }
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    /// <summary>White-noise NPS of <paramref name="window"/> on the Realistic geometry (same seeds for every kernel).</summary>
    private static NoisePowerSpectrum WhiteNoiseNps(FanBeamGeometry g, IKernelWindow window)
    {
        var grid = new ReconstructionGrid(NoiseMatrix, NoisePixelMm);
        var images = new List<float[]>();
        for (int seed = 1; seed <= NoiseImages; seed++)
        {
            var random = new Random(seed);
            var fan = new Sinogram([0.0], g.ViewsPerRotation, g.Channels);
            for (int i = 0; i < fan.Values.Length; i++)
            {
                double u1 = 1.0 - random.NextDouble(), u2 = random.NextDouble();
                fan.Values[i] = (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2));
            }
            images.Add(Fbp.ReconstructMu(fan, g, window, grid, cancellationToken: Ct));
        }
        return Nps.Measure(images, NoiseMatrix, NoisePixelMm, NoiseRoi, Nps.Tiles(NoiseMatrix, NoiseMatrix, NoiseRoi));
    }

    [Fact(Explicit = true)]
    public void Shipped_kernels_keep_at_most_5_percent_of_noise_variance_above_13_9_lp_per_cm_and_rho10_under_the_cap()
    {
        SystemMtf system = SystemOf(Unit, SimulationRecipe.Realistic);
        var failures = new List<string>();
        foreach (SiemensStyleFamily family in SiemensStyleKernels.OfferedFamilies())
        {
            // the family's range ends, its mid index, its highest unlimited index on this unit and the next (limited) one
            var indices = new SortedSet<int> { family.MinIndex, (family.MinIndex + family.MaxIndex) / 2, family.MaxIndex };
            int top = family.MaxIndex;
            while (top > family.MinIndex && KernelCalibrator.Analytic(SiemensStyleKernel.Parse($"{family.Family}{top}"), system).Limited) top--;
            indices.Add(top);
            if (top < family.MaxIndex) indices.Add(top + 1);
            foreach (int index in indices)
            {
                // the filter the pipeline ships: the full calibration's, wire correction included
                KernelCalibration c = Calibrated($"{family.Family}{index}", system, out _);
                NoisePowerSpectrum nps = WhiteNoiseNps(system.Geometry, c);
                double above = nps.FractionAbove(KernelCalibrator.ResolvableLpPerCm), scaledRho10 = c.FrequencyScale * c.TargetRho10LpPerCm;
                Report($"noise {family.Family}{index}{(c.Limited ? " (limited)" : "")}: variance above {KernelCalibrator.ResolvableLpPerCm} lp/cm {F(100 * above, "0.00")} %, NPS mean {F(nps.MeanLpPerCm)} lp/cm, "
                    + $"peak gain {F(c.PeakGain)}, f_s {F(c.StopLpPerCm)}, k {F(c.FrequencyScale, "0.0000")}, scaled target rho10 {F(scaledRho10)}, analytic rho10 {F(c.AnalyticRho10LpPerCm)}, wire rho10 {F(c.WireRho10LpPerCm)}");
                if (!(above <= MaxNoiseFractionAbove)) failures.Add($"{family.Family}{index}: {F(100 * above, "0.00")} % above {KernelCalibrator.ResolvableLpPerCm}");
                if (!(scaledRho10 <= KernelCalibrator.MaxTargetRho10LpPerCm + CapSlackLpPerCm && c.AnalyticRho10LpPerCm <= KernelCalibrator.MaxTargetRho10LpPerCm + CapSlackLpPerCm))
                    failures.Add($"{family.Family}{index}: rho10 {F(scaledRho10)}/{F(c.AnalyticRho10LpPerCm)} over the {KernelCalibrator.MaxTargetRho10LpPerCm} cap");
                if (!(c.PeakGain <= KernelCalibrator.MaxGain)) failures.Add($"{family.Family}{index}: peak gain {F(c.PeakGain)}");
            }
        }
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    [Fact(Explicit = true)]
    public void Independent_projected_edge_of_sharp_kernels_is_within_3_percent_of_the_target()
    {
        SystemMtf system = SystemOf(Unit, SimulationRecipe.Realistic);
        Sinogram centred = EdgeSinogram(system);
        Sinogram offCentre = EdgeMtf.Sinogram(system.Geometry, Ct, new ProjectorOptions { DetectorSubRays = system.DetectorSubRays, FocalSpotSubRays = system.FocalSpotSubRays },
            offsetXMm: OffCentreEdgeXMm, offsetYMm: OffCentreEdgeYMm);
        var grid = ReconstructionGrid.ForFieldOfView(512, Fbp.DefaultFieldOfViewMm);
        var failures = new List<string>();
        foreach (string name in new[] { "Br56", "Hr60", "Br64" })
        {
            KernelCalibration c = Calibrated(name, system, out _);
            (double c50, double c10) = EdgeRho(centred, system, c);
            EdgeMtf m = EdgeMtf.Measure(Fbp.ReconstructMu(offCentre, system.Geometry, c, grid, cancellationToken: Ct), grid, OffCentreEdgeXMm, OffCentreEdgeYMm);
            double o50 = m.FrequencyAt(SiemensStyleTarget.HalfLevel), o10 = m.FrequencyAt(SiemensStyleTarget.TenthLevel), err = o50 / c.TargetRho50LpPerCm - 1.0;
            Report($"Realistic edge {KernelCalibrator.Describe(c)}; off-centre edge ({OffCentreEdgeXMm}, {OffCentreEdgeYMm}) mm {F(o50)}/{F(o10)} ({F(100 * err, "+0.00;-0.00")} % of target, tol ±3 %); "
                + $"centred edge {F(c50)}/{F(c10)} ({F(100 * (c50 / c.TargetRho50LpPerCm - 1), "+0.00;-0.00")} %, reported: the centred cylinder's edge sits at one phase of the bins in every view)");
            if (c.Limited) failures.Add($"{name} limited");
            if (!(Math.Abs(err) <= EdgeRelTolerance)) failures.Add($"{name}: off-centre edge rho50 {F(o50)} vs target {F(c.TargetRho50LpPerCm)} ({F(100 * err, "0.00")} %)");
        }
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    [Fact(Explicit = true)]
    public void Fine_noise_kernels_have_an_nps_mean_frequency_at_least_5_percent_above_regular_ones()
    {
        SystemMtf system = SystemOf(Unit, SimulationRecipe.Realistic);
        var failures = new List<string>();
        foreach (int index in new[] { 32, 36, 40, 44 })
        {
            double br = WhiteNoiseNps(system.Geometry, KernelCalibrator.Analytic(SiemensStyleKernel.Parse($"Br{index}"), system)).MeanLpPerCm;
            double bf = WhiteNoiseNps(system.Geometry, KernelCalibrator.Analytic(SiemensStyleKernel.Parse($"Bf{index}"), system)).MeanLpPerCm;
            Report($"NPS mean Bf{index} {F(bf)} vs Br{index} {F(br)} lp/cm: {F(100 * (bf / br - 1), "+0.0;-0.0")} %");
            if (!(bf >= MinFineNoiseMeanShift * br)) failures.Add($"index {index}: Bf/Br {F(bf / br)}");
        }
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }
}
