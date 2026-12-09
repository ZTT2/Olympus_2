using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus_2.Data;
using LibraryScatterModel = Olympus.Simulation.Compute.ScatterModel;

namespace Olympus_2.Services.Simulation;

/// <summary>A set-up estimate: how long an acquisition takes about, how big its raw data is, and where it runs.</summary>
/// <param name="Seconds">About how long the acquisition runs on this computer, s.</param>
/// <param name="RawBytes">The raw data file's size (noise-free projections, float32), bytes.</param>
/// <param name="Compute">Where it runs, e.g. "CPU · 16 threads".</param>
public sealed record SetupEstimate(double Seconds, long RawBytes, string Compute);

/// <summary>
/// The set-up estimate (plan step 6.5b): a CPU micro-benchmark runs once per computer (a small Preview-like pipeline run) and its
/// result, seconds per unit of work, is kept in the data folder (<see cref="FileName"/>); an estimate scales it by the request's
/// views, slices, channels, sub-rays and matrix and by the scatter model. The scaling is ours and approximate: the screen says
/// "about", and the job strip's time left switches to the measured rate once a job runs.
/// </summary>
public static class SimulationEstimates
{
    /// <summary>The benchmark result's file in the data folder.</summary>
    public const string FileName = "simulation-benchmark.json";

    /// <summary>
    /// The weight of one projected ray sample against one backprojected pixel per view. Our assumption: a ray carries the spectral
    /// quadrature's few energy nodes and traces every region, a backprojected pixel is one interpolation; 8 is of that order.
    /// </summary>
    public const double ProjectionWeight = 8.0;

    /// <summary>
    /// Time factor of kernel scatter over no scatter. Our assumption (the kernel estimate is a few convolutions per sparse view, plus a
    /// table that is made once per unit and beam).
    /// </summary>
    public const double KernelScatterFactor = 1.25;

    /// <summary>
    /// Time factor of Monte Carlo scatter over no scatter. From Phase 5: the Monte Carlo history floor added about 50 s to the reference
    /// job of about 59 s (SimulationRecipe.RealisticMinHistoriesPerView), so about twice the time without scatter.
    /// </summary>
    public const double MonteCarloScatterFactor = 2.0;

    /// <summary>
    /// SAFIRE-style's extra work per slice, in backprojections of the slice (plan step 8.7b, addendum §3 "≈ 8 backprojections per slice").
    /// Measured on this PC (AMD Ryzen 7 9800X3D, 16 threads, 2026-11-16; generic-ct-64@1, water cylinder, Br40, 512², 1000 views, 250 mm
    /// field, Ni 28): the reconstruct stage took 0.065 s with FBP and 0.64 s with SAFIRE-style, ≈ 8.8 FBP backprojections more.
    /// </summary>
    public const double IterativeBackprojections = 8.0;

    /// <summary>
    /// ADMIRE-style's iterative work per 1.25 mm sub-slice against SAFIRE-style's per slice (plan step 8.7b: "4–13× that"). Measured with
    /// the run above: ADMIRE-style's reconstruct stage took 0.53, 1.06, 2.11 and 4.16 s more than FBP at 1, 2, 4 and 8 sub-slices (1.25,
    /// 2.5, 5, 10 mm) against SAFIRE-style's 0.57 s: 0.93 × the sub-slices (3.7× at 5 mm, 7.3× at 10 mm). Its projections are per sub-slice too.
    /// </summary>
    public const double AdmireWorkPerSubSlice = 0.93;

    /// <summary>Seconds per work unit used until the benchmark has run (and in the tests): our order of magnitude for one modern core.</summary>
    public const double FallbackSecondsPerWork = 2e-9;

    private static double? _secondsPerWork;
    private static Task<double>? _benchmark;
    private static readonly Lock Gate = new();

    /// <summary>False in the tests: no benchmark runs and <see cref="FallbackSecondsPerWork"/> is used.</summary>
    internal static bool RunBenchmark { get; set; } = true;

    /// <summary>The benchmark's result, s per work unit, once known (from the file or a run); null until then.</summary>
    public static double? SecondsPerWork
    {
        get
        {
            lock (Gate) return _secondsPerWork;
        }
    }

    /// <summary>
    /// The benchmark's result: read from the data folder, or measured once on the thread pool and saved. Without the benchmark (tests)
    /// it is <see cref="FallbackSecondsPerWork"/> at once.
    /// </summary>
    public static Task<double> EnsureBenchmarkAsync()
    {
        lock (Gate)
        {
            if (_secondsPerWork is { } known) return Task.FromResult(known);
            if (!RunBenchmark) return Task.FromResult(FallbackSecondsPerWork);
            return _benchmark ??= Task.Run(LoadOrMeasure);
        }
    }

    /// <summary>
    /// The work of a request in benchmark units: views × slices × (channels × sub-rays × <see cref="ProjectionWeight"/> × projected rows per
    /// slice + matrix² × (1 + the iterative backprojections, <see cref="IterativeBackprojectionsOf"/>)); ADMIRE-style projects one row per
    /// 1.25 mm sub-slice.
    /// </summary>
    public static double Work(CtAcquisitionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var recipe = request.Recipe;
        double slices = request.ReconstructedSlicesZMm.Count;
        double channels = FanBeamGeometry.FromUnit(request.Unit).Channels;
        double rays = channels * recipe.DetectorSubRays * recipe.FocalSpotSubRays * ProjectionWeight * SubSlicesOf(request);
        return recipe.Views * slices * (rays + (double)recipe.Matrix * recipe.Matrix * (1 + IterativeBackprojectionsOf(request)));
    }

    /// <summary>
    /// The backprojections per slice an iterative method adds (0 for FBP and OS-SART, whose time the views and matrix already scale):
    /// SAFIRE-style <see cref="IterativeBackprojections"/>; ADMIRE-style that × <see cref="AdmireWorkPerSubSlice"/> × its sub-slices; a
    /// 2D recipe (Preview: "IR preview (2D)") runs either on SAFIRE-style's path.
    /// </summary>
    public static double IterativeBackprojectionsOf(CtAcquisitionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.Recipe.Method switch
        {
            ReconstructionMethod.SafireStyle => IterativeBackprojections,
            ReconstructionMethod.AdmireStyle when request.Recipe.IterativeIn2D => IterativeBackprojections,
            ReconstructionMethod.AdmireStyle => IterativeBackprojections * AdmireWorkPerSubSlice * SubSlicesOf(request),
            _ => 0.0,
        };
    }

    /// <summary>Projected rows per slice: ADMIRE-style in 3D projects one per 1.25 mm sub-slice; everything else one.</summary>
    public static int SubSlicesOf(CtAcquisitionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Recipe is not { Method: ReconstructionMethod.AdmireStyle, IterativeIn2D: false } || request.SliceThicknessMm is not { } mm) return 1;
        return Math.Max(1, (int)Math.Round(mm / SiemensStyleIr.AdmireSubSliceMm));
    }

    /// <summary>The scatter model's time factor (1 for none).</summary>
    public static double ScatterFactor(LibraryScatterModel model) => model switch
    {
        LibraryScatterModel.Kernel => KernelScatterFactor,
        LibraryScatterModel.MonteCarlo => MonteCarloScatterFactor,
        _ => 1.0,
    };

    /// <summary>The estimate of <paramref name="request"/> at <paramref name="secondsPerWork"/> (pure, for tests).</summary>
    public static SetupEstimate Estimate(CtAcquisitionRequest request, double secondsPerWork)
    {
        ArgumentNullException.ThrowIfNull(request);
        var seconds = Work(request) * secondsPerWork * ScatterFactor(request.Recipe.Scatter);
        return new SetupEstimate(seconds, RawBytes(request), ComputeText());
    }

    /// <summary>
    /// The time of <paramref name="request"/> on this computer (SRD-08): at the measured rate of the device the next job uses
    /// (<see cref="SimulationRates"/>) when a job has run on it, else at the CPU benchmark's rate. <c>Measured</c> says which.
    /// </summary>
    public static (double Seconds, ComputeBackend Device, bool Measured) TimeOnThisComputer(CtAcquisitionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var device = SimulationRates.ExpectedBackend();
        var measured = SimulationRates.RateFor(device);
        var rate = measured ?? SecondsPerWork ?? FallbackSecondsPerWork;
        return (Work(request) * rate * ScatterFactor(request.Recipe.Scatter), device, measured is not null);
    }

    /// <summary>"about 2 min on GPU" from a measured rate, "about 2 min" from the CPU benchmark (pure, for tests).</summary>
    public static string DurationOnDeviceText(double seconds, ComputeBackend device, bool measured) =>
        measured ? DurationText(seconds) + " on " + SimulationRates.DeviceWord(device) : DurationText(seconds);

    /// <summary>The raw data file's size: views × slices (ADMIRE-style: sub-slices) × channels × 4 bytes (float32), as the job writes it.</summary>
    public static long RawBytes(CtAcquisitionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        long channels = FanBeamGeometry.FromUnit(request.Unit).Channels;
        return (long)request.Recipe.Views * request.ReconstructedSlicesZMm.Count * SubSlicesOf(request) * channels * sizeof(float);
    }

    /// <summary>
    /// Where acquisitions run on this computer: "GPU · NVIDIA GeForce RTX 5080 (D3D12) + CPU · 16 threads" while Auto has a working GPU
    /// (the GPU stages and the CPU's), otherwise "CPU · 16 threads". The time estimate stays the CPU benchmark's, so with a GPU it is an
    /// upper bound; the job strip's time left switches to the measured rate once the job runs.
    /// </summary>
    public static string ComputeText() => ComputeText(ComputeSetup.Policy, ComputeSetup.State, ComputeSetup.StatusText, Environment.ProcessorCount);

    /// <summary><see cref="ComputeText()"/> for the given choice and GPU state (pure, for tests).</summary>
    public static string ComputeText(ComputePolicy policy, GpuState state, string adapter, int threads)
    {
        string cpu = string.Create(CultureInfo.CurrentCulture, $"CPU · {threads} threads");
        return policy == ComputePolicy.Auto && state == GpuState.Ready ? $"GPU · {adapter} + {cpu}" : cpu;
    }

    /// <summary>"about 3 min", "about 40 s", "under 5 s".</summary>
    public static string DurationText(double seconds)
    {
        const double ShortSeconds = 5, SecondsPerMinute = 60, MinutesPerHour = 60;
        if (!double.IsFinite(seconds) || seconds < ShortSeconds) return "under 5 s";
        if (seconds < SecondsPerMinute) return string.Create(CultureInfo.CurrentCulture, $"about {Math.Round(seconds):0} s");
        var minutes = seconds / SecondsPerMinute;
        if (minutes < MinutesPerHour) return string.Create(CultureInfo.CurrentCulture, $"about {Math.Round(minutes):0} min");
        return string.Create(CultureInfo.CurrentCulture, $"about {minutes / MinutesPerHour:0.#} h");
    }

    /// <summary>"12 MB", "1.4 GB".</summary>
    public static string SizeText(long bytes)
    {
        const double MiB = 1024.0 * 1024, GiB = MiB * 1024;
        return bytes >= GiB
            ? string.Create(CultureInfo.CurrentCulture, $"{bytes / GiB:0.0} GB")
            : string.Create(CultureInfo.CurrentCulture, $"{Math.Max(0.1, bytes / MiB):0.#} MB");
    }

    // ------------------------------------------------------------------ the benchmark

    /// <summary>Views of the benchmark run (small, so it takes well under a second).</summary>
    private const int BenchmarkViews = 90;

    /// <summary>Matrix of the benchmark run.</summary>
    private const int BenchmarkMatrix = 128;

    /// <summary>Runs before the timed one, so the timed one meets warm code and loaded tables.</summary>
    private const int WarmUpRuns = 1;

    /// <summary>The benchmark's request: the water cylinder on the generic CT, a small Preview recipe, no scatter, one slice.</summary>
    internal static CtAcquisitionRequest BenchmarkRequest() => new()
    {
        Phantom = BuiltInDefinitions.Phantoms.Get("water-200@1"),
        Unit = BuiltInDefinitions.Units.Get("generic-ct-64@1"),
        Kv = 120,
        MAs = 100,
        Recipe = SimulationRecipe.Preview with { Views = BenchmarkViews, Matrix = BenchmarkMatrix },
    };

    private static double LoadOrMeasure()
    {
        var result = LoadOrMeasure(Path.Combine(GlobalConfig.appFolder, FileName), Measure);
        lock (Gate) _secondsPerWork = result;
        return result;
    }

    /// <summary>
    /// The rate saved in <paramref name="path"/>, or what <paramref name="measure"/> gives, which is saved. A failed measurement (null) uses
    /// <see cref="FallbackSecondsPerWork"/> for this run only and is not saved, so the next start measures again.
    /// </summary>
    internal static double LoadOrMeasure(string path, Func<double?> measure)
    {
        var stored = Load(path);
        var measured = stored is null ? measure() : null;
        if (measured is { } real) Save(path, real);
        return stored ?? measured ?? FallbackSecondsPerWork;
    }

    private static double? Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var file = JsonSerializer.Deserialize<BenchmarkFile>(File.ReadAllText(path));
            return file is { SecondsPerWork: > 0 } && file.Version == BenchmarkVersion && file.Processors == Environment.ProcessorCount
                ? file.SecondsPerWork : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            LogService.Warn($"Could not read {FileName}; the benchmark runs again", e);
            return null;
        }
    }

    private static void Save(string path, double secondsPerWork)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(new BenchmarkFile(BenchmarkVersion, Environment.ProcessorCount, secondsPerWork, DateTime.UtcNow)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"Could not save {FileName}", e);
        }
    }

    /// <summary>Times one small CPU pipeline run (after a warm-up) and divides by its work; null when the run failed.</summary>
    private static double? Measure()
    {
        try
        {
            var request = BenchmarkRequest();
            var operators = ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0));
            for (var i = 0; i < WarmUpRuns; i++) new CtAcquisitionPipeline(operators, new InMemoryStageCache()).Run(request);
            var clock = Stopwatch.StartNew();
            new CtAcquisitionPipeline(operators, new InMemoryStageCache()).Run(request);
            var seconds = clock.Elapsed.TotalSeconds;
            LogService.Info(string.Create(CultureInfo.InvariantCulture, $"Simulation benchmark: {seconds:0.000} s for the benchmark run."));
            return Math.Max(seconds / Work(request), double.Epsilon);
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or InvalidDataException or IOException)
        {
            LogService.Warn("The simulation benchmark failed; estimates use a default rate", e);
            return null;
        }
    }

    /// <summary>Changes when the benchmark or the work model changes, so an old result is measured again.</summary>
    private const int BenchmarkVersion = 1;

    private sealed record BenchmarkFile(int Version, int Processors, double SecondsPerWork, DateTime MeasuredUtc);
}
