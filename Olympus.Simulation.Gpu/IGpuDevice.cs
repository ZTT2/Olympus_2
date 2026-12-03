namespace Olympus.Simulation.Gpu;

/// <summary>A GPU buffer (storage, copy source and copy destination); its size is a multiple of 4 bytes.</summary>
public interface IGpuBuffer : IDisposable
{
    /// <summary>Size in bytes.</summary>
    ulong SizeBytes { get; }
}

/// <summary>A compiled compute pipeline (one WGSL entry point, bind group 0, layout taken from the shader).</summary>
public interface IGpuPipeline : IDisposable
{
    /// <summary>Wall time of shader compilation and pipeline creation, ms.</summary>
    double CompileMs { get; }
}

/// <summary>One storage-buffer binding of bind group 0; a size of 0 binds the rest of the buffer from the offset (bytes).</summary>
public readonly record struct GpuBinding(uint Binding, IGpuBuffer Buffer, ulong OffsetBytes = 0, ulong SizeBytes = 0);

/// <summary>The device limits the operators size their dispatches by (bytes or counts, as the WebGPU limits of the same names).</summary>
public sealed record GpuLimits(ulong MaxStorageBufferBindingSize, ulong MaxBufferSize, uint MaxStorageBuffersPerShaderStage,
    uint MaxComputeInvocationsPerWorkgroup, uint MaxComputeWorkgroupsPerDimension, uint MinStorageBufferOffsetAlignment)
{
    /// <summary>The WebGPU specification's default limits: what a device gets when it requests none (the operators stay within them).</summary>
    public static GpuLimits WebGpuDefaults { get; } = new(128UL << 20, 256UL << 20, 8, 256, 65535, 256);
}

/// <summary>What the adapter is: shown in Settings › Compute and written to each study's fingerprint.</summary>
/// <param name="Name">Human-readable adapter name, e.g. "NVIDIA GeForce RTX 5080".</param>
/// <param name="Backend">The native API under WebGPU (D3D12, Metal, Vulkan).</param>
/// <param name="Vendor">Vendor text as the adapter reports it.</param>
/// <param name="Driver">Driver description as the adapter reports it.</param>
/// <param name="Library">The WebGPU implementation and its version.</param>
/// <param name="ShaderF16Offered">True when the adapter offers the optional <c>shader-f16</c> feature (never required).</param>
public sealed record GpuAdapterInfo(string Name, string Backend, string Vendor, string Driver, string Library, bool ShaderF16Offered)
{
    /// <summary>"NVIDIA GeForce RTX 5080 (D3D12)".</summary>
    public string DisplayName => string.IsNullOrWhiteSpace(Backend) ? Name : $"{Name} ({Backend})";
}

/// <summary>
/// The GPU surface the simulation needs (plan §2.4: about ten methods, core WebGPU only, default limits but the buffer sizes: D177). <see cref="Dispatch"/> records
/// into a pending command encoder, <see cref="Submit"/> sends it, <see cref="WaitIdle"/> blocks until the queue is done, and
/// <see cref="Upload{T}"/> is ordered before the next submit. <see cref="Download{T}"/> submits pending work and blocks until the copy
/// is mapped. Not thread-safe: one caller at a time. After a device loss (or a hang past the device's timeout) every call throws
/// <see cref="GpuDeviceLostException"/>.
/// </summary>
public interface IGpuDevice : IDisposable
{
    /// <summary>The adapter the device runs on.</summary>
    GpuAdapterInfo Adapter { get; }

    /// <summary>The device's limits: the WebGPU defaults, except the storage-binding and buffer sizes, which are the adapter's (D177).</summary>
    GpuLimits Limits { get; }

    /// <summary>True once the device is lost; it never recovers.</summary>
    bool IsLost { get; }

    /// <summary>Creates a zeroed buffer of at least <paramref name="sizeBytes"/> bytes (rounded up to 4).</summary>
    IGpuBuffer CreateBuffer(ulong sizeBytes, string label);

    /// <summary>Writes <paramref name="data"/> at <paramref name="offsetBytes"/> (a multiple of 4).</summary>
    void Upload<T>(IGpuBuffer buffer, ReadOnlySpan<T> data, ulong offsetBytes = 0) where T : unmanaged;

    /// <summary>Reads <paramref name="destination"/>.Length elements from <paramref name="offsetBytes"/> (a multiple of 4), after all submitted work.</summary>
    void Download<T>(IGpuBuffer buffer, Span<T> destination, ulong offsetBytes = 0) where T : unmanaged;

    /// <summary>Compiles <paramref name="wgsl"/>'s <paramref name="entryPoint"/>; throws <see cref="InvalidOperationException"/> with the compiler's messages on an error.</summary>
    IGpuPipeline CreatePipeline(string wgsl, string entryPoint, string label);

    /// <summary>Records one dispatch of <paramref name="x"/> × <paramref name="y"/> × <paramref name="z"/> workgroups with these bindings.</summary>
    void Dispatch(IGpuPipeline pipeline, ReadOnlySpan<GpuBinding> bindings, uint x, uint y = 1, uint z = 1);

    /// <summary>Submits the recorded work.</summary>
    void Submit();

    /// <summary>Submits the recorded work and blocks until the queue has finished it.</summary>
    void WaitIdle();

    /// <summary>
    /// Drops the recorded work without submitting it (a call that failed or was cancelled part-way: its passes may bind buffers it has
    /// since destroyed). Never throws, also after a device loss.
    /// </summary>
    void DiscardPending();
}
