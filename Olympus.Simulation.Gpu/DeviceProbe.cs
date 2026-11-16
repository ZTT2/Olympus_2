using System.Globalization;

namespace Olympus.Simulation.Gpu;

/// <summary>How a GPU probe ended.</summary>
public enum GpuProbeOutcome
{
    /// <summary>A device is open and ready.</summary>
    Available,

    /// <summary>The system has no WebGPU adapter.</summary>
    NoAdapter,

    /// <summary>Opening the device failed with an error (logged; nothing crashed).</summary>
    Failed,

    /// <summary>The adapter did not answer within the timeout; the native call may still be running, so the sentinel stays.</summary>
    TimedOut,

    /// <summary>The crash sentinel of an earlier probe was found: that probe never finished, so the GPU stays off until the user retries.</summary>
    CrashedBefore,
}

/// <summary>The result of <see cref="DeviceProbe.Run"/>: the outcome, the device when available, and a sentence for Settings and the log.</summary>
public sealed record GpuProbeResult(GpuProbeOutcome Outcome, IGpuDevice? Device, string Explanation);

/// <summary>
/// Opens a GPU device safely (plan §2.4, GPU safety): a crash sentinel file is written before the first native call and deleted once
/// the call returns, so a probe that takes the process down leaves the file behind and the next start keeps the GPU off with an
/// explanation; the native call runs on its own background thread and is abandoned after a timeout (a hung driver cannot block the
/// caller). Platform-neutral: the sentinel is a plain file and the thread a managed one.
/// </summary>
public static class DeviceProbe
{
    /// <summary>The sentinel's file name in the data folder.</summary>
    public const string SentinelFileName = "gpu-probe.sentinel";

    /// <summary>
    /// Opens a device with <paramref name="create"/> (null = no adapter) unless <paramref name="sentinelPath"/> exists, waiting at most
    /// <paramref name="timeout"/>. A device that arrives after the timeout is disposed.
    /// </summary>
    public static GpuProbeResult Run(Func<IGpuDevice?> create, string sentinelPath, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(create);
        ArgumentException.ThrowIfNullOrEmpty(sentinelPath);
        if (File.Exists(sentinelPath))
            return new GpuProbeResult(GpuProbeOutcome.CrashedBefore, null,
                $"The last GPU check did not finish ({SentinelTime(sentinelPath)}): it may have crashed Olympus, so the simulation runs on the CPU.");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(sentinelPath))!);
        File.WriteAllText(sentinelPath, DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));

        var finished = new ManualResetEventSlim();
        IGpuDevice? device = null;
        Exception? error = null;
        bool abandoned = false;
        var gate = new Lock();
        var thread = new Thread(() =>
        {
            try
            {
                device = create();
            }
            catch (Exception e)
            {
                error = e;
            }
            lock (gate)
            {
                if (abandoned) device?.Dispose();
                else finished.Set();
            }
        })
        { IsBackground = true, Name = "Olympus GPU probe" };
        thread.Start();

        if (!finished.Wait(timeout))
        {
            lock (gate)
            {
                if (!finished.IsSet)
                {
                    abandoned = true;
                    return new GpuProbeResult(GpuProbeOutcome.TimedOut, null,
                        $"The GPU did not answer within {timeout.TotalSeconds:F0} s, so the simulation runs on the CPU.");
                }
            }
        }

        File.Delete(sentinelPath);
        if (error is not null)
            return new GpuProbeResult(GpuProbeOutcome.Failed, null, $"The GPU could not be opened ({error.Message}), so the simulation runs on the CPU.");
        return device is null
            ? new GpuProbeResult(GpuProbeOutcome.NoAdapter, null, "No GPU that supports WebGPU was found, so the simulation runs on the CPU.")
            : new GpuProbeResult(GpuProbeOutcome.Available, device, $"{device.Adapter.DisplayName}");
    }

    /// <summary>Deletes the sentinel (the user asked to try the GPU again); false when it could not be deleted.</summary>
    public static bool ClearSentinel(string sentinelPath)
    {
        try
        {
            File.Delete(sentinelPath);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string SentinelTime(string path)
    {
        try
        {
            return DateTime.TryParse(File.ReadAllText(path), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime t)
                ? t.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)
                : "time unknown";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "time unknown";
        }
    }
}
