using Olympus.Simulation.Compute;
using Olympus.Simulation.Gpu;
using Olympus.Simulation.Gpu.Operators;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Pipeline;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 7.4 (fingerprint on fallback): a GPU device that is lost in the middle of a job (buffers made and filled, then the first dispatch
/// fails) makes the running stage finish on the CPU, and the fingerprint records CPU — backend and API — for that stage and every GPU
/// stage after it, while the stage keys keep naming the operators the job was resolved with.
/// </summary>
public class GpuFallbackFingerprintTests
{
    private static readonly SimulationRecipe Small = new("Test", 64, 60, true, 1, 1, false, false, ScatterModel.MonteCarlo, false)
    {
        ScatterOptions = new CtScatterOptions { SparseViews = 4 },
    };

    [Fact]
    public void A_device_lost_mid_job_is_fingerprinted_as_CPU_for_the_stage_that_fell_back_and_the_ones_after()
    {
        var device = new LosingDevice();
        using var gpu = new GpuDeviceFactory(device);
        var transportCpu = new FakeTransport();
        OperatorSet cpu = ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 1)) with
        {
            ForwardProjector = new FakeProjector(), PhotonTransport = transportCpu,
        };
        // the fake projector stays on the CPU, so the first GPU work of the job is the transport's (the device is lost inside the scatter stage)
        OperatorSet operators = gpu.Operators(cpu) with { ForwardProjector = cpu.ForwardProjector, PhotonTransport = new TransportGpu(gpu, transportCpu) };
        Assert.Equal(ComputeBackend.Gpu, operators.PhotonTransport.Backend);
        Assert.Equal(ComputeBackend.Gpu, operators.Backprojector.Backend);

        SimulationFingerprint f = new CtAcquisitionPipeline(operators).Run(new CtAcquisitionRequest
        {
            Phantom = BuiltInDefinitions.Phantoms.Get("water-200@1"), Unit = Unit, Kv = 120, MAs = 100, Recipe = Small, Seed = 7,
        }, cancellationToken: TestContext.Current.CancellationToken).Fingerprint;

        Assert.True(device.Dispatches > 0, "the transport reached the GPU before the loss");
        Assert.Equal(1, transportCpu.Calls); // the scatter stage finished on the CPU twin
        Assert.False(gpu.IsAvailable);
        Assert.Contains("fake device reset", gpu.OffReason);
        StageFingerprint scatter = f.Stages.Single(s => s.Stage == "scatter"), reconstruct = f.Stages.Single(s => s.Stage == "reconstruct");
        Assert.Equal(nameof(ComputeBackend.Cpu), scatter.Backend);
        Assert.Equal(transportCpu.Api, scatter.Api);
        Assert.Equal(nameof(ComputeBackend.Cpu), reconstruct.Backend);
        Assert.StartsWith("managed .NET", reconstruct.Api);
        Assert.Equal(ComputeBackend.Gpu, operators.PhotonTransport.Backend); // the operator's identity (stage keys) is unchanged
        Assert.Equal(ComputeBackend.Cpu, operators.PhotonTransport.LastCallBackend);
    }

    [Fact]
    public void Any_GPU_error_falls_back_to_the_CPU_turns_the_GPU_off_and_is_fingerprinted_as_CPU()
    {
        var device = new LosingDevice();
        using var gpu = new GpuDeviceFactory(device);
        var transportCpu = new FakeTransport();
        var twin = new TwinTransport(gpu, transportCpu, new InvalidOperationException("The GPU rejected a bind group."));

        SimulationFingerprint f = new CtAcquisitionPipeline(CpuSet(twin)).Run(SmallJob(7), cancellationToken: TestContext.Current.CancellationToken).Fingerprint;

        Assert.Equal(1, transportCpu.Calls); // the scatter stage finished on the CPU twin instead of failing the job
        Assert.Equal(1, device.Discards); // the failed call's recorded work was dropped
        Assert.False(gpu.IsAvailable);
        Assert.Contains("rejected a bind group", gpu.OffReason);
        StageFingerprint scatter = f.Stages.Single(s => s.Stage == "scatter");
        Assert.Equal((nameof(ComputeBackend.Cpu), transportCpu.Api), (scatter.Backend, scatter.Api));
    }

    [Fact]
    public void A_cancelled_GPU_call_drops_its_recorded_work_and_leaves_the_GPU_on()
    {
        var device = new LosingDevice();
        using var gpu = new GpuDeviceFactory(device);
        var transportCpu = new FakeTransport();
        var twin = new TwinTransport(gpu, transportCpu, new OperationCanceledException());

        Assert.ThrowsAny<OperationCanceledException>(() =>
            new CtAcquisitionPipeline(CpuSet(twin)).Run(SmallJob(7), cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(1, device.Discards);
        Assert.Equal(0, transportCpu.Calls); // no fallback: cancellation passes through
        Assert.True(gpu.IsAvailable, gpu.OffReason);
    }

    [Fact]
    public void A_kernel_table_made_on_the_CPU_by_design_does_not_make_a_GPU_scatter_stage_read_CPU()
    {
        var device = new LosingDevice();
        using var gpu = new GpuDeviceFactory(device);
        var twin = new TwinTransport(gpu, new FakeTransport());
        var pipeline = new CtAcquisitionPipeline(CpuSet(twin));
        CtAcquisitionRequest Smoothed(ulong seed) =>
            SmallJob(seed, Small with { ScatterOptions = new CtScatterOptions { SparseViews = 4, RatioSmoothing = true } });
        pipeline.Run(Smoothed(7), cancellationToken: TestContext.Current.CancellationToken);
        int tables = twin.KernelTables;

        // a new seed: the kernel calibration is a cache hit, so the scatter stage asks for its kernel table itself (on the CPU) and runs
        // its Monte Carlo on the GPU
        SimulationFingerprint f = pipeline.Run(Smoothed(8), cancellationToken: TestContext.Current.CancellationToken).Fingerprint;
        Assert.True(f.Stages.Single(s => s.Stage == "calibrate scatter correction").CacheHit);
        Assert.True(twin.KernelTables > tables, "the scatter stage made a kernel-table call");
        StageFingerprint scatter = f.Stages.Single(s => s.Stage == "scatter");
        Assert.False(scatter.CacheHit);
        Assert.Equal((nameof(ComputeBackend.Gpu), twin.Api), (scatter.Backend, scatter.Api));
    }

    [Fact]
    public void A_job_too_big_for_the_GPU_runs_on_the_CPU_and_leaves_the_GPU_on()
    {
        var device = new LosingDevice();
        using var gpu = new GpuDeviceFactory(device);
        var transportCpu = new FakeTransport();
        var twin = new TwinTransport(gpu, transportCpu, new GpuCapacityException("The transport grid needs 300 MiB, more than the GPU allows (128 MiB)."));

        SimulationFingerprint f = new CtAcquisitionPipeline(CpuSet(twin)).Run(SmallJob(7), cancellationToken: TestContext.Current.CancellationToken).Fingerprint;

        Assert.Equal(1, transportCpu.Calls);
        Assert.Equal(1, device.Discards);
        Assert.True(gpu.IsAvailable, gpu.OffReason); // the device is healthy: only that call moved to the CPU
        StageFingerprint scatter = f.Stages.Single(s => s.Stage == "scatter");
        Assert.Equal((nameof(ComputeBackend.Cpu), transportCpu.Api), (scatter.Backend, scatter.Api));
    }

    [Fact]
    public void An_operators_first_GPU_run_of_the_session_is_guarded_by_the_crash_sentinel()
    {
        string folder = Path.Combine(Path.GetTempPath(), "olympus-sentinel-" + Guid.NewGuid().ToString("N"));
        string probeSentinel = Path.Combine(folder, DeviceProbe.SentinelFileName), sentinel = DeviceProbe.RunSentinelPath(probeSentinel);
        try
        {
            using var gpu = new GpuDeviceFactory(new LosingDevice(), sentinel);
            var seen = new List<bool>();
            var twin = new TwinTransport(gpu, new FakeTransport(), during: () => seen.Add(File.Exists(sentinel)));
            var pipeline = new CtAcquisitionPipeline(CpuSet(twin));

            pipeline.Run(SmallJob(7), cancellationToken: TestContext.Current.CancellationToken);
            Assert.False(File.Exists(sentinel)); // removed once the first run returned
            pipeline.Run(SmallJob(8), cancellationToken: TestContext.Current.CancellationToken);

            Assert.Equal([true, false], seen); // written for the first run only

            // a first run still going on in this process is not a crash: a probe now (the user chose CPU only, then Auto) opens the GPU
            DeviceProbe.WriteSentinel(sentinel, $"GPU run of {twin.Name} (its first this session)");
            GpuProbeResult now = DeviceProbe.Run(() => null, probeSentinel, TimeSpan.FromSeconds(5));
            Assert.Equal(GpuProbeOutcome.NoAdapter, now.Outcome);
            Assert.True(File.Exists(sentinel), "the probe left the running call's sentinel alone");

            // a first run that never returned (Olympus crashed: another process wrote it) keeps the GPU off at the next start, naming the operator
            File.WriteAllText(sentinel, $"2026-11-17T10:00:00.0000000Z\nGPU run of {twin.Name} (its first this session)\n{Environment.ProcessId + 1}");
            GpuProbeResult next = DeviceProbe.Run(() => throw new InvalidOperationException("not called"), probeSentinel, TimeSpan.FromSeconds(1));
            Assert.Equal(GpuProbeOutcome.CrashedBefore, next.Outcome);
            Assert.Contains($"The last GPU run of {twin.Name} (its first this session) did not finish", next.Explanation);
            Assert.True(DeviceProbe.ClearSentinel(probeSentinel)); // Try the GPU Again clears both
            Assert.False(File.Exists(sentinel));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void Closing_the_GPU_during_a_call_waits_for_the_call_and_sends_later_calls_to_the_CPU()
    {
        var device = new LosingDevice();
        var gpu = new GpuDeviceFactory(device);
        var transportCpu = new FakeTransport();
        int disposalsDuringCall = -1;
        var twin = new TwinTransport(gpu, transportCpu, during: () =>
        {
            // another thread (the UI choosing CPU only) closes the GPU while this call holds it
            Task.Run(gpu.Dispose, TestContext.Current.CancellationToken).Wait(TestContext.Current.CancellationToken);
            disposalsDuringCall = device.Disposals;
        });
        var pipeline = new CtAcquisitionPipeline(CpuSet(twin));

        pipeline.Run(SmallJob(7), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(0, disposalsDuringCall); // the running call kept its device
        Assert.Equal(1, device.Disposals); // and disposed it as the call ended
        Assert.False(gpu.IsAvailable);
        Assert.Null(gpu.OffReason); // closed, not turned off: no notice
        pipeline.Run(SmallJob(8), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(1, transportCpu.Calls); // the next call ran on the CPU twin
        gpu.Dispose();
        Assert.Equal(1, device.Disposals);
    }

    [Fact]
    public void Closing_an_idle_GPU_disposes_its_device_at_once()
    {
        var device = new LosingDevice();
        var gpu = new GpuDeviceFactory(device);

        gpu.Dispose();
        gpu.Dispose();

        Assert.Equal(1, device.Disposals);
        Assert.False(gpu.IsAvailable);
    }

    private static OperatorSet CpuSet(IPhotonTransport transport) =>
        ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 1)) with { ForwardProjector = new FakeProjector(), PhotonTransport = transport };

    private static CtAcquisitionRequest SmallJob(ulong seed, SimulationRecipe? recipe = null) => new()
    {
        Phantom = BuiltInDefinitions.Phantoms.Get("water-200@1"), Unit = Unit, Kv = 120, MAs = 100, Recipe = recipe ?? Small, Seed = seed,
    };

    /// <summary>
    /// A GPU twin of the fake transport: its Monte Carlo "runs on the GPU" (the CPU fake, recorded as the GPU's, or <paramref name="gpuFailure"/>
    /// thrown) through <see cref="GpuOperator{TCpu}"/>'s Run, and its kernel tables are CPU by design, as <see cref="TransportGpu"/>'s.
    /// </summary>
    private sealed class TwinTransport(GpuDeviceFactory gpu, FakeTransport cpu, Exception? gpuFailure = null, Action? during = null)
        : GpuOperator<FakeTransport>(gpu, cpu), IPhotonTransport
    {
        private int _kernelTables;

        public int KernelTables => Volatile.Read(ref _kernelTables);

        public CtScatterResult Estimate(ScatterRequest request, IProgress<double>? progress, CancellationToken ct) =>
            Run(() =>
            {
                during?.Invoke();
                return gpuFailure is null ? PipelineScatterTests.FakeEstimate(request, 0.1) : throw gpuFailure;
            }, () => Cpu.Estimate(request, progress, ct));

        public ScatterKernelTable KernelTable(ScatterKernelSpec spec, IProgress<double>? progress, CancellationToken ct)
        {
            Interlocked.Increment(ref _kernelTables);
            return OnCpuByDesign(() => Cpu.KernelTable(spec, progress, ct));
        }
    }

    [Fact]
    public void A_GPU_call_that_fails_part_way_does_not_send_the_progress_back_when_the_CPU_twin_reruns_it()
    {
        using var gpu = new GpuDeviceFactory(new LosingDevice());
        var twin = new ProgressTwin(gpu, new FakeTransport());
        var seen = new List<double>();

        int result = twin.Fly(new ListProgress(seen));

        Assert.Equal(42, result); // the CPU twin finished the call
        Assert.Equal([0.7, 0.8, 1.0], seen); // 0.7 from the GPU attempt, then only what is above it from the rerun
    }

    private sealed class ListProgress(List<double> values) : IProgress<double>
    {
        public void Report(double value) => values.Add(value);
    }

    /// <summary>A GPU twin that reports 70 % and then fails; its CPU rerun reports from 0 again (as the real twins do).</summary>
    private sealed class ProgressTwin(GpuDeviceFactory gpu, FakeTransport cpu) : GpuOperator<FakeTransport>(gpu, cpu)
    {
        public int Fly(IProgress<double> progress) => Run(progress,
            p =>
            {
                p!.Report(0.7);
                throw new InvalidOperationException("The GPU failed part-way.");
            },
            p =>
            {
                p!.Report(0.0);
                p.Report(0.5);
                p.Report(0.8);
                p.Report(1.0);
                return 42;
            });
    }

    /// <summary>A GPU whose buffers, uploads and pipelines work, and that is lost at the first dispatch (every call after it throws).</summary>
    private sealed class LosingDevice : IGpuDevice
    {
        public int Dispatches { get; private set; }

        public int Discards { get; private set; }

        public int Disposals { get; private set; }

        public void DiscardPending() => Discards++;

        public GpuAdapterInfo Adapter { get; } = new("Fake GPU 9000", "Fake", "Fake vendor", "Fake driver 1.0", "Fake WebGPU", false);

        public GpuLimits Limits => GpuLimits.WebGpuDefaults;

        public bool IsLost { get; private set; }

        public IGpuBuffer CreateBuffer(ulong sizeBytes, string label) => Alive(new FakeBuffer(sizeBytes));

        public void Upload<T>(IGpuBuffer buffer, ReadOnlySpan<T> data, ulong offsetBytes = 0) where T : unmanaged => Alive(0);

        public void Download<T>(IGpuBuffer buffer, Span<T> destination, ulong offsetBytes = 0) where T : unmanaged => Alive(0);

        public IGpuPipeline CreatePipeline(string wgsl, string entryPoint, string label) => Alive(new FakePipeline());

        public void Dispatch(IGpuPipeline pipeline, ReadOnlySpan<GpuBinding> bindings, uint x, uint y = 1, uint z = 1)
        {
            Dispatches++;
            IsLost = true;
            throw new GpuDeviceLostException("The fake device reset.");
        }

        public void Submit() => Alive(0);

        public void WaitIdle() => Alive(0);

        public void Dispose() => Disposals++;

        private T Alive<T>(T value) => IsLost ? throw new GpuDeviceLostException("The fake device reset.") : value;
    }

    private sealed class FakeBuffer(ulong size) : IGpuBuffer
    {
        public ulong SizeBytes => size;

        public void Dispose()
        {
        }
    }

    private sealed class FakePipeline : IGpuPipeline
    {
        public double CompileMs => 0;

        public void Dispose()
        {
        }
    }

    /// <summary>The CPU twin of the transport: a constant estimate (the fallback's result), counting its calls.</summary>
    private sealed class FakeTransport : CpuOperator, IPhotonTransport
    {
        public int Calls { get; private set; }
        public override string Name => "fake-scatter";
        public override string Version => "test";

        public CtScatterResult Estimate(ScatterRequest request, IProgress<double>? progress, CancellationToken ct)
        {
            Calls++;
            return PipelineScatterTests.FakeEstimate(request, 0.1);
        }

        public ScatterKernelTable KernelTable(ScatterKernelSpec spec, IProgress<double>? progress, CancellationToken ct) => PipelineScatterTests.ZeroKernels(spec);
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
}
