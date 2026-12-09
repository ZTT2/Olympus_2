using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using Olympus.Simulation.Compute;
using Olympus_2.Data;

namespace Olympus_2.Services.Simulation;

/// <summary>
/// This computer's measured simulation rate per device (SRD-08): each finished acquisition adds its pipeline seconds per unit of work
/// (<see cref="SimulationEstimates.Work"/> × the scatter factor) for the device it ran on; the estimate uses the median of the last
/// <see cref="Kept"/> runs of the device the next job will use, so one fast run that met a warm stage cache (Acquire a Series) does
/// not halve every estimate. Kept per computer in the data folder (<see cref="FileName"/>), never synced. Until a device has run once
/// the estimate uses the CPU benchmark (<see cref="SimulationEstimates.SecondsPerWork"/>).
/// </summary>
public static class SimulationRates
{
    /// <summary>The measured rates' file in the data folder.</summary>
    public const string FileName = "simulation-rates.json";

    /// <summary>Runs kept per device (the median of these is the rate).</summary>
    public const int Kept = 5;

    private static readonly Lock Gate = new();
    private static Dictionary<string, List<double>>? _rates;

    /// <summary>A file the tests use instead of the data folder's.</summary>
    internal static string? PathOverride { get; set; }

    /// <summary>Where the rates are kept: the data folder in the app; null in the tests unless they set <see cref="PathOverride"/>.</summary>
    private static string? FilePath =>
        PathOverride ?? (SimulationEstimates.RunBenchmark ? Path.Combine(GlobalConfig.appFolder, FileName) : null);

    /// <summary>The measured rate of <paramref name="backend"/>, s per work unit; null until a job has run on it.</summary>
    public static double? RateFor(ComputeBackend backend)
    {
        lock (Gate)
        {
            var samples = Loaded().GetValueOrDefault(Key(backend));
            return samples is { Count: > 0 } ? Median(samples) : null;
        }
    }

    /// <summary>Adds a finished run: <paramref name="seconds"/> of pipeline time for <paramref name="work"/> units on <paramref name="backend"/>.</summary>
    public static void Record(ComputeBackend backend, double seconds, double work)
    {
        if (!(seconds > 0) || !(work > 0) || !double.IsFinite(seconds / work)) return;
        lock (Gate)
        {
            var rates = Loaded();
            if (!rates.TryGetValue(Key(backend), out var samples)) rates[Key(backend)] = samples = [];
            samples.Add(seconds / work);
            if (samples.Count > Kept) samples.RemoveRange(0, samples.Count - Kept);
            Save(rates);
        }
    }

    /// <summary>The device the next acquisition uses: the GPU under Auto with a working GPU (or GPU required), else the CPU.</summary>
    public static ComputeBackend ExpectedBackend() => ExpectedBackend(ComputeSetup.Policy, ComputeSetup.State);

    /// <summary><see cref="ExpectedBackend()"/> for the given choice and GPU state (pure, for tests).</summary>
    public static ComputeBackend ExpectedBackend(ComputePolicy policy, GpuState state) =>
        policy == ComputePolicy.GpuRequired || (policy == ComputePolicy.Auto && state == GpuState.Ready) ? ComputeBackend.Gpu : ComputeBackend.Cpu;

    /// <summary>"GPU" or "CPU".</summary>
    public static string DeviceWord(ComputeBackend backend) => backend == ComputeBackend.Gpu ? "GPU" : "CPU";

    /// <summary>
    /// The job strip's device pill for a job running on <paramref name="backend"/> (pure, for tests): "GPU" (Info); "CPU" (Neutral) when
    /// the CPU was the choice or no GPU is usable; "CPU (GPU not used)" (Warn) when a working GPU was expected under Auto but the job fell
    /// back to the CPU.
    /// </summary>
    public static (string Text, string Tone) DevicePill(ComputeBackend backend, ComputePolicy policy, GpuState state) =>
        backend == ComputeBackend.Gpu ? ("GPU", "Info")
        : ExpectedBackend(policy, state) == ComputeBackend.Gpu ? ("CPU (GPU not used)", "Warn")
        : ("CPU", "Neutral");

    /// <summary>Forgets the loaded rates (tests).</summary>
    internal static void Reset()
    {
        lock (Gate) _rates = null;
    }

    private static string Key(ComputeBackend backend) => backend.ToString();

    internal static double Median(IReadOnlyList<double> values)
    {
        var sorted = values.OrderBy(v => v).ToList();
        var mid = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }

    private static Dictionary<string, List<double>> Loaded()
    {
        if (_rates is not null) return _rates;
        _rates = [];
        if (FilePath is not { } path) return _rates;
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<Dictionary<string, List<double>>>(File.ReadAllText(path)) is { } read)
                _rates = read.Where(p => p.Value is not null).ToDictionary(p => p.Key, p => p.Value.Where(v => v > 0 && double.IsFinite(v)).ToList());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            LogService.Warn($"Could not read {FileName}; estimates use the benchmark until a job has run", e);
        }
        return _rates;
    }

    private static void Save(Dictionary<string, List<double>> rates)
    {
        if (FilePath is not { } path) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(rates));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn(string.Create(CultureInfo.InvariantCulture, $"Could not save {FileName}"), e);
        }
    }
}
