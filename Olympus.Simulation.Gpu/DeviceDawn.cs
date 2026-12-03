using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using WebGpuSharp;
using WebGpuSharp.Marshalling;
using WBuffer = WebGpuSharp.Buffer;

namespace Olympus.Simulation.Gpu;

/// <summary>
/// <see cref="IGpuDevice"/> on Dawn through WebGPUSharp (plan decision P11): the high-performance adapter, core features, default
/// limits except the two buffer sizes, raised to the adapter's (D177). Every wait happens on the calling thread with <c>WaitAny</c> and a timeout (<see cref="WaitTimeout"/>, after which the
/// device counts as lost): queue idle by <c>OnSubmittedWorkSync</c>, read-backs by <c>MapSync</c> with its timeout unit corrected
/// (see <see cref="MapForReading"/>) — never WebGPUSharp's callback forms, which complete on the thread pool and stall while a CPU
/// stage keeps it busy. Every call is serialised by one lock. No platform-specific calls: the same code runs on D3D12 (Windows) and
/// Metal (macOS).
/// </summary>
public sealed class DawnGpuDevice : IGpuDevice
{
    /// <summary>
    /// The longest a queue wait or buffer map may take before the device counts as hung: far above a ≤ 50 ms submit (plan §2.4) and
    /// above the 2 s Windows display-driver timeout after which the OS resets the GPU anyway.
    /// </summary>
    public static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The longest a shader compile and pipeline creation may take before the device counts as hung. <c>CreateComputePipelineSync</c>
    /// takes no timeout, so the compile runs on its own thread and is abandoned after this; a cold driver compiles the transport shader
    /// in a few seconds at most.
    /// </summary>
    public static readonly TimeSpan CompileTimeout = TimeSpan.FromSeconds(30);

    private const ulong NanosecondsPerSecond = 1_000_000_000UL;
    private const uint CopyAlignmentBytes = 4; // WebGPU: buffer sizes, offsets and copy sizes are multiples of 4

    private readonly Lock _gate = new();
    private readonly Instance _instance;
    private readonly Device _device;
    private readonly Queue _queue;
    private CommandEncoder? _encoder;
    private WBuffer? _staging;
    private ulong _stagingSize;
    private volatile string? _lostReason;
    private bool _disposed, _compileAbandoned;

    private DawnGpuDevice(Instance instance, Adapter adapter)
    {
        _instance = instance;
        AdapterInfo info = adapter.GetInfo();
        Adapter = new GpuAdapterInfo(info.Device ?? "Unnamed GPU", info.BackendType.ToString(), info.Vendor ?? "", info.Description ?? "",
            $"Dawn (WebGPUSharp {typeof(WebGPU).Assembly.GetName().Version?.ToString(3) ?? "?"})", adapter.HasFeature(FeatureName.ShaderF16));
        // every limit at the WebGPU default except the two buffer sizes, raised to what the adapter supports: a whole anatomy grid
        // for the photon transport needs more than the default 128 MiB storage binding (D177); an adapter that reports none gets the defaults
        Limits? supported = adapter.GetLimits();
        Limits? required = supported is { } s
            ? new Limits { MaxStorageBufferBindingSize = s.MaxStorageBufferBindingSize, MaxBufferSize = s.MaxBufferSize }
            : null;
        var descriptor = new DeviceDescriptor
        {
            RequiredLimits = required,
            UncapturedErrorCallback = (type, message) => OnUncapturedError(type, Encoding.UTF8.GetString(message)),
            DeviceLostCallback = (reason, message) =>
            {
                if (reason is not (DeviceLostReason.Destroyed or DeviceLostReason.CallbackCancelled))
                    _lostReason ??= $"The GPU was lost ({reason}): {Encoding.UTF8.GetString(message)}";
            },
        };
        _device = adapter.RequestDeviceSync(in descriptor, TimeoutNs(WaitTimeout))
            ?? throw new InvalidOperationException("The GPU adapter did not create a device.");
        _queue = _device.GetQueue();
        Limits l = _device.GetLimits();
        Limits = new GpuLimits(l.MaxStorageBufferBindingSize, l.MaxBufferSize, l.MaxStorageBuffersPerShaderStage,
            l.MaxComputeInvocationsPerWorkgroup, l.MaxComputeWorkgroupsPerDimension, l.MinStorageBufferOffsetAlignment);
    }

    /// <inheritdoc />
    public GpuAdapterInfo Adapter { get; }

    /// <inheritdoc />
    public GpuLimits Limits { get; }

    /// <inheritdoc />
    public bool IsLost => _lostReason is not null;

    /// <summary>
    /// Opens the high-performance adapter's device; null when the system has no WebGPU adapter. Blocks (the caller runs it off the UI
    /// thread, with its own timeout and crash sentinel: see the app's ComputeSetup).
    /// </summary>
    public static DawnGpuDevice? Create()
    {
        Span<InstanceFeatureName> features = [InstanceFeatureName.TimedWaitAny];
        var instanceDescriptor = new InstanceDescriptor { RequiredFeatures = features };
        Instance instance = WebGPU.CreateInstance(in instanceDescriptor) ?? throw new InvalidOperationException("WebGPU could not start (no instance).");
        var options = new RequestAdapterOptions { PowerPreference = PowerPreference.HighPerformance, FeatureLevel = FeatureLevel.Core, CompatibleSurface = null! };
        Adapter? adapter = instance.RequestAdapterSync(in options, TimeoutNs(WaitTimeout));
        return adapter is null ? null : new DawnGpuDevice(instance, adapter);
    }

    /// <inheritdoc />
    public IGpuBuffer CreateBuffer(ulong sizeBytes, string label)
    {
        lock (_gate)
        {
            ThrowIfUnusable();
            ulong size = Math.Max(CopyAlignmentBytes, RoundUp(sizeBytes));
            GpuCapacityException.ThrowIfOver(size, Limits.MaxBufferSize, $"The buffer {label}");
            var descriptor = new BufferDescriptor { Usage = BufferUsage.Storage | BufferUsage.CopySrc | BufferUsage.CopyDst, Size = size, Label = new WGPURefText(label) };
            WBuffer buffer = _device.CreateBuffer(ref descriptor) ?? throw Lost($"The GPU could not allocate {size} bytes for {label}.");
            return new DawnBuffer(buffer, size);
        }
    }

    /// <inheritdoc />
    public void Upload<T>(IGpuBuffer buffer, ReadOnlySpan<T> data, ulong offsetBytes = 0) where T : unmanaged
    {
        lock (_gate)
        {
            ThrowIfUnusable();
            if (MemoryMarshal.AsBytes(data).Length % CopyAlignmentBytes != 0) throw new ArgumentException("Uploads must be a multiple of 4 bytes.", nameof(data));
            _queue.WriteBuffer(Native(buffer), offsetBytes, data);
        }
    }

    /// <inheritdoc />
    public void Download<T>(IGpuBuffer buffer, Span<T> destination, ulong offsetBytes = 0) where T : unmanaged
    {
        lock (_gate)
        {
            ThrowIfUnusable();
            int bytes = MemoryMarshal.AsBytes(destination).Length;
            ulong rounded = RoundUp((ulong)bytes);
            if (rounded == 0) return;
            if (_staging is null || _stagingSize < rounded)
            {
                _staging?.Destroy();
                var descriptor = new BufferDescriptor { Usage = BufferUsage.MapRead | BufferUsage.CopyDst, Size = rounded, Label = new WGPURefText("olympus-readback") };
                _staging = _device.CreateBuffer(ref descriptor) ?? throw Lost($"The GPU could not allocate a {rounded}-byte read-back buffer.");
                _stagingSize = rounded;
            }
            CommandEncoder encoder = _encoder ??= _device.CreateCommandEncoder();
            encoder.CopyBufferToBuffer(Native(buffer), offsetBytes, _staging, 0, rounded);
            SubmitLocked();
            MapForReading(_staging, rounded);
            byte[] copy = new byte[bytes];
            _staging.GetConstMappedRange<byte>(0, (nuint)rounded, span => span[..bytes].CopyTo(copy));
            _staging.Unmap();
            copy.CopyTo(MemoryMarshal.AsBytes(destination));
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// The compile runs on a thread of its own, waited for at most <see cref="CompileTimeout"/> (the native call takes no timeout): a
    /// compile that hangs marks the device lost and is abandoned, so the job falls back to the CPU instead of hanging. The error scope is
    /// pushed and popped on that same thread, so it captures the compile's errors whether the implementation keeps error scopes per thread
    /// or per device. Nothing else uses the device meanwhile: the caller holds the device's lock until the compile returns or is abandoned.
    /// </remarks>
    public IGpuPipeline CreatePipeline(string wgsl, string entryPoint, string label)
    {
        lock (_gate)
        {
            ThrowIfUnusable();
            IGpuPipeline? pipeline = null;
            Exception? error = null;
            var finished = new ManualResetEventSlim();
            var thread = new Thread(() =>
            {
                try
                {
                    pipeline = CompileLocked(wgsl, entryPoint, label);
                }
                catch (Exception e)
                {
                    error = e;
                }
                finished.Set();
            })
            { IsBackground = true, Name = "Olympus GPU shader compile" };
            thread.Start();
            if (!finished.Wait(CompileTimeout))
            {
                _compileAbandoned = true;
                throw Lost($"The GPU did not compile the shader {label} within {CompileTimeout.TotalSeconds:F0} s.");
            }
            finished.Dispose();
            if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
            return pipeline!;
        }
    }

    /// <summary>Compiles one entry point and creates its pipeline (on the compile thread, while the caller holds the device's lock).</summary>
    private DawnPipeline CompileLocked(string wgsl, string entryPoint, string label)
    {
        var sw = Stopwatch.StartNew();
        _device.PushErrorScope(ErrorFilter.Validation);
        var source = new ShaderModuleWGSLDescriptor { Code = new WGPURefText(wgsl) };
        ShaderModule module = _device.CreateShaderModuleWGSL(new WGPURefText(label), in source)
            ?? throw new InvalidOperationException($"The GPU could not create the shader module {label}.");
        var messages = new List<string>();
        module.GetCompilationInfoSync((_, info) =>
        {
            foreach (var m in info) messages.Add($"{m.Type} {m.LineNum}:{m.LinePos} {Encoding.UTF8.GetString(m.Message)}");
        }, TimeoutNs(WaitTimeout));
        var descriptor = new ComputePipelineDescriptor
        {
            Label = new WGPURefText(label),
            Compute = new ComputeState { Module = module, EntryPoint = new WGPURefText(entryPoint) },
        };
        ComputePipeline? pipeline = _device.CreateComputePipelineSync(in descriptor);
        (ErrorType error, var errorMessage) = _device.PopErrorScopeSync(TimeoutNs(WaitTimeout));
        ThrowIfUnusable();
        if (pipeline is null || error != ErrorType.NoError)
            throw new InvalidOperationException($"The shader {label} did not compile ({error}: {errorMessage}). {string.Join(" | ", messages)}");
        return new DawnPipeline(pipeline, pipeline.GetBindGroupLayout(0), sw.Elapsed.TotalMilliseconds);
    }

    /// <inheritdoc />
    public void Dispatch(IGpuPipeline pipeline, ReadOnlySpan<GpuBinding> bindings, uint x, uint y = 1, uint z = 1)
    {
        lock (_gate)
        {
            ThrowIfUnusable();
            var p = (DawnPipeline)pipeline;
            var entries = new BindGroupEntry[bindings.Length];
            for (int i = 0; i < bindings.Length; i++)
            {
                var b = (DawnBuffer)bindings[i].Buffer;
                ulong size = bindings[i].SizeBytes != 0 ? bindings[i].SizeBytes : b.SizeBytes - bindings[i].OffsetBytes;
                GpuCapacityException.ThrowIfOver(size, Limits.MaxStorageBufferBindingSize, $"Binding {bindings[i].Binding}");
                entries[i] = new BindGroupEntry { Binding = bindings[i].Binding, Buffer = b.Native, Offset = bindings[i].OffsetBytes, Size = size };
            }
            var groupDescriptor = new BindGroupDescriptor { Layout = p.Layout, Entries = entries };
            BindGroup group = _device.CreateBindGroup(in groupDescriptor) ?? throw new InvalidOperationException("The GPU rejected a bind group.");
            CommandEncoder encoder = _encoder ??= _device.CreateCommandEncoder();
            ComputePassEncoder pass = encoder.BeginComputePass();
            pass.SetPipeline(p.Native);
            pass.SetBindGroup(0, group);
            pass.DispatchWorkgroups(x, y, z);
            pass.End();
        }
    }

    /// <inheritdoc />
    public void Submit()
    {
        lock (_gate)
        {
            ThrowIfUnusable();
            SubmitLocked();
        }
    }

    /// <inheritdoc />
    public void WaitIdle()
    {
        lock (_gate)
        {
            ThrowIfUnusable();
            SubmitLocked();
            try
            {
                _queue.OnSubmittedWorkSync(TimeoutNs(WaitTimeout));
            }
            catch (Exception e) when (e is not GpuDeviceLostException)
            {
                throw Lost($"The GPU did not finish its work ({e.Message}).");
            }
            ThrowIfUnusable();
        }
    }

    /// <inheritdoc />
    public void DiscardPending()
    {
        lock (_gate) _encoder = null; // never finished: its passes are never submitted
    }

    /// <summary>True while work is recorded and not yet submitted (for tests).</summary>
    internal bool HasPendingWork
    {
        get
        {
            lock (_gate) return _encoder is not null;
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// Destroys the read-back buffer and the device: destroying the device frees all its GPU memory at once (buffers, pipelines, bind
    /// groups), where WebGPUSharp 0.5.8's wrappers would otherwise release their handles only when the garbage collector finalises them.
    /// The device's lost callback then reports <c>Destroyed</c>, which is not a loss. Work recorded and not submitted is dropped.
    /// </remarks>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _encoder = null;
            _staging?.Destroy();
            _staging = null;
            // a compile that hung may still be inside the device: leave the device to the finaliser rather than destroy it under that call
            if (!_compileAbandoned) WebGPUMarshal.GetHandle(_device).Destroy();
            // The instance must outlive the device; WebGPUSharp releases the handles themselves.
            GC.KeepAlive(_instance);
        }
    }

    private void SubmitLocked()
    {
        if (_encoder is not { } encoder) return;
        CommandBuffer commands = encoder.Finish();
        _queue.Submit(commands);
        _encoder = null;
    }

    /// <summary>
    /// Maps <paramref name="staging"/> for reading and blocks until it is mapped, on this thread. WebGPUSharp 0.5.8 completes
    /// <c>Buffer.Map(callback)</c> from a polling task on the .NET thread pool, so a CPU stage's <c>Parallel.For</c> beside the GPU work
    /// delayed every read-back past the timeout (reproduced by DeviceGpuTests); <c>MapSync</c> waits with <c>WaitAny</c> on the caller's
    /// thread instead. Its "timeoutMilliseconds" goes to <c>WaitAny</c> unconverted, which counts nanoseconds — the spike's
    /// "MapSync fails intermittently" (30 000 passed as milliseconds was a 30 µs timeout) — so the timeout is given in nanoseconds.
    /// </summary>
    private void MapForReading(WBuffer staging, ulong bytes)
    {
        try
        {
            staging.MapSync(MapMode.Read, 0, (nuint)bytes, TimeoutNs(WaitTimeout));
        }
        catch (TimeoutException)
        {
            throw Lost($"The GPU did not answer within {WaitTimeout.TotalSeconds:F0} s while reading back a buffer.");
        }
        catch (Exception e) when (e is not GpuDeviceLostException)
        {
            throw Lost($"The GPU could not map a read-back buffer ({e.Message}).");
        }
        ThrowIfUnusable();
    }

    private void OnUncapturedError(ErrorType type, string message)
    {
        // Out-of-memory and internal errors leave results undefined: treat them as a lost device. Validation errors are bugs in our
        // shaders or bindings; they too make the results unusable, so the same path (CPU fallback) keeps the study correct.
        _lostReason ??= $"The GPU reported an error ({type}): {message}";
    }

    private GpuDeviceLostException Lost(string reason)
    {
        _lostReason ??= reason;
        return new GpuDeviceLostException(reason);
    }

    private void ThrowIfUnusable()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_lostReason is { } reason) throw new GpuDeviceLostException(reason);
    }

    private static WBuffer Native(IGpuBuffer buffer) => ((DawnBuffer)buffer).Native;

    private static ulong RoundUp(ulong bytes) => (bytes + CopyAlignmentBytes - 1) / CopyAlignmentBytes * CopyAlignmentBytes;

    private static ulong TimeoutNs(TimeSpan t) => (ulong)t.TotalSeconds * NanosecondsPerSecond;

    private sealed class DawnBuffer(WBuffer native, ulong size) : IGpuBuffer
    {
        public WBuffer Native { get; } = native;

        public ulong SizeBytes { get; } = size;

        public void Dispose() => Native.Destroy();
    }

    private sealed class DawnPipeline(ComputePipeline native, BindGroupLayout layout, double compileMs) : IGpuPipeline
    {
        public ComputePipeline Native { get; } = native;

        public BindGroupLayout Layout { get; } = layout;

        public double CompileMs { get; } = compileMs;

        public void Dispose()
        {
            // WebGPUSharp releases pipelines and layouts through their safe handles.
        }
    }
}
