using Olympus.Simulation.Compute;
using Olympus.Simulation.Gpu.Operators;

namespace Olympus.Simulation.Gpu;

/// <summary>
/// The simulation's GPU for one app session: one open <see cref="IGpuDevice"/>, the GPU twins of the CPU operators, and the switch
/// that turns the GPU off for the rest of the session when the device is lost (<see cref="TurnedOff"/> tells the app, which shows a
/// notice). The operators share <see cref="Gate"/>, so one GPU job runs at a time.
/// </summary>
public sealed class GpuDeviceFactory : IGpuDeviceFactory, IDisposable
{
    private readonly Lock _stateGate = new();
    private string? _offReason;

    /// <summary>Wraps an open device (from <see cref="DeviceProbe"/>).</summary>
    public GpuDeviceFactory(IGpuDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        Device = device;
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
            lock (_stateGate) return _offReason is null && !Device.IsLost;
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
    /// The backprojector only, for now: <see cref="AnalyticProjectorGpu"/> joins when the library can describe a compiled phantom as a
    /// <see cref="RayCastScene"/> (it needs read access to the compiled solids' sizes and placements).
    /// </remarks>
    public OperatorSet Operators(OperatorSet cpu)
    {
        ArgumentNullException.ThrowIfNull(cpu);
        return cpu with { Backprojector = new BackprojectorGpu(this, cpu.Backprojector) };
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

    /// <inheritdoc />
    public void Dispose() => Device.Dispose();
}
