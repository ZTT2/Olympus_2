using Olympus.Simulation.Gpu;
using Olympus.Simulation.Gpu.Operators;

namespace Olympus.Simulation.Tests;

/// <summary>WP-50 A10-16: a pipeline compiles once per device, shader file and entry point, however many operators ask for it.</summary>
public class GpuPipelineCacheTests
{
    [Fact]
    public void Two_requests_for_the_same_entry_point_compile_once_and_share_the_pipeline()
    {
        var device = new CountingDevice();
        IGpuPipeline a = GpuPipelineCache.Get(device, "joseph.wgsl", "forward", "first");
        IGpuPipeline b = GpuPipelineCache.Get(device, "joseph.wgsl", "forward", "second");
        Assert.Same(a, b);
        Assert.Equal(1, device.Created);
    }

    [Fact]
    public void Another_entry_point_or_another_device_compiles_separately()
    {
        var device = new CountingDevice();
        var other = new CountingDevice();
        GpuPipelineCache.Get(device, "joseph.wgsl", "forward", "x");
        GpuPipelineCache.Get(device, "joseph.wgsl", "back", "x");
        GpuPipelineCache.Get(other, "joseph.wgsl", "forward", "x");
        Assert.Equal(2, device.Created);
        Assert.Equal(1, other.Created);
    }

    private sealed class CountingDevice : IGpuDevice
    {
        public int Created { get; private set; }

        public GpuAdapterInfo Adapter { get; } = new("Fake GPU", "Fake", "Fake vendor", "Fake driver 1.0", "Fake WebGPU", false);

        public GpuLimits Limits => GpuLimits.WebGpuDefaults;

        public bool IsLost => false;

        public IGpuPipeline CreatePipeline(string wgsl, string entryPoint, string label)
        {
            Created++;
            return new Pipeline();
        }

        public IGpuBuffer CreateBuffer(ulong sizeBytes, string label) => throw new NotSupportedException();

        public void Upload<T>(IGpuBuffer buffer, ReadOnlySpan<T> data, ulong offsetBytes = 0) where T : unmanaged => throw new NotSupportedException();

        public void Download<T>(IGpuBuffer buffer, Span<T> destination, ulong offsetBytes = 0) where T : unmanaged => throw new NotSupportedException();

        public void Dispatch(IGpuPipeline pipeline, ReadOnlySpan<GpuBinding> bindings, uint x, uint y = 1, uint z = 1) => throw new NotSupportedException();

        public void Submit()
        {
        }

        public void WaitIdle()
        {
        }

        public void DiscardPending()
        {
        }

        public void Dispose()
        {
        }
    }

    private sealed class Pipeline : IGpuPipeline
    {
        public double CompileMs => 0;

        public void Dispose()
        {
        }
    }
}
