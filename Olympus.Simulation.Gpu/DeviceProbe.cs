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

    /// <summary>
    /// The crash sentinel of an earlier probe, or of an operator's first GPU run in a session, was found: that call never finished, so
    /// the GPU stays off until the user retries.
    /// </summary>
    CrashedBefore,
}

/// <summary>
/// The result of <see cref="DeviceProbe.Run"/>: the outcome, the device when available, a sentence for Settings and the log, and a
/// <paramref name="Warning"/> for the log only (null when there is none), e.g. that the sentinel could not be deleted.
/// </summary>
public sealed record GpuProbeResult(GpuProbeOutcome Outcome, IGpuDevice? Device, string Explanation, string? Warning = null);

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
    /// Opens a device with <paramref name="create"/> (null = no adapter) unless a crash sentinel stands, waiting at most
    /// <paramref name="timeout"/>. A device that arrives after the timeout is disposed. The sentinels are the probe's own
    /// (<paramref name="sentinelPath"/>) and the operators' first-run sentinel beside it (<see cref="RunSentinelPath"/>); a first-run
    /// sentinel written by this process is a run still going on, not a crash, and is ignored. A probe's sentinel that cannot be deleted
    /// once the device is open does not cost the device: <paramref name="deleteSentinel"/> (default <see cref="DeleteSentinel"/>; a seam for
    /// tests) returning false, or throwing an IO or access error, leaves the result as it is, adds a <see cref="GpuProbeResult.Warning"/>
    /// and marks the sentinel finished (<see cref="ProbeFinishedActivity"/>); any other exception disposes the device and propagates.
    /// </summary>
    public static GpuProbeResult Run(Func<IGpuDevice?> create, string sentinelPath, TimeSpan timeout, Func<string, bool>? deleteSentinel = null)
    {
        ArgumentNullException.ThrowIfNull(create);
        ArgumentException.ThrowIfNullOrEmpty(sentinelPath);
        foreach (string path in new[] { sentinelPath, RunSentinelPath(sentinelPath) })
        {
            if (!File.Exists(path)) continue;
            (string when, string what, int? process) = ReadSentinel(path);
            if (what == ProbeFinishedActivity)
            {
                DeleteSentinel(path); // a finished probe's sentinel that could not be deleted then: not a crash (A10-01)
                continue;
            }
            if (path != sentinelPath && process == Environment.ProcessId) continue;
            return new GpuProbeResult(GpuProbeOutcome.CrashedBefore, null,
                $"The last {what} did not finish ({when}): it may have crashed Olympus, so the simulation runs on the CPU.");
        }
        WriteSentinel(sentinelPath, ProbeActivity);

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

        try
        {
            string? warning = null;
            if (!TryDelete(deleteSentinel ?? DeleteSentinel, sentinelPath))
            {
                // The device is open and works: keep it. The sentinel stays, so say in it that this probe finished (the next start must
                // not call it a crash) and let the caller log the warning.
                MarkProbeFinished(sentinelPath);
                warning = $"The GPU check finished, but its crash sentinel ({SentinelFileName}) could not be deleted (another program may hold it); "
                          + "it is marked as finished and removed at the next start.";
            }
            if (error is not null)
                return new GpuProbeResult(GpuProbeOutcome.Failed, null, $"The GPU could not be opened ({error.Message}), so the simulation runs on the CPU.", warning);
            return device is null
                ? new GpuProbeResult(GpuProbeOutcome.NoAdapter, null, "No GPU that supports WebGPU was found, so the simulation runs on the CPU.", warning)
                : new GpuProbeResult(GpuProbeOutcome.Available, device, $"{device.Adapter.DisplayName}", warning);
        }
        catch
        {
            device?.Dispose(); // nothing returns it: never leak the native device
            throw;
        }
    }

    /// <summary>Runs <paramref name="delete"/> on <paramref name="path"/>; false when it says so or throws an IO or access error.</summary>
    private static bool TryDelete(Func<string, bool> delete, string path)
    {
        try
        {
            return delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Overwrites the probe's sentinel that could not be deleted with <see cref="ProbeFinishedActivity"/>; best effort.</summary>
    private static void MarkProbeFinished(string sentinelPath)
    {
        try
        {
            WriteSentinel(sentinelPath, ProbeFinishedActivity);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Locked for writing as well: the next start reports it as a crash, which Try the GPU Again clears.
        }
    }

    /// <summary>What the probe's sentinel names: "The last GPU check did not finish".</summary>
    public const string ProbeActivity = "GPU check";

    /// <summary>What a probe's sentinel that could not be deleted says after the probe returned: the check finished, so it is not a crash.</summary>
    public const string ProbeFinishedActivity = "GPU check (finished)";

    /// <summary>The operators' first-run sentinel's file name (beside the probe's): its own file, so a run and a probe never delete each other's.</summary>
    public const string RunSentinelFileName = "gpu-first-run.sentinel";

    /// <summary>The operators' first-run sentinel beside the probe's <paramref name="sentinelPath"/>.</summary>
    public static string RunSentinelPath(string sentinelPath) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(sentinelPath))!, RunSentinelFileName);

    /// <summary>
    /// Writes a sentinel: the time (UTC, round-trip format), <paramref name="activity"/> (e.g. "GPU check", "GPU run of
    /// fbp-backprojector (its first this session)"), which the next start's message names, and this process's id, one per line.
    /// </summary>
    public static void WriteSentinel(string sentinelPath, string activity)
    {
        ArgumentException.ThrowIfNullOrEmpty(sentinelPath);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(sentinelPath))!);
        File.WriteAllText(sentinelPath, string.Join('\n', DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture), activity,
            Environment.ProcessId.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>
    /// Deletes the probe's sentinel and the first-run sentinel beside it (the user asked to try the GPU again); false when either could
    /// not be deleted.
    /// </summary>
    public static bool ClearSentinel(string sentinelPath) => DeleteSentinel(sentinelPath) & DeleteSentinel(RunSentinelPath(sentinelPath));

    /// <summary>Deletes one sentinel file, retrying once after a short wait (a virus scanner may hold a new file); false when it stays.</summary>
    public static bool DeleteSentinel(string path)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                File.Delete(path);
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (attempt > 0) return false;
                Thread.Sleep(DeleteRetryMs);
            }
        }
    }

    /// <summary>The wait before a sentinel's delete is retried, ms.</summary>
    private const int DeleteRetryMs = 100;

    /// <summary>
    /// The sentinel's local time ("time unknown" when unreadable), activity (a sentinel of the first format, time only, is a probe's) and
    /// writer's process id (null when absent).
    /// </summary>
    private static (string When, string What, int? Process) ReadSentinel(string path)
    {
        string[] lines;
        try
        {
            lines = File.ReadAllText(path).Split('\n', 3, StringSplitOptions.TrimEntries);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return ("time unknown", ProbeActivity, null);
        }
        string when = DateTime.TryParse(lines[0], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime t)
            ? t.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)
            : "time unknown";
        int? process = lines.Length > 2 && int.TryParse(lines[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) ? id : null;
        return (when, lines.Length > 1 && lines[1].Length > 0 ? lines[1] : ProbeActivity, process);
    }
}
