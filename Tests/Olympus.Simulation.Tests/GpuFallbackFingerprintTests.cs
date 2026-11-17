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

    /// <summary>A GPU whose buffers, uploads and pipelines work, and that is lost at the first dispatch (every call after it throws).</summary>
    private sealed class LosingDevice : IGpuDevice
    {
        public int Dispatches { get; private set; }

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

        public void Dispose()
        {
        }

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
