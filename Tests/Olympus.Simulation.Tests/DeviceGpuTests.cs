using Olympus.Simulation.Gpu;
using Olympus.Simulation.Gpu.Shaders;

namespace Olympus.Simulation.Tests;

/// <summary>Step 7.1 (GPU tier, explicit): the Dawn device opens with the default limits (the buffer sizes raised to the adapter's, D177), names its adapter, round-trips a buffer and never waits on the thread pool.</summary>
public class DeviceGpuTests
{
    [Fact(Explicit = true)]
    public void The_device_opens_names_its_adapter_and_round_trips_a_buffer()
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        IGpuDevice device = gpu.Device;
        const int Words = 1 << 20; // 4 MB: several staging pages
        uint[] data = Enumerable.Range(0, Words).Select(i => (uint)(i * 2654435761u)).ToArray();
        var back = new uint[Words];

        lock (gpu.Gate)
        {
            using IGpuBuffer buffer = device.CreateBuffer(Words * sizeof(uint), "round-trip");
            device.Upload<uint>(buffer, data);
            device.WaitIdle();
            device.Download<uint>(buffer, back);
        }

        Assert.Equal(data, back);
        Assert.False(string.IsNullOrWhiteSpace(device.Adapter.Name));
        Assert.True(device.Limits.MaxStorageBufferBindingSize >= GpuLimits.WebGpuDefaults.MaxStorageBufferBindingSize);
        GpuTestDevice.Report(gpu, $"device: {device.Adapter.Library}; vendor {device.Adapter.Vendor}; driver {device.Adapter.Driver}; "
            + $"shader-f16 offered {device.Adapter.ShaderF16Offered}; max storage binding {device.Limits.MaxStorageBufferBindingSize >> 20} MiB");
    }

    /// <summary>
    /// Queue waits, read-backs and shader compiles keep working while every thread-pool thread is busy and other threads collect
    /// garbage: WebGPUSharp's callback forms complete on the thread pool, so a CPU projection beside a GPU backprojection once stalled
    /// a read-back past the device timeout.
    /// </summary>
    [Fact(Explicit = true)]
    public void Waits_and_read_backs_survive_a_busy_thread_pool_and_garbage_collections()
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        IGpuDevice device = gpu.Device;
        const int Iterations = 300, PipelineEvery = 50;
        var data = new uint[1 << 16];
        var back = new uint[data.Length];
        bool stop = false;
        var collector = new Thread(() =>
        {
            while (!Volatile.Read(ref stop))
            {
                _ = new byte[100_000];
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        }) { IsBackground = true };
        collector.Start();
        // and every thread-pool thread busy, as a CPU projection's Parallel.For beside the GPU work keeps them
        using var spinners = new CountdownEvent(4 * Environment.ProcessorCount);
        for (int s = 0; s < spinners.InitialCount; s++)
            ThreadPool.QueueUserWorkItem(_ =>
            {
                double x = 1.0;
                while (!Volatile.Read(ref stop)) x = Math.Sqrt(x + 1.0);
                spinners.Signal();
            });
        try
        {
            lock (gpu.Gate)
            {
                using IGpuBuffer buffer = device.CreateBuffer((ulong)data.Length * sizeof(uint), "gc-stress");
                for (int i = 0; i < Iterations; i++)
                {
                    if (i % PipelineEvery == 0) device.CreatePipeline(ShaderSource.Load("backproject.wgsl"), "main", "gc-stress").Dispose();
                    data[0] = (uint)i;
                    device.Upload<uint>(buffer, data);
                    device.WaitIdle();
                    device.Download<uint>(buffer, back);
                    Assert.Equal((uint)i, back[0]);
                }
            }
        }
        finally
        {
            Volatile.Write(ref stop, true);
            collector.Join();
            spinners.Wait(TestContext.Current.CancellationToken);
        }
        Assert.False(device.IsLost);
    }

    /// <summary>
    /// A buffer or binding above the device's limits is refused before it reaches the GPU (<see cref="GpuCapacityException"/>), so the
    /// device stays healthy and the operator runs that call on the CPU.
    /// </summary>
    [Fact(Explicit = true)]
    public void A_buffer_or_binding_over_the_limits_is_refused_and_the_device_stays_healthy()
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        IGpuDevice device = gpu.Device;
        lock (gpu.Gate)
        {
            Assert.Throws<GpuCapacityException>(() => device.CreateBuffer(device.Limits.MaxBufferSize + 4, "too-big"));
            ulong overBinding = device.Limits.MaxStorageBufferBindingSize + 4;
            if (overBinding <= device.Limits.MaxBufferSize)
            {
                using IGpuBuffer big = device.CreateBuffer(overBinding, "over-binding");
                using IGpuPipeline pipeline = device.CreatePipeline(ShaderSource.Load("backproject.wgsl"), "main", "over-binding");
                Assert.Throws<GpuCapacityException>(() => device.Dispatch(pipeline, [new GpuBinding(0, big)], 1));
                device.DiscardPending();
            }
            device.WaitIdle();
        }
        Assert.False(device.IsLost);
    }

    /// <summary>Disposing a device destroys it (its GPU memory is freed) without reporting a loss; a second dispose does nothing.</summary>
    [Fact(Explicit = true)]
    public void Disposing_a_device_destroys_it_without_a_loss()
    {
        GpuTestDevice.Require();
        DawnGpuDevice device = DawnGpuDevice.Create()!;
        using (IGpuBuffer buffer = device.CreateBuffer(1 << 20, "dispose-test")) device.Upload<uint>(buffer, new uint[1 << 18]);
        device.WaitIdle();

        device.Dispose();
        device.Dispose();

        Assert.False(device.IsLost);
        Assert.Throws<ObjectDisposedException>(() => device.CreateBuffer(4, "after-dispose"));
    }
}
