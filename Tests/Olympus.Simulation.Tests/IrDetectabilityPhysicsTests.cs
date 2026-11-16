using System.Globalization;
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
/// Step 5.9d2 (explicit, physics tier): low-contrast detectability of the iterative profiles at reduced dose against FBP at full dose, on
/// ACR 464 module 2 (the 6 HU-class rods; projected monoenergetically at 70 keV through <c>generic-ct-64@1</c>'s Realistic geometry,
/// 120 kV quanta, 5 mm), Br40 and Hr56, 0.45 mm pixels, 3 seed sets × 16 realisations per method. FBP runs at 200 mAs; SAFIRE-style S3
/// at 45 % of it (90 mAs) on the 5 mm slice, ADMIRE-style S3 at 49 % (98 mAs) on four 1.25 mm sub-slices. Per seed set and method: the
/// contrast of the 25 mm rod (ensemble mean, 8 mm ROI, against a 20 mm ROI at the centre), the noise SD (noise-only images, the
/// difference of two realisations ÷ √2, in the central 20 mm ROI), the task transfer function from the 25 mm rod's circular edge over the
/// ensemble (TG-233 style), the 2D NPS from the noise-only images (a 2 × 2 block of 128 px ROIs about the centre: 57.6 mm, wide enough for
/// the 25 mm rod's d′) and the NPW d′ of the 6 mm and 25 mm rods. Bounds (addendum 5.9d2): SAFIRE-style S3 at 45 % has noise SD and CNR
/// within 10 % of FBP at 100 % and a 6 mm d′ ratio of 0.70 ± 0.05 (toy 0.70; Solomon 2016's ≈ 8 % dose saving implies √0.49); ADMIRE-style
/// S3 at 49 %: 6 mm d′ ratio 0.73 ± 0.05. Each seed set must meet them. Every number goes to the test output and to
/// %TEMP%/olympus-ir-detectability-report.txt.
/// </summary>
public class IrDetectabilityPhysicsTests
{
    private const double Kv = 120, ReferenceMAs = 200, SliceMm = 5, AcrKev = 70.0, FieldMm = 208.0, PixelMm = 0.45;
    private const double Module2ZMm = 40.0; // acr-ct-464.json: module 2 is centred at z = 40 mm
    private const double SafireDoseFraction = 0.45, AdmireDoseFraction = 0.49;
    private const double NoiseCnrTolerance = 0.10, SafireDPrimeRatio = 0.70, AdmireDPrimeRatio = 0.73, DPrimeTolerance = 0.05;
    private const int SeedSets = 3, Realisations = 16, NpsRoiPx = 128;
    private const double SmallRodMm = 6.0, LargeRodMm = 25.0, RodRoiMm = 8.0, BackgroundRoiMm = 20.0, MinContrastHu = 2.0;
    private const ulong FirstSeed = 5_991_001;

    /// <summary>The 25 mm rod's centre in the image: acr-ct-464.json's (0, 60) with y negated (the image's y runs opposite to the file's, as 5.9d/5.9e found on module 1 and 4).</summary>
    private const double LargeRodX = 0.0, LargeRodY = -60.0;

    private static readonly string ReportPath = Path.Combine(Path.GetTempPath(), "olympus-ir-detectability-report.txt");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Setup(FanBeamGeometry Geometry, SystemMtf System, DetectorQuanta Quanta, Sinogram Thick, Sinogram Stack, double HuPerMu, int SubSlices);

    private static readonly Lazy<Setup> Shared = new(() =>
    {
        SimulationRecipe recipe = SimulationRecipe.Realistic;
        FanBeamGeometry g = UnitGeometry(recipe.Views);
        var system = SystemMtf.For(g, recipe.DetectorSubRays, recipe.FocalSpotSubRays);
        DetectorQuanta quanta = DetectorQuanta.Build(CtBeam.ForUnit(Unit, Kv), g, EnergyIntegratingDetector.GenericGos, AntiScatterGrid.GenericCt(1.0));
        var projector = new AnalyticProjector(CompiledPhantom.Compile(BuiltInDefinitions.Phantoms.Get("acr-ct-464@1"), PhantomPlacement.Default),
            PhantomMaterialLibrary.BuiltIn, g, ProjectorSpectrum.Monoenergetic(AcrKev, g.Channels), new ProjectorOptions { DetectorSubRays = 3, FocalSpotSubRays = 3 });
        Sinogram thick = projector.Project([Module2ZMm], TestContext.Current.CancellationToken);
        int subSlices = AdmireNoiseProbe.SubSlicesPerSlice(SliceMm);
        var stack = new Sinogram(Enumerable.Range(0, subSlices).Select(i => Module2ZMm + (i - (subSlices - 1) / 2.0) * SiemensStyleIr.AdmireSubSliceMm).ToArray(), thick.Views, thick.Channels);
        for (int s = 0; s < subSlices; s++) Array.Copy(thick.Values, 0, stack.Values, (long)s * thick.Values.Length, thick.Values.Length); // the rods run the module's 40 mm
        double huPerMu = 1000.0 / (MaterialMixing.LinearAttenuationPerCm(PhantomMaterialLibrary.BuiltIn.Resolve("water"), AcrKev) / FbpKernel.MmPerCm);
        return new Setup(g, system, quanta, thick, stack, huPerMu, subSlices);
    });

    private static void Report(string line)
    {
        TestContext.Current.TestOutputHelper?.WriteLine(line);
        File.AppendAllText(ReportPath, line + Environment.NewLine);
    }

    private static string F(double v, string format = "0.000") => v.ToString(format, CultureInfo.InvariantCulture);

    private static NoiseSettings Noise(double mAs, double sliceMm, ulong seed) =>
        new(mAs, sliceMm, seed, EnergyIntegratingDetector.GenericGos.ElectronicNoiseSigmaCounts);

    /// <summary>What one method gives over one seed set's realisations.</summary>
    private sealed record Measures(double ContrastHu, double NoiseSdHu, double DPrimeSmall, double DPrimeLarge, double Rho50LpPerCm)
    {
        public double Cnr => ContrastHu / NoiseSdHu;
    }

    [Theory(Explicit = true)]
    [InlineData("Br40")]
    [InlineData("Hr56")]
    public void Safire_style_s3_at_45_percent_and_admire_style_s3_at_49_percent_keep_their_detectability_against_fbp_at_full_dose(string kernelName)
    {
        Setup s = Shared.Value;
        KernelCalibration kernel = KernelCalibrator.Calibrate(SiemensStyleKernel.Parse(kernelName), s.System, cancellationToken: Ct);
        var grid = new ReconstructionGrid((int)Math.Ceiling(FieldMm / PixelMm / 2.0) * 2, PixelMm);
        double safireMAs = SafireDoseFraction * ReferenceMAs, admireMAs = AdmireDoseFraction * ReferenceMAs;
        Sinogram safireVariance = NoiseVarianceMap.FanVariance(s.Thick, s.Quanta, Noise(safireMAs, SliceMm, 0), 0, Ct);
        Sinogram admireVariance = NoiseVarianceMap.FanVariance(s.Stack, s.Quanta, Noise(admireMAs, SiemensStyleIr.AdmireSubSliceMm, 0), 0, Ct);
        Report($"5.9d2 ACR 464 module 2, {kernelName} ({KernelCalibrator.Describe(kernel)}), {PixelMm} mm, {SliceMm} mm, {SeedSets} seed sets x {Realisations}: set, method, mAs, "
            + "25 mm contrast HU, noise SD HU, CNR, TTF50 lp/cm, d' 6 mm, d' 25 mm; ratios to FBP at 100 %");
        var failures = new List<string>();
        for (int set = 0; set < SeedSets; set++)
        {
            ulong seed = FirstSeed + (ulong)(set * 3 * Realisations);
            Measures fbp = Measure(s, grid, k => Fbp.ReconstructMu(QuantumNoise.Apply(s.Thick, s.Quanta, Noise(ReferenceMAs, SliceMm, seed + (ulong)k), 0, Ct), s.Geometry, kernel, grid, cancellationToken: Ct));
            Measures safire = Measure(s, grid, k => SiemensStyleIr.ReconstructMu(QuantumNoise.Apply(s.Thick, s.Quanta, Noise(safireMAs, SliceMm, seed + (ulong)(Realisations + k)), 0, Ct),
                s.Geometry, safireVariance, grid, kernel, new SiemensStyleIrSettings(3), cancellationToken: Ct));
            Measures admire = Measure(s, grid, k => SupportGrid.ReconstructAdmireMu(
                QuantumNoise.Apply(s.Stack, s.Quanta, Noise(admireMAs, SiemensStyleIr.AdmireSubSliceMm, seed + (ulong)(2 * Realisations + k)), 0, Ct),
                s.Geometry, admireVariance, grid, kernel, new SiemensStyleIrSettings(3, Profile: IrProfile.AdmireStyle), s.SubSlices, maxThreads: 0, cancellationToken: Ct));
            ReportLine(set, "FBP", ReferenceMAs, fbp, fbp);
            ReportLine(set, "SAFIRE-style S3", safireMAs, safire, fbp);
            ReportLine(set, "ADMIRE-style S3", admireMAs, admire, fbp);
            if (!(Math.Abs(fbp.ContrastHu) >= MinContrastHu)) failures.Add($"set {set + 1}: the 25 mm rod's contrast is {F(fbp.ContrastHu, "0.00")} HU (rod not found)");
            double noise = safire.NoiseSdHu / fbp.NoiseSdHu, cnr = safire.Cnr / fbp.Cnr, dSafire = safire.DPrimeSmall / fbp.DPrimeSmall, dAdmire = admire.DPrimeSmall / fbp.DPrimeSmall;
            if (!(Math.Abs(noise - 1) <= NoiseCnrTolerance)) failures.Add($"set {set + 1} SAFIRE-style noise ratio {F(noise)}");
            if (!(Math.Abs(cnr - 1) <= NoiseCnrTolerance)) failures.Add($"set {set + 1} SAFIRE-style CNR ratio {F(cnr)}");
            if (!(Math.Abs(dSafire - SafireDPrimeRatio) <= DPrimeTolerance)) failures.Add($"set {set + 1} SAFIRE-style 6 mm d' ratio {F(dSafire)}");
            if (!(Math.Abs(dAdmire - AdmireDPrimeRatio) <= DPrimeTolerance)) failures.Add($"set {set + 1} ADMIRE-style 6 mm d' ratio {F(dAdmire)}");
        }
        Assert.True(failures.Count == 0, $"{kernelName}: " + string.Join(", ", failures));
    }

    private static void ReportLine(int set, string method, double mAs, Measures m, Measures fbp) =>
        Report($"  set {set + 1}  {method,-16} {F(mAs, "0"),4} mAs  contrast {F(m.ContrastHu, "0.00")}  SD {F(m.NoiseSdHu, "0.00")}  CNR {F(m.Cnr)}  TTF50 {F(m.Rho50LpPerCm, "0.00")}  "
            + $"d' {F(m.DPrimeSmall, "0.00")} / {F(m.DPrimeLarge, "0.00")}  ratios SD {F(m.NoiseSdHu / fbp.NoiseSdHu)} CNR {F(m.Cnr / fbp.Cnr)} d' {F(m.DPrimeSmall / fbp.DPrimeSmall)} / {F(m.DPrimeLarge / fbp.DPrimeLarge)}");

    /// <summary>The measures over <see cref="Realisations"/> images from <paramref name="reconstruct"/> (realisation index → image, 1/mm).</summary>
    private static Measures Measure(Setup s, ReconstructionGrid grid, Func<int, float[]> reconstruct)
    {
        float[][] images = Enumerable.Range(0, Realisations).Select(reconstruct).ToArray();
        int pixels = grid.Matrix * grid.Matrix;
        var mean = new float[pixels];
        foreach (float[] im in images)
            for (int p = 0; p < pixels; p++) mean[p] += im[p] / Realisations;
        double contrast = (RoiMean(mean, grid, LargeRodX, LargeRodY, RodRoiMm) - RoiMean(mean, grid, 0.0, 0.0, BackgroundRoiMm)) * s.HuPerMu;
        float[][] noise = Enumerable.Range(0, Realisations / 2).Select(k => Nps.NoiseOnly(images[2 * k], images[2 * k + 1])).ToArray();
        double sumSquares = 0.0;
        int n = 0;
        foreach (float[] im in noise)
            for (int row = 0; row < grid.Matrix; row++)
                for (int col = 0; col < grid.Matrix; col++)
                {
                    double x = grid.X(col), y = grid.Y(row);
                    if (x * x + y * y >= BackgroundRoiMm * BackgroundRoiMm) continue;
                    double v = im[row * grid.Matrix + col] * s.HuPerMu;
                    sumSquares += v * v;
                    n++;
                }
        double sd = Math.Sqrt(sumSquares / n); // noise-only images have zero mean: the ROI mean of a difference image carries no signal
        float[][] noiseHu = noise.Select(im => im.Select(v => (float)(v * s.HuPerMu)).ToArray()).ToArray();
        int c0 = grid.Matrix / 2 - NpsRoiPx;
        PixelRoi[] rois = [new(c0, c0), new(c0, c0 + NpsRoiPx), new(c0 + NpsRoiPx, c0), new(c0 + NpsRoiPx, c0 + NpsRoiPx)];
        NoisePowerSpectrum nps = Nps.Measure(noiseHu, grid.Matrix, grid.PixelSpacingMm, NpsRoiPx, rois);
        double centreColumn = (LargeRodX - grid.X(0)) / grid.PixelSpacingMm, centreRow = (LargeRodY - grid.Y(0)) / grid.PixelSpacingMm;
        MtfCurve ttf = Mtf.RodEdge(images, grid.Matrix, grid.PixelSpacingMm, centreColumn, centreRow, LargeRodMm / 2.0).Ttf;
        return new Measures(contrast, sd, Detectability.NpwDisc(nps, ttf.At, SmallRodMm, Math.Abs(contrast)),
            Detectability.NpwDisc(nps, ttf.At, LargeRodMm, Math.Abs(contrast)), ttf.FrequencyAt(0.5));
    }
}
