using System.Text.Json;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Pipeline;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Phase 5 wiring of the scatter stage with fake operators: Off / Kernel / Monte Carlo switching, stage keys, the fingerprint's σ and
/// histories, scatter added in intensity, the correction toggle, rotation grouping, the grid on and off, and the grid acceptance.
/// </summary>
public class PipelineScatterTests
{
    private const float FakeScatterToBlank = 0.1f;

    private static readonly SimulationRecipe Small = new("Test", 64, 60, true, 1, 1, false, false, ScatterModel.MonteCarlo, false)
    {
        ScatterOptions = new CtScatterOptions { SparseViews = 4 },
    };

    /// <summary>A fake coarse estimate: constant scatter-to-blank <paramref name="s"/>, transmission ½, σ 0.75 bins, 12 345 histories per view.</summary>
    internal static CtScatterResult FakeEstimate(ScatterRequest r, double s)
    {
        CtScatterOptions o = r.Options;
        int n1 = r.Geometry.Channels / o.ChannelsPerBin, n2 = r.Rows / o.RowsPerBin, views = o.SparseViews;
        double[][] Fill(double v) => Enumerable.Range(0, views).Select(_ => Enumerable.Repeat(v, n1 * n2).ToArray()).ToArray();
        return new CtScatterResult(views, n1, n2, o.ChannelsPerBin, o.RowsPerBin, Fill(s), Fill(0.5), Enumerable.Repeat(0.75, views).ToArray(),
            Enumerable.Repeat(12_345L, views).ToArray(), Enumerable.Repeat(0.4, views).ToArray());
    }

    /// <summary>A kernel table of the spec's binning whose kernels are all zero (the correction then changes nothing).</summary>
    internal static ScatterKernelTable ZeroKernels(ScatterKernelSpec spec)
    {
        int n1 = spec.Geometry.Channels / spec.ChannelsPerBin, n2 = spec.Rows / spec.RowsPerBin, size = (2 * n1 - 1) * (2 * n2 - 1);
        double[][] water = Enumerable.Range(0, n1).Select(_ => new[] { 0.0, 0.04, 0.08 }).ToArray();
        return new ScatterKernelTable(spec.Key, n1, n2, spec.ChannelsPerBin, spec.RowsPerBin, [0.0, 100.0], [new double[size], new double[size]], [2.0], water,
            Enumerable.Repeat(1.0, n1 * n2).ToArray(), [320.0], [1.0]);
    }

    private sealed class FakeTransport : CpuOperator, IPhotonTransport
    {
        public readonly List<ScatterRequest> Requests = [];
        public int TableCalls;
        public override string Name => "fake-scatter";
        public override string Version => "test";

        public CtScatterResult Estimate(ScatterRequest request, IProgress<double>? progress, CancellationToken ct)
        {
            Requests.Add(request);
            return FakeEstimate(request, FakeScatterToBlank);
        }

        public ScatterKernelTable KernelTable(ScatterKernelSpec spec, IProgress<double>? progress, CancellationToken ct)
        {
            TableCalls++;
            return ZeroKernels(spec);
        }
    }

    private sealed class FakeProjector : CpuOperator, IForwardProjector
    {
        public override string Name => "fake-projector";
        public override string Version => "test";

        public Sinogram Project(ForwardProjectionRequest r, IProgress<double>? progress, CancellationToken ct)
        {
            var s = new Sinogram(r.RowZMm, r.Geometry.ViewsPerRotation, r.Geometry.Channels);
            Sinogram one = FanSinogram(r.Geometry, new Disc(0, 0, 100, 0.02));
            for (int row = 0; row < r.RowZMm.Count; row++) Array.Copy(one.Values, 0, s.Values, s.Index(row, 0, 0), one.Values.Length);
            return s;
        }
    }

    private static (CtAcquisitionPipeline Pipeline, FakeTransport Transport) Pipeline()
    {
        var transport = new FakeTransport();
        OperatorSet real = ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0));
        return (new CtAcquisitionPipeline(real with { ForwardProjector = new FakeProjector(), PhotonTransport = transport }), transport);
    }

    private static CtAcquisitionRequest Request(ScatterModel model = ScatterModel.MonteCarlo, SimulatedUnitDefinition? unit = null) => new()
    {
        Phantom = BuiltInDefinitions.Phantoms.Get("water-200@1"),
        Unit = unit ?? Unit,
        Kv = 120,
        MAs = 100,
        Recipe = Small with { Scatter = model },
        Seed = 7,
    };

    private static SimulationFingerprint Run(CtAcquisitionPipeline p, CtAcquisitionRequest r) =>
        p.Run(r, cancellationToken: TestContext.Current.CancellationToken).Fingerprint;

    [Fact]
    public void Preview_has_no_scatter_and_realistic_runs_monte_carlo_with_the_correction()
    {
        Assert.Equal(ScatterModel.Off, SimulationRecipe.Preview.Scatter);
        Assert.Equal(ScatterModel.MonteCarlo, SimulationRecipe.Realistic.Scatter);
        Assert.True(SimulationRecipe.Realistic.ScatterCorrection.Enabled);
    }

    [Fact]
    public void Off_skips_the_stage_and_kernel_and_monte_carlo_run_it_with_the_grid()
    {
        var (p, transport) = Pipeline();
        SimulationFingerprint off = Run(p, Request(ScatterModel.Off));
        Assert.True(off.Stages[3].Skipped);
        Assert.Empty(transport.Requests);
        Assert.False(off.Scatter!.Correction);
        Assert.Equal(0, transport.TableCalls); // nothing to correct with the stage off

        SimulationFingerprint kernel = Run(p, Request(ScatterModel.Kernel));
        Assert.Equal(ScatterModel.Kernel, transport.Requests[^1].Model);
        Assert.NotNull(transport.Requests[^1].Table);
        SimulationFingerprint mc = Run(p, Request(ScatterModel.MonteCarlo));
        Assert.Equal(ScatterModel.MonteCarlo, transport.Requests[^1].Model);
        Assert.Null(transport.Requests[^1].Table);
        Assert.NotNull(transport.Requests[^1].Acceptance); // the unit has an anti-scatter grid
        Assert.Equal("fake-scatter", mc.Stages[3].Operator);
        Assert.True(mc.Scatter!.Correction);
        Assert.Contains("generic-ct-tungsten", mc.Scatter.Grid);
        Assert.Equal(["rasterise", "primary", "calibrate scatter correction", "scatter", "detector", "noise", "reconstruct"], mc.Stages.Select(s => s.Stage));
        Assert.True(off.Stages[2].Skipped); // no kernel tables with the scatter stage off
        Assert.False(kernel.Stages[2].Skipped);
        Assert.False(mc.Stages[2].Skipped); // the correction's tables
        Assert.NotEqual(off.Stages[3].CacheKey, kernel.Stages[3].CacheKey);
        Assert.NotEqual(kernel.Stages[3].CacheKey, mc.Stages[3].CacheKey);
        Assert.Equal(off.Stages[1].CacheKey, mc.Stages[1].CacheKey); // the primary does not depend on the scatter model
    }

    [Fact]
    public void Scatter_key_excludes_mAs_noise_kernel_and_reconstruction_and_the_seed_matters_only_for_monte_carlo()
    {
        var (p, _) = Pipeline();
        string Key(CtAcquisitionRequest r) => Run(p, r).Stages[3].CacheKey;
        CtAcquisitionRequest mc = Request();
        string k = Key(mc);
        Assert.Equal(k, Key(mc with { MAs = 321, Kernel = FbpKernel.Bone, Recipe = mc.Recipe with { Matrix = 32, QuantumNoise = true } }));
        Assert.Equal(k, Key(mc with { Recipe = mc.Recipe with { ScatterCorrection = new ScatterCorrectionOptions { Enabled = false } } }));
        Assert.NotEqual(k, Key(mc with { Seed = 8 }));
        Assert.NotEqual(k, Key(mc with { Recipe = mc.Recipe with { ScatterOptions = new CtScatterOptions { SparseViews = 6 } } }));
        CtAcquisitionRequest kernel = Request(ScatterModel.Kernel);
        Assert.Equal(Key(kernel), Key(kernel with { Seed = 8 }));
        // the correction toggle changes only the reconstruction
        SimulationFingerprint on = Run(p, mc), offCorrection = Run(p, mc with { Recipe = mc.Recipe with { ScatterCorrection = new ScatterCorrectionOptions { Enabled = false } } });
        Assert.Equal(on.Stages[5].CacheKey, offCorrection.Stages[5].CacheKey);
        Assert.NotEqual(on.Stages[6].CacheKey, offCorrection.Stages[6].CacheKey);
    }

    [Fact]
    public void Grid_off_changes_the_primary_and_scatter_keys_and_passes_no_acceptance()
    {
        var (p, transport) = Pipeline();
        SimulationFingerprint with = Run(p, Request());
        SimulatedUnitDefinition noGrid = Unit with { Ct = Unit.Ct! with { AntiScatterGrid = false } };
        SimulationFingerprint without = Run(p, Request(unit: noGrid));
        Assert.Null(transport.Requests[^1].Acceptance);
        Assert.Equal("none", without.Scatter!.Grid);
        Assert.NotEqual(with.Stages[1].CacheKey, without.Stages[1].CacheKey);
        Assert.NotEqual(with.Stages[3].CacheKey, without.Stages[3].CacheKey);
    }

    [Fact]
    public void Scatter_is_added_in_intensity_and_the_sigma_and_histories_reach_the_fingerprint()
    {
        var (p, _) = Pipeline();
        CtAcquisitionResult r = p.Run(Request(), cancellationToken: TestContext.Current.CancellationToken);
        Sinogram primary = FanSinogram(UnitGeometry(Small.Views), new Disc(0, 0, 100, 0.02));
        Sinogram measured = r.NoiseFreeProjections!;
        foreach (int c in new[] { 0, 300, 448 })
            Assert.Equal(-Math.Log(Math.Exp(-primary[0, 5, c]) + FakeScatterToBlank), measured[0, 5, c], 4);
        RotationScatterFingerprint rotation = Assert.Single(r.Fingerprint.Scatter!.Rotations);
        Assert.Equal(0.0, rotation.CentreZMm);
        Assert.Equal(4, rotation.SparseViews);
        Assert.All(rotation.SigmaBinsPerView, s => Assert.Equal(0.75, s));
        Assert.All(rotation.HistoriesPerView, n => Assert.Equal(12_345L, n));
        Assert.NotNull(r.Fingerprint.Scatter.KernelTableKeySha256);
        using JsonDocument doc = JsonDocument.Parse(r.Fingerprint.ToJson());
        JsonElement scatter = doc.RootElement.GetProperty("scatter");
        Assert.Equal("MonteCarlo", scatter.GetProperty("model").GetString());
        Assert.Equal(12_345, scatter.GetProperty("rotations")[0].GetProperty("historiesPerView")[0].GetInt64());
        Assert.Equal(0.75, scatter.GetProperty("rotations")[0].GetProperty("sigmaBinsPerView")[0].GetDouble());
    }

    /// <summary>A transport labelled GPU (records its calls as a GPU twin does) with the fake estimate; it signals when an estimate starts.</summary>
    private sealed class GpuLabelledTransport : IPhotonTransport
    {
        public readonly TaskCompletionSource EstimateStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Estimates;
        public string Name => "fake-gpu-scatter";
        public string Version => "test";
        public ComputeBackend Backend => ComputeBackend.Gpu;
        public string Api => "fake gpu";
        public bool IsPlaceholder => false;

        public CtScatterResult Estimate(ScatterRequest request, IProgress<double>? progress, CancellationToken ct)
        {
            Interlocked.Increment(ref Estimates);
            EstimateStarted.TrySetResult();
            ComputeCallLog.Record(this, ComputeBackend.Gpu, Api);
            return FakeEstimate(request, FakeScatterToBlank);
        }

        public ScatterKernelTable KernelTable(ScatterKernelSpec spec, IProgress<double>? progress, CancellationToken ct) => ZeroKernels(spec);
    }

    /// <summary>The fake projector that waits (up to 10 s) for the scatter estimate to start, and says whether it did meanwhile.</summary>
    private sealed class WaitingProjector(GpuLabelledTransport transport) : CpuOperator, IForwardProjector
    {
        private readonly FakeProjector _inner = new();
        public bool SawScatterStart;
        public override string Name => "fake-projector";
        public override string Version => "test";

        public Sinogram Project(ForwardProjectionRequest r, IProgress<double>? progress, CancellationToken ct)
        {
            SawScatterStart |= transport.EstimateStarted.Task.Wait(TimeSpan.FromSeconds(10), ct);
            return _inner.Project(r, progress, ct);
        }
    }

    [Fact]
    public void A_gpu_scatter_runs_beside_the_primary_and_gives_the_same_image_and_stages()
    {
        // D222: the transport on the GPU estimates while the primary is projected; every value is as when it runs after the primary
        var gpu = new GpuLabelledTransport();
        var projector = new WaitingProjector(gpu);
        OperatorSet real = ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0));
        var ahead = new CtAcquisitionPipeline(real with { ForwardProjector = projector, PhotonTransport = gpu }, new InMemoryStageCache());
        CtAcquisitionRequest r = Request() with { SliceZMm = [0.0, 60.0], Recipe = Small with { CentralSliceOnly = false } };
        CtAcquisitionResult a = ahead.Run(r, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(projector.SawScatterStart);
        Assert.Equal(2, gpu.Estimates);

        var (after, _) = Pipeline();
        CtAcquisitionResult b = after.Run(r, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(b.Volume.Hu, a.Volume.Hu);
        Assert.Equal(b.NoiseFreeProjections!.Values, a.NoiseFreeProjections!.Values);
        Assert.Equal(b.Fingerprint.Stages.Select(s => s.Stage), a.Fingerprint.Stages.Select(s => s.Stage)); // in run order
        StageFingerprint scatter = a.Fingerprint.Stages[3];
        Assert.Equal(("Gpu", "fake gpu", "fake-gpu-scatter"), (scatter.Backend, scatter.Api, scatter.Operator)); // the estimate's calls reach the stage
        Assert.Equal(2, a.Fingerprint.Scatter!.Rotations.Count);

        // a cached scatter stage starts nothing
        CtAcquisitionResult again = ahead.Run(r, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2, gpu.Estimates);
        Assert.True(again.Fingerprint.Stages[3].CacheHit);
        Assert.Equal(a.Volume.Hu, again.Volume.Hu);
    }

    [Fact]
    public void A_failed_primary_stops_the_scatter_started_beside_it()
    {
        var gpu = new GpuLabelledTransport();
        OperatorSet real = ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0));
        var pipeline = new CtAcquisitionPipeline(real with { ForwardProjector = new FailingProjector(), PhotonTransport = gpu }, new InMemoryStageCache());
        Assert.Throws<InvalidOperationException>(() => pipeline.Run(Request(), cancellationToken: TestContext.Current.CancellationToken));
    }

    private sealed class FailingProjector : CpuOperator, IForwardProjector
    {
        public override string Name => "failing-projector";
        public override string Version => "test";
        public Sinogram Project(ForwardProjectionRequest r, IProgress<double>? progress, CancellationToken ct) => throw new InvalidOperationException("primary failed");
    }

    [Fact]
    public void Slices_are_grouped_into_rotations_that_fit_the_field()
    {
        double[] slices = Enumerable.Range(0, 32).Select(i => -17.5 + 5.0 * i).Reverse().ToArray();
        var groups = CtAcquisitionPipeline.RotationGroups(slices, 40.0, 5.0);
        Assert.Equal([0.0, 40.0, 80.0, 120.0], groups.Select(g => g.CentreZMm));
        Assert.All(groups, g => Assert.Equal(8, g.Rows.Length));
        Assert.All(groups, g => Assert.All(g.Rows, i => Assert.InRange(slices[i] - g.CentreZMm, -17.5, 17.5)));
        Assert.Single(CtAcquisitionPipeline.RotationGroups([3.0], 40.0, 5.0));
    }

    [Fact]
    public void Each_rotation_gets_its_own_phantom_placement_and_seed()
    {
        var (p, transport) = Pipeline();
        CtAcquisitionRequest r = Request() with { SliceZMm = [0.0, 60.0], Recipe = Small with { CentralSliceOnly = false } };
        SimulationFingerprint f = Run(p, r);
        Assert.Equal(2, transport.Requests.Count);
        Assert.NotEqual(transport.Requests[0].Seed, transport.Requests[1].Seed);
        Assert.Equal([0.0, 60.0], f.Scatter!.Rotations.Select(x => x.CentreZMm));
        Assert.Equal(64, transport.Requests[0].Rows);
        Assert.Equal(0.625, transport.Requests[0].RowWidthMm);
    }

    [Fact]
    public void Grid_acceptance_passes_primary_at_the_open_fraction_and_stops_oblique_scatter()
    {
        FanBeamGeometry g = UnitGeometry(36);
        var det = new ArcScatterDetector(g, 3, 64, 0.625, 8, 4);
        AntiScatterGrid grid = AntiScatterGrid.GenericCt(g.SourceToDetectorMm * g.ChannelPitchRad);
        ScatterAcceptance acc = GridAcceptance.For(det, grid);
        int bin = 5 * det.Count1 + 40;
        Vec3 toBin = det.Centre(bin) - det.SourceMm;
        Vec3 focal = new Vec3(toBin.X, toBin.Y, 0).Normalized(); // in-plane: the across-septa angle is measured in the scan plane
        Assert.Equal(grid.OpenFraction, acc(bin, focal), 12);
        Vec3 tangent = new Vec3(-focal.Y, focal.X, 0).Normalized();
        Vec3 Tilt(double deg) => (focal * Math.Cos(deg * Math.PI / 180) + tangent * Math.Sin(deg * Math.PI / 180)).Normalized();
        Assert.Equal(grid.ScatterTransmission(Math.PI / 180), acc(bin, Tilt(1.0)), 9);  // geometric limit across the septa
        Assert.Equal(0.0, acc(bin, Tilt(5.0)));
        Vec3 up = (focal + new Vec3(0, 0, 0.3)).Normalized();
        Assert.Equal(grid.OpenFraction, acc(bin, up), 9); // along the septa (z) the 1-D grid does not stop scatter
        Assert.Equal(0.0, acc(bin, focal * -1.0));
    }

    [Fact]
    public void Interpolation_at_slice_positions_follows_the_coarse_rows()
    {
        FanBeamGeometry g = UnitGeometry(8);
        int n1 = g.Channels / 8, n2 = 16;
        double[][] maps = Enumerable.Range(0, 4).Select(_ => Enumerable.Range(0, n1 * n2).Select(b => (double)(b / n1)).ToArray()).ToArray();
        var e = new CtScatterResult(4, n1, n2, 8, 4, maps, maps, new double[4], new long[4], new double[4]);
        // coarse row j is centred at z = −20 + 2.5·(j + ½) mm: z = −18.75 → row 0, z = 0 → between rows 7 and 8, beyond the field → held
        float[] s = e.InterpolateAt(g, [-18.75, 0.0, 30.0], 0.625);
        int nv = g.ViewsPerRotation, nc = g.Channels;
        Assert.Equal(0.0, s[(0 * nv + 2) * nc + 100], 6);
        Assert.Equal(7.5, s[(1 * nv + 2) * nc + 100], 6);
        Assert.Equal(15.0, s[(2 * nv + 2) * nc + 100], 6);
    }
}
