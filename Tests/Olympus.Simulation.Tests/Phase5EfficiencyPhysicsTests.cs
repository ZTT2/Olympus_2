using System.Diagnostics;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Pipeline;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.6 efficiency measures (explicit; plan §2.4 table): each measure's accuracy gate and its measured saving on the Realistic
/// settings (ACR, generic-ct-64@1, CPU). Appends to the Phase 5 report (%TEMP%/olympus-phase5-report.txt).
/// </summary>
public partial class Phase5ValidationPhysicsTests
{
    private const double QuadratureGateHu = 0.5, SprGate = 0.03, ScatterErrorGateHu = 1.0, CorrelatedPlanGate = 1.2;

    private static AntiScatterGrid UnitGrid(FanBeamGeometry g) => AntiScatterGrid.GenericCt(g.SourceToDetectorMm * g.ChannelPitchRad);

    private static double Seconds(Action a)
    {
        var sw = Stopwatch.StartNew();
        a();
        return sw.Elapsed.TotalSeconds;
    }

    /// <summary>
    /// Spectral quadrature in Realistic: the ACR module-1 inserts of the noise-free, scatter-free Realistic reconstruction (512², 1000
    /// views, 5 × 5 sub-rays, water and bone BHC) with the quadrature nodes and with the 1 keV sum agree within 0.5 HU at 80, 120 and
    /// 140 kV; the saving is the primary projector's time for one slice at 120 kV. A monoenergetic projection (one exponential per
    /// sub-ray) of the same slice bounds what the two-material basis lookup could still save over the quadrature (it replaces the
    /// node sum by one table lookup and keeps the tracing).
    /// </summary>
    [Fact(Explicit = true)]
    public void Spectral_quadrature_in_realistic_meets_its_gate_and_the_basis_lookup_bound_is_measured()
    {
        var failures = new List<string>();
        Log("== 5.6 spectral quadrature (Realistic, noise-free, scatter off, slice z = 0) ==");
        foreach (double kv in new[] { 80.0, 120.0, 140.0 })
        {
            Dictionary<string, double> full = InsertMeans(Run(Request(kv, [0.0], ReferenceRecipe with { UseSpectralQuadrature = false })), 0);
            Dictionary<string, double> quad = InsertMeans(Run(Request(kv, [0.0], ReferenceRecipe with { UseSpectralQuadrature = true })), 0);
            double worst = full.Max(p => Math.Abs(quad[p.Key] - p.Value));
            Log($"  {F(kv, "F0")} kV: quadrature - 1 keV {string.Join(", ", full.Select(p => $"{p.Key} {F(quad[p.Key] - p.Value, "+0.00;-0.00")}"))} HU; worst {F(worst, "F2")} (gate {F(QuadratureGateHu, "F1")}) {(worst <= QuadratureGateHu ? "PASS" : "FAIL")}");
            if (worst > QuadratureGateHu) failures.Add($"quadrature {F(kv, "F0")} kV worst {F(worst, "F2")} HU");
        }
        CtBeam beam = CtBeam.ForUnit(CtTestHelpers.Unit, 120, "body");
        FanBeamGeometry g = FanBeamGeometry.FromUnit(CtTestHelpers.Unit);
        ProjectorSpectrum detected = DetectorQuanta.DetectedSpectrum(beam, EnergyIntegratingDetector.GenericGos, UnitGrid(g));
        ProjectorSpectrum reduced = SpectralQuadrature.Reduce(detected);
        CompiledPhantom acr = CompiledPhantom.Compile(Acr, PhantomPlacement.Default);
        var options = new ProjectorOptions { DetectorSubRays = 5, FocalSpotSubRays = 5 };
        double Time(ProjectorSpectrum s) => Seconds(() => new AnalyticProjector(acr, PhantomMaterialLibrary.BuiltIn, g, s, options).Project([0.0], TestContext.Current.CancellationToken));
        double tFull = Time(detected), tQuad = Time(reduced), tMono = Time(ProjectorSpectrum.Monoenergetic(60.0, g.Channels));
        Log($"  primary of one slice, 120 kV: 1 keV ({detected.MaxEnergiesPerChannel} energies) {F(tFull, "F1")} s, quadrature ({reduced.MaxEnergiesPerChannel} nodes) {F(tQuad, "F1")} s "
            + $"(saving {F(100 * (1 - tQuad / tFull), "F0")} %), monoenergetic {F(tMono, "F1")} s -> a basis lookup could save at most {F(100 * (1 - tMono / tQuad), "F0")} % of the quadrature primary");
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    /// <summary>
    /// Two-material basis lookup: the ACR module-1 inserts of the noise-free, scatter-free Realistic reconstruction with the lookup and
    /// with the exact (quadrature) sum agree within 1 HU at 80, 120 and 140 kV; a K-edge material falls back automatically (tungsten
    /// carbide, and iodinated water standing in for the module-2 rods); the saving is the primary projector's time for one slice at
    /// 120 kV, table build included.
    /// </summary>
    [Fact(Explicit = true)]
    public void Basis_lookup_meets_its_gate_and_falls_back_for_k_edges()
    {
        var failures = new List<string>();
        Log("== 5.6 two-material basis lookup (Realistic, noise-free, scatter off, slice z = 0) ==");
        foreach (double kv in new[] { 80.0, 120.0, 140.0 })
        {
            Dictionary<string, double> exact = InsertMeans(Run(Request(kv, [0.0], ReferenceRecipe with { UseBasisLookup = false })), 0);
            Dictionary<string, double> lut = InsertMeans(Run(Request(kv, [0.0], ReferenceRecipe with { UseBasisLookup = true })), 0);
            double worst = exact.Max(p => Math.Abs(lut[p.Key] - p.Value));
            Log($"  {F(kv, "F0")} kV: lookup - exact {string.Join(", ", exact.Select(p => $"{p.Key} {F(lut[p.Key] - p.Value, "+0.00;-0.00")}"))} HU; worst {F(worst, "F2")} (gate 1) {(worst <= 1.0 ? "PASS" : "FAIL")}");
            if (worst > 1.0) failures.Add($"basis lookup {F(kv, "F0")} kV worst {F(worst, "F2")} HU");
        }
        CtBeam beam = CtBeam.ForUnit(CtTestHelpers.Unit, 120, "body");
        FanBeamGeometry g = FanBeamGeometry.FromUnit(CtTestHelpers.Unit);
        ProjectorSpectrum reduced = SpectralQuadrature.Reduce(DetectorQuanta.DetectedSpectrum(beam, EnergyIntegratingDetector.GenericGos, UnitGrid(g)));
        PhantomMaterial rod = CtPhantomMaterials.AcrModule2Rod;
        var iodine = new PhantomMaterialLibrary([new PhantomMaterial(rod.Key, "Iodinated water", "2 % iodine by mass",
            new Dictionary<int, double> { [1] = 0.98 * 0.111894, [8] = 0.98 * 0.888106, [53] = 0.02 }, Olympus.Simulation.Reference.SourceId.Stoichiometry,
            new Sourced<double>(1.02, Olympus.Simulation.Reference.SourceId.AssumedStartingValue))]);
        CompiledPhantom acr = CompiledPhantom.Compile(Acr, PhantomPlacement.Default);
        AnalyticProjector? withLut = null;
        double Time(bool lut) => Seconds(() =>
        {
            var p = new AnalyticProjector(acr, PhantomMaterialLibrary.BuiltIn, g, reduced, new ProjectorOptions { DetectorSubRays = 5, FocalSpotSubRays = 5, UseBasisLookup = lut });
            p.Project([0.0], TestContext.Current.CancellationToken);
            if (lut) withLut = p;
        });
        double tExact = Time(false), tLut = Time(true);
        var fits = new AnalyticProjector(acr, iodine, g, reduced, new ProjectorOptions { DetectorSubRays = 1, FocalSpotSubRays = 1, UseBasisLookup = true }).BasisFit;
        Log($"  basis fits (water mm, bone mm per mm; * = exact sum): {string.Join(", ", fits.Select(f => $"{f.MaterialKey}{(f.MaterialKey == rod.Key ? " (iodinated)" : "")} {F(f.Water, "F3")}/{F(f.Bone, "F3")}{(f.Exact ? "*" : "")}"))}");
        Log($"  primary of one slice, 120 kV, quadrature: exact sum {F(tExact, "F2")} s, basis lookup {F(tLut, "F2")} s incl. the table (saving {F(100 * (1 - tLut / tExact), "F0")} %)");
        foreach ((string key, bool exactExpected) in new[] { (CtPhantomMaterials.TungstenCarbide.Key, true), (rod.Key, true), (CtPhantomMaterials.SolidWater.Key, false), (CtPhantomMaterials.BoneMimic.Key, false) })
            if (fits.Single(f => f.MaterialKey == key).Exact != exactExpected) failures.Add($"{key} fallback {(exactExpected ? "missing" : "unexpected")}");
        Assert.NotNull(withLut);
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    /// <summary>
    /// One noise-free sinogram per z-invariant module: the primary of the reference job's 32 slices (120 kV, quadrature, 5 × 5 sub-rays,
    /// 1000 views) cast row by row against casting only the distinct cross-sections (<see cref="ZInvariantRows"/>); the gate (bit-identical
    /// rows) is <see cref="ZInvariantRowsTests"/>.
    /// </summary>
    [Fact(Explicit = true)]
    public void Z_invariant_rows_save_primary_time()
    {
        double[] slices = Enumerable.Range(0, 32).Select(i => -17.5 + 5.0 * i).ToArray();
        int[] rep = ZInvariantRows.Representatives(Acr, PhantomPlacement.Default, slices);
        double[] distinct = rep.Distinct().Select(i => slices[i]).ToArray();
        CtBeam beam = CtBeam.ForUnit(CtTestHelpers.Unit, 120, "body");
        FanBeamGeometry g = FanBeamGeometry.FromUnit(CtTestHelpers.Unit);
        ProjectorSpectrum reduced = SpectralQuadrature.Reduce(DetectorQuanta.DetectedSpectrum(beam, EnergyIntegratingDetector.GenericGos, UnitGrid(g)));
        var projector = new AnalyticProjector(CompiledPhantom.Compile(Acr, PhantomPlacement.Default), PhantomMaterialLibrary.BuiltIn, g, reduced,
            new ProjectorOptions { DetectorSubRays = 5, FocalSpotSubRays = 5 });
        double tAll = Seconds(() => projector.Project(slices, TestContext.Current.CancellationToken));
        double tDistinct = Seconds(() => projector.Project(distinct, TestContext.Current.CancellationToken));
        Log("== 5.6 one sinogram per z-invariant cross-section (reference job slices, 120 kV, quadrature) ==");
        Log($"  {distinct.Length} distinct cross-sections of {slices.Length} slices ({string.Join(", ", distinct.Select(z => F(z)))} mm); primary every row {F(tAll, "F1")} s, distinct rows only {F(tDistinct, "F1")} s (saving {F(100 * (1 - tDistinct / tAll), "F0")} %)");
        Assert.True(distinct.Length < slices.Length);
    }

    /// <summary>
    /// Coarse transport grid: the Monte Carlo scatter-to-primary ratio of the ACR module 1 (field centred at z = 0, 4 views, 1 M
    /// histories each, same seed) on the pipeline's 2 mm grid agrees with a 1 mm grid within 3 % over the rays within 80 mm of the
    /// isocentre; the saving is the grid build plus transport time.
    /// </summary>
    [Fact(Explicit = true)]
    public void Coarse_transport_grid_spr_is_within_3_percent_of_a_fine_grid()
    {
        CtUnitParameters ct = CtTestHelpers.Unit.Ct!;
        FanBeamGeometry g = FanBeamGeometry.FromUnit(CtTestHelpers.Unit);
        CtBeam beam = CtBeam.ForUnit(CtTestHelpers.Unit, 120, "body");
        CompiledPhantom acr = CompiledPhantom.Compile(Acr, PhantomPlacement.Default);
        var o = new CtScatterOptions { SparseViews = 4, MinHistoriesPerView = 1_000_000, MaxHistoriesPerView = 1_000_000, FixedSigmaBins = 1.0 };
        ScatterResponse response = e => e >= 1.0 ? EnergyIntegratingDetector.GenericGos.Response(e).FirstMomentKeV : 0.0;
        AntiScatterGrid grid = UnitGrid(g);
        var results = new Dictionary<double, (CtScatterResult R, double Seconds)>();
        foreach (double voxel in new[] { 2.0, 1.0 })
        {
            CtScatterResult? r = null;
            double t = Seconds(() =>
            {
                TransportGrid tg = TransportGrid.FromPhantom(acr, PhantomMaterialLibrary.BuiltIn, voxel, 0, TestContext.Current.CancellationToken);
                r = CtScatterSimulation.Run(tg, g, ct.Detector.Rows, ct.Detector.RowWidthAtIsocentreMm, beam.AtFanAngle, response, 7, o,
                    det => GridAcceptance.For(det, grid), cancellationToken: TestContext.Current.CancellationToken);
            });
            results[voxel] = (r!, t);
        }
        CtScatterResult coarse = results[2.0].R, fine = results[1.0].R;
        var central = Enumerable.Range(0, coarse.Bins1 * coarse.Bins2).Where(b =>
        {
            int c = b % coarse.Bins1;
            double gamma = (g.ChannelAngleRad(c * o.ChannelsPerBin) + g.ChannelAngleRad(c * o.ChannelsPerBin + o.ChannelsPerBin - 1)) / 2;
            return Math.Abs(g.SourceToIsocentreMm * Math.Sin(gamma)) <= 80.0;
        }).ToArray();
        double worst = 0;
        for (int v = 0; v < coarse.Views; v++)
        {
            double[] a = coarse.ScatterToPrimary(v), b = fine.ScatterToPrimary(v);
            worst = Math.Max(worst, Math.Abs(central.Average(i => a[i]) / central.Average(i => b[i]) - 1));
        }
        Log($"== 5.6 coarse transport grid (ACR z = 0, 120 kV, 4 views x 1 M histories, same seed) ==");
        Log($"  mean central SPR 2 mm vs 1 mm: worst view {F(100 * worst, "F2")} % (gate 3 %) {(worst <= SprGate ? "PASS" : "FAIL")}; time 2 mm {F(results[2.0].Seconds, "F1")} s, 1 mm {F(results[1.0].Seconds, "F1")} s (saving {F(100 * (1 - results[2.0].Seconds / results[1.0].Seconds), "F0")} %)");
        // lazy rasterisation: the transport grid is the only raster of an analytic phantom; its build time per rotation
        double raster = Seconds(() => TransportGrid.FromPhantom(acr, PhantomMaterialLibrary.BuiltIn, CtAcquisitionPipeline.ScatterVoxelMm, 0, TestContext.Current.CancellationToken));
        Log($"  lazy rasterisation: the 2 mm transport grid of the whole ACR builds in {F(raster, "F2")} s per rotation (the primary traces the solids, no raster)");
        Assert.True(worst <= SprGate, $"SPR differs by {F(100 * worst, "F2")} %");
    }
}
