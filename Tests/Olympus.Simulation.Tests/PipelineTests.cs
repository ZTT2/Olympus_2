using System.Numerics;
using System.Text.Json;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Raster;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>Step 3.8: the acquisition pipeline with fake operators: stage order, cache reuse, fingerprint, progress and cancellation.</summary>
public class PipelineTests
{
    private static readonly SimulationRecipe Small = new("Test", 64, 60, true, 1, 1, false, false, ScatterModel.MonteCarlo, true)
    {
        ScatterOptions = new Olympus.Simulation.Physics.Transport.CtScatterOptions { SparseViews = 4 },
    };

    private static CtAcquisitionRequest Request(double mAs = 100, FbpKernel? kernel = null) => new()
    {
        Phantom = BuiltInDefinitions.Phantoms.Get("acr-ct-464@1"),
        Unit = Unit,
        Kv = 120,
        MAs = mAs,
        Recipe = Small,
        Kernel = kernel ?? FbpKernel.Standard,
        Seed = 7,
    };

    /// <summary>Fake operators that log each call; the projector returns a closed-form 200 mm water-like disc for any phantom.</summary>
    private sealed class Fakes
    {
        public readonly List<string> Log = [];
        public readonly List<int> ProjectedRows = [];
        public Action<string>? OnCall;

        public OperatorSet Set => new(new Projector(this), new Transport(this), new Detector(this), new Noise(this), new Backprojector(this));

        private void Record(string what)
        {
            lock (Log) Log.Add(what);
            OnCall?.Invoke(what);
        }

        private abstract class Fake(Fakes owner, string name) : IComputeOperator
        {
            protected Fakes Owner => owner;
            public string Name => name;
            public string Version => "test";
            public ComputeBackend Backend => ComputeBackend.Cpu;
            public string Api => "fake";
            public bool IsPlaceholder => name == "fake-transport";
        }

        private sealed class Projector(Fakes o) : Fake(o, "fake-projector"), IForwardProjector
        {
            public Sinogram Project(ForwardProjectionRequest r, IProgress<double>? progress, CancellationToken ct)
            {
                Owner.Record("primary:" + r.Phantom.Labels[1].RegionId);
                lock (Owner.ProjectedRows) Owner.ProjectedRows.Add(r.RowZMm.Count);
                progress?.Report(0.5);
                ct.ThrowIfCancellationRequested();
                Sinogram one = FanSinogram(r.Geometry, new Disc(0, 0, 100, 0.02));
                var all = new Sinogram(r.RowZMm, one.Views, one.Channels);
                for (int row = 0; row < r.RowZMm.Count; row++) Array.Copy(one.Values, 0, all.Values, all.Index(row, 0, 0), one.Values.Length);
                return all;
            }
        }

        private sealed class Transport(Fakes o) : Fake(o, "fake-transport"), IPhotonTransport
        {
            public Olympus.Simulation.Physics.Transport.CtScatterResult Estimate(ScatterRequest request, IProgress<double>? progress, CancellationToken ct)
            {
                Owner.Record("scatter");
                return PipelineScatterTests.FakeEstimate(request, 0.0);
            }

            public ScatterKernelTable KernelTable(ScatterKernelSpec spec, IProgress<double>? progress, CancellationToken ct) => PipelineScatterTests.ZeroKernels(spec);
        }

        private sealed class Detector(Fakes o) : Fake(o, "fake-detector"), IDetectorResponse
        {
            public DetectedSinogram Apply(Sinogram signal, DetectorRequest request, CancellationToken ct)
            {
                Owner.Record("detector");
                return new DetectedSinogram(signal, Quanta.Value);
            }

            private static readonly Lazy<DetectorQuanta> Quanta = new(() =>
                DetectorQuanta.Build(CtBeam.ForUnit(Unit, 120), UnitGeometry(60), EnergyIntegratingDetector.GenericGos, null));
        }

        private sealed class Noise(Fakes o) : Fake(o, "fake-noise"), INoiseOperator
        {
            public Sinogram Apply(DetectedSinogram signal, NoiseSettings settings, CancellationToken ct)
            {
                Owner.Record("noise");
                Assert.Equal(signal.Mean.Channels, signal.Quanta.Channels);
                Assert.True(settings.MAs > 0 && settings.SliceThicknessMm > 0);
                return signal.Mean.Clone();
            }
        }

        private sealed class Backprojector(Fakes o) : Fake(o, "fake-backprojector"), IBackprojector
        {
            public float[] Backproject(ParallelSinogram filtered, ReconstructionGrid grid, IProgress<double>? progress, CancellationToken ct)
            {
                Owner.Record("backproject");
                return PixelDrivenBackprojection.Backproject(filtered, grid, 0, progress, ct);
            }
        }
    }

    [Fact]
    public void Stages_run_in_order_and_the_calibration_runs_once()
    {
        var fakes = new Fakes();
        var pipeline = new CtAcquisitionPipeline(fakes.Set);
        CtAcquisitionResult r = pipeline.Run(Request(), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(["primary:m1/body", "scatter", "detector", "noise", "primary:body/water", "backproject", "backproject"], fakes.Log);
        Assert.Equal(CtAcquisitionPipeline.StageNames, r.Fingerprint.Stages.Select(s => s.Stage));
        Assert.Equal(64, r.Volume.Columns);
        Assert.Equal(1, r.Volume.SliceCount);
        Assert.InRange(r.Volume.At(0, 32, 32), -5f, 5f); // the fake disc is the calibration water: 0 HU at the centre
    }

    [Fact]
    public void The_result_carries_the_noise_free_projections_of_the_detector_stage()
    {
        var cache = new InMemoryStageCache();
        CtAcquisitionResult r = new CtAcquisitionPipeline(new Fakes().Set, cache).Run(Request(), cancellationToken: TestContext.Current.CancellationToken);
        Sinogram raw = Assert.IsType<Sinogram>(r.NoiseFreeProjections);
        Assert.True(cache.TryGet(r.Fingerprint.Stages[4].CacheKey, out object? detector));
        Assert.Same(Assert.IsType<DetectedSinogram>(detector).Mean, raw);   // the detector stage's mean signal, before noise
        Assert.Equal(Small.Views, raw.Views);
    }

    [Fact]
    public void The_result_carries_the_projections_of_the_stages_that_keep_nothing_on_disk_for_their_previews()
    {
        var cache = new InMemoryStageCache();
        CtAcquisitionResult r = new CtAcquisitionPipeline(new Fakes().Set, cache).Run(Request(), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(["noise", "primary", "scatter"], r.StageProjections.Keys.Order(StringComparer.Ordinal));
        Assert.True(cache.TryGet(r.Fingerprint.Stages[1].CacheKey, out object? primary));
        Assert.Same(primary, r.StageProjections["primary"]);
        Assert.All(r.StageProjections.Values, s => Assert.Equal(Small.Views, s.Views));
    }

    [Fact]
    public void Changing_only_mAs_reuses_the_primary_and_changing_only_the_kernel_reuses_everything_before_reconstruction()
    {
        var fakes = new Fakes();
        var pipeline = new CtAcquisitionPipeline(fakes.Set, new InMemoryStageCache());
        CancellationToken ct = TestContext.Current.CancellationToken;
        pipeline.Run(Request(100), cancellationToken: ct);
        fakes.Log.Clear();

        CtAcquisitionResult mAs = pipeline.Run(Request(200), cancellationToken: ct);
        Assert.Equal(["noise", "backproject"], fakes.Log);
        Assert.Equal([false, true, true, true, true, false, false], mAs.Fingerprint.Stages.Select(s => s.CacheHit));
        fakes.Log.Clear();

        CtAcquisitionResult kernel = pipeline.Run(Request(200, FbpKernel.Bone), cancellationToken: ct);
        Assert.Equal(["primary:body/water", "backproject", "backproject"], fakes.Log); // only the (kernel-specific) calibration re-projects
        Assert.Equal([false, true, true, true, true, true, false], kernel.Fingerprint.Stages.Select(s => s.CacheHit));
        Assert.Equal("Bone", kernel.Volume.Kernel);
        fakes.Log.Clear();

        CtAcquisitionResult same = pipeline.Run(Request(200, FbpKernel.Bone), cancellationToken: ct);
        Assert.Empty(fakes.Log);
        Assert.True(same.Fingerprint.Stages.Skip(1).All(s => s.CacheHit));
        Assert.Same(kernel.Volume, same.Volume);
    }

    [Fact]
    public void Primary_key_ignores_mAs_noise_and_kernel_but_not_kV_or_placement()
    {
        var pipeline = new CtAcquisitionPipeline(new Fakes().Set);
        CancellationToken ct = TestContext.Current.CancellationToken;
        string Key(CtAcquisitionRequest r) => pipeline.Run(r, cancellationToken: ct).Fingerprint.Stages[1].CacheKey;
        string k = Key(Request());
        Assert.Equal(k, Key(Request(321, FbpKernel.Hann) with { Seed = 99 }));
        Assert.NotEqual(k, Key(Request() with { Kv = 100 }));
        Assert.NotEqual(k, Key(Request() with { Placement = new PhantomPlacement(1, 0, 0, 0, PatientOrientation.HeadFirst) }));
        Assert.Matches("^[0-9a-f]{64}$", k);
    }

    private static PhantomMaterial Denser(string key, double factor)
    {
        PhantomMaterial m = PhantomMaterialLibrary.BuiltIn.Resolve(key);
        return new PhantomMaterial(m.Key, m.DisplayName, m.VariantName, m.MassFractions, m.CompositionSource,
            m.DensityGPerCm3 with { Value = m.DensityGPerCm3.Value * factor });
    }

    /// <summary>A11-12: OS-SART applies no reconstruction kernel, so changing the (ignored) kernel must not change the reconstruct stage's cache key.</summary>
    [Fact]
    public void An_OS_SART_run_ignores_the_kernel_in_its_reconstruct_key()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        var pipeline = new CtAcquisitionPipeline(new Fakes().Set);
        string Key(FbpKernel k) => pipeline.Run(Request(100, k) with { Recipe = Small with { Method = ReconstructionMethod.OsSart } }, cancellationToken: ct)
            .Fingerprint.Stages.Single(s => s.Stage == "reconstruct").CacheKey;
        Assert.Equal(Key(FbpKernel.Standard), Key(FbpKernel.Bone));
    }

    [Fact]
    public void Slice_profile_defaults_to_the_detector_rows_the_slice_covers()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        var fakes = new Fakes();
        var pipeline = new CtAcquisitionPipeline(fakes.Set);
        CtAcquisitionRequest thick = Request() with { SliceThicknessMm = 5.0 }; // 5 mm on 0.625 mm rows: 8 rows
        string Key(CtAcquisitionRequest r) => pipeline.Run(r, cancellationToken: ct).Fingerprint.Stages[1].CacheKey;
        string auto = Key(thick);
        // the slice at z = 0 cuts the module-1 wire ramps: 8 rows, of which those that cut no wire share one projection (7 cast)
        Assert.InRange(fakes.ProjectedRows.Max(), 2, 8);
        Assert.Equal(auto, Key(thick with { Recipe = Small with { SliceProfileSamples = 8 } }));
        Assert.NotEqual(auto, Key(thick with { Recipe = Small with { SliceProfileSamples = 1 } }));
        fakes.ProjectedRows.Clear();
        new CtAcquisitionPipeline(fakes.Set).Run(Request(), cancellationToken: ct); // a slice one row thick: its centre row only (a fresh cache)
        Assert.Equal(1, fakes.ProjectedRows.Max());
        Assert.Equal(1, SimulationRecipe.Preview.SliceProfileSamples);
        Assert.Null(SimulationRecipe.Realistic.SliceProfileSamples);
    }

    [Fact]
    public void Calibration_and_bhc_keys_follow_the_resolved_materials()
    {
        var pipeline = new CtAcquisitionPipeline(new Fakes().Set);
        var (cal, bhc) = pipeline.CorrectionKeys(Request());
        // Equal inputs (a fresh library with the same built-ins) give equal keys.
        Assert.Equal((cal, bhc), pipeline.CorrectionKeys(Request() with { Materials = new PhantomMaterialLibrary() }));
        // The calibration water cylinder's material changes the calibration key (the BHC's world material is air, so it stays).
        var (calWater, bhcWater) = pipeline.CorrectionKeys(Request() with { Materials = new PhantomMaterialLibrary([Denser("water", 1.01)]) });
        Assert.NotEqual(cal, calWater);
        Assert.Equal(bhc, bhcWater);
        // The phantom's world material changes both (the BHC uses it as the surrounding medium; the calibration runs through the BHC).
        string world = Request().Phantom.WorldMaterialKey;
        var (calWorld, bhcWorld) = pipeline.CorrectionKeys(Request() with { Materials = new PhantomMaterialLibrary([Denser(world, 1.01)]) });
        Assert.NotEqual(cal, calWorld);
        Assert.NotEqual(bhc, bhcWorld);
    }

    [Fact]
    public void Every_stage_key_carries_the_physics_data_version()
    {
        string version = PhysicsDataVersion.Value;
        Assert.StartsWith(PhysicsDataVersion.PhysicsVersion + ";xcom=", version);
        Assert.Matches("xcom=[0-9a-f]{64}", version);
        Assert.Contains("w-th12.csv=", version);
        Assert.Same(version, PhysicsDataVersion.Value); // computed once
        Assert.Contains("physics=" + version + "\n", new StageKey("any").Text);
    }

    [Fact]
    public void Changing_only_mAs_with_noise_off_reuses_the_reconstruction()
    {
        var fakes = new Fakes();
        var pipeline = new CtAcquisitionPipeline(fakes.Set, new InMemoryStageCache());
        CancellationToken ct = TestContext.Current.CancellationToken;
        // Kernel scatter: the Monte Carlo's seed is an input of the scatter stage, so a seed change would re-run it
        CtAcquisitionRequest NoNoise(double mAs) => Request(mAs) with { Recipe = Small with { QuantumNoise = false, Scatter = ScatterModel.Kernel } };
        CtAcquisitionResult first = pipeline.Run(NoNoise(100), cancellationToken: ct);
        fakes.Log.Clear();
        CtAcquisitionResult second = pipeline.Run(NoNoise(250) with { Seed = 99 }, cancellationToken: ct);
        Assert.Empty(fakes.Log);
        Assert.Equal(first.Fingerprint.Stages[5].CacheKey, second.Fingerprint.Stages[5].CacheKey);
        Assert.True(second.Fingerprint.Stages[6].CacheHit);
        Assert.Same(first.Volume, second.Volume);
    }

    [Fact]
    public void A_cached_reconstruction_reused_at_another_slice_thickness_carries_the_run_s_thickness()
    {
        // A11-02: a centre-row slice profile with scatter and noise off keys nothing on the thickness, so 5 mm then 3 mm reuse one
        // reconstruction; the returned volume (written to DICOM as Slice Thickness) must say 3 mm
        var fakes = new Fakes();
        var pipeline = new CtAcquisitionPipeline(fakes.Set, new InMemoryStageCache());
        CancellationToken ct = TestContext.Current.CancellationToken;
        CtAcquisitionRequest Quiet(double sliceMm) => Request() with
        {
            Recipe = Small with { SliceProfileSamples = 1, Scatter = ScatterModel.Off, QuantumNoise = false }, SliceThicknessMm = sliceMm,
        };
        CtAcquisitionResult thick = pipeline.Run(Quiet(5.0), cancellationToken: ct);
        CtAcquisitionResult thin = pipeline.Run(Quiet(3.0), cancellationToken: ct);
        Assert.True(thin.Fingerprint.Stages[6].CacheHit);
        Assert.Equal(5.0, thick.Volume.SliceThicknessMm);
        Assert.Equal(3.0, thin.Volume.SliceThicknessMm);
        Assert.Same(thick.Volume.Hu, thin.Volume.Hu); // the pixels are the cached ones
        Assert.Equal(5.0, pipeline.Run(Quiet(5.0), cancellationToken: ct).Volume.SliceThicknessMm);
    }

    [Fact]
    public void Fingerprint_records_every_input_and_the_platform()
    {
        CtAcquisitionResult r = new CtAcquisitionPipeline(new Fakes().Set).Run(Request(), cancellationToken: TestContext.Current.CancellationToken);
        SimulationFingerprint f = r.Fingerprint;
        Assert.True(f.Stages[0].Skipped); // all-analytic phantom: no rasterising
        Assert.Equal("fake-projector", f.Stages[1].Operator);
        Assert.True(f.Stages[3].IsPlaceholder);
        Assert.Equal(Vector<float>.Count, f.VectorFloatCount);
        using JsonDocument doc = JsonDocument.Parse(f.ToJson());
        JsonElement root = doc.RootElement;
        Assert.Equal(7UL, root.GetProperty("seed").GetUInt64());
        Assert.Equal("Test", root.GetProperty("recipe").GetString());
        Assert.Equal("acr-ct-464@1", root.GetProperty("phantom").GetString());
        Assert.Equal("generic-ct-64@1", root.GetProperty("unit").GetString());
        Assert.Equal("body", root.GetProperty("bowtie").GetString());
        Assert.Equal(120, root.GetProperty("kv").GetDouble());
        Assert.Equal(100, root.GetProperty("mAs").GetDouble());
        Assert.Equal("HeadFirst", root.GetProperty("placement").GetProperty("orientation").GetString());
        Assert.Equal(64, root.GetProperty("recipeSettings").GetProperty("matrix").GetInt32());
        Assert.False(string.IsNullOrEmpty(root.GetProperty("os").GetString()));
        Assert.False(string.IsNullOrEmpty(root.GetProperty("architecture").GetString()));
        Assert.False(string.IsNullOrEmpty(root.GetProperty("libraryVersion").GetString()));
        JsonElement stage = root.GetProperty("stages")[1];
        Assert.Equal("primary", stage.GetProperty("stage").GetString());
        Assert.Equal("Cpu", stage.GetProperty("backend").GetString());
        Assert.Equal("fake", stage.GetProperty("api").GetString());
        Assert.Equal("test", stage.GetProperty("operatorVersion").GetString());
    }

    [Fact]
    public void Progress_reports_each_stage_from_0_to_1_in_order()
    {
        var reports = new List<PipelineProgress>();
        new CtAcquisitionPipeline(new Fakes().Set).Run(Request(), new SyncProgress<PipelineProgress>(reports.Add), TestContext.Current.CancellationToken);
        Assert.Equal(CtAcquisitionPipeline.StageNames, reports.Select(p => p.Stage).Distinct());
        Assert.All(reports, p => Assert.InRange(p.Fraction, 0.0, 1.0));
        Assert.Equal(1.0, reports[^1].Fraction);
        Assert.Contains(reports, p => p.Stage == "primary" && p.Fraction == 0.5);
        int[] order = reports.Select(p => p.StageIndex).ToArray();
        Assert.True(order.Zip(order.Skip(1)).All(t => t.Second >= t.First));
    }

    [Fact]
    public void Parallel_chunk_progress_never_steps_back()
    {
        var reports = new List<double>();
        var progress = new ChunkProgress(new SyncProgress<double>(reports.Add), 2000);
        Parallel.For(0, 2000, new ParallelOptions { MaxDegreeOfParallelism = 8 }, _ => progress.ChunkDone());
        Assert.Equal(2000, reports.Count);
        Assert.True(reports.Zip(reports.Skip(1)).All(t => t.Second > t.First), "a report stepped back");
        Assert.Equal(1.0, reports[^1]);
    }

    [Fact]
    public void Cancellation_stops_between_stages_and_inside_the_projector()
    {
        var fakes = new Fakes();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        fakes.OnCall = what => { if (what == "detector") cts.Cancel(); };
        Assert.ThrowsAny<OperationCanceledException>(() => new CtAcquisitionPipeline(fakes.Set).Run(Request(), cancellationToken: cts.Token));
        Assert.DoesNotContain("noise", fakes.Log);

        // Inside a long stage: the real projector checks the token per view chunk; cancel after the first chunk reports.
        using var inside = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        FanBeamGeometry g = UnitGeometry(1000);
        var request = new ForwardProjectionRequest(CompiledPhantom.Compile(BuiltInDefinitions.Phantoms.Get("acr-ct-464@1"), PhantomPlacement.Default),
            PhantomMaterialLibrary.BuiltIn, g, ProjectorSpectrum.Monoenergetic(70, g.Channels), new ProjectorOptions { DetectorSubRays = 1, FocalSpotSubRays = 1 }, [0.0]);
        double reported = 0.0;
        var progress = new SyncProgress<double>(f => { reported = f; inside.Cancel(); });
        Assert.ThrowsAny<OperationCanceledException>(() => new CpuForwardProjector(1).Project(request, progress, inside.Token));
        Assert.InRange(reported, 1e-6, 0.5);
    }

    [Fact]
    public void Compute_resolves_to_cpu_operators_without_a_gpu()
    {
        OperatorSet set = ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.Auto, null, 2));
        Assert.Equal(ComputeBackend.Cpu, set.ForwardProjector.Backend);
        Assert.Equal(ComputeBackend.Cpu, set.Backprojector.Backend);
        Assert.False(set.PhotonTransport.IsPlaceholder); // the Phase 5 Monte Carlo and kernel scatter (the placeholder is gone)
        Assert.IsType<CpuPhotonTransport>(set.PhotonTransport);
        Assert.False(set.DetectorResponse.IsPlaceholder || set.Noise.IsPlaceholder);
        Assert.Throws<InvalidOperationException>(() => ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.GpuRequired, null, 0)));
    }
}
