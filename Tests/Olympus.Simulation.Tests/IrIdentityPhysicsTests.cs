using System.Globalization;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Truth;
using Olympus.Tools.IrStrengthCal;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.9b extended (explicit, physics tier): the SAFIRE-style engine's β = 0 identity for every kernel of the strength calibration grid
/// (<c>tools/IrStrengthCal</c>: 8 ρ50 values × 4 shape groups) at 0.4, 0.6, 0.8 and 1.0 mm pixels, on the calibration's 200 mm water
/// cylinder of <c>generic-ct-64@1</c> (Realistic views and blur, 120 kV, 200 mAs, 5 mm). With no prior: the wire MTF's ρ50 and ρ10
/// (a 0.1 mm wire at the isocentre, noise-free) equal FBP's within 2 %, and the noise SD (two fresh seeds, the calibration's 70 mm ROI)
/// equals FBP's within 2 %, where FBP uses the kernel the engine reports it ran (<see cref="SiemensStyleIr.EngineKernel"/>: the kernel
/// itself, or for ρ50 × pixel above 0.5 the kernel limited to the pixel Nyquist frequency). A kernel whose I-kernel loop transfer reaches 2
/// on the pixels is refused with a reason naming the kernel and the pixel size. Every number goes to the test output and to
/// %TEMP%/olympus-ir-identity-report.txt.
/// </summary>
public class IrIdentityPhysicsTests
{
    private const double Tolerance = 0.02;
    private const double WireRoiRadiusMm = 10;
    private const ulong FirstSeed = 5_950_001;
    private static readonly double[] PixelSizesMm = [0.4, 0.6, 0.8, 1.0];
    private static readonly string ReportPath = Path.Combine(Path.GetTempPath(), "olympus-ir-identity-report.txt");
    private static readonly Lazy<IrWaterPhantom> Phantom = new(() => IrWaterPhantom.Build(Unit, IrCalibrationSettings.Default with { FirstSeed = FirstSeed }));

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
        IrWaterPhantom phantom = Phantom.Value;
        ParallelSinogram wire = WireSinogram(phantom);
        Report("5.9b identity, beta = 0 vs FBP with the kernel the engine ran: kernel, pixel, rho50 x pixel, limited, loop transfer, Ni, noise ratio, rho50 ratio, rho10 ratio (FBP rho50/rho10 lp/cm)");
        var failures = new List<string>();
        int checkedPoints = 0, refused = 0, limited = 0;
        double worstNoise = 0, worstMtf = 0;
        foreach (string name in GridKernels())
        {
            KernelCalibration kernel = KernelCalibrator.Calibrate(SiemensStyleKernel.Parse(name), phantom.System, cancellationToken: Ct);
            foreach (double px in PixelSizesMm)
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
                    Report($"  {name,-5} {F(px, "0.0")} mm  x {F(x)}  REFUSED: {e.Message}");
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
                Report($"  {name,-5} {F(px, "0.0")} mm  x {F(x)}  {(isLimited ? "limited" : "       ")}  loop {F(probe.LargestLoopTransfer)}  Ni {probe.ImageLoops,3}  noise {F(noise, "0.0000")}  rho50 {F(r50, "0.0000")}  rho10 {F(r10, "0.0000")}  (FBP {F(f50, "0.00")}/{F(f10, "0.00")})");
                if (!(Math.Abs(noise - 1) <= Tolerance)) failures.Add($"{name} {px} mm noise {F(noise, "0.0000")}");
                if (!(Math.Abs(r50 - 1) <= Tolerance)) failures.Add($"{name} {px} mm rho50 {F(r50, "0.0000")}");
                if (!(Math.Abs(r10 - 1) <= Tolerance)) failures.Add($"{name} {px} mm rho10 {F(r10, "0.0000")}");
            }
        }
        Report($"  {checkedPoints} points checked ({limited} limited to the pixel Nyquist frequency), {refused} refused; largest |noise ratio - 1| {F(worstNoise, "0.0000")}, largest |MTF ratio - 1| {F(worstMtf, "0.0000")}");
        Assert.True(failures.Count == 0, "outside 2 %: " + string.Join(", ", failures));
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
        double centre = (grid.Matrix - 1) / 2.0;
        return Mtf.Wire(image, grid.Matrix, grid.PixelSpacingMm, centre, centre, WireRoiRadiusMm, KernelCalibrator.WireDiameterMm);
    }
}
