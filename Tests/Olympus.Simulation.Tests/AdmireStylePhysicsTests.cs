using System.Globalization;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Pipeline;
using Olympus.Simulation.Raster;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.9e (explicit, physics tier): the ADMIRE-style profile on <c>generic-ct-64@1</c>'s Realistic geometry, 120 kV, 1.25 mm sub-slices
/// combined four at a time into 5 mm slices. (1) β = 0 with the count weights: the noise ratio against FBP on the calibration's water
/// cylinder (fresh seeds, 200 mAs) ≥ 0.91 at 0.45 and 0.8 mm; ACR 464 module 1 (70 keV, noise-free, σ from 200 mAs counts) inserts
/// within 1 HU of FBP at 0.45 mm; module 4's bar modulation (the noise-free SD in each 4–8 lp/cm bar group) ≥ 95 % of FBP's.
/// (2) At held-out seeds and settings (50 mAs, 0.7 mm, Br48, three seed sets) S1 / S3 / S5 = 0.90 / 0.70 / 0.47 ± 0.05 with the table's
/// κ. (3) S5 is reached at ≤ 80 % of the κ bound 1.6 at ρ50 × pixel 0.10, 0.16 and 0.32. (4) Its S3 NPS mean shift (5.9d's set-up,
/// Br40, 0.45 and 0.8 mm) is ≥ 3 points smaller than SAFIRE-style's. Every number goes to the test output and to
/// %TEMP%/olympus-admire-style-report.txt.
/// </summary>
public partial class AdmireStylePhysicsTests
{
    private const double Kv = 120, MAs = 200, SliceMm = 5, AcrKev = 70.0, FieldMm = 208.0;
    private const double MinNoRatio = 0.91, InsertToleranceHu = 1.0, InsertRoiMm = 6.0, MinBarModulation = 0.95, BarRoiMm = 4.0;
    private const double Module4ZMm = 119.0;
    private const ulong FirstSeed = 5_960_001, EndToEndFirstSeed = 7_300_001;
    private static readonly int SubSlices = AdmireNoiseProbe.SubSlicesPerSlice(SliceMm);
    private static readonly string ReportPath = Path.Combine(Path.GetTempPath(), "olympus-admire-style-report.txt");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static void Report(string line)
    {
        TestContext.Current.TestOutputHelper?.WriteLine(line);
        File.AppendAllText(ReportPath, line + Environment.NewLine);
    }

    private static string F(double v, string format = "0.000") => v.ToString(format, CultureInfo.InvariantCulture);

    private static ReconstructionGrid GridFor(double pixelMm) => new((int)Math.Ceiling(FieldMm / pixelMm / 2.0) * 2, pixelMm);

    private static readonly Lazy<IrWaterPhantom> Water = new(() => AdmireNoiseProbe.Phantom(Unit, IrCalibrationSettings.Default with { FirstSeed = FirstSeed }));

    private static KernelCalibration Kernel(string name, SystemMtf system) => KernelCalibrator.Calibrate(SiemensStyleKernel.Parse(name), system, cancellationToken: Ct);

    private static SiemensStyleIrSettings Admire(int strength = SiemensStyleIrSettings.DefaultStrength, double? kappa = null) =>
        new(strength, Kappa: kappa, Profile: IrProfile.AdmireStyle);

    /// <summary>The sub-slice centres of one 5 mm slice centred on <paramref name="zMm"/>.</summary>
    private static double[] SubSliceZ(double zMm) => Enumerable.Range(0, SubSlices).Select(i => zMm + (i - (SubSlices - 1) / 2.0) * SiemensStyleIr.AdmireSubSliceMm).ToArray();

    [Fact(Explicit = true)]
    public void No_prior_noise_ratio_is_at_least_0_91()
    {
        IrWaterPhantom phantom = Water.Value;
        KernelCalibration br40 = Kernel("Br40", phantom.System);
        Report($"5.9e beta = 0 with the count weights, Br40, water cylinder {MAs} mAs, {SubSlices} x {SiemensStyleIr.AdmireSubSliceMm} mm sub-slices: pixel, noise ratio to FBP");
        var failures = new List<string>();
        foreach (double px in new[] { 0.45, 0.8 })
        {
            double r = new AdmireNoiseProbe(phantom, br40, px, SubSlices, 0, Ct).Ratio(0.0, Ct);
            Report($"  {F(px, "0.00")} mm  {F(r, "0.0000")}");
            if (!(r >= MinNoRatio)) failures.Add($"{px} mm: {F(r, "0.0000")}");
        }
        Assert.True(failures.Count == 0, "below 0.91: " + string.Join(", ", failures));
    }

    [Fact(Explicit = true)]
    public void No_prior_keeps_acr_inserts_within_1_hu_and_bar_modulation_at_95_percent_of_fbp()
    {
        SimulationRecipe recipe = SimulationRecipe.Realistic;
        FanBeamGeometry g = UnitGeometry(recipe.Views);
        KernelCalibration br40 = Kernel("Br40", SystemMtf.For(g, recipe.DetectorSubRays, recipe.FocalSpotSubRays));
        DetectorQuanta quanta = DetectorQuanta.Build(CtBeam.ForUnit(Unit, Kv), g, EnergyIntegratingDetector.GenericGos, AntiScatterGrid.GenericCt(1.0));
        var noise = new NoiseSettings(MAs, SiemensStyleIr.AdmireSubSliceMm, FirstSeed, EnergyIntegratingDetector.GenericGos.ElectronicNoiseSigmaCounts);
        var projector = new AnalyticProjector(CompiledPhantom.Compile(BuiltInDefinitions.Phantoms.Get("acr-ct-464@1"), PhantomPlacement.Default),
            PhantomMaterialLibrary.BuiltIn, g, ProjectorSpectrum.Monoenergetic(AcrKev, g.Channels), new ProjectorOptions { DetectorSubRays = 3, FocalSpotSubRays = 3 });
        double huPerMu = 1000.0 / (MaterialMixing.LinearAttenuationPerCm(PhantomMaterialLibrary.BuiltIn.Resolve("water"), AcrKev) / FbpKernel.MmPerCm);
        const double px = 0.45;
        ReconstructionGrid grid = GridFor(px);
        var failures = new List<string>();

        (float[] Fbp, float[] Ir) Run(double zMm)
        {
            Sinogram fan = projector.Project(SubSliceZ(zMm), Ct);
            Sinogram variance = NoiseVarianceMap.FanVariance(fan, quanta, noise, 0, Ct);
            float[] ir = SupportGrid.ReconstructAdmireMu(fan, g, variance, grid, br40, Admire(kappa: 0.0), SubSlices, maxThreads: 0, cancellationToken: Ct);
            float[] rows = Fbp.ReconstructMu(fan, g, br40, grid, cancellationToken: Ct);
            int pixels = grid.Matrix * grid.Matrix;
            var fbp = new float[pixels];
            for (int s = 0; s < SubSlices; s++)
                for (int p = 0; p < pixels; p++) fbp[p] += rows[(long)s * pixels + p] / SubSlices;
            return (fbp, ir);
        }

        (float[] fbp1, float[] ir1) = Run(0.0);
        (string Name, double X, double Y)[] inserts = [("polyethylene", -44.3, -44.3), ("bone", 44.3, -44.3), ("acrylic", -44.3, 44.3), ("air", 44.3, 44.3), ("water", -62.649661, 0.0)];
        double water = RoiMean(fbp1, grid, 0.0, 0.0, InsertRoiMm);
        Report($"5.9e ACR 464 module 1, Br40, beta = 0, {px} mm, noise-free (sigma from {MAs} mAs, {SiemensStyleIr.AdmireSubSliceMm} mm counts): insert, FBP HU vs water, IR - FBP HU");
        foreach ((string name, double x, double y) in inserts)
        {
            double fbp = RoiMean(fbp1, grid, x, y, InsertRoiMm), d = (RoiMean(ir1, grid, x, y, InsertRoiMm) - fbp) * huPerMu;
            Report($"  {name,-12} {F((fbp - water) * huPerMu, "0.0"),8}  {F(d, "+0.000;-0.000")}");
            if (!(Math.Abs(d) <= InsertToleranceHu)) failures.Add($"{name}: {F(d)} HU");
        }

        (float[] fbp4, float[] ir4) = Run(Module4ZMm);
        // Bar group centres from acr-ct-464.json (m4/bars-*lpcm), y negated: the image's y runs opposite to the phantom file's (as module 1's
        // insert positions above, measured on images, show).
        (int Lp, double X, double Y)[] bars = [(4, -35.355339, -35.355339), (5, -50.0, 0.0), (6, -35.355339, 35.355339), (7, 0.0, 50.0), (8, 35.355339, 35.355339)];
        Report($"5.9e ACR 464 module 4, Br40, beta = 0, {px} mm, noise-free: bar group, FBP SD HU, IR SD HU, modulation ratio");
        foreach ((int lp, double x, double y) in bars)
        {
            double a = RoiSd(fbp4, grid, x, y, BarRoiMm) * huPerMu, b = RoiSd(ir4, grid, x, y, BarRoiMm) * huPerMu;
            Report($"  {lp,2} lp/cm  FBP {F(a, "0.00")}  IR {F(b, "0.00")}  ratio {F(b / a, "0.0000")}");
            if (!(b / a >= MinBarModulation)) failures.Add($"{lp} lp/cm bars: {F(b / a, "0.0000")}");
        }
        Assert.True(failures.Count == 0, "beta = 0 bounds broken: " + string.Join(", ", failures));
    }

    private static double RoiSd(float[] image, ReconstructionGrid grid, double x, double y, double radiusMm)
    {
        double mean = RoiMean(image, grid, x, y, radiusMm), sum = 0.0;
        int n = 0;
        for (int row = 0; row < grid.Matrix; row++)
            for (int col = 0; col < grid.Matrix; col++)
            {
                double dx = grid.X(col) - x, dy = grid.Y(row) - y;
                if (dx * dx + dy * dy >= radiusMm * radiusMm) continue;
                double d = image[row * grid.Matrix + col] - mean;
                sum += d * d;
                n++;
            }
        return Math.Sqrt(sum / n);
    }
}
