using System.Globalization;
using Olympus.Simulation.Gpu;

namespace Olympus.Simulation.Tests;

/// <summary>
/// The GPU tier's shared device (explicit tests whose class names end in GpuTests): the high-performance WebGPU adapter, opened once
/// per run; a machine without one skips the GPU tests with a message. Numbers go to %TEMP%/olympus-gpu-report.txt.
/// </summary>
internal static class GpuTestDevice
{
    private static readonly Lazy<GpuDeviceFactory?> Shared = new(() => DawnGpuDevice.Create() is { } device ? new GpuDeviceFactory(device) : null);

    /// <summary>The report file the GPU tests append to.</summary>
    public static string ReportPath => Path.Combine(Path.GetTempPath(), "olympus-gpu-report.txt");

    /// <summary>The shared GPU, or a skip when this machine has no WebGPU adapter.</summary>
    public static GpuDeviceFactory Require()
    {
        GpuDeviceFactory? gpu = Shared.Value;
        if (gpu is null) Assert.Skip("No WebGPU adapter on this machine: the GPU tier needs one (it runs on the RTX 5080 PC and the Mac).");
        return gpu!;
    }

    /// <summary>Appends a line (with the time and the adapter) to <see cref="ReportPath"/>.</summary>
    public static void Report(GpuDeviceFactory gpu, string line) =>
        File.AppendAllText(ReportPath, string.Create(CultureInfo.InvariantCulture,
            $"{DateTime.Now:yyyy-MM-dd HH:mm} [{gpu.Device.Adapter.DisplayName}] {line}{Environment.NewLine}"));
}
