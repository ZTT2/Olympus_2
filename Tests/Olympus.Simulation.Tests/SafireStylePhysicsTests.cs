using System.Globalization;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Pipeline;
using Olympus.Simulation.Raster;
using Olympus.Simulation.Truth;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.9d (explicit, physics tier): what the SAFIRE-style engine, at the calibrated strengths (<c>ir-strength.json</c>), does to an
/// image beside FBP with the same kernel, Br40 on <c>generic-ct-64@1</c>'s Realistic geometry, 120 kV, 5 mm, at 0.45 and 0.8 mm pixels.
/// (1) ACR 464 module 1 (projected monoenergetically at 70 keV, noise-free, the prior's σ from 200 mAs counts): every insert's mean within
/// 1 HU of FBP's at S3 and S5. (2) A 200 mm water cylinder with a 25 mm bone rod (+900 HU) and a 25 mm +20 HU rod (closed-form chords,
/// noise-free, σ from 200 mAs): the bone edge's ρ50 within 5 % of FBP's at S3 and S5 while the +20 HU rod edge's ρ50 falls by ≥ 10 %.
/// (3) The water cylinder at 200 mAs, three pairs of seeds: S3's NPS mean frequency 12–25 % below FBP's in the water region (a 2 × 2
/// block of NPS ROIs of 128 px at 0.45 mm and 64 px at 0.8 mm, about 55 mm either way, centred on the cylinder). Every number goes to the test output and to
/// %TEMP%/olympus-safire-style-report.txt.
/// </summary>
public class SafireStylePhysicsTests
{
    private const double Kv = 120, MAs = 200, SliceMm = 5, AcrKev = 70.0;
    private const double FieldMm = 208.0; // the 200 mm phantoms and a margin: the projector needs the whole object
    private const double InsertRoiMm = 6.0, InsertToleranceHu = 1.0;
    private const double BoneHu = 900.0; // ACR 464 module 1's bone insert reads about +850 to +970 HU at 120 kV
    private const double LowContrastHu = 20.0;
    private const double RodRadiusMm = 12.5, RodOffsetMm = 50.0, CylinderRadiusMm = 100.0;
    private const double BoneTolerance = 0.05, LowContrastMinDrop = 0.10;
    private const double NpsShiftMin = 0.12, NpsShiftMax = 0.25, NpsRegionRadiusMm = 85.0;
    private const ulong NoiseSeed = 5_940_001;
    private const int NoiseSeeds = 6;
    private static readonly int[] Strengths = [3, 5];
    private static readonly (double PixelMm, int NpsRoi)[] Pixels = [(0.45, 128), (0.8, 64)];
    private static readonly string ReportPath = Path.Combine(Path.GetTempPath(), "olympus-safire-style-report.txt");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Setup(FanBeamGeometry Geometry, KernelCalibration Br40, DetectorQuanta Quanta, NoiseSettings Noise, double MuWaterPerMm);

    private static readonly Lazy<Setup> Shared = new(() =>
    {
        SimulationRecipe recipe = SimulationRecipe.Realistic;
        FanBeamGeometry g = UnitGeometry(recipe.Views);
        KernelCalibration br40 = KernelCalibrator.Calibrate(SiemensStyleKernel.Parse("Br40"), SystemMtf.For(g, recipe.DetectorSubRays, recipe.FocalSpotSubRays));
        DetectorQuanta quanta = DetectorQuanta.Build(CtBeam.ForUnit(Unit, Kv), g, EnergyIntegratingDetector.GenericGos, AntiScatterGrid.GenericCt(1.0));
        var noise = new NoiseSettings(MAs, SliceMm, NoiseSeed, EnergyIntegratingDetector.GenericGos.ElectronicNoiseSigmaCounts);
        double mu = CtNumberReference.EffectiveMuPerCm(BuiltInMaterials.Water, CtNumberReference.Spectrum(Kv)) / FbpKernel.MmPerCm;
        return new Setup(g, br40, quanta, noise, mu);
    });

    private static void Report(string line)
    {
        TestContext.Current.TestOutputHelper?.WriteLine(line);
        File.AppendAllText(ReportPath, line + Environment.NewLine);
    }

    private static string F(double v, string format = "0.000") => v.ToString(format, CultureInfo.InvariantCulture);

    private static ReconstructionGrid GridFor(double pixelMm) => new((int)Math.Ceiling(FieldMm / pixelMm / 2.0) * 2, pixelMm);

    /// <summary>FBP with Br40 and the engine at each of <see cref="Strengths"/> on the same data (index 0 is FBP).</summary>
    private static float[][] Reconstruct(Setup s, Sinogram fan, Sinogram fanVariance, ReconstructionGrid grid)
    {
        ParallelSinogram data = FanToParallelRebinning.Rebin(fan, s.Geometry, 0, Ct);
        float[] variance = SiemensStyleIr.NoiseVariance(fanVariance, s.Geometry, s.Br40, grid, 0, Ct);
        var images = new List<float[]> { PixelDrivenBackprojection.Backproject(RampFilter.Apply(data, s.Br40, 0, Ct), grid, 0, null, Ct) };
        images.AddRange(Strengths.Select(st => SiemensStyleIr.ReconstructMu(data, variance, grid, s.Br40, new SiemensStyleIrSettings(st), cancellationToken: Ct)));
        return images.ToArray();
    }

    [Fact(Explicit = true)]
    public void Acr_module_1_inserts_stay_within_1_hu_of_fbp_at_s3_and_s5()
    {
        Setup s = Shared.Value;
        var options = new ProjectorOptions { DetectorSubRays = 3, FocalSpotSubRays = 3 };
        Sinogram acr = new AnalyticProjector(CompiledPhantom.Compile(BuiltInDefinitions.Phantoms.Get("acr-ct-464@1"), PhantomPlacement.Default),
            PhantomMaterialLibrary.BuiltIn, s.Geometry, ProjectorSpectrum.Monoenergetic(AcrKev, s.Geometry.Channels), options).Project([0.0], Ct);
        Sinogram variance = NoiseVarianceMap.FanVariance(acr, s.Quanta, s.Noise, 0, Ct);
        double huPerMu = 1000.0 / (MaterialMixing.LinearAttenuationPerCm(PhantomMaterialLibrary.BuiltIn.Resolve("water"), AcrKev) / FbpKernel.MmPerCm);
        (string Name, double X, double Y)[] inserts = [("polyethylene", -44.3, -44.3), ("bone", 44.3, -44.3), ("acrylic", -44.3, 44.3), ("air", 44.3, 44.3), ("water", -62.649661, 0.0)];
        Report("5.9d ACR 464 module 1, Br40, noise-free (sigma from 200 mAs): pixel, insert, FBP HU vs water, IR - FBP at S3 and S5 (HU)");
        var failures = new List<string>();
        foreach ((double px, _) in Pixels)
        {
            ReconstructionGrid grid = GridFor(px);
            float[][] images = Reconstruct(s, acr, variance, grid);
            double water = RoiMean(images[0], grid, 0.0, 0.0, InsertRoiMm);
            foreach ((string name, double x, double y) in inserts)
            {
                double fbp = RoiMean(images[0], grid, x, y, InsertRoiMm);
                double[] diff = images.Skip(1).Select(im => (RoiMean(im, grid, x, y, InsertRoiMm) - fbp) * huPerMu).ToArray();
                Report($"  {F(px, "0.00")} mm  {name,-12} {F((fbp - water) * huPerMu, "0.0"),8}  S3 {F(diff[0], "+0.000;-0.000")}  S5 {F(diff[1], "+0.000;-0.000")}");
                for (int i = 0; i < diff.Length; i++)
                    if (!(Math.Abs(diff[i]) <= InsertToleranceHu)) failures.Add($"{px} mm {name} S{Strengths[i]}: {F(diff[i])} HU");
            }
        }
        Assert.True(failures.Count == 0, "outside 1 HU: " + string.Join(", ", failures));
    }

    [Fact(Explicit = true)]
    public void The_bone_edge_keeps_its_rho50_while_the_20_hu_rod_edge_softens()
    {
        Setup s = Shared.Value;
        double mu = s.MuWaterPerMm;
        Sinogram mean = FanSinogram(s.Geometry, new Disc(0, 0, CylinderRadiusMm, mu), new Disc(RodOffsetMm, 0, RodRadiusMm, mu * BoneHu / 1000.0),
            new Disc(-RodOffsetMm, 0, RodRadiusMm, mu * LowContrastHu / 1000.0));
        Sinogram variance = NoiseVarianceMap.FanVariance(mean, s.Quanta, s.Noise, 0, Ct);
        Report("5.9d rod edges, Br40, noise-free (sigma from 200 mAs): pixel, rod, FBP rho50 lp/cm, IR/FBP rho50 at S3 and S5");
        var failures = new List<string>();
        foreach ((double px, _) in Pixels)
        {
            ReconstructionGrid grid = GridFor(px);
            float[][] images = Reconstruct(s, mean, variance, grid);
            foreach ((string name, double x) in new[] { ("bone", RodOffsetMm), ("+20 HU", -RodOffsetMm) })
            {
                double centreColumn = (x - grid.X(0)) / px, centreRow = (0.0 - grid.Y(0)) / px;
                double[] rho = images.Select(im => Mtf.RodEdge(im, grid.Matrix, px, centreColumn, centreRow, RodRadiusMm).Ttf.FrequencyAt(0.5)).ToArray();
                double[] ratio = rho.Skip(1).Select(r => r / rho[0]).ToArray();
                Report($"  {F(px, "0.00")} mm  {name,-7} FBP {F(rho[0])}  S3 {F(ratio[0], "0.0000")}  S5 {F(ratio[1], "0.0000")}");
                for (int i = 0; i < ratio.Length; i++)
                {
                    bool ok = name == "bone" ? Math.Abs(ratio[i] - 1.0) <= BoneTolerance : ratio[i] <= 1.0 - LowContrastMinDrop;
                    if (!ok) failures.Add($"{px} mm {name} S{Strengths[i]}: {F(ratio[i], "0.0000")}");
                }
            }
        }
        Assert.True(failures.Count == 0, "edge rule broken: " + string.Join(", ", failures));
    }

    [Fact(Explicit = true)]
    public void S3_noise_grain_is_coarser_nps_mean_frequency_12_to_25_percent_below_fbp()
    {
        Setup s = Shared.Value;
        Sinogram mean = FanSinogram(s.Geometry, new Disc(0, 0, CylinderRadiusMm, s.MuWaterPerMm));
        Sinogram variance = NoiseVarianceMap.FanVariance(mean, s.Quanta, s.Noise, 0, Ct);
        Sinogram[] noisy = Enumerable.Range(0, NoiseSeeds).Select(k => QuantumNoise.Apply(mean, s.Quanta, s.Noise with { Seed = NoiseSeed + (ulong)k }, 0, Ct)).ToArray();
        Report($"5.9d NPS, Br40, water cylinder, {MAs} mAs, {NoiseSeeds / 2} seed pairs: pixel, ROI px, ROIs, FBP / S3 mean and peak lp/cm, mean shift");
        var failures = new List<string>();
        foreach ((double px, int roiSize) in Pixels)
        {
            ReconstructionGrid grid = GridFor(px);
            var fbp = new List<float[]>();
            var ir = new List<float[]>();
            foreach (Sinogram n in noisy)
            {
                float[][] images = Reconstruct(s, n, variance, grid);
                fbp.Add(images[0]);
                ir.Add(images[1]);
            }
            float[][] fbpNoise = Enumerable.Range(0, NoiseSeeds / 2).Select(k => Nps.NoiseOnly(fbp[2 * k], fbp[2 * k + 1])).ToArray();
            float[][] irNoise = Enumerable.Range(0, NoiseSeeds / 2).Select(k => Nps.NoiseOnly(ir[2 * k], ir[2 * k + 1])).ToArray();
            int c0 = grid.Matrix / 2 - roiSize; // a 2 × 2 block of ROIs centred on the cylinder
            PixelRoi[] rois = [new(c0, c0), new(c0, c0 + roiSize), new(c0 + roiSize, c0), new(c0 + roiSize, c0 + roiSize)];
            Assert.All(rois, r => Assert.True(InsideWater(grid, r, roiSize)));
            NoisePowerSpectrum a = Nps.Measure(fbpNoise, grid.Matrix, px, roiSize, rois), b = Nps.Measure(irNoise, grid.Matrix, px, roiSize, rois);
            double shift = 1.0 - b.MeanLpPerCm / a.MeanLpPerCm;
            Report($"  {F(px, "0.00")} mm  {roiSize} px  {rois.Length} ROIs x {fbpNoise.Length}  FBP {F(a.MeanLpPerCm)} / {F(a.PeakLpPerCm)}  S3 {F(b.MeanLpPerCm)} / {F(b.PeakLpPerCm)}  mean {F(-100 * shift, "0.0")} %");
            if (!(shift >= NpsShiftMin && shift <= NpsShiftMax)) failures.Add($"{px} mm: {F(100 * shift, "0.0")} % lower");
        }
        Assert.True(failures.Count == 0, "NPS mean shift outside 12-25 %: " + string.Join(", ", failures));
    }

    /// <summary>True when every corner of the ROI lies within <see cref="NpsRegionRadiusMm"/> of the centre (15 mm inside the water's edge).</summary>
    private static bool InsideWater(ReconstructionGrid grid, PixelRoi roi, int size)
    {
        foreach (int row in new[] { roi.FirstRow, roi.FirstRow + size - 1 })
            foreach (int col in new[] { roi.FirstColumn, roi.FirstColumn + size - 1 })
            {
                double x = grid.X(col), y = grid.Y(row);
                if (x * x + y * y > NpsRegionRadiusMm * NpsRegionRadiusMm) return false;
            }
        return true;
    }
}
