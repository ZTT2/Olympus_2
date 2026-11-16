using System.Diagnostics;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Raster;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>Step 5.9i, measure 3: ADMIRE-style on 1.25 mm sub-slices (two native rows combined) against the 0.625 mm native rows.</summary>
public partial class IrEfficiencyGatePhysicsTests
{
    private const double AcrKev = 70.0, BoneX = 44.3, BoneY = -44.3, InsertRadiusMm = 12.5, BandMm = 3.0;
    private const double SspCylinderRadiusMm = 40.0, SspDiscRadiusMm = 10.0, SspContrastHu = 20.0, SspFieldMm = 100.0, SspPixelMm = 0.8;
    private const double SspBackgroundXMm = 25.0, SspBackgroundRoiMm = 8.0; // inside the cylinder, clear of the disc
    private const int SspSlices = 3;

    /// <summary>Radius of the central noise ROI the edge band is also reported against, mm (as 5.9f's).</summary>
    private const double CentralRoiMm = 15.0;

    /// <summary>Noise pairs for the edge band (its ~1,300 pixels need more realisations than the 70 mm ROI for a few-per-cent SD).</summary>
    private const int EdgeBandPairs = 4;

    private static int NativePerSub => (int)Math.Round(SiemensStyleIr.AdmireSubSliceMm / NativeRowMm);

    /// <summary>S3's κ from the table's ADMIRE-style entry (calibrated on 4 sub-slices per 5 mm slice), used by both runs.</summary>
    private static double AdmireS3Kappa(Setup s, double px) =>
        SiemensStyleIr.AdmireTableKappa(s.Br40, px, Admire(3), AdmireNoiseProbe.SubSlicesPerSlice(SliceMm), IrStrengthTable.BuiltIn);

    /// <summary>ADMIRE-style S3 on native rows of <paramref name="nativeMean"/> (one noisy realisation per seed) and on their 1.25 mm merge, the same noise; FBP of the rows' mean.</summary>
    private static (List<float[]> Native, List<float[]> Sub, List<float[]> Fbp, double NativeSeconds, double SubSeconds) RunBoth(Setup s, Sinogram nativeMean, ReconstructionGrid grid, ulong seed,
        int pairs = Pairs)
    {
        int native = (int)Math.Round(SliceMm / NativeRowMm), sub = native / NativePerSub;
        double kappa = AdmireS3Kappa(s, grid.PixelSpacingMm);
        Sinogram nativeVariance = NoiseVarianceMap.FanVariance(nativeMean, s.Quanta, Noise(NativeRowMm, 0), 0, Ct);
        Sinogram subVariance = NoiseVarianceMap.FanVariance(Merge(nativeMean, NativePerSub), s.Quanta, Noise(SiemensStyleIr.AdmireSubSliceMm, 0), 0, Ct);
        var result = (Native: new List<float[]>(), Sub: new List<float[]>(), Fbp: new List<float[]>(), NativeSeconds: 0.0, SubSeconds: 0.0);
        int pixels = grid.Matrix * grid.Matrix;
        for (int k = 0; k < 2 * pairs; k++)
        {
            Sinogram noisy = QuantumNoise.Apply(nativeMean, s.Quanta, Noise(NativeRowMm, seed + (ulong)k), 0, Ct);
            var clock = Stopwatch.StartNew();
            result.Native.Add(SupportGrid.ReconstructAdmireMu(noisy, s.Geometry, nativeVariance, grid, s.Br40, Admire(3, kappa), native, maxThreads: 0, cancellationToken: Ct));
            result.NativeSeconds += clock.Elapsed.TotalSeconds;
            clock.Restart();
            result.Sub.Add(SupportGrid.ReconstructAdmireMu(Merge(noisy, NativePerSub), s.Geometry, subVariance, grid, s.Br40, Admire(3, kappa), sub, maxThreads: 0, cancellationToken: Ct));
            result.SubSeconds += clock.Elapsed.TotalSeconds;
            result.Fbp.Add(MeanOfSlices(Fbp.ReconstructMu(noisy, s.Geometry, s.Br40, grid, cancellationToken: Ct), pixels));
        }
        return result;
    }

    [Fact(Explicit = true)]
    public void Sub_slices_keep_the_s3_ratio_edge_band_noise_and_slice_profile_of_native_rows()
    {
        Setup s = Shared.Value;
        int native = (int)Math.Round(SliceMm / NativeRowMm);
        var failures = new List<string>();

        const double px = 0.8;
        ReconstructionGrid grid = GridFor(FieldMm, px);
        var water = RunBoth(s, Stack(s.Cylinder, native, NativeRowMm), grid, FirstSeed + 100);
        double fbpSd = NoiseSd(water.Fbp, grid, 0, 0, RoiRadiusMm);
        double rNative = NoiseSd(water.Native, grid, 0, 0, RoiRadiusMm) / fbpSd, rSub = NoiseSd(water.Sub, grid, 0, 0, RoiRadiusMm) / fbpSd;
        Report($"5.9i sub-slices, ADMIRE-style Br40 S3 (kappa {F(AdmireS3Kappa(s, px), "0.0000")}), water cylinder {MAs} mAs, {px} mm, {2 * Pairs} realisations: noise ratio "
            + $"native {native} x {NativeRowMm} mm {F(rNative, "0.0000")}, {native / NativePerSub} x {SiemensStyleIr.AdmireSubSliceMm} mm {F(rSub, "0.0000")}, difference {F(rSub - rNative, "+0.0000;-0.0000;0.0000")}; "
            + $"time native {F(water.NativeSeconds, "0.0")} s, sub-slices {F(water.SubSeconds, "0.0")} s (x{F(water.NativeSeconds / water.SubSeconds, "0.00")})");
        if (!(Math.Abs(rSub - rNative) <= SubSliceRatioGate)) failures.Add($"S3 ratio {F(rSub - rNative, "+0.0000;-0.0000;0.0000")}");

        const double acrPx = 0.45;
        ReconstructionGrid acrGrid = GridFor(FieldMm, acrPx);
        var projector = new AnalyticProjector(CompiledPhantom.Compile(BuiltInDefinitions.Phantoms.Get("acr-ct-464@1"), PhantomPlacement.Default),
            PhantomMaterialLibrary.BuiltIn, s.Geometry, ProjectorSpectrum.Monoenergetic(AcrKev, s.Geometry.Channels), new ProjectorOptions { DetectorSubRays = 3, FocalSpotSubRays = 3 });
        var acr = RunBoth(s, Stack(projector.Project([0.0], Ct), native, NativeRowMm), acrGrid, FirstSeed + 200, EdgeBandPairs);
        double bandNative = NoiseSd(acr.Native, acrGrid, BoneX, BoneY, InsertRadiusMm + BandMm, InsertRadiusMm);
        double bandSub = NoiseSd(acr.Sub, acrGrid, BoneX, BoneY, InsertRadiusMm + BandMm, InsertRadiusMm);
        double centreNative = NoiseSd(acr.Native, acrGrid, 0, 0, CentralRoiMm), centreSub = NoiseSd(acr.Sub, acrGrid, 0, 0, CentralRoiMm);
        // Lead's gate definition: the edge metric is 5.9f's, edge-band SD over central SD; the absolute noise level is gated by the S3 ratio above.
        double edgeChange = bandSub / centreSub / (bandNative / centreNative) - 1;
        Report($"5.9i sub-slices, ACR 464 module 1, {acrPx} mm, {2 * EdgeBandPairs} realisations: edge-band SD (3 mm outside the bone insert) over central 15 mm SD native "
            + $"{F(bandNative / centreNative, "0.0000")}, sub-slices {F(bandSub / centreSub, "0.0000")}, {F(100 * edgeChange, "+0.0;-0.0;0.0")} % (gate +-3 %); absolute edge-band SD "
            + $"{F(100 * (bandSub / bandNative - 1), "+0.0;-0.0;0.0")} %, central SD {F(100 * (centreSub / centreNative - 1), "+0.0;-0.0;0.0")} % (reported); time native {F(acr.NativeSeconds, "0.0")} s, sub-slices {F(acr.SubSeconds, "0.0")} s");
        if (!(Math.Abs(edgeChange) <= EdgeBandGate)) failures.Add($"edge band over central {F(100 * edgeChange, "+0.0;-0.0;0.0")} %");

        double fwhmNative = SliceProfileFwhm(s, subSlices: false), fwhmSub = SliceProfileFwhm(s, subSlices: true);
        Report($"5.9i sub-slices, slice profile of the {SliceMm} mm slice ({SspContrastHu} HU disc in one native row, noise-free, sigma from {MAs} mAs, {SspPixelMm} mm): "
            + $"FWHM native {F(fwhmNative, "0.000")} mm, sub-slices {F(fwhmSub, "0.000")} mm, difference {F(fwhmSub - fwhmNative, "+0.000;-0.000;0.000")} mm");
        if (!(Math.Abs(fwhmSub - fwhmNative) <= FwhmGateMm)) failures.Add($"FWHM {F(fwhmSub - fwhmNative, "+0.000;-0.000;0.000")} mm");
        Assert.True(failures.Count == 0, "the 1.25 mm sub-slices miss their gate: " + string.Join(", ", failures));
    }

    /// <summary>
    /// The FWHM (mm) of the middle of <see cref="SspSlices"/> 5 mm slices' response to a +20 HU disc present in one native row, the row
    /// stepped across the slice's lower edge (the profile is symmetric): ADMIRE-style S3 on native rows or on 1.25 mm sub-slices.
    /// </summary>
    private static double SliceProfileFwhm(Setup s, bool subSlices)
    {
        int perSlice = (int)Math.Round(SliceMm / NativeRowMm), rows = SspSlices * perSlice, first = perSlice;
        double mu = s.MuWaterPerMm;
        Sinogram cylinder = FanSinogram(s.Geometry, new Disc(0, 0, SspCylinderRadiusMm, mu));
        Sinogram disc = FanSinogram(s.Geometry, new Disc(0, 0, SspDiscRadiusMm, mu * SspContrastHu / 1000.0));
        var grid = GridFor(SspFieldMm, SspPixelMm);
        double kappa = AdmireS3Kappa(s, SspPixelMm);
        double Z(int k) => (k - (rows - 1) / 2.0) * NativeRowMm;
        var response = new List<(double Z, double Hu)>();
        for (int k = first - perSlice / 2; k <= first + perSlice / 2 - 1; k++) // up to the slice's centre row (the plateau)
        {
            Sinogram stack = Stack(cylinder, rows, NativeRowMm);
            for (long i = 0; i < disc.Values.Length; i++) stack.Values[(long)k * disc.Values.Length + i] += disc.Values[i];
            Sinogram data = subSlices ? Merge(stack, NativePerSub) : stack;
            double rowMm = subSlices ? SiemensStyleIr.AdmireSubSliceMm : NativeRowMm;
            Sinogram variance = NoiseVarianceMap.FanVariance(data, s.Quanta, Noise(rowMm, 0), 0, Ct);
            float[] image = SupportGrid.ReconstructAdmireMu(data, s.Geometry, variance, grid, s.Br40, Admire(3, kappa), subSlices ? perSlice / NativePerSub : perSlice,
                maxThreads: 0, cancellationToken: Ct);
            double hu = (RoiMean(image, grid, 0, 0, SspDiscRadiusMm * 0.6, slice: 1) - RoiMean(image, grid, SspBackgroundXMm, 0, SspBackgroundRoiMm, slice: 1)) * 1000.0 / mu;
            response.Add((Z(k), hu));
        }
        double plateau = response[^1].Hu, half = plateau / 2.0;
        for (int i = 1; i < response.Count; i++)
            if (response[i].Hu >= half && response[i - 1].Hu < half)
            {
                double zEdge = response[i - 1].Z + (half - response[i - 1].Hu) / (response[i].Hu - response[i - 1].Hu) * (response[i].Z - response[i - 1].Z);
                Report($"  {(subSlices ? "sub-slices" : "native")}: response HU by row z (mm): {string.Join("  ", response.Select(r => $"{F(r.Z, "0.000")}:{F(r.Hu, "0.000")}"))}");
                return 2.0 * Math.Abs(zEdge);
            }
        throw new InvalidOperationException("The slice profile never crosses half its plateau.");
    }
}
