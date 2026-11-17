using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Pipeline;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 7.6 (fingerprint truthfulness): a stage records the back end and API of the work that ran inside it. SAFIRE-style and
/// ADMIRE-style make their image on the CPU (<see cref="JosephIrOperators"/>), so their reconstruct stage is CPU even when the
/// backprojector, which the stage key names, is a GPU twin; a stage that made no call of its operator never takes the operator's
/// latest call of an earlier run (<see cref="ComputeCallLog"/>); and where a call ran changes the fingerprint, never a stage key.
/// </summary>
public class StageBackendFingerprintTests
{
    private const string FakeGpuApi = "WebGPU, Fake, Fake GPU 9000";
    private static readonly SimulationRecipe Fast = new("Test", 256, 120, true, 1, 1, false, false, ScatterModel.Off, true);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static OperatorSet Cpu => ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0));

    private static CtAcquisitionRequest Request(ReconstructionMethod method, ulong seed = 11) => new()
    {
        Phantom = BuiltInDefinitions.Phantoms.Get(CtAcquisitionPipeline.CalibrationPhantomKeyAtVersion),
        Unit = Unit,
        Kv = 120,
        MAs = 200,
        Recipe = Fast with { Method = method },
        Kernel = KernelCatalogue.For(Unit).Resolve("Br40"),
        SliceThicknessMm = 5.0,
        Seed = seed,
    };

    private static StageFingerprint Reconstruct(CtAcquisitionResult r) => r.Fingerprint.Stages.Single(s => s.Stage == "reconstruct");

    [Theory]
    [InlineData(ReconstructionMethod.SafireStyle)]
    [InlineData(ReconstructionMethod.AdmireStyle)]
    public void An_iterative_job_with_a_gpu_backprojector_is_fingerprinted_as_CPU_for_reconstruct(ReconstructionMethod method)
    {
        var backprojector = new FakeGpuBackprojector(Cpu.Backprojector);
        CtAcquisitionResult r = new CtAcquisitionPipeline(Cpu with { Backprojector = backprojector }, new InMemoryStageCache()).Run(Request(method), null, Ct);

        Assert.True(backprojector.Calls > 0, "the HU calibration's FBP ran through the GPU backprojector");
        StageFingerprint reconstruct = Reconstruct(r);
        Assert.Equal(nameof(ComputeBackend.Cpu), reconstruct.Backend);
        Assert.Equal(CpuOperator.ManagedApi, reconstruct.Api);
        Assert.Equal(backprojector.Name, reconstruct.Operator); // the key's operator is unchanged
    }

    [Fact]
    public void An_fbp_job_records_where_its_backprojector_calls_ran()
    {
        var backprojector = new FakeGpuBackprojector(Cpu.Backprojector);
        StageFingerprint onGpu = Reconstruct(new CtAcquisitionPipeline(Cpu with { Backprojector = backprojector }).Run(Request(ReconstructionMethod.Fbp), null, Ct));
        Assert.Equal((nameof(ComputeBackend.Gpu), FakeGpuApi), (onGpu.Backend, onGpu.Api));

        var fellBack = new FakeGpuBackprojector(Cpu.Backprojector, fallBack: true);
        StageFingerprint onCpu = Reconstruct(new CtAcquisitionPipeline(Cpu with { Backprojector = fellBack }).Run(Request(ReconstructionMethod.Fbp), null, Ct));
        Assert.Equal((nameof(ComputeBackend.Cpu), CpuOperator.ManagedApi), (onCpu.Backend, onCpu.Api));
    }

    [Fact]
    public void A_reconstruct_stage_that_makes_no_backprojector_call_does_not_inherit_the_operators_previous_call()
    {
        var backprojector = new FakeGpuBackprojector(Cpu.Backprojector);
        var pipeline = new CtAcquisitionPipeline(Cpu with { Backprojector = backprojector }, new InMemoryStageCache());
        pipeline.Run(Request(ReconstructionMethod.SafireStyle, seed: 11), null, Ct);
        int calls = backprojector.Calls;

        // a new seed: the reconstruct stage runs again, with the HU calibration cached and no bone correction, so no backprojector call
        CtAcquisitionResult second = pipeline.Run(Request(ReconstructionMethod.SafireStyle, seed: 12), null, Ct);
        Assert.Equal(calls, backprojector.Calls);
        Assert.Equal(ComputeBackend.Gpu, backprojector.LastCallBackend); // the stale value of the first run's call
        StageFingerprint reconstruct = Reconstruct(second);
        Assert.False(reconstruct.CacheHit);
        Assert.Equal(nameof(ComputeBackend.Cpu), reconstruct.Backend);
        Assert.Equal(CpuOperator.ManagedApi, reconstruct.Api);
    }

    [Theory]
    [InlineData(ReconstructionMethod.Fbp, nameof(ComputeBackend.Gpu))]
    [InlineData(ReconstructionMethod.OsSart, nameof(ComputeBackend.Gpu))]
    [InlineData(ReconstructionMethod.SafireStyle, nameof(ComputeBackend.Cpu))]
    public void Where_a_call_ran_changes_the_fingerprint_and_never_a_stage_key(ReconstructionMethod method, string reconstructOnGpu)
    {
        SimulationFingerprint Run(bool fallBack) => new CtAcquisitionPipeline(Cpu with
        {
            Backprojector = new FakeGpuBackprojector(Cpu.Backprojector, fallBack), OsSart = new FakeGpuOsSart(Cpu.OsSart, fallBack),
        }, new InMemoryStageCache()).Run(Request(method), null, Ct).Fingerprint;

        SimulationFingerprint gpu = Run(fallBack: false), fellBack = Run(fallBack: true);
        Assert.Equal(gpu.Stages.Select(s => s.CacheKey), fellBack.Stages.Select(s => s.CacheKey));
        Assert.Equal(reconstructOnGpu, gpu.Stages[^1].Backend);
        Assert.Equal(nameof(ComputeBackend.Cpu), fellBack.Stages[^1].Backend);
    }

    [Fact]
    public void The_call_log_sees_only_calls_made_inside_it_and_a_cpu_call_wins()
    {
        var op = new FakeGpuBackprojector(Cpu.Backprojector);
        ComputeCallLog.Record(op, ComputeBackend.Gpu, FakeGpuApi); // no log open: recorded nowhere
        using (ComputeCallLog log = ComputeCallLog.Begin())
        {
            Assert.Null(log.Ran(op));
            Parallel.For(0, 4, _ => ComputeCallLog.Record(op, ComputeBackend.Gpu, FakeGpuApi)); // worker threads record into the stage's log
            Assert.Equal((ComputeBackend.Gpu, FakeGpuApi), log.Ran(op));
            ComputeCallLog.Record(op, ComputeBackend.Cpu, "cpu");
            ComputeCallLog.Record(op, ComputeBackend.Gpu, FakeGpuApi);
            Assert.Equal((ComputeBackend.Cpu, "cpu"), log.Ran(op));
        }
        using (ComputeCallLog next = ComputeCallLog.Begin()) Assert.Null(next.Ran(op)); // a new stage starts empty
    }

    [Fact]
    public void A_cpu_call_by_design_never_overrides_the_stages_gpu_calls_and_a_fallback_still_wins()
    {
        var op = new FakeGpuBackprojector(Cpu.Backprojector);
        using (ComputeCallLog log = ComputeCallLog.Begin())
        {
            ComputeCallLog.RecordByDesign(op, "cpu");
            Assert.Equal((ComputeBackend.Cpu, "cpu"), log.Ran(op)); // alone, it is what ran
            ComputeCallLog.Record(op, ComputeBackend.Gpu, FakeGpuApi);
            ComputeCallLog.RecordByDesign(op, "cpu");
            Assert.Equal((ComputeBackend.Gpu, FakeGpuApi), log.Ran(op));
            ComputeCallLog.Record(op, ComputeBackend.Cpu, "fallback");
            ComputeCallLog.RecordByDesign(op, "cpu");
            ComputeCallLog.Record(op, ComputeBackend.Gpu, FakeGpuApi);
            Assert.Equal((ComputeBackend.Cpu, "fallback"), log.Ran(op));
        }
    }

    [Fact]
    public void A_cache_hit_reports_the_results_producer_not_the_operator_that_asks_for_it()
    {
        StageFingerprint Fbp(bool fallBack, IStageCache cache) => Reconstruct(new CtAcquisitionPipeline(Cpu with
        {
            Backprojector = new FakeGpuBackprojector(Cpu.Backprojector, fallBack),
        }, cache).Run(Request(ReconstructionMethod.Fbp), null, Ct));

        // made on the CPU by a GPU set that fell back: a later GPU job's hit (same key) reads CPU
        var cache = new InMemoryStageCache();
        StageFingerprint made = Fbp(fallBack: true, cache), hit = Fbp(fallBack: false, cache);
        Assert.False(made.CacheHit);
        Assert.True(hit.CacheHit);
        Assert.Equal(made.CacheKey, hit.CacheKey);
        Assert.Equal((nameof(ComputeBackend.Cpu), CpuOperator.ManagedApi), (hit.Backend, hit.Api));

        // made on the GPU: a hit reads GPU
        var onGpu = new InMemoryStageCache();
        Fbp(fallBack: false, onGpu);
        StageFingerprint gpuHit = Fbp(fallBack: true, onGpu);
        Assert.True(gpuHit.CacheHit);
        Assert.Equal((nameof(ComputeBackend.Gpu), FakeGpuApi), (gpuHit.Backend, gpuHit.Api));

        // a result cached without a producer (an older entry) reads as the operator its key names, as before
        var old = new NoProducerCache();
        Fbp(fallBack: true, old);
        StageFingerprint oldHit = Fbp(fallBack: true, old);
        Assert.True(oldHit.CacheHit);
        Assert.Equal((nameof(ComputeBackend.Gpu), FakeGpuApi), (oldHit.Backend, oldHit.Api));
    }

    /// <summary>A stage cache that keeps no producers (as one filled before they were kept).</summary>
    private sealed class NoProducerCache : IStageCache
    {
        private readonly InMemoryStageCache _inner = new();

        public bool TryGet(string key, out object? value) => _inner.TryGet(key, out value);

        public void Set(string key, object value)
        {
            if (value is not StageProducer) _inner.Set(key, value);
        }
    }

    /// <summary>A GPU twin of the backprojector that computes on its CPU twin and records each call as the GPU's (or as a fallback's).</summary>
    private sealed class FakeGpuBackprojector(IBackprojector cpu, bool fallBack = false) : IBackprojector
    {
        private volatile bool _lastCallOnCpu;
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);
        public string Name => cpu.Name;
        public string Version => cpu.Version;
        public ComputeBackend Backend => ComputeBackend.Gpu;
        public string Api => FakeGpuApi;
        public bool IsPlaceholder => false;
        public ComputeBackend LastCallBackend => _lastCallOnCpu ? ComputeBackend.Cpu : ComputeBackend.Gpu;

        public float[] Backproject(ParallelSinogram filtered, ReconstructionGrid grid, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            _lastCallOnCpu = fallBack;
            ComputeCallLog.Record(this, fallBack ? ComputeBackend.Cpu : ComputeBackend.Gpu, fallBack ? cpu.Api : Api);
            return cpu.Backproject(filtered, grid, progress, cancellationToken);
        }
    }

    /// <summary>A GPU twin of OS-SART that computes on its CPU twin and records each call as the GPU's (or as a fallback's).</summary>
    private sealed class FakeGpuOsSart(IOsSartReconstructor cpu, bool fallBack) : IOsSartReconstructor
    {
        public string Name => cpu.Name;
        public string Version => cpu.Version;
        public ComputeBackend Backend => ComputeBackend.Gpu;
        public string Api => FakeGpuApi;
        public bool IsPlaceholder => false;

        public float[] Reconstruct(ParallelSinogram data, ReconstructionGrid grid, OsSartSettings settings, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            ComputeCallLog.Record(this, fallBack ? ComputeBackend.Cpu : ComputeBackend.Gpu, fallBack ? cpu.Api : Api);
            return cpu.Reconstruct(data, grid, settings, progress, cancellationToken);
        }
    }
}
