using Olympus.Simulation.Compute;

namespace Olympus.Simulation.Gpu.Operators;

/// <summary>
/// Shared behaviour of the GPU twins: the same name and version as the CPU operator they replace (the same algorithm), the backend and
/// API for the fingerprint, and the safety net — a call that fails on the GPU (a lost device or any other GPU error) turns the GPU off
/// for the session and finishes on the CPU twin, so the job still completes (plan §2.4). <see cref="Backend"/> is the GPU (the operator's identity in stage keys);
/// <see cref="LastCallBackend"/> and <see cref="LastCallApi"/> say where the latest call ran (the CPU for a call that fell back or that
/// the GPU does not cover, and once the GPU is off). Each call is also recorded in the stage's <see cref="ComputeCallLog"/>, which is
/// what the fingerprint reads, so a stage that fell back mid-job is fingerprinted as CPU and a stage never takes another's call.
/// </summary>
public abstract class GpuOperator<TCpu>(GpuDeviceFactory gpu, TCpu cpu) : IComputeOperator where TCpu : IComputeOperator
{
    private volatile bool _lastCallOnCpu;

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
    public ComputeBackend LastCallBackend => _lastCallOnCpu || !Gpu.IsAvailable ? ComputeBackend.Cpu : ComputeBackend.Gpu;

    /// <inheritdoc />
    public string LastCallApi => LastCallBackend == ComputeBackend.Cpu ? Cpu.Api : Api;

    /// <inheritdoc />
    public bool IsPlaceholder => false;

    /// <summary>
    /// Runs <paramref name="onGpu"/> holding the device, or <paramref name="onCpu"/> when the GPU is off or was closed while the call
    /// waited for it. The operator's first GPU run of the session is guarded by the crash sentinel (<see cref="GpuDeviceFactory.Guarded{T}"/>).
    /// Any failure drops the work the call recorded but did not submit (<see cref="IGpuDevice.DiscardPending"/>), so the next GPU job
    /// never submits a pass of this one. Cancellation then passes through; a call too big for the device (<see cref="GpuCapacityException"/>)
    /// finishes with <paramref name="onCpu"/> and leaves the GPU on; any other failure (a lost device, a shader that does not compile, a
    /// rejected bind group) turns the GPU off for the session with the reason and the call finishes with <paramref name="onCpu"/>.
    /// </summary>
    protected T Run<T>(Func<T> onGpu, Func<T> onCpu)
    {
        ArgumentNullException.ThrowIfNull(onGpu);
        ArgumentNullException.ThrowIfNull(onCpu);
        if (!Gpu.IsAvailable) return OnCpu(onCpu);
        T result = default!;
        bool ran = false;
        try
        {
            lock (Gpu.Gate)
            {
                try
                {
                    // closed or turned off while this call waited for the gate: the CPU runs it (outside the gate, below)
                    if (Gpu.IsAvailable)
                    {
                        result = Gpu.Guarded(Name, onGpu);
                        ran = true;
                    }
                }
                catch
                {
                    Gpu.Device.DiscardPending();
                    throw;
                }
                finally
                {
                    Gpu.DisposeDeviceIfClosed();
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (GpuCapacityException)
        {
            return OnCpu(onCpu);
        }
        catch (Exception e)
        {
            Gpu.TurnOff(e is GpuDeviceLostException ? $"{e.Message} ({Name} on the GPU)" : $"The GPU failed: {e.Message} ({Name} on the GPU)");
            return OnCpu(onCpu);
        }
        finally
        {
            Gpu.DisposeDeviceIfClosedAndFree(); // a close that landed after the check inside the gate
        }
        if (!ran) return OnCpu(onCpu);
        _lastCallOnCpu = false;
        ComputeCallLog.Record(this, ComputeBackend.Gpu, Api);
        return result;
    }

    /// <summary>
    /// <see cref="Run{T}(Func{T}, Func{T})"/> for a call that reports progress: both attempts receive one never-decreasing wrapper of
    /// <paramref name="progress"/>, so a CPU rerun after a part-way GPU failure does not take the bar back to 0.
    /// </summary>
    protected T Run<T>(IProgress<double>? progress, Func<IProgress<double>?, T> onGpu, Func<IProgress<double>?, T> onCpu)
    {
        ArgumentNullException.ThrowIfNull(onGpu);
        ArgumentNullException.ThrowIfNull(onCpu);
        IProgress<double>? monotonic = progress is null ? null : new MonotonicProgress(progress);
        return Run(() => onGpu(monotonic), () => onCpu(monotonic));
    }

    /// <summary>Forwards a report only when it is higher than every earlier one (one lock, so threads cannot reorder reports).</summary>
    private sealed class MonotonicProgress(IProgress<double> inner) : IProgress<double>
    {
        private readonly Lock _gate = new();
        private double _reported = double.NegativeInfinity;

        public void Report(double value)
        {
            lock (_gate)
            {
                if (!(value > _reported)) return;
                _reported = value;
                inner.Report(value);
            }
        }
    }

    /// <summary>Runs <paramref name="onCpu"/> on the CPU twin for a call the GPU does not take (a size or setting it does not cover), and records it.</summary>
    protected T OnCpu<T>(Func<T> onCpu)
    {
        ArgumentNullException.ThrowIfNull(onCpu);
        _lastCallOnCpu = true;
        ComputeCallLog.Record(this, ComputeBackend.Cpu, Cpu.Api);
        return onCpu();
    }

    /// <summary>
    /// Runs <paramref name="onCpu"/> on the CPU twin for work that is on the CPU by design (the scatter kernel tables), not a fallback:
    /// it is recorded so that it does not override the stage's GPU calls (<see cref="ComputeCallLog.RecordByDesign"/>).
    /// </summary>
    protected T OnCpuByDesign<T>(Func<T> onCpu)
    {
        ArgumentNullException.ThrowIfNull(onCpu);
        _lastCallOnCpu = true;
        ComputeCallLog.RecordByDesign(this, Cpu.Api);
        return onCpu();
    }
}
