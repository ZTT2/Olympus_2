using Olympus.Simulation.Compute;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Pipeline;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// The production scatter correction (<c>CtAcquisitionPipeline.CorrectScatter</c>) against a hand-computed expectation, the bone
/// correction's full-object first pass, and the scatter fingerprint of a warm (cached) run.
/// </summary>
public class PipelineCorrectionTests
{
    private const double KernelValue = 1e-6, Amplitude = 1.5, Transmission = 0.5, EdgeTransmission = 0.95, ScatterToBlank = 0.1;

    private static readonly SimulationRecipe Small = new("Test", 64, 60, true, 1, 1, false, true, ScatterModel.MonteCarlo, false)
    {
        ScatterOptions = new CtScatterOptions { SparseViews = 4 },
    };

    /// <summary>A table whose kernel is <see cref="KernelValue"/> at every offset and thickness, blank 1, one amplitude <see cref="Amplitude"/>.</summary>
    private static ScatterKernelTable ConstantKernels(ScatterKernelSpec spec)
    {
        int n1 = spec.Geometry.Channels / spec.ChannelsPerBin, n2 = spec.Rows / spec.RowsPerBin, size = (2 * n1 - 1) * (2 * n2 - 1);
        double[][] water = Enumerable.Range(0, n1).Select(_ => new[] { 0.0, 0.04, 0.08 }).ToArray();
        double[] k = Enumerable.Repeat(KernelValue, size).ToArray();
        return new ScatterKernelTable(spec.Key, n1, n2, spec.ChannelsPerBin, spec.RowsPerBin, [0.0, 100.0], [k, k], [2.0], water,
            Enumerable.Repeat(1.0, n1 * n2).ToArray(), [320.0], [Amplitude]);
    }

    private sealed class TableOnlyTransport : CpuOperator, IPhotonTransport
    {
        public override string Name => "fake-scatter";
        public override string Version => "test";
        public CtScatterResult Estimate(ScatterRequest request, IProgress<double>? progress, CancellationToken ct) => PipelineScatterTests.FakeEstimate(request, 0.1);
        public ScatterKernelTable KernelTable(ScatterKernelSpec spec, IProgress<double>? progress, CancellationToken ct) => ConstantKernels(spec);
    }

    /// <summary>
    /// CorrectScatter with T = t + s: in sparse view v the first 10·(v + 1) channel-bin columns have t = 0.95 and s = 0.1, so T = 1.05
    /// is clamped to 1 (no object, excluded from the kernel sum; were t used alone they would count), the rest t = 0.5, T = 0.6. With
    /// a constant kernel k, blank 1 and amplitude A the estimate is ŝ_v = A·k·N_v (N_v the included bins; ŝ is far below 0.05, so the
    /// iterations never move a bin across T = 1), the same for every coarse bin, so the interpolation returns it at every row and
    /// channel of the views that fall on a sparse view; each row is corrected as p_c = −ln(e^(−p) − ŝ_v).
    /// </summary>
    [Fact]
    public void Correct_scatter_subtracts_the_kernel_estimate_of_the_measured_transmission_per_row()
    {
        OperatorSet real = ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0));
        var pipeline = new CtAcquisitionPipeline(real with { PhotonTransport = new TableOnlyTransport() });
        var request = new CtAcquisitionRequest
        {
            Phantom = BuiltInDefinitions.Phantoms.Get("water-200@1"), Unit = Unit, Kv = 120, MAs = 100, Recipe = Small with { CentralSliceOnly = false },
            SliceZMm = [0.0, 5.0], Seed = 7,
        };
        FanBeamGeometry g = UnitGeometry(Small.Views);
        CtScatterOptions o = Small.ScatterOptions;
        int n1 = g.Channels / o.ChannelsPerBin, n2 = Unit.Ct!.Detector.Rows / o.RowsPerBin, views = o.SparseViews;
        int Excluded(int v) => 10 * (v + 1);
        double[][] t = Enumerable.Range(0, views).Select(v => Enumerable.Range(0, n1 * n2).Select(b => b % n1 < Excluded(v) ? EdgeTransmission : Transmission).ToArray()).ToArray();
        double[][] s = Enumerable.Range(0, views).Select(_ => Enumerable.Repeat(ScatterToBlank, n1 * n2).ToArray()).ToArray();
        var estimate = new CtScatterResult(views, n1, n2, o.ChannelsPerBin, o.RowsPerBin, s, t, new double[views], new long[views], new double[views]);
        var measured = new Sinogram([0.0, 5.0], g.ViewsPerRotation, g.Channels);
        Array.Fill(measured.Values, 1.0f);
        var scatter = new ScatterStageResult(measured, [new RotationScatter(2.5, [0, 1], estimate)]);

        Sinogram corrected = pipeline.CorrectScatterForTests(request, measured, scatter);

        for (int v = 0; v < views; v++)
        {
            int view = v * g.ViewsPerRotation / views;
            double sHat = Amplitude * KernelValue * (n1 * n2 - Excluded(v) * n2);
            double expected = -Math.Log(Math.Exp(-1.0) - sHat);
            foreach (int row in new[] { 0, 1 })
                foreach (int ch in new[] { 0, 3, g.Channels / 2, g.Channels - 1 })
                    Assert.Equal(expected, corrected[row, view, ch], 5);
        }
    }

    /// <summary>
    /// The bone correction's first pass covers the whole object: a water cylinder with a bone rod at the centre and two outside a 100 mm
    /// display field (whose hardening reaches the centre's rays) reads the centre rod the same at 100 and 250 mm from the same raw data.
    /// </summary>
    [Fact]
    public void Bone_insert_reads_within_2_hu_at_100_and_250_mm_display_fields()
    {
        PhantomRegion Rod(string id, double x, double diameterMm) =>
            new(id, CylinderSpec.Circular(diameterMm, 20, TransformSpec.At(x, 0, 0)), "acr-bone-mimic", 2);
        var water = new PhantomRegion("m/water", CylinderSpec.Circular(200, 20), "water", 1);
        var phantom = new PhantomDefinition(1, "bone-field", 1, "Bone field", "", [new PhantomModule("m", [water, Rod("m/centre", 0, 20), Rod("m/left", -80, 30), Rod("m/right", 80, 30)])]);
        SimulationRecipe recipe = new("Test", 128, 360, true, 1, 1, true, true, ScatterModel.Off, false) { BoneBeamHardeningCorrection = true };
        var pipeline = new CtAcquisitionPipeline(ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0)), new InMemoryStageCache());
        double Centre(double fovMm)
        {
            var r = new CtAcquisitionRequest { Phantom = phantom, Unit = Unit, Kv = 120, MAs = 100, Recipe = recipe, FieldOfViewMm = fovMm, Seed = 1 };
            CtImageVolume v = pipeline.Run(r, cancellationToken: TestContext.Current.CancellationToken).Volume;
            return RoiMean(v.Hu, ReconstructionGrid.ForFieldOfView(v.Columns, fovMm), 0, 0, 5.0);
        }
        double narrow = Centre(100), wide = Centre(250);
        TestContext.Current.SendDiagnosticMessage($"centre bone rod: {narrow:F1} HU at 100 mm, {wide:F1} HU at 250 mm");
        Assert.InRange(narrow - wide, -2.0, 2.0);
    }

    /// <summary>A warm run (every stage from the cache) has the same scatter fingerprint as the cold run that made it, kernel table key and amplitude included.</summary>
    [Fact]
    public void A_warm_run_has_the_same_scatter_fingerprint_as_the_cold_run()
    {
        OperatorSet real = ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0));
        var pipeline = new CtAcquisitionPipeline(real with { PhotonTransport = new TableOnlyTransport() }, new InMemoryStageCache());
        var request = new CtAcquisitionRequest { Phantom = BuiltInDefinitions.Phantoms.Get("water-200@1"), Unit = Unit, Kv = 120, MAs = 100, Recipe = Small, Seed = 7 };
        SimulationFingerprint cold = pipeline.Run(request, cancellationToken: TestContext.Current.CancellationToken).Fingerprint;
        SimulationFingerprint warm = pipeline.Run(request, cancellationToken: TestContext.Current.CancellationToken).Fingerprint;
        Assert.True(warm.Stages.Where(x => !x.Skipped).All(x => x.CacheHit));
        Assert.NotNull(cold.Scatter!.KernelTableKeySha256);
        Assert.Equal(Amplitude, cold.Scatter.KernelAmplitudeFactor);
        Assert.Equal(cold.Scatter.KernelTableKeySha256, warm.Scatter!.KernelTableKeySha256);
        Assert.Equal(cold.Scatter.KernelAmplitudeFactor, warm.Scatter.KernelAmplitudeFactor);
        Assert.Equal(cold.Scatter.Rotations.Select(r => r.CentreZMm), warm.Scatter.Rotations.Select(r => r.CentreZMm));
    }
}
