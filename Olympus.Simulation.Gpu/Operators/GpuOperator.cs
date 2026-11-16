using Olympus.Simulation.Compute;

namespace Olympus.Simulation.Gpu.Operators;

/// <summary>
/// Shared behaviour of the GPU twins: the same name and version as the CPU operator they replace (the same algorithm), the GPU
/// backend and API for the fingerprint, and the safety net — a call that loses the device turns the GPU off for the session and
/// finishes on the CPU twin, so the job still completes (plan §2.4).
/// </summary>
public abstract class GpuOperator<TCpu>(GpuDeviceFactory gpu, TCpu cpu) : IComputeOperator where TCpu : IComputeOperator
{
    /// <summary>The device and its session state.</summary>
    protected GpuDeviceFactory Gpu { get; } = gpu ?? throw new ArgumentNullException(nameof(gpu));

    /// <summary>The CPU operator this one replaces (and falls back to).</summary>
    protected TCpu Cpu { get; } = cpu ?? throw new ArgumentNullException(nameof(cpu));

    /// <inheritdoc />
    public string Name => Cpu.Name;

    /// <inheritdoc />
    public string Version => Cpu.Version;

    /// <inheritdoc />
    public ComputeBackend Backend => ComputeBackend.Gpu;

    /// <inheritdoc />
    public string Api => $"WebGPU, {Gpu.Device.Adapter.Library}, {Gpu.Device.Adapter.DisplayName}";

    /// <inheritdoc />
    public bool IsPlaceholder => false;

    /// <summary>
    /// Runs <paramref name="onGpu"/> holding the device, or <paramref name="onCpu"/> when the GPU is off; a lost device turns the GPU
    /// off and the call finishes with <paramref name="onCpu"/>. Cancellation passes through.
    /// </summary>
    protected T Run<T>(Func<T> onGpu, Func<T> onCpu)
    {
        ArgumentNullException.ThrowIfNull(onGpu);
        ArgumentNullException.ThrowIfNull(onCpu);
        if (!Gpu.IsAvailable) return onCpu();
        try
        {
            lock (Gpu.Gate) return onGpu();
        }
        catch (GpuDeviceLostException e)
        {
            Gpu.TurnOff($"{e.Message} ({Name} on the GPU)");
            return onCpu();
        }
    }
}
