using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Pipeline;
using Olympus.Simulation.Truth;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>Step 5.9e: the ADMIRE-style strengths end to end, their reach within the κ bound, and the noise texture against SAFIRE-style's.</summary>
public partial class AdmireStylePhysicsTests
{
    private const double EndToEndMAs = 50.0, EndToEndPixelMm = 0.7, EndToEndTolerance = 0.05, KappaBoundFraction = 0.8, MinShiftGap = 0.03;
    private const string EndToEndKernel = "Br48";
    private const int SeedSets = 3, SeedsPerSet = 2, NpsSeeds = 6;
    private const double CylinderRadiusMm = 100.0, NpsRegionRadiusMm = 85.0;
    private const ulong NpsSeed = 5_970_001;

    private static IrStrengthProfileTable AdmireTable => IrStrengthTable.BuiltIn.Profile(IrProfile.AdmireStyle);

    [Fact(Explicit = true)]
    public void End_to_end_br48_at_0_7_mm_and_50_mas_meets_s1_s3_s5_within_0_05_in_three_seed_sets()
    {
        int[] strengths = [1, 3, 5];
        var failures = new List<string>();
        for (int set = 0; set < SeedSets; set++)
        {
            IrCalibrationSettings settings = IrCalibrationSettings.Default with { MAs = EndToEndMAs, FirstSeed = EndToEndFirstSeed + (ulong)(set * SeedsPerSet * SubSlices), Seeds = SeedsPerSet };
            IrWaterPhantom phantom = AdmireNoiseProbe.Phantom(Unit, settings, 0, Ct);
            KernelCalibration br48 = Kernel(EndToEndKernel, phantom.System);
            double[] kappa = strengths.Select(s => Admire(s).EffectiveKappa(br48, EndToEndPixelMm)).ToArray();
            var probe = new AdmireNoiseProbe(phantom, br48, EndToEndPixelMm, SubSlices, 0, Ct);
            double[] ratio = kappa.Select(k => probe.Ratio(k, Ct)).ToArray();
            if (set == 0)
                Report($"5.9e end to end: {EndToEndKernel}, {EndToEndPixelMm} mm, {EndToEndMAs} mAs, {SubSlices} sub-slices, seeds from {EndToEndFirstSeed}: set, ratio S1 S3 S5 "
                    + $"(table {IrStrengthTable.BuiltIn.KeyAtVersion}, kappa {string.Join(" ", kappa.Select(k => F(k, "0.0000")))})");
            Report($"  set {set + 1}: ratio {string.Join(" ", ratio.Select(r => F(r)))}");
            for (int i = 0; i < strengths.Length; i++)
                if (!(Math.Abs(ratio[i] - AdmireTable.Targets[strengths[i] - 1]) <= EndToEndTolerance)) failures.Add($"set {set + 1} S{strengths[i]}: {F(ratio[i])}");
        }
        Assert.True(failures.Count == 0, "outside ± 0.05: " + string.Join(", ", failures));
    }

    [Theory(Explicit = true)]
    [InlineData("Br32", 0.10)]
    [InlineData("Br40", 0.16)]
    [InlineData("Br40", 0.32)]
    public void S5_is_reached_at_most_80_percent_of_the_kappa_bound(string kernel, double rho50TimesPixel)
    {
        IrWaterPhantom phantom = Water.Value;
        KernelCalibration k = Kernel(kernel, phantom.System);
        double px = rho50TimesPixel / (k.AimRho50LpPerCm / FbpKernel.MmPerCm);
        var probe = new AdmireNoiseProbe(phantom, k, px, SubSlices, 0, Ct);
        IrStrengthSolution solved = IrStrengthCalibration.Solve(probe, AdmireTable.Targets, IrCalibrationSettings.Default.Bisections, Ct);
        double tableKappa = Admire(5).EffectiveKappa(k, px), tableRatio = probe.Ratio(tableKappa, Ct);
        Report($"5.9e kappa bound: {kernel} at {F(px)} mm (rho50 x pixel {F(rho50TimesPixel, "0.00")}, Ni {probe.ImageLoops}): solved kappa {string.Join(" ", solved.Kappa.Select(v => F(v, "0.0000")))} "
            + $"(S5 at {F(100 * solved.Kappa[4] / SiemensStyleIr.AdmireMaxKappa, "0.0")} % of the bound {SiemensStyleIr.AdmireMaxKappa}), ratio {string.Join(" ", solved.Ratio.Select(v => F(v)))}; "
            + $"table S5 kappa {F(tableKappa, "0.0000")} -> ratio {F(tableRatio)}");
        Assert.True(solved.Kappa[4] <= KappaBoundFraction * SiemensStyleIr.AdmireMaxKappa, $"S5 needs κ {solved.Kappa[4]}");
        Assert.InRange(tableRatio, AdmireTable.Targets[4] - EndToEndTolerance, AdmireTable.Targets[4] + EndToEndTolerance);
    }

    [Fact(Explicit = true)]
    public void S3_nps_mean_shift_is_at_least_3_points_smaller_than_safire_styles()
    {
        SimulationRecipe recipe = SimulationRecipe.Realistic;
        FanBeamGeometry g = UnitGeometry(recipe.Views);
        KernelCalibration br40 = Kernel("Br40", SystemMtf.For(g, recipe.DetectorSubRays, recipe.FocalSpotSubRays));
        DetectorQuanta quanta = DetectorQuanta.Build(CtBeam.ForUnit(Unit, Kv), g, EnergyIntegratingDetector.GenericGos, AntiScatterGrid.GenericCt(1.0));
        double mu = CtNumberReference.EffectiveMuPerCm(BuiltInMaterials.Water, CtNumberReference.Spectrum(Kv)) / FbpKernel.MmPerCm;
        Sinogram one = FanSinogram(g, new Disc(0, 0, CylinderRadiusMm, mu));
        var stack = new Sinogram(SubSliceZ(0.0), one.Views, one.Channels);
        for (int s = 0; s < SubSlices; s++) Array.Copy(one.Values, 0, stack.Values, (long)s * one.Values.Length, one.Values.Length);
        var thick = new NoiseSettings(MAs, SliceMm, NpsSeed, EnergyIntegratingDetector.GenericGos.ElectronicNoiseSigmaCounts);
        var thin = thick with { SliceThicknessMm = SiemensStyleIr.AdmireSubSliceMm };
        Sinogram thickVariance = NoiseVarianceMap.FanVariance(one, quanta, thick, 0, Ct), thinVariance = NoiseVarianceMap.FanVariance(stack, quanta, thin, 0, Ct);
        Report($"5.9e NPS, Br40, water cylinder, {MAs} mAs, {NpsSeeds / 2} seed pairs each: pixel, FBP / SAFIRE-style S3 / FBP (sub-slices) / ADMIRE-style S3 mean lp/cm, shifts, gap");
        var failures = new List<string>();
        foreach ((double px, int roiSize) in new[] { (0.45, 128), (0.8, 64) })
        {
            ReconstructionGrid grid = GridFor(px);
            var images = new List<float[]>[4];
            for (int i = 0; i < 4; i++) images[i] = [];
            for (int k = 0; k < NpsSeeds; k++)
            {
                Sinogram a = QuantumNoise.Apply(one, quanta, thick with { Seed = NpsSeed + (ulong)k }, 0, Ct);
                images[0].Add(Fbp.ReconstructMu(a, g, br40, grid, cancellationToken: Ct));
                images[1].Add(SiemensStyleIr.ReconstructMu(a, g, thickVariance, grid, br40, new SiemensStyleIrSettings(3), cancellationToken: Ct));
                Sinogram b = QuantumNoise.Apply(stack, quanta, thin with { Seed = NpsSeed + 1000 + (ulong)k }, 0, Ct);
                images[2].Add(MeanOfSlices(Fbp.ReconstructMu(b, g, br40, grid, cancellationToken: Ct), grid));
                images[3].Add(SupportGrid.ReconstructAdmireMu(b, g, thinVariance, grid, br40, Admire(3), SubSlices, maxThreads: 0, cancellationToken: Ct));
            }
            int c0 = grid.Matrix / 2 - roiSize;
            PixelRoi[] rois = [new(c0, c0), new(c0, c0 + roiSize), new(c0 + roiSize, c0), new(c0 + roiSize, c0 + roiSize)];
            double[] mean = images.Select(list => Nps.Measure(Enumerable.Range(0, NpsSeeds / 2).Select(k => Nps.NoiseOnly(list[2 * k], list[2 * k + 1])).ToArray(),
                grid.Matrix, px, roiSize, rois).MeanLpPerCm).ToArray();
            double safire = 1.0 - mean[1] / mean[0], admire = 1.0 - mean[3] / mean[2];
            Report($"  {F(px, "0.00")} mm  {F(mean[0])} / {F(mean[1])} / {F(mean[2])} / {F(mean[3])}  SAFIRE-style {F(-100 * safire, "0.0")} %  ADMIRE-style {F(-100 * admire, "0.0")} %  gap {F(100 * (safire - admire), "0.0")} points");
            if (!(safire - admire >= MinShiftGap)) failures.Add($"{px} mm: gap {F(100 * (safire - admire), "0.0")} points");
        }
        Assert.True(failures.Count == 0, "ADMIRE-style's NPS shift is not 3 points smaller: " + string.Join(", ", failures));
    }

    private static float[] MeanOfSlices(float[] rows, ReconstructionGrid grid)
    {
        int pixels = grid.Matrix * grid.Matrix, slices = rows.Length / pixels;
        var mean = new float[pixels];
        for (int s = 0; s < slices; s++)
            for (int p = 0; p < pixels; p++) mean[p] += rows[(long)s * pixels + p] / slices;
        return mean;
    }
}
