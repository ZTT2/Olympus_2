namespace Olympus.Simulation.Compute;

/// <summary>Where the simulation's operators run.</summary>
public enum ComputePolicy
{
    /// <summary>The GPU when a factory is given and a device is available, else the CPU.</summary>
    Auto,
    /// <summary>Always the CPU.</summary>
    CpuOnly,
    /// <summary>The GPU, failing when none is available.</summary>
    GpuRequired,
}

/// <summary>The back end an operator runs on.</summary>
public enum ComputeBackend
{
    /// <summary>Managed CPU code (multi-threaded).</summary>
    Cpu,
    /// <summary>A GPU device (Olympus.Simulation.Gpu, Phase 7).</summary>
    Gpu,
}

/// <summary>
/// The simulation's GPU: declared here so the core library can accept one without referencing the GPU library; implemented in
/// Olympus.Simulation.Gpu (<c>GpuDeviceFactory</c>, Phase 7) and built by the app (<c>ComputeSetup</c>).
/// </summary>
public interface IGpuDeviceFactory
{
    /// <summary>Human-readable name of the GPU and its API, e.g. "WebGPU on NVIDIA GeForce RTX 5080 (D3D12)".</summary>
    string Name { get; }

    /// <summary>True while a usable device is present (false once it is lost or turned off).</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// <paramref name="cpu"/> with every operator that has a GPU twin replaced by it; each twin finishes its call on the CPU operator it
    /// replaces when the device is lost.
    /// </summary>
    OperatorSet Operators(OperatorSet cpu);
}

/// <summary>The compute choice of one simulation run (plan §2.4).</summary>
/// <param name="Policy">Where the operators run.</param>
/// <param name="Gpu">The GPU device factory, or null for CPU only.</param>
/// <param name="MaxThreads">At most this many CPU threads (≤ 0 = all cores); no result depends on it.</param>
public sealed record ComputeOptions(ComputePolicy Policy, IGpuDeviceFactory? Gpu, int MaxThreads)
{
    /// <summary>Where generated scatter kernel tables are kept (e.g. a <see cref="Physics.Ct.DirectoryScatterKernelCache"/>); one per-process memory cache when null.</summary>
    public Physics.Ct.IScatterKernelCache? ScatterKernels { get; init; }

    /// <summary>Auto policy, no GPU, all cores.</summary>
    public static ComputeOptions Default { get; } = new(ComputePolicy.Auto, null, 0);
}

/// <summary>The operators of one run, resolved from <see cref="ComputeOptions"/> by <see cref="ComputeResolver.Resolve"/>.</summary>
public sealed record OperatorSet(IForwardProjector ForwardProjector, IPhotonTransport PhotonTransport, IDetectorResponse DetectorResponse,
    INoiseOperator Noise, IBackprojector Backprojector)
{
    /// <summary>The OS-SART reconstruction of the OS-SART recipes (the CPU one on all cores unless set).</summary>
    public IOsSartReconstructor OsSart { get; init; } = new CpuOsSart(0);
}

/// <summary>
/// The one entry point that turns <see cref="ComputeOptions"/> into an <see cref="OperatorSet"/> (named ComputeResolver, not Compute, so
/// that it does not clash with this namespace inside Olympus.Simulation).
/// </summary>
public static class ComputeResolver
{
    /// <summary>The kernel tables of this process when the options name no cache (a table takes about two minutes to generate).</summary>
    private static readonly Physics.Ct.MemoryScatterKernelCache ProcessKernels = new();

    /// <summary>
    /// The operators for <paramref name="options"/>: the GPU twins (<see cref="IGpuDeviceFactory.Operators"/>, CPU operators where an
    /// operation has none) when the policy is <see cref="ComputePolicy.Auto"/> or <see cref="ComputePolicy.GpuRequired"/> and the
    /// factory has a usable device; otherwise every operator is the CPU one. <see cref="ComputePolicy.GpuRequired"/> without a device throws.
    /// </summary>
    public static OperatorSet Resolve(ComputeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        bool gpu = options.Policy != ComputePolicy.CpuOnly && options.Gpu is { IsAvailable: true };
        if (options.Policy == ComputePolicy.GpuRequired && !gpu)
            throw new InvalidOperationException("A GPU was required but no GPU device is available.");
        var cpu = new OperatorSet(new CpuForwardProjector(options.MaxThreads), new CpuPhotonTransport(options.MaxThreads, options.ScatterKernels ?? ProcessKernels),
            new CpuDetectorResponse(options.MaxThreads),
            new CpuQuantumNoise(options.MaxThreads), new CpuBackprojector(options.MaxThreads)) { OsSart = new CpuOsSart(options.MaxThreads) };
        return gpu ? options.Gpu!.Operators(cpu) : cpu;
    }
}
