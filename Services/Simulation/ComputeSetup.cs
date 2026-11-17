using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Gpu;
using Olympus_2.Data;

namespace Olympus_2.Services.Simulation;

/// <summary>Where the GPU stands this session (Settings › Compute shows it).</summary>
public enum GpuState
{
    /// <summary>Not checked yet: the first simulation (or Settings) checks it.</summary>
    NotChecked,

    /// <summary>The check is running.</summary>
    Checking,

    /// <summary>A GPU is open and the simulation uses it under Auto.</summary>
    Ready,

    /// <summary>No usable GPU (none found, the check failed or timed out, or an earlier check crashed Olympus).</summary>
    Unavailable,

    /// <summary>The GPU was lost during this session; it stays off until the user tries again or Olympus restarts.</summary>
    TurnedOff,
}

/// <summary>This computer's compute choice, stored as <c>compute-settings.json</c> in the data folder.</summary>
/// <param name="Policy"><see cref="ComputePolicy.Auto"/> or <see cref="ComputePolicy.CpuOnly"/> (anything else reads as Auto).</param>
public sealed record ComputeSettings(ComputePolicy Policy);

/// <summary>
/// The app's compute set-up (step 7.1; glossary "Compute backend"): the user's choice (Settings › Compute: Auto or CPU only, per
/// computer) and this session's GPU. The GPU is probed lazily — on the first acquisition that resolves its operators (on the job's
/// thread) or when Settings opens (on the thread pool) — through <see cref="DeviceProbe"/>, with a timeout and a crash sentinel
/// (an earlier probe that never finished keeps the GPU off, with an explanation, until the user chooses Try the GPU Again). A device
/// lost mid-job finishes that job on the CPU and turns the GPU off for the session with a notice. <see cref="Probe"/> is the test seam.
/// </summary>
public static class ComputeSetup
{
    public const string FileName = "compute-settings.json";

    /// <summary>
    /// How long the probe may take: opening Dawn's adapter takes about a second on a warm driver; 20 s leaves room for a cold driver
    /// start on a slow machine, and anything longer counts as hung.
    /// </summary>
    public static readonly TimeSpan DefaultProbeTimeout = TimeSpan.FromSeconds(20);

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly Lock Gate = new();
    private static readonly SessionGpu SessionFactory = new();
    private static string? _folder;
    private static TimeSpan _timeout = DefaultProbeTimeout;
    private static ComputeSettings? _settings;
    private static GpuState _state = GpuState.NotChecked;
    private static string _status = "The GPU is checked the first time a simulation runs.";
    private static GpuDeviceFactory? _factory;
    private static Task? _probing;

    /// <summary>Opens the GPU device, or null when the system has none (the test seam: tests swap in a fake).</summary>
    internal static Func<IGpuDevice?> Probe { get; set; } = DawnGpuDevice.Create;

    /// <summary>Raised (on any thread) when the choice or the GPU's state changes.</summary>
    public static event Action? Changed;

    /// <summary>The user's choice for this computer.</summary>
    public static ComputePolicy Policy
    {
        get
        {
            lock (Gate) return (_settings ??= Load()).Policy;
        }
    }

    /// <summary>Where the GPU stands.</summary>
    public static GpuState State
    {
        get
        {
            lock (Gate) return _state;
        }
    }

    /// <summary>The adapter's name when ready, otherwise why there is no GPU (one sentence).</summary>
    public static string StatusText
    {
        get
        {
            lock (Gate) return _status;
        }
    }

    /// <summary>The compute options of an acquisition: CPU only, or Auto with this session's GPU (probed when the operators are resolved).</summary>
    public static ComputeOptions Options() =>
        Policy == ComputePolicy.CpuOnly ? new ComputeOptions(ComputePolicy.CpuOnly, null, 0) : new ComputeOptions(ComputePolicy.Auto, SessionFactory, 0);

    /// <summary>Saves the choice for this computer; Auto starts the probe in the background. False (logged) when the file can't be written.</summary>
    public static bool SetPolicy(ComputePolicy policy)
    {
        var settings = new ComputeSettings(policy == ComputePolicy.CpuOnly ? ComputePolicy.CpuOnly : ComputePolicy.Auto);
        bool saved = true;
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Path.Combine(Folder, FileName), JsonSerializer.Serialize(settings, JsonOptions));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Error($"Could not save {FileName}", e);
            saved = false;
        }
        lock (Gate) _settings = settings;
        Changed?.Invoke();
        if (settings.Policy == ComputePolicy.Auto) _ = StartProbe();
        return saved;
    }

    /// <summary>Starts the probe on the thread pool unless it ran or is running (Settings calls this so it can show the adapter).</summary>
    public static Task StartProbe()
    {
        lock (Gate)
        {
            if (_probing is not null) return _probing;
            if (_state != GpuState.NotChecked) return Task.CompletedTask;
            _state = GpuState.Checking;
            _status = "Checking the GPU…";
            _probing = Task.Run(RunProbe);
        }
        Changed?.Invoke();
        lock (Gate) return _probing ?? Task.CompletedTask;
    }

    /// <summary>Settings › Compute › Try the GPU Again: forgets the sentinel and the session's failure, then probes again.</summary>
    public static Task TryAgain()
    {
        DeviceProbe.ClearSentinel(SentinelPath);
        lock (Gate)
        {
            if (_probing is not null) return _probing;
            _factory?.Dispose();
            _factory = null;
            _state = GpuState.NotChecked;
        }
        return StartProbe();
    }

    /// <summary>Tests: a data folder, a probe and a timeout, with the session state reset (null restores the app's).</summary>
    internal static void UseForTests(string? folder, Func<IGpuDevice?>? probe = null, TimeSpan? timeout = null)
    {
        lock (Gate)
        {
            _factory?.Dispose();
            _factory = null;
            _folder = folder;
            _timeout = timeout ?? DefaultProbeTimeout;
            _settings = null;
            _state = GpuState.NotChecked;
            _status = "The GPU is checked the first time a simulation runs.";
            _probing = null;
            Probe = probe ?? DawnGpuDevice.Create;
        }
    }

    private static string Folder => _folder ?? GlobalConfig.appFolder;

    private static string SentinelPath => Path.Combine(Folder, DeviceProbe.SentinelFileName);

    /// <summary>The GPU for an acquisition: probes first when needed (blocking: called on the job's thread), null when there is none.</summary>
    private static GpuDeviceFactory? WaitForGpu()
    {
        Task probing = StartProbe();
        probing.Wait();
        GpuDeviceFactory? factory;
        lock (Gate) factory = _factory;
        if (factory is { Device.IsLost: true, OffReason: null }) factory.TurnOff("The GPU was lost.");
        return factory is { IsAvailable: true } ? factory : null;
    }

    private static void RunProbe()
    {
        GpuProbeResult result;
        try
        {
            result = DeviceProbe.Run(Probe, SentinelPath, _timeout);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            result = new GpuProbeResult(GpuProbeOutcome.Failed, null, $"The GPU check could not run ({e.Message}), so the simulation runs on the CPU.");
        }
        if (result.Outcome == GpuProbeOutcome.Available) LogService.Info($"GPU ready: {result.Device!.Adapter.DisplayName}, {result.Device.Adapter.Library}");
        else LogService.Warn($"GPU not used ({result.Outcome}): {result.Explanation}");
        lock (Gate)
        {
            _probing = null;
            if (result.Device is { } device)
            {
                _factory = new GpuDeviceFactory(device);
                _factory.TurnedOff += OnTurnedOff;
                _state = GpuState.Ready;
            }
            else
            {
                _state = GpuState.Unavailable;
            }
            _status = result.Explanation;
        }
        Changed?.Invoke();
    }

    private static void OnTurnedOff(string reason)
    {
        lock (Gate)
        {
            _state = GpuState.TurnedOff;
            _status = $"{reason} The GPU is off until you try it again or restart Olympus.";
        }
        LogService.Warn($"GPU turned off for the session: {reason}");
        UserNotices.Warn("GPU turned off", $"{reason} The simulation finished on the CPU; the GPU stays off until you try it again in Settings or restart Olympus.");
        Changed?.Invoke();
    }

    private static ComputeSettings Load()
    {
        var path = Path.Combine(Folder, FileName);
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<ComputeSettings>(File.ReadAllText(path), JsonOptions) is { } read)
                return read.Policy == ComputePolicy.CpuOnly ? read : new ComputeSettings(ComputePolicy.Auto);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            LogService.Warn($"Using Auto compute ({FileName} unreadable)", e);
        }
        return new ComputeSettings(ComputePolicy.Auto);
    }

    /// <summary>The GPU handed to the library: probes on first use (on the resolving thread) and passes the operators through.</summary>
    private sealed class SessionGpu : IGpuDeviceFactory
    {
        public string Name
        {
            get
            {
                lock (Gate) return _factory?.Name ?? "WebGPU";
            }
        }

        public bool IsAvailable => WaitForGpu() is not null;

        public OperatorSet Operators(OperatorSet cpu) => WaitForGpu()?.Operators(cpu) ?? cpu;
    }
}
