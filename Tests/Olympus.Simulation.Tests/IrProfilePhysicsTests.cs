using System.Globalization;
using Olympus.Simulation.Geometry;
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
/// Step 5.9f (explicit, physics tier): the two profiles compared on the same noise. <c>generic-ct-64@1</c>'s Realistic geometry, 120 kV
/// quanta, 50 mAs, Br40; each realisation is four 1.25 mm sub-slices with their own noise (counts at 1.25 mm): ADMIRE-style runs on
/// them and combines them into the 5 mm slice, SAFIRE-style runs on their mean (the same noise, the 5 mm slice's variance). Noise-only
/// images are differences of two realisations ÷ √2, 4 pairs per phantom. (1) ACR 464 module 1 (70 keV, 0.45 mm pixels in a 208 mm
/// field): the edge-band SD (a 3 mm band outside the 25 mm bone insert's edge) over the central SD (a 15 mm ROI at the centre); ADMIRE-style's
/// ratio ≥ 5 % (S3) and ≥ 10 % (S5) lower than SAFIRE-style's. (2) A 350 × 200 mm water ellipse (closed-form chords, 0.7 mm pixels in a
/// 360 mm field): the streak index, the SD over y of the x-averaged noise in the central 160 × 70 mm, at S3 for both profiles, reported
/// only (the addendum's ≥ 10 % bound was dropped with the streak claim, lead's decision B). The edge bounds are chosen (addendum 5.9f; toy
/// −14 % edge band at S3). Every number goes to the
/// test output and to %TEMP%/olympus-ir-profile-report.txt.
/// </summary>
public class IrProfilePhysicsTests
{
    private const double Kv = 120, MAs = 50, SliceMm = 5, AcrKev = 70.0;
    private const double AcrPixelMm = 0.45, AcrFieldMm = 208.0, EllipsePixelMm = 0.7, EllipseFieldMm = 360.0;
    private const double BoneX = 44.3, BoneY = -44.3, InsertRadiusMm = 12.5, BandMm = 3.0, CentralRoiMm = 15.0;
    private const double EllipseHalfXMm = 175.0, EllipseHalfYMm = 100.0, StreakHalfXMm = 80.0, StreakHalfYMm = 35.0;
    private const double MinEdgeDropS3 = 0.05, MinEdgeDropS5 = 0.10;
    private const int Pairs = 4;
    private const ulong FirstSeed = 5_992_001;
    private static readonly string ReportPath = Path.Combine(Path.GetTempPath(), "olympus-ir-profile-report.txt");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Setup(FanBeamGeometry Geometry, KernelCalibration Br40, DetectorQuanta Quanta, int SubSlices, double MuWaterPerMm);

    private static readonly Lazy<Setup> Shared = new(() =>
    {
        SimulationRecipe recipe = SimulationRecipe.Realistic;
        FanBeamGeometry g = UnitGeometry(recipe.Views);
        KernelCalibration br40 = KernelCalibrator.Calibrate(SiemensStyleKernel.Parse("Br40"), SystemMtf.For(g, recipe.DetectorSubRays, recipe.FocalSpotSubRays));
        DetectorQuanta quanta = DetectorQuanta.Build(CtBeam.ForUnit(Unit, Kv), g, EnergyIntegratingDetector.GenericGos, AntiScatterGrid.GenericCt(1.0));
        double mu = CtNumberReference.EffectiveMuPerCm(BuiltInMaterials.Water, CtNumberReference.Spectrum(Kv)) / FbpKernel.MmPerCm;
        return new Setup(g, br40, quanta, AdmireNoiseProbe.SubSlicesPerSlice(SliceMm), mu);
    });

    private static void Report(string line)
    {
        TestContext.Current.TestOutputHelper?.WriteLine(line);
        File.AppendAllText(ReportPath, line + Environment.NewLine);
    }

    private static string F(double v, string format = "0.000") => v.ToString(format, CultureInfo.InvariantCulture);

    private static NoiseSettings Noise(double sliceMm, ulong seed) => new(MAs, sliceMm, seed, EnergyIntegratingDetector.GenericGos.ElectronicNoiseSigmaCounts);

    private static ReconstructionGrid GridFor(double fieldMm, double pixelMm) => new((int)Math.Ceiling(fieldMm / pixelMm / 2.0) * 2, pixelMm);

    [Fact(Explicit = true)]
    public void Admire_style_has_less_noise_next_to_the_bone_insert_than_safire_style()
    {
        Setup s = Shared.Value;
        var projector = new AnalyticProjector(CompiledPhantom.Compile(BuiltInDefinitions.Phantoms.Get("acr-ct-464@1"), PhantomPlacement.Default),
            PhantomMaterialLibrary.BuiltIn, s.Geometry, ProjectorSpectrum.Monoenergetic(AcrKev, s.Geometry.Channels), new ProjectorOptions { DetectorSubRays = 3, FocalSpotSubRays = 3 });
        Sinogram one = projector.Project([0.0], Ct); // module 1's inserts and centre are uniform in z over the slice
        ReconstructionGrid grid = GridFor(AcrFieldMm, AcrPixelMm);
        int[] band = Pixels(grid, (x, y) => Hypot(x - BoneX, y - BoneY) is var r && r >= InsertRadiusMm && r < InsertRadiusMm + BandMm);
        int[] centre = Pixels(grid, (x, y) => Hypot(x, y) < CentralRoiMm);
        int[] strengths = [3, 5];
        Dictionary<(IrProfile, int), float[][]> noise = NoiseImages(s, one, grid, strengths);
        Report($"5.9f ACR 464 module 1, Br40, {MAs} mAs, {SliceMm} mm from {s.SubSlices} x {SiemensStyleIr.AdmireSubSliceMm} mm sub-slices, {AcrPixelMm} mm, {Pairs} noise pairs: "
            + "strength, profile, edge-band SD HU, central SD HU, ratio; ADMIRE-style's ratio against SAFIRE-style's");
        double huPerMu = 1000.0 / (MaterialMixing.LinearAttenuationPerCm(PhantomMaterialLibrary.BuiltIn.Resolve("water"), AcrKev) / FbpKernel.MmPerCm);
        var failures = new List<string>();
        foreach (int st in strengths)
        {
            double[] ratio = new double[2];
            foreach ((IrProfile profile, int i) in new[] { (IrProfile.SafireStyle, 0), (IrProfile.AdmireStyle, 1) })
            {
                double edge = Rms(noise[(profile, st)], band) * huPerMu, mid = Rms(noise[(profile, st)], centre) * huPerMu;
                ratio[i] = edge / mid;
                Report($"  S{st}  {profile,-12} edge band {F(edge, "0.00")}  central {F(mid, "0.00")}  ratio {F(ratio[i], "0.0000")}");
            }
            double drop = 1.0 - ratio[1] / ratio[0], needed = st == 3 ? MinEdgeDropS3 : MinEdgeDropS5;
            Report($"  S{st}  ADMIRE-style edge-band ratio {F(-100 * drop, "+0.0;-0.0;0.0")} % against SAFIRE-style's (bound <= {F(-100 * needed, "0")} %)");
            if (!(drop >= needed)) failures.Add($"S{st}: {F(-100 * drop, "+0.0;-0.0;0.0")} %");
        }
        Assert.True(failures.Count == 0, "ADMIRE-style's edge-band noise is not lower enough: " + string.Join(", ", failures));
    }

    /// <summary>
    /// Reported, not asserted (lead's decision B after 5.9f): ADMIRE-style's count weights act only on the residual the raw-data loops add,
    /// and the I-kernel seed already carries nearly all of FBP's band (its loop transfer q is close to 1 there), so they cannot reach the
    /// noise that makes the streaks: +2.6 % against SAFIRE-style as built, +0.2 % with the weights also on the view-direction high-pass
    /// (σ 1 view), which also cost 7 % of ACR module 4's 7–8 lp/cm bar modulation at β = 0. The streak claim is dropped from ADMIRE-style.
    /// </summary>
    [Fact(Explicit = true)]
    public void The_streak_index_of_both_profiles_on_a_350_by_200_mm_ellipse_is_reported()
    {
        Setup s = Shared.Value;
        Sinogram one = EllipseSinogram(s.Geometry, s.MuWaterPerMm);
        ReconstructionGrid grid = GridFor(EllipseFieldMm, EllipsePixelMm);
        Dictionary<(IrProfile, int), float[][]> noise = NoiseImages(s, one, grid, [3]);
        double huPerMu = 1000.0 / s.MuWaterPerMm;
        double safire = StreakIndex(noise[(IrProfile.SafireStyle, 3)], grid) * huPerMu, admire = StreakIndex(noise[(IrProfile.AdmireStyle, 3)], grid) * huPerMu;
        double drop = 1.0 - admire / safire;
        Report($"5.9f streak index, 350 x 200 mm water ellipse, Br40 S3, {MAs} mAs, {SliceMm} mm from {s.SubSlices} sub-slices, {EllipsePixelMm} mm, {Pairs} noise pairs "
            + $"(SD over y of the x-averaged noise in the central 160 x 70 mm, HU): SAFIRE-style {F(safire)}  ADMIRE-style {F(admire)}  {F(-100 * drop, "+0.0;-0.0;0.0")} % "
            + "(reported only: the streak claim is dropped from ADMIRE-style)");
        Assert.True(double.IsFinite(drop) && safire > 0 && admire > 0, "the streak index must be measurable for both profiles");
    }

    /// <summary>Noise-only images (<see cref="Pairs"/> per profile and strength) of <paramref name="one"/> (one noise-free row), both profiles on the same noise.</summary>
    private static Dictionary<(IrProfile, int), float[][]> NoiseImages(Setup s, Sinogram one, ReconstructionGrid grid, int[] strengths)
    {
        var stack = new Sinogram(Enumerable.Range(0, s.SubSlices).Select(i => (i - (s.SubSlices - 1) / 2.0) * SiemensStyleIr.AdmireSubSliceMm).ToArray(), one.Views, one.Channels);
        for (int k = 0; k < s.SubSlices; k++) Array.Copy(one.Values, 0, stack.Values, (long)k * one.Values.Length, one.Values.Length);
        Sinogram thinVariance = NoiseVarianceMap.FanVariance(stack, s.Quanta, Noise(SiemensStyleIr.AdmireSubSliceMm, 0), 0, Ct);
        Sinogram thickVariance = NoiseVarianceMap.FanVariance(one, s.Quanta, Noise(SliceMm, 0), 0, Ct);
        var images = strengths.SelectMany(st => new[] { (IrProfile.SafireStyle, st), (IrProfile.AdmireStyle, st) }).ToDictionary(k => k, _ => new List<float[]>());
        for (int k = 0; k < 2 * Pairs; k++)
        {
            Sinogram noisy = QuantumNoise.Apply(stack, s.Quanta, Noise(SiemensStyleIr.AdmireSubSliceMm, FirstSeed + (ulong)k), 0, Ct);
            Sinogram mean = MeanRow(noisy, one);
            foreach (int st in strengths)
            {
                images[(IrProfile.SafireStyle, st)].Add(SiemensStyleIr.ReconstructMu(mean, s.Geometry, thickVariance, grid, s.Br40, new SiemensStyleIrSettings(st), cancellationToken: Ct));
                images[(IrProfile.AdmireStyle, st)].Add(SupportGrid.ReconstructAdmireMu(noisy, s.Geometry, thinVariance, grid, s.Br40,
                    new SiemensStyleIrSettings(st, Profile: IrProfile.AdmireStyle), s.SubSlices, maxThreads: 0, cancellationToken: Ct));
            }
        }
        return images.ToDictionary(e => e.Key, e => Enumerable.Range(0, Pairs).Select(k => Nps.NoiseOnly(e.Value[2 * k], e.Value[2 * k + 1])).ToArray());
    }

    /// <summary>The rows of <paramref name="stack"/> averaged into one row shaped like <paramref name="like"/> (the 5 mm slice of the same noise).</summary>
    private static Sinogram MeanRow(Sinogram stack, Sinogram like)
    {
        var mean = new Sinogram([0.0], like.Views, like.Channels);
        int rows = stack.Values.Length / like.Values.Length;
        for (int r = 0; r < rows; r++)
            for (long i = 0; i < like.Values.Length; i++) mean.Values[i] += stack.Values[r * like.Values.Length + i] / rows;
        return mean;
    }

    /// <summary>Fan-beam line integrals of the water ellipse (semi-axes 175 and 100 mm, centred on the isocentre) along every nominal ray (one row at z = 0).</summary>
    private static Sinogram EllipseSinogram(FanBeamGeometry g, double muPerMm)
    {
        var s = new Sinogram([0.0], g.ViewsPerRotation, g.Channels);
        double ia = 1.0 / (EllipseHalfXMm * EllipseHalfXMm), ib = 1.0 / (EllipseHalfYMm * EllipseHalfYMm);
        for (int v = 0; v < g.ViewsPerRotation; v++)
            for (int c = 0; c < g.Channels; c++)
            {
                (Ray ray, _) = g.NominalRay(v, c, 0.0);
                Vec3 o = ray.Origin, d = ray.Direction;
                double a = d.X * d.X * ia + d.Y * d.Y * ib, b = 2.0 * (o.X * d.X * ia + o.Y * d.Y * ib), cc = o.X * o.X * ia + o.Y * o.Y * ib - 1.0;
                double disc = b * b - 4.0 * a * cc;
                s.Values[s.Index(0, v, c)] = disc > 0.0 ? (float)(muPerMm * Math.Sqrt(disc) / a) : 0f;
            }
        return s;
    }

    /// <summary>RMS over the noise-only images of <paramref name="pixels"/> (1/mm; the difference images have zero mean).</summary>
    private static double Rms(float[][] noise, int[] pixels)
    {
        double sum = 0.0;
        foreach (float[] im in noise)
            foreach (int p in pixels) sum += (double)im[p] * im[p];
        return Math.Sqrt(sum / (noise.Length * pixels.Length));
    }

    /// <summary>The streak index: per noise-only image, the SD over rows of the row means across the central 160 × 70 mm; RMS over the images (1/mm).</summary>
    private static double StreakIndex(float[][] noise, ReconstructionGrid grid)
    {
        int[] cols = Enumerable.Range(0, grid.Matrix).Where(c => Math.Abs(grid.X(c)) <= StreakHalfXMm).ToArray();
        int[] rows = Enumerable.Range(0, grid.Matrix).Where(r => Math.Abs(grid.Y(r)) <= StreakHalfYMm).ToArray();
        double sum = 0.0;
        foreach (float[] im in noise)
        {
            double[] means = rows.Select(r => cols.Average(c => (double)im[r * grid.Matrix + c])).ToArray();
            double m = means.Average();
            sum += means.Sum(v => (v - m) * (v - m)) / (means.Length - 1);
        }
        return Math.Sqrt(sum / noise.Length);
    }

    private static double Hypot(double x, double y) => Math.Sqrt(x * x + y * y);

    private static int[] Pixels(ReconstructionGrid grid, Func<double, double, bool> inside) =>
        Enumerable.Range(0, grid.Matrix * grid.Matrix).Where(p => inside(grid.X(p % grid.Matrix), grid.Y(p / grid.Matrix))).ToArray();
}
