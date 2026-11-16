using System.Diagnostics;
using System.Globalization;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Pipeline;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.9e2 (explicit, physics tier): the ADMIRE-style engine on a field smaller than the object. A 350 × 200 mm water ellipse
/// (closed-form chords, noise-free, σ from 200 mAs counts at 1.25 mm, four sub-slices into 5 mm), 120 kV, Br40, 0.8 mm pixels, S3, on
/// <c>generic-ct-64@1</c>'s Realistic geometry: in a 250 mm field (the engine's support grid covers the ellipse and is cropped back) the
/// central ROI (r = 20 mm) lies within 1 HU of a run on a 360 mm field that holds the whole ellipse. The same field without the support
/// grid is reported (not asserted). Every number goes to the test output and to %TEMP%/olympus-admire-style-report.txt.
/// </summary>
public class SupportGridPhysicsTests
{
    private const double Kv = 120, MAs = 200, SliceMm = 5, PixelMm = 0.8, SemiXMm = 175, SemiYMm = 100, FieldMm = 250, FullFieldMm = 360;
    private const double RoiMm = 20, ToleranceHu = 1.0;
    private static readonly string ReportPath = Path.Combine(Path.GetTempPath(), "olympus-admire-style-report.txt");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static void Report(string line)
    {
        TestContext.Current.TestOutputHelper?.WriteLine(line);
        File.AppendAllText(ReportPath, line + Environment.NewLine);
    }

    private static string F(double v, string format = "0.00") => v.ToString(format, CultureInfo.InvariantCulture);

    /// <summary>Chord (mm) of the line through <paramref name="o"/> along unit <paramref name="d"/> with the centred ellipse of semi-axes a (x) and b (y).</summary>
    private static double EllipseChord(Vec3 o, Vec3 d, double a, double b)
    {
        double qa = d.X * d.X / (a * a) + d.Y * d.Y / (b * b), qb = 2.0 * (o.X * d.X / (a * a) + o.Y * d.Y / (b * b));
        double qc = o.X * o.X / (a * a) + o.Y * o.Y / (b * b) - 1.0, disc = qb * qb - 4.0 * qa * qc;
        return disc > 0.0 ? Math.Sqrt(disc) / qa : 0.0;
    }

    private static ReconstructionGrid Grid(double fieldMm) => new((int)Math.Ceiling(fieldMm / PixelMm / 2.0) * 2, PixelMm);

    [Fact(Explicit = true)]
    public void A_350_mm_ellipse_in_a_250_mm_field_matches_a_full_field_run_within_1_hu_at_the_centre()
    {
        SimulationRecipe recipe = SimulationRecipe.Realistic;
        FanBeamGeometry g = UnitGeometry(recipe.Views);
        KernelCalibration br40 = KernelCalibrator.Calibrate(SiemensStyleKernel.Parse("Br40"), SystemMtf.For(g, recipe.DetectorSubRays, recipe.FocalSpotSubRays), cancellationToken: Ct);
        double mu = CtNumberReference.EffectiveMuPerCm(BuiltInMaterials.Water, CtNumberReference.Spectrum(Kv)) / FbpKernel.MmPerCm, huPerMu = 1000.0 / mu;
        int subSlices = AdmireNoiseProbe.SubSlicesPerSlice(SliceMm);
        var fan = new Sinogram(Enumerable.Range(0, subSlices).Select(i => i * SiemensStyleIr.AdmireSubSliceMm).ToArray(), g.ViewsPerRotation, g.Channels);
        for (int v = 0; v < g.ViewsPerRotation; v++)
            for (int c = 0; c < g.Channels; c++)
            {
                (Ray ray, _) = g.NominalRay(v, c, 0.0);
                float p = (float)(mu * EllipseChord(ray.Origin, ray.Direction, SemiXMm, SemiYMm));
                for (int s = 0; s < subSlices; s++) fan.Values[fan.Index(s, v, c)] = p;
            }
        DetectorQuanta quanta = DetectorQuanta.Build(CtBeam.ForUnit(Unit, Kv), g, EnergyIntegratingDetector.GenericGos, AntiScatterGrid.GenericCt(1.0));
        var noise = new NoiseSettings(MAs, SiemensStyleIr.AdmireSubSliceMm, 1, EnergyIntegratingDetector.GenericGos.ElectronicNoiseSigmaCounts);
        Sinogram variance = NoiseVarianceMap.FanVariance(fan, quanta, noise, 0, Ct);
        var settings = new SiemensStyleIrSettings(3, Profile: IrProfile.AdmireStyle);
        ReconstructionGrid field = Grid(FieldMm), full = Grid(FullFieldMm);

        double Centre(float[] image, ReconstructionGrid grid) => RoiMean(image, grid, 0.0, 0.0, RoiMm) * huPerMu - 1000.0;
        var clock = Stopwatch.StartNew();
        double supported = Centre(SupportGrid.ReconstructAdmireMu(fan, g, variance, field, br40, settings, subSlices, cancellationToken: Ct), field);
        double tSupported = clock.Elapsed.TotalSeconds;
        clock.Restart();
        double whole = Centre(SupportGrid.ReconstructAdmireMu(fan, g, variance, full, br40, settings, subSlices, cancellationToken: Ct), full);
        double tWhole = clock.Elapsed.TotalSeconds;
        ParallelSinogram data = FanToParallelRebinning.Rebin(fan, g, 0, Ct);
        float[] truncatedVariance = SiemensStyleIr.NoiseVariance(variance, g, br40, field, 0, Ct);
        float[] weights = SiemensStyleIr.AdmireRayWeights(data, FanToParallelRebinning.Rebin(variance, g, 0, Ct));
        double truncated = Centre(SiemensStyleIr.ReconstructAdmireMu(data, truncatedVariance, weights, field, br40, settings, subSlices, cancellationToken: Ct), field);
        double fbp = Centre(Fbp.ReconstructMu(fan, g, br40, field, cancellationToken: Ct), field);
        ReconstructionGrid support = SupportGrid.For(data, field);
        Report($"5.9e2 support grid: {2 * SemiXMm:0} x {2 * SemiYMm:0} mm water ellipse, Br40 S3 ADMIRE-style, {PixelMm} mm, central ROI r {RoiMm} mm (HU vs 0): "
            + $"{FieldMm:0} mm field with the support grid ({support.Matrix}^2 for {field.Matrix}^2) {F(supported)} in {F(tSupported, "0.0")} s; {FullFieldMm:0} mm field {F(whole)} in {F(tWhole, "0.0")} s; "
            + $"difference {F(supported - whole, "+0.00;-0.00")} HU; {FieldMm:0} mm field without the support grid {F(truncated)}; FBP {F(fbp)}");
        Assert.InRange(supported - whole, -ToleranceHu, ToleranceHu);
    }
}
