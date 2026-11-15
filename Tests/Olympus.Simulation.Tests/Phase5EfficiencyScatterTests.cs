using System.Diagnostics;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Pipeline;
using Olympus.Simulation.Raster;
using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Tests;

/// <summary>Step 5.6 scatter efficiency measures (explicit): sparse views on the coarse detector, and correlated sampling for A/B.</summary>
public partial class Phase5ValidationPhysicsTests
{
    /// <summary>Runs <paramref name="r"/> on the shared pipeline and returns the volume and each stage's wall time (s).</summary>
    private static (CtImageVolume Volume, Dictionary<string, double> Seconds) Timed(CtAcquisitionRequest r)
    {
        var stages = new Dictionary<string, double>();
        var sw = Stopwatch.StartNew();
        string current = "";
        double last = 0;
        var progress = new CtTestHelpers.SyncProgress<PipelineProgress>(p =>
        {
            if (p.Stage == current) return;
            if (current.Length > 0) stages[current] = stages.GetValueOrDefault(current) + sw.Elapsed.TotalSeconds - last;
            current = p.Stage;
            last = sw.Elapsed.TotalSeconds;
        });
        CtImageVolume v = Shared.Run(r, progress, TestContext.Current.CancellationToken).Volume;
        stages[current] = stages.GetValueOrDefault(current) + sw.Elapsed.TotalSeconds - last;
        return (v, stages);
    }

    /// <summary>
    /// Scatter on the coarse detector (8 × 4 channels × rows per bin) at 36 sparse views, interpolated: the scatter-induced error
    /// (Realistic noise-free with the correction off, minus the scatter-free reference) of the module-1 inserts and the centre ROI at
    /// 120 kV is within 1 HU of a dense run (72 views, 4 × 2 bins), both at 4 M histories per view so the Monte Carlo noise does not
    /// mask the binning; the saving is the scatter stage's time. The Realistic run itself (the stopping rule from
    /// <see cref="SimulationRecipe.RealisticMinHistoriesPerView"/>; it watches only the central ROI) is logged against the dense run too.
    /// </summary>
    [Fact(Explicit = true)]
    public void Sparse_coarse_scatter_error_is_within_1_hu_of_a_dense_run()
    {
        const long denseHistories = 4_000_000;
        SimulationRecipe noCorrection = SimulationRecipe.Realistic with { QuantumNoise = false, ScatterCorrection = new ScatterCorrectionOptions { Enabled = false } };
        SimulationRecipe With(int views, int channelsPerBin, int rowsPerBin) => noCorrection with
        {
            ScatterOptions = new CtScatterOptions
            {
                SparseViews = views, ChannelsPerBin = channelsPerBin, RowsPerBin = rowsPerBin, MinHistoriesPerView = denseHistories, MaxHistoriesPerView = denseHistories,
            },
        };
        CtImageVolume reference = Run(Request(120, [0.0], ReferenceRecipe));
        Dictionary<string, double> r = InsertMeans(reference, 0);
        r["centre"] = Roi(reference, 0, 0, 0, 20).Mean;
        var runs = new List<(string Name, Dictionary<string, double> Error, double Seconds)>();
        foreach ((string name, SimulationRecipe recipe, ulong seed) in new[]
        {
            ("Realistic (36 views, 8x4 bins, stopping rule from its floor)", noCorrection, 1UL), ("sparse 36 views, 8x4 bins, seed 2", With(36, 8, 4), 2UL),
            ("sparse 36 views, 8x4 bins", With(36, 8, 4), 1UL), ("dense 72 views, 4x2 bins", With(72, 4, 2), 1UL),
        })
        {
            (CtImageVolume v, Dictionary<string, double> t) = Timed(Request(120, [0.0], recipe, seed: seed));
            Dictionary<string, double> m = InsertMeans(v, 0);
            m["centre"] = Roi(v, 0, 0, 0, 20).Mean;
            runs.Add((name, r.Keys.ToDictionary(k => k, k => m[k] - r[k]), t.GetValueOrDefault("scatter")));
        }
        Log("== 5.6 coarse detector + sparse views (120 kV, z = 0, noise off, correction off; scatter-induced error vs the scatter-free reference) ==");
        foreach (var x in runs)
            Log($"  {x.Name}: {string.Join(", ", x.Error.Select(p => $"{p.Key} {F(p.Value, "+0.0;-0.0")}"))} HU; scatter stage {F(x.Seconds, "F1")} s");
        Dictionary<string, double> realistic = runs[0].Error, sparse = runs[2].Error, dense = runs[^1].Error;
        double worst = r.Keys.Max(k => Math.Abs(sparse[k] - dense[k])), worstRealistic = r.Keys.Max(k => Math.Abs(realistic[k] - dense[k]));
        Log($"  sparse - dense (same histories per view): worst {F(worst, "F2")} HU (gate 1) {(worst <= ScatterErrorGateHu ? "PASS" : "FAIL")}; saving {F(100 * (1 - runs[2].Seconds / runs[^1].Seconds), "F0")} % of the scatter stage; "
            + $"Realistic (its floor and sigma) - dense: worst {F(worstRealistic, "F2")} HU; Monte Carlo noise, sparse seed 1 - seed 2: worst {F(r.Keys.Max(k => Math.Abs(sparse[k] - runs[1].Error[k])), "F2")} HU");
        Assert.True(worst <= ScatterErrorGateHu, $"scatter error differs by {F(worst, "F2")} HU");
    }

    /// <summary>
    /// Correlated sampling for A/B: A = the ACR at z = 0, B = the same with the bone mimic 10 % denser (a material A/B); with the same seed
    /// A and B draw the same Philox streams (keyed by seed, view and batch, one substream per history, so a history that takes more
    /// draws in B does not shift the ones after it; with one stream per batch the ratio was 2.05, uncorrelated). The noise SD of the coarse scatter difference A − B (rays
    /// within 80 mm, 8 views; from two replicates, SD(D₁ − D₂)/√2) with correlated streams at N histories per view is at most 1.2 × that
    /// of independent streams at 4N (plan: "A − B readable with 4–10× fewer histories").
    /// </summary>
    [Fact(Explicit = true)]
    public void Correlated_sampling_reads_a_minus_b_with_4_times_fewer_histories()
    {
        const long n = 250_000;
        CtUnitParameters ct = CtTestHelpers.Unit.Ct!;
        FanBeamGeometry g = FanBeamGeometry.FromUnit(CtTestHelpers.Unit);
        CtBeam beam = CtBeam.ForUnit(CtTestHelpers.Unit, 120, "body");
        CompiledPhantom acr = CompiledPhantom.Compile(Acr, PhantomPlacement.Default);
        PhantomMaterial bone = CtPhantomMaterials.BoneMimic;
        var denser = new PhantomMaterialLibrary([new PhantomMaterial(bone.Key, bone.DisplayName, bone.VariantName, bone.MassFractions, bone.CompositionSource,
            new Sourced<double>(1.1 * bone.DensityGPerCm3.Value, SourceId.UserEntered))]);
        TransportGrid a = TransportGrid.FromPhantom(acr, PhantomMaterialLibrary.BuiltIn, CtAcquisitionPipeline.ScatterVoxelMm, 0, TestContext.Current.CancellationToken);
        TransportGrid b = TransportGrid.FromPhantom(acr, denser, CtAcquisitionPipeline.ScatterVoxelMm, 0, TestContext.Current.CancellationToken);
        ScatterResponse response = e => e >= 1.0 ? EnergyIntegratingDetector.GenericGos.Response(e).FirstMomentKeV : 0.0;
        AntiScatterGrid grid = UnitGrid(g);
        CtScatterResult Mc(TransportGrid t, ulong seed, long histories) => CtScatterSimulation.Run(t, g, ct.Detector.Rows, ct.Detector.RowWidthAtIsocentreMm,
            beam.AtFanAngle, response, seed, new CtScatterOptions { SparseViews = 8, MinHistoriesPerView = histories, MaxHistoriesPerView = histories, FixedSigmaBins = 1.0 },
            det => GridAcceptance.For(det, grid), cancellationToken: TestContext.Current.CancellationToken);
        var sw = Stopwatch.StartNew();
        CtScatterResult a1 = Mc(a, 11, n), b1 = Mc(b, 11, n), a2 = Mc(a, 12, n), b2 = Mc(b, 12, n);
        double tCorrelated = sw.Elapsed.TotalSeconds;
        sw.Restart();
        CtScatterResult a3 = Mc(a, 13, 4 * n), b3 = Mc(b, 14, 4 * n), a4 = Mc(a, 15, 4 * n), b4 = Mc(b, 16, 4 * n);
        double tDense = sw.Elapsed.TotalSeconds;
        int[] central = Enumerable.Range(0, a1.Bins1 * a1.Bins2).Where(i =>
        {
            int c = i % a1.Bins1;
            double gamma = (g.ChannelAngleRad(c * 8) + g.ChannelAngleRad(c * 8 + 7)) / 2;
            return Math.Abs(g.SourceToIsocentreMm * Math.Sin(gamma)) <= 80.0;
        }).ToArray();
        double NoiseOfDifference(CtScatterResult x1, CtScatterResult y1, CtScatterResult x2, CtScatterResult y2)
        {
            var d = new List<double>();
            for (int v = 0; v < x1.Views; v++)
                foreach (int i in central)
                    d.Add((x1.ScatterToBlank[v][i] - y1.ScatterToBlank[v][i]) - (x2.ScatterToBlank[v][i] - y2.ScatterToBlank[v][i]));
            double mean = d.Average();
            return Math.Sqrt(d.Sum(x => (x - mean) * (x - mean)) / (d.Count - 1)) / Math.Sqrt(2.0);
        }
        double correlated = NoiseOfDifference(a1, b1, a2, b2), independent = NoiseOfDifference(a3, b3, a4, b4);
        double signal = central.Average(i => Enumerable.Range(0, a3.Views).Average(v => a3.ScatterToBlank[v][i] - b3.ScatterToBlank[v][i]));
        bool ok = correlated <= CorrelatedGate * independent;
        Log("== 5.6 correlated sampling (A = ACR z = 0, B = bone mimic +10 % density; 8 views, coarse bins within 80 mm) ==");
        Log($"  A - B noise SD: correlated at {n:N0}/view {correlated:E2}, independent at {4 * n:N0}/view {independent:E2} (ratio {F(correlated / independent, "F2")}, gate <= {F(CorrelatedGate, "F1")}) {(ok ? "PASS" : "FAIL")}; mean A - B {signal:E2}; time {F(tCorrelated, "F0")} s vs {F(tDense, "F0")} s (saving {F(100 * (1 - tCorrelated / tDense), "F0")} %)");
        Assert.True(ok, $"correlated A - B noise {correlated:E2} vs independent {independent:E2}");
    }
}
