using Olympus.Simulation.Gpu;

namespace Olympus.Simulation.Tests;

/// <summary>
/// A10-01: the probe's sentinel that cannot be deleted (a virus scanner holds it) does not cost the device or turn the next start's
/// message into "may have crashed Olympus". The delete goes through a seam so the test can refuse it.
/// </summary>
public class DeviceProbeTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "olympus-probe-" + Guid.NewGuid().ToString("N"));

    private string Sentinel => Path.Combine(_folder, DeviceProbe.SentinelFileName);

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private GpuProbeResult Probe(CountingDevice device, Func<string, bool> delete) =>
        DeviceProbe.Run(() => device, Sentinel, TimeSpan.FromSeconds(10), delete);

    [Fact]
    public void A_sentinel_that_is_deleted_leaves_a_clean_Available_result()
    {
        var device = new CountingDevice();
        var deleted = new List<string>();

        GpuProbeResult result = Probe(device, path => { deleted.Add(path); return DeviceProbe.DeleteSentinel(path); });

        Assert.Equal(GpuProbeOutcome.Available, result.Outcome);
        Assert.Same(device, result.Device);
        Assert.Null(result.Warning);
        Assert.Equal([Sentinel], deleted);
        Assert.False(File.Exists(Sentinel));
        Assert.Equal(0, device.Disposals);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_sentinel_that_cannot_be_deleted_keeps_the_device_reports_Available_warns_and_marks_the_probe_finished(bool seamThrows)
    {
        var device = new CountingDevice();

        GpuProbeResult result = Probe(device, _ => seamThrows ? throw new UnauthorizedAccessException("locked by the scanner") : false);

        Assert.Equal(GpuProbeOutcome.Available, result.Outcome);
        Assert.Same(device, result.Device);
        Assert.Equal(0, device.Disposals);
        Assert.False(string.IsNullOrWhiteSpace(result.Warning));
        Assert.Contains("gpu-probe.sentinel", result.Warning);
        Assert.True(File.Exists(Sentinel)); // the delete was refused ...

        // ... but the next start does not call it a crash: the probe runs (here: no adapter) and clears the finished sentinel
        GpuProbeResult next = DeviceProbe.Run(() => null, Sentinel, TimeSpan.FromSeconds(5));
        Assert.Equal(GpuProbeOutcome.NoAdapter, next.Outcome);
        Assert.False(File.Exists(Sentinel));
    }

    [Fact]
    public void A_probe_that_never_finished_is_still_a_crash_at_the_next_start()
    {
        DeviceProbe.WriteSentinel(Sentinel, DeviceProbe.ProbeActivity);
        GpuProbeResult next = DeviceProbe.Run(() => throw new InvalidOperationException("not called"), Sentinel, TimeSpan.FromSeconds(1));
        Assert.Equal(GpuProbeOutcome.CrashedBefore, next.Outcome);
    }

    [Fact]
    public void An_unexpected_exception_while_deleting_disposes_the_device_and_propagates()
    {
        var device = new CountingDevice();

        Assert.Throws<InvalidOperationException>(() => Probe(device, _ => throw new InvalidOperationException("boom")));

        Assert.Equal(1, device.Disposals);
    }

    private sealed class CountingDevice : IGpuDevice
    {
        public int Disposals { get; private set; }

        public GpuAdapterInfo Adapter { get; } = new("Fake GPU 9000", "Fake", "Fake vendor", "Fake driver 1.0", "Fake WebGPU", false);

        public GpuLimits Limits => GpuLimits.WebGpuDefaults;

        public bool IsLost => false;

        public IGpuBuffer CreateBuffer(ulong sizeBytes, string label) => throw new NotSupportedException();

        public void Upload<T>(IGpuBuffer buffer, ReadOnlySpan<T> data, ulong offsetBytes = 0) where T : unmanaged => throw new NotSupportedException();

        public void Download<T>(IGpuBuffer buffer, Span<T> destination, ulong offsetBytes = 0) where T : unmanaged => throw new NotSupportedException();

        public IGpuPipeline CreatePipeline(string wgsl, string entryPoint, string label) => throw new NotSupportedException();

        public void Dispatch(IGpuPipeline pipeline, ReadOnlySpan<GpuBinding> bindings, uint x, uint y = 1, uint z = 1) => throw new NotSupportedException();

        public void Submit() { }

        public void WaitIdle() { }

        public void DiscardPending() { }

        public void Dispose() => Disposals++;
    }
}
