using Olympus.Simulation.Compute;
using Olympus.Simulation.Gpu.Operators;

namespace Olympus.Simulation.Gpu;

/// <summary>
/// The simulation's GPU for one app session: one open <see cref="IGpuDevice"/>, the GPU twins of the CPU operators, and the switch
/// that turns the GPU off for the rest of the session when the device is lost (<see cref="TurnedOff"/> tells the app, which shows a
/// notice). The operators share <see cref="Gate"/>, so one GPU job runs at a time. With a sentinel path, each operator's first GPU run
/// of the session is guarded like the probe (<see cref="Guarded{T}"/>): a driver that crashes Olympus on its first dispatch leaves the
/// sentinel, and the next start keeps the GPU off instead of crashing on every study.
/// </summary>
public sealed class GpuDeviceFactory : IGpuDeviceFactory, IDisposable
{
    private readonly Lock _stateGate = new();
    private readonly HashSet<string> _proven = [];
    private readonly string? _sentinelPath;
    private string? _offReason;
    private bool _closed, _deviceDisposed;

    /// <summary>
    /// Wraps an open device (from <see cref="DeviceProbe"/>); <paramref name="sentinelPath"/> is the operators' first-run crash sentinel
    /// (<see cref="DeviceProbe.RunSentinelPath"/>, beside the probe's), which the next probe reads (null: no guard, as in the GPU tests).
    /// </summary>
    public GpuDeviceFactory(IGpuDevice device, string? sentinelPath = null)
    {
        ArgumentNullException.ThrowIfNull(device);
        Device = device;
        _sentinelPath = sentinelPath;
    }

    /// <summary>Raised once, with the reason, when the GPU is turned off for the session (device lost or hung); may come from any thread.</summary>
    public event Action<string>? TurnedOff;

    /// <summary>The open device.</summary>
    public IGpuDevice Device { get; }

    /// <summary>Held by a GPU operator for its whole call (the device's command encoder is shared).</summary>
    internal Lock Gate { get; } = new();

    /// <inheritdoc />
    public string Name => $"WebGPU on {Device.Adapter.DisplayName}";

    /// <inheritdoc />
    public bool IsAvailable
    {
        get
        {
            lock (_stateGate) return _offReason is null && !_closed && !Device.IsLost;
        }
    }

    /// <summary>Why the GPU was turned off, or null while it is on.</summary>
    public string? OffReason
    {
        get
        {
            lock (_stateGate) return _offReason;
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// The twins that are faster than their CPU operator in a Release build (the user's rule, 2026-11-16: a GPU operator ships if it is
    /// faster at all; timings compare only in Release, architecture D112): the analytic projector (its scene from
    /// <see cref="RayCastScene.Of"/>), the Monte Carlo transport, the backprojector and OS-SART.
    /// </remarks>
    public OperatorSet Operators(OperatorSet cpu)
    {
        ArgumentNullException.ThrowIfNull(cpu);
        return cpu with
        {
            ForwardProjector = new AnalyticProjectorGpu(this, cpu.ForwardProjector, RayCastScene.Of),
            PhotonTransport = new TransportGpu(this, cpu.PhotonTransport),
            Backprojector = new BackprojectorGpu(this, cpu.Backprojector),
            OsSart = new OsSartGpu(this, cpu.OsSart),
        };
    }

    /// <summary>Turns the GPU off for the rest of the session (first reason wins) and raises <see cref="TurnedOff"/> once.</summary>
    public void TurnOff(string reason)
    {
        lock (_stateGate)
        {
            if (_offReason is not null) return;
            _offReason = reason;
        }
        TurnedOff?.Invoke(reason);
    }

    /// <summary>
    /// Runs <paramref name="work"/> (an operator's GPU call, under <see cref="Gate"/>). The first call of operator <paramref name="name"/>
    /// this session writes the crash sentinel first and deletes it when the call returns or throws; only a call that takes the process
    /// down leaves it. Later calls of the same operator run unguarded.
    /// </summary>
    internal T Guarded<T>(string name, Func<T> work)
    {
        if (_sentinelPath is null || _proven.Contains(name)) return work();
        bool written = TryWriteSentinel($"GPU run of {name} (its first this session)");
        try
        {
            T result = work();
            _proven.Add(name);
            return result;
        }
        finally
        {
            if (written) DeviceProbe.DeleteSentinel(_sentinelPath);
        }
    }

    /// <summary>
    /// Closes the GPU for this session without a notice (the user chose CPU only, or Try the GPU Again opens a new one): <see cref="IsAvailable"/>
    /// is false at once, so no new GPU call starts. The device is disposed now when no operator holds <see cref="Gate"/>, otherwise by
    /// that operator as its call ends (<see cref="DisposeDeviceIfClosed"/>, then <see cref="DisposeDeviceIfClosedAndFree"/>), so a running
    /// call never loses its device and the caller (the UI thread) never waits for a job.
    /// </summary>
    public void Dispose()
    {
        lock (_stateGate)
        {
            if (_closed) return;
            _closed = true;
        }
        DisposeDeviceIfClosedAndFree();
    }

    /// <summary>
    /// Disposes the device of a closed factory when no call holds <see cref="Gate"/>: from <see cref="Dispose"/>, and from an operator
    /// after it has left the gate (a close that came after the operator's own check, before it let go, is not missed). Not on a thread
    /// that holds the gate (it is reentrant): that thread's operator disposes the device as its call ends.
    /// </summary>
    internal void DisposeDeviceIfClosedAndFree()
    {
        lock (_stateGate)
        {
            if (!_closed || _deviceDisposed) return;
        }
        if (Gate.IsHeldByCurrentThread || !Gate.TryEnter()) return;
        try
        {
            DisposeDeviceIfClosed();
        }
        finally
        {
            Gate.Exit();
        }
    }

    /// <summary>Disposes the device once the factory is closed; called holding <see cref="Gate"/>.</summary>
    internal void DisposeDeviceIfClosed()
    {
        lock (_stateGate)
        {
            if (!_closed || _deviceDisposed) return;
            _deviceDisposed = true;
        }
        Device.Dispose();
    }

    private bool TryWriteSentinel(string activity)
    {
        try
        {
            DeviceProbe.WriteSentinel(_sentinelPath!, activity);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false; // no sentinel: the call still runs (the guard is a safety net, not a precondition)
        }
    }
}
