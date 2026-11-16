using System.Globalization;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Truth;
using Olympus.Tools.IrStrengthCal;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.9b extended (explicit, physics tier): the SAFIRE-style engine's β = 0 identity for every kernel of the strength calibration grid
/// (<c>tools/IrStrengthCal</c>: 8 ρ50 values × 4 shape groups) at 0.4, 0.6, 0.8 and 1.0 mm pixels, and for the presets' kernels (Br40,
/// Hr40, Hr56, Hr60, Bl60) at realistic pixel sizes 0.45–0.98 mm, on the calibration's 200 mm water cylinder of <c>generic-ct-64@1</c>
/// (Realistic views and blur, 120 kV, 200 mAs, 5 mm). With no prior: the wire MTF's ρ50 and ρ10 (a 0.1 mm wire
/// <see cref="KernelCalibrator.WireOffsetMm"/> off the axis, noise-free) equal FBP's within 2 %, and the noise SD (two fresh seeds, the
/// calibration's 70 mm ROI) equals FBP's within 2 %, where FBP uses the kernel the engine reports it ran
/// (<see cref="SiemensStyleIr.EngineKernel"/>: the kernel itself, or for ρ50 × pixel above <see cref="PixelLimitedKernel.MaxRho50TimesPixel"/>
/// the kernel limited to the pixel Nyquist frequency). Grid points listed in <see cref="KnownDeviations"/> (non-preset kernels at ρ50 ×
/// pixel 0.25–0.3, lead's rule) are reported and held to their documented values instead. A kernel whose I-kernel loop transfer reaches 2
/// on the pixels is refused with a reason naming the kernel and the pixel size. Every number goes to the test output and to
/// %TEMP%/olympus-ir-identity-report.txt.
/// </summary>
public class IrIdentityPhysicsTests
{
    private const double Tolerance = 0.02;
    private const double WireRoiRadiusMm = 10;
    private const ulong FirstSeed = 5_950_001;

    /// <summary>A documented deviation may not grow by more than this beyond its recorded value (seed and calibration jitter).</summary>
    private const double DeviationSlack = 0.005;

    /// <summary>The lead's band for documented deviations: unlimited, non-preset kernels with ρ50 × pixel in (0.25, 0.3].</summary>
    private const double DeviationBandLow = 0.25;

    private static readonly double[] PixelSizesMm = [0.4, 0.6, 0.8, 1.0];
    private static readonly string[] PresetKernels = ["Br40", "Hr40", "Hr56", "Hr60", "Bl60"];
    private static readonly double[] PresetPixelSizesMm = [0.45, 0.6, 0.7, 0.8, 0.98];
    private static readonly string ReportPath = Path.Combine(Path.GetTempPath(), "olympus-ir-identity-report.txt");
    private static readonly Lazy<IrWaterPhantom> Phantom = new(() => IrWaterPhantom.Build(Unit, IrCalibrationSettings.Default with { FirstSeed = FirstSeed }));

    /// <summary>
    /// Grid points whose β = 0 identity misses 2 % and that the lead's rule lets stand as documented deviations (measured on this branch
    /// after the rebase onto the kernels' review fixes, Release, 2026-11-15): (kernel, pixel mm, noise ratio, ρ50 ratio, ρ10 ratio, reason).
    /// All eight are sharp non-preset kernels on 0.4 mm pixels at ρ50 × pixel 0.254–0.299, just under the 0.3 limit: their ρ10
    /// (11.6–12.3 lp/cm with FBP) lies at 0.93–0.99 of the pixels' Nyquist frequency (12.5 lp/cm), so the I-kernel, solved on the pixel
    /// lattice's aliases, leaves 2–5 % of the noise and up to 2.3 % of ρ50/ρ10 out. Every preset kernel at 0.45–0.98 mm passes.
    /// </summary>
    private const string SharpOnFinePixels = "rho10 at 0.93-0.99 of the 0.4 mm pixel Nyquist frequency: the I-kernel cannot reproduce the band next to it (unlimited: rho50 x pixel <= 0.3)";

    private static readonly (string Kernel, double PixelMm, double Noise, double Rho50, double Rho10, string Reason)[] KnownDeviations =
    [
        ("Br64", 0.4, 0.9677, 0.9838, 0.9796, SharpOnFinePixels),
        ("Br69", 0.4, 0.9666, 0.9837, 0.9773, SharpOnFinePixels),
        ("Bf59", 0.4, 0.9705, 0.9870, 0.9842, SharpOnFinePixels),
        ("Bf64", 0.4, 0.9551, 0.9849, 0.9766, SharpOnFinePixels),
        ("Bf69", 0.4, 0.9551, 0.9849, 0.9766, SharpOnFinePixels),
        ("Qr59", 0.4, 0.9776, 0.9811, 0.9910, SharpOnFinePixels),
        ("Qr64", 0.4, 0.9544, 0.9779, 0.9807, SharpOnFinePixels),
        ("Qr69", 0.4, 0.9544, 0.9779, 0.9807, SharpOnFinePixels),
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static void Report(string line)
    {
        TestContext.Current.TestOutputHelper?.WriteLine(line);
        File.AppendAllText(ReportPath, line + Environment.NewLine);
    }

    private static string F(double v, string format = "0.000") => v.ToString(format, CultureInfo.InvariantCulture);

    /// <summary>The grid's kernels (each once) with their group, in the generator's order.</summary>
    private static IEnumerable<string> GridKernels() =>
        StrengthTableGenerator.Plan(StrengthTableGenerator.AllGroups, IrCalibrationSettings.Default).Select(p => p.Kernel).Distinct(StringComparer.Ordinal);

    [Fact(Explicit = true)]
    public void No_prior_identity_holds_for_every_grid_kernel_at_every_grid_pixel_size()
    {
        Report("5.9b identity, beta = 0 vs FBP with the kernel the engine ran: kernel, pixel, rho50 x pixel, limited, loop transfer, Ni, noise ratio, rho50 ratio, rho10 ratio (FBP rho50/rho10 lp/cm)");
        Run(GridKernels(), PixelSizesMm, allowDeviations: true);
    }

    [Fact(Explicit = true)]
    public void No_prior_identity_holds_for_the_preset_kernels_at_realistic_pixel_sizes()
    {
        Report("5.9b identity, preset kernels at realistic pixels, beta = 0 vs FBP with the kernel the engine ran: kernel, pixel, rho50 x pixel, limited, loop transfer, Ni, noise, rho50, rho10 ratios (FBP rho50/rho10 lp/cm)");
        Run(PresetKernels, PresetPixelSizesMm, allowDeviations: false);
    }

    private static void Run(IEnumerable<string> kernels, double[] pixelSizesMm, bool allowDeviations)
    {
        IrWaterPhantom phantom = Phantom.Value;
        ParallelSinogram wire = WireSinogram(phantom);
        var failures = new List<string>();
        var deviations = new List<string>();
        int checkedPoints = 0, refused = 0, limited = 0;
        double worstNoise = 0, worstMtf = 0;
        foreach (string name in kernels)
        {
            KernelCalibration kernel = KernelCalibrator.Calibrate(SiemensStyleKernel.Parse(name), phantom.System, cancellationToken: Ct);
            foreach (double px in pixelSizesMm)
            {
                double x = IrStrengthFit.Rho50TimesPixel(kernel.AimRho50LpPerCm, px);
                IrNoiseProbe probe;
                try
                {
                    probe = new IrNoiseProbe(phantom, kernel, px, 0, Ct);
                }
                catch (InvalidOperationException e)
                {
                    refused++;
                    Report($"  {name,-5} {F(px, "0.00")} mm  x {F(x)}  REFUSED: {e.Message}");
                    if (!e.Message.Contains(name, StringComparison.Ordinal)) failures.Add($"{name} {px} mm: the refusal does not name the kernel");
                    continue;
                }
                double noise = probe.Ratio(0.0, Ct);
                IKernelWindow ran = probe.EngineKernel;
                ReconstructionGrid grid = probe.Grid;
                MtfCurve fbp = WireMtf(Fbp(wire, ran, grid), grid);
                float[] variance = SiemensStyleIr.NoiseVariance(phantom.FanVariance, phantom.Geometry, ran, grid, 0, Ct);
                MtfCurve ir = WireMtf(SiemensStyleIr.ReconstructMu(wire, variance, grid, kernel, new SiemensStyleIrSettings(Kappa: 0.0), cancellationToken: Ct), grid);
                double f50 = fbp.FrequencyAt(0.5), f10 = fbp.FrequencyAt(0.1), r50 = ir.FrequencyAt(0.5) / f50, r10 = ir.FrequencyAt(0.1) / f10;
                bool isLimited = !ReferenceEquals(ran, kernel);
                if (isLimited) limited++;
                checkedPoints++;
                worstNoise = Math.Max(worstNoise, Math.Abs(noise - 1));
                worstMtf = Math.Max(worstMtf, Math.Max(Math.Abs(r50 - 1), Math.Abs(r10 - 1)));
                string line = $"  {name,-5} {F(px, "0.00")} mm  x {F(x)}  {(isLimited ? "limited" : "       ")}  loop {F(probe.LargestLoopTransfer)}  Ni {probe.ImageLoops,3}  noise {F(noise, "0.0000")}  rho50 {F(r50, "0.0000")}  rho10 {F(r10, "0.0000")}  (FBP {F(f50, "0.00")}/{F(f10, "0.00")})";
                var known = KnownDeviations.Where(d => d.Kernel == name && d.PixelMm == px).ToArray();
                if (allowDeviations && known.Length == 1)
                {
                    var d = known[0];
                    Report(line + "  KNOWN DEVIATION: " + d.Reason);
                    deviations.Add($"{name} {px} mm");
                    if (isLimited || !(x > DeviationBandLow && x <= PixelLimitedKernel.MaxRho50TimesPixel) || PresetKernels.Contains(name))
                        failures.Add($"{name} {px} mm: a documented deviation must be an unlimited non-preset kernel at rho50 x pixel 0.25-0.3 (x {F(x)})");
                    Check(failures, name, px, "noise", noise, Math.Max(Tolerance, Math.Abs(d.Noise - 1) + DeviationSlack));
                    Check(failures, name, px, "rho50", r50, Math.Max(Tolerance, Math.Abs(d.Rho50 - 1) + DeviationSlack));
                    Check(failures, name, px, "rho10", r10, Math.Max(Tolerance, Math.Abs(d.Rho10 - 1) + DeviationSlack));
                    continue;
                }
                Report(line);
                Check(failures, name, px, "noise", noise, Tolerance);
                Check(failures, name, px, "rho50", r50, Tolerance);
                Check(failures, name, px, "rho10", r10, Tolerance);
            }
        }
        Report($"  {checkedPoints} points checked ({limited} limited to the pixel Nyquist frequency, {deviations.Count} documented deviations), {refused} refused; largest |noise ratio - 1| {F(worstNoise, "0.0000")}, largest |MTF ratio - 1| {F(worstMtf, "0.0000")}");
        Assert.True(failures.Count == 0, "outside the bounds: " + string.Join(", ", failures));
    }

    private static void Check(List<string> failures, string name, double px, string what, double ratio, double tolerance)
    {
        if (!(Math.Abs(ratio - 1) <= tolerance)) failures.Add($"{name} {px} mm {what} {F(ratio, "0.0000")}");
    }

    private static ParallelSinogram WireSinogram(IrWaterPhantom phantom)
    {
        Sinogram mean = phantom.Mean.Clone();
        Sinogram w = KernelCalibrator.WireSinogram(phantom.System);
        for (int i = 0; i < mean.Values.Length; i++) mean.Values[i] += w.Values[i];
        return FanToParallelRebinning.Rebin(mean, phantom.Geometry, 0, Ct);
    }

    private static float[] Fbp(ParallelSinogram data, IKernelWindow kernel, ReconstructionGrid grid) =>
        PixelDrivenBackprojection.Backproject(RampFilter.Apply(data, kernel, 0, Ct), grid, 0, null, Ct);

    private static MtfCurve WireMtf(float[] image, ReconstructionGrid grid)
    {
        double centre = (grid.Matrix - 1) / 2.0; // the wire sits KernelCalibrator.WireOffsetMm off the axis along +x (columns run along +x)
        return Mtf.Wire(image, grid.Matrix, grid.PixelSpacingMm, centre + KernelCalibrator.WireOffsetMm / grid.PixelSpacingMm, centre, WireRoiRadiusMm,
            KernelCalibrator.WireDiameterMm);
    }
}
