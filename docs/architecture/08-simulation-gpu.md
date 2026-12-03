# Olympus.Simulation.Gpu (WebGPU back end)

Part of the [Olympus architecture](../../architecture.md) file and function reference (§14). Written from the source at commit `0d8c37f` (version 2.9.3) on 20 November 2026.

The WebGPU device, probe and factory, the GPU twins of the CPU operators and their WGSL shaders.

Every file has an overview and a table of its members with inputs, outputs and behaviour. Views (`.axaml`) list their regions and controls instead.

## Contents

- [Olympus.Simulation.Gpu](#olympussimulationgpu) (5 files)
- [Olympus.Simulation.Gpu/Operators](#olympussimulationgpuoperators) (9 files)
- [Olympus.Simulation.Gpu/Shaders](#olympussimulationgpushaders) (5 files)

## Olympus.Simulation.Gpu

| File | Lines |
|---|---|
| [DeviceDawn.cs](#devicedawncs) | 381 |
| [DeviceErrors.cs](#deviceerrorscs) | 38 |
| [DeviceFactory.cs](#devicefactorycs) | 173 |
| [DeviceProbe.cs](#deviceprobecs) | 176 |
| [IGpuDevice.cs](#igpudevicecs) | 85 |

### DeviceDawn.cs

`Olympus.Simulation.Gpu/DeviceDawn.cs` · 381 lines

The only `IGpuDevice` implementation: `DawnGpuDevice` drives Dawn (native WebGPU) through the WebGPUSharp wrapper on the high-performance adapter with core features and default limits, except the storage-binding and buffer sizes, which it requests at the adapter's own (D177). Every public call takes one `_gate` lock, so the device is serialised. Every wait (adapter and device request, queue idle, buffer map, shader-compilation info, error-scope pop) happens on the calling thread with a 10 s timeout (`WaitTimeout`, expressed in nanoseconds); a timeout, an uncaptured Dawn error or a device-lost callback sets `_lostReason`, after which every call throws `GpuDeviceLostException`. Shader compilation runs on its own thread with a 30 s abandon timeout. Work is recorded into one pending `CommandEncoder` (`Dispatch`), sent by `Submit`/`WaitIdle`/`Download`. It owns one lazily grown MapRead staging buffer for read-backs. Nested private classes `DawnBuffer` and `DawnPipeline` wrap native handles. No files or DB tables.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DawnGpuDevice` (sealed class) | - | - | `IGpuDevice` on Dawn/WebGPUSharp; created only through `Create`. |
| `WaitTimeout` / `CompileTimeout` (static readonly) | - | `TimeSpan` | 10 s limit for queue/map/adapter waits and 30 s limit for one shader compile; past either the device counts as hung/lost. |
| `DawnGpuDevice` (private ctor) | `instance` (Instance) - WebGPU instance kept alive; `adapter` (Adapter) - adapter to open | - | Reads adapter info into `GpuAdapterInfo` (name, backend, vendor, description, library version, shader-f16 offered), builds a `DeviceDescriptor` whose uncaptured-error callback calls `OnUncapturedError` and whose device-lost callback records a reason unless the loss is `Destroyed`/`CallbackCancelled`, requests the device synchronously with the 10 s timeout (throws `InvalidOperationException` when null), gets the queue and copies the device limits into `GpuLimits`. |
| State properties | - | - | `Adapter` (GpuAdapterInfo) and `Limits` (GpuLimits) captured in the ctor; `IsLost` is true once `_lostReason` is set. |
| `Create` | - | `DawnGpuDevice?` - null when no adapter | Static. Creates an instance with the TimedWaitAny feature, requests the high-performance Core-feature adapter synchronously (10 s) and wraps it. Blocking: the caller (DeviceProbe thread) runs it off the UI thread. Throws `InvalidOperationException` when no instance. The instance is not released when no adapter is found. |
| `CreateBuffer` | `sizeBytes` (ulong) - requested size; `label` (string) - debug label | `IGpuBuffer` - storage+copy-src+copy-dst buffer | Under the gate: throws if the device is unusable; rounds the size up to a multiple of 4 (minimum 4); throws `GpuCapacityException` above `Limits.MaxBufferSize`; creates the buffer (null result is turned into `GpuDeviceLostException`). |
| `Upload<T>` | `buffer` (IGpuBuffer) - target; `data` (ReadOnlySpan<T>) - source; `offsetBytes` (ulong) - byte offset | void | Under the gate: requires the byte length to be a multiple of 4 (`ArgumentException`), then `Queue.WriteBuffer` (ordered before the next submit). Offset alignment and bounds are not checked here (a violation arrives as an uncaptured Dawn error). |
| `Download<T>` | `buffer` (IGpuBuffer) - source; `destination` (Span<T>) - filled; `offsetBytes` (ulong) | void | Under the gate: rounds the byte count up to 4 (returns at once for 0), grows/recreates the MapRead staging buffer when too small, records a copy into the pending encoder, submits everything pending, maps the staging buffer with `MapForReading` (blocks), copies the mapped bytes into a temporary `byte[]`, unmaps, then copies into `destination`. |
| `CreatePipeline` | `wgsl` (string) - shader source; `entryPoint` (string); `label` (string) | `IGpuPipeline` | Under the gate: runs `CompileLocked` on a new background thread and waits `CompileTimeout`. On timeout marks the compile abandoned, sets the lost reason and throws `GpuDeviceLostException`. Otherwise rethrows the compile thread's exception (original stack kept) or returns the pipeline. Each call compiles the whole module again. |
| `CompileLocked` | `wgsl`, `entryPoint`, `label` (string) | `DawnPipeline` | On the compile thread: pushes a validation error scope, creates the shader module, collects compilation messages (10 s wait), creates the compute pipeline synchronously, pops the scope (10 s wait), re-checks the device is usable and throws `InvalidOperationException` with Dawn's error and the compiler messages when the pipeline is null or an error was reported. Returns the pipeline with bind-group layout 0 and the elapsed ms. |
| `Dispatch` | `pipeline` (IGpuPipeline) - compiled pipeline; `bindings` (ReadOnlySpan<GpuBinding>) - buffers of group 0; `x`,`y`,`z` (uint) - workgroup counts | void | Under the gate: builds bind-group entries (size 0 means rest of buffer from offset; each binding checked against `MaxStorageBufferBindingSize` with `GpuCapacityException`), creates a bind group, opens a compute pass on the shared pending encoder, sets pipeline and bind group, dispatches and ends the pass. Nothing is submitted. |
| `Submit` | - | void | Under the gate: finishes and submits the pending encoder (no-op when none). |
| `WaitIdle` | - | void | Under the gate: submits pending work and waits for the queue with `OnSubmittedWorkSync(10 s)`; any wait failure other than a device-lost exception becomes a `GpuDeviceLostException`; re-checks the device afterwards. |
| `DiscardPending` | - | void | Under the gate: drops the pending encoder without submitting. Does not throw even after a loss. |
| `HasPendingWork` (internal property) | - | bool | For tests: true while an encoder holds unsubmitted work. |
| `Dispose` | - | void | Idempotent. Drops the encoder, destroys the staging buffer and (unless a compile was abandoned) destroys the native device, which frees all its GPU memory; keeps the instance alive. |
| `SubmitLocked` | - | void | Finishes the pending encoder into a command buffer, submits it to the queue and clears the encoder. Caller holds the gate. |
| `MapForReading` | `staging` (WBuffer) - MapRead buffer; `bytes` (ulong) - range | void | Maps the buffer with `MapSync` on the calling thread and a nanosecond timeout (works around WebGPUSharp passing the timeout to WaitAny unconverted). `TimeoutException` and other failures become `GpuDeviceLostException`; re-checks the device afterwards. |
| `OnUncapturedError` | `type` (ErrorType); `message` (string) | void | Any uncaptured Dawn error (out of memory, internal, validation) marks the device lost (first reason wins). |
| `Lost` | `reason` (string) | `GpuDeviceLostException` | Records the lost reason if none is set and returns the exception for the caller to throw. |
| `ThrowIfUnusable` | - | void | Throws `ObjectDisposedException` after Dispose, or `GpuDeviceLostException` when a lost reason is set. |
| `Native` | `buffer` (IGpuBuffer) | `WBuffer` | Casts to `DawnBuffer` and returns its native buffer (InvalidCastException for foreign buffers). |
| `RoundUp` | `bytes` (ulong) | ulong | Rounds up to the next multiple of 4. |
| `TimeoutNs` | `t` (TimeSpan) | ulong | Whole seconds of the timeout converted to nanoseconds (fractions are truncated). |
| `DawnBuffer` (private class) | `native` (WBuffer); `size` (ulong) | - | `IGpuBuffer` wrapper; `Native`, `SizeBytes`; `Dispose` destroys the native buffer (not taking the device gate). |
| `DawnPipeline` (private class) | `native` (ComputePipeline); `layout` (BindGroupLayout); `compileMs` (double) | - | `IGpuPipeline` wrapper holding the pipeline, its group-0 layout and compile time; `Dispose` does nothing (WebGPUSharp releases the handles). |

### DeviceErrors.cs

`Olympus.Simulation.Gpu/DeviceErrors.cs` · 38 lines

Two exception types that drive the GPU safety net: `GpuDeviceLostException` (device lost or hung; the GPU then stays off for the session) and `GpuCapacityException` (a buffer or binding too large; the call goes to the CPU twin and the GPU stays on).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `GpuDeviceLostException` (sealed class) | `message` (string) [, `inner` (Exception)] | - | Two constructors: reason shown to the user and logged, optionally with the revealing error. |
| `GpuCapacityException` (sealed class) | `message` (string) | - | Thrown before anything reaches the GPU when a call needs more than the device allows. |
| `GpuCapacityException.ThrowIfOver` | `bytes` (ulong) - requested; `limitBytes` (ulong) - device limit; `what` (string) - names the buffer/binding | void | Static. Throws `GpuCapacityException` with MiB figures (right-shift 20) when `bytes > limitBytes`. |

### DeviceFactory.cs

`Olympus.Simulation.Gpu/DeviceFactory.cs` · 173 lines

`GpuDeviceFactory` is the per-session GPU object: it wraps one open `IGpuDevice`, builds the GPU operator set, owns the "turn the GPU off for the session" switch, the shared operator lock `Gate`, and the first-run crash-sentinel guard. It is created by the app's ComputeSetup after a successful `DeviceProbe`. Threading: `_stateGate` protects the off/closed flags; `Gate` (a reentrant `Lock`) is held by one GPU operator call at a time. A closed factory disposes its device either at once (no operator holds `Gate`) or when the running operator leaves the gate. State files: the first-run sentinel file named by `sentinelPath` (`gpu-first-run.sentinel`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `GpuDeviceFactory` (sealed class) | `device` (IGpuDevice) - open device; `sentinelPath` (string?) - first-run sentinel file, null for no guard | - | Stores the device (null throws `ArgumentNullException`) and the sentinel path. Implements `IGpuDeviceFactory` and `IDisposable`. |
| `TurnedOff` (event) | `Action<string>` - reason | - | Raised once, possibly from any thread, when the GPU is turned off for the session. |
| State properties | - | - | `Device` (the open IGpuDevice); `Gate` (internal Lock held by an operator for its whole call); `Name` ("WebGPU on" adapter display name). |
| `IsAvailable` | - | bool | True while not turned off, not closed and the device is not lost (under `_stateGate`). |
| `OffReason` | - | string? | Why the GPU was turned off, null while on. |
| `Operators` | `cpu` (OperatorSet) - the CPU operator set | `OperatorSet` - copy with GPU twins | Returns `cpu with { ForwardProjector = AnalyticProjectorGpu (scene from RayCastScene.Of), PhotonTransport = TransportGpu, Backprojector = BackprojectorGpu, OsSart = OsSartGpu }`; each call creates new operator instances (their pipeline caches start empty). Null throws. |
| `TurnOff` | `reason` (string) | void | First reason wins; sets `_offReason` under the lock and raises `TurnedOff` outside the lock. |
| `Guarded<T>` | `name` (string) - operator name; `work` (Func<T>) - the GPU call | `T` | Internal. With no sentinel path or an already proven operator, runs `work` directly. Otherwise writes the first-run sentinel (IO failures ignored), runs the work, adds the name to `_proven` on success, and always deletes the sentinel in `finally` (only a process crash leaves it). |
| `Dispose` | - | void | Marks the factory closed (idempotent) so `IsAvailable` is false at once, then tries to dispose the device through `DisposeDeviceIfClosedAndFree`. |
| `DisposeDeviceIfClosedAndFree` | - | void | Internal. When closed and not yet disposed, takes `Gate` with `TryEnter` (skips when the current thread already holds it or another thread holds it) and calls `DisposeDeviceIfClosed`; the running operator disposes the device when it leaves. |
| `DisposeDeviceIfClosed` | - | void | Internal; caller holds `Gate`. Once per factory, disposes the device when closed. |
| `TryWriteSentinel` | `activity` (string) | bool | Writes the sentinel via `DeviceProbe.WriteSentinel`; returns false on IOException/UnauthorizedAccessException instead of throwing. |

### DeviceProbe.cs

`Olympus.Simulation.Gpu/DeviceProbe.cs` · 176 lines

Opens a GPU device safely at app start: a crash sentinel file is written before the first native call and deleted when it returns, so a probe that takes the process down leaves the file and the next start keeps the GPU off with an explanation. The native call runs on a background thread abandoned after a timeout. Declares `GpuProbeOutcome` (enum), `GpuProbeResult` (record) and the static `DeviceProbe`. Files: `gpu-probe.sentinel` and `gpu-first-run.sentinel` in the data folder, three lines each (UTC round-trip time, activity text, process id).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `GpuProbeOutcome` (enum) | - | - | `Available`, `NoAdapter`, `Failed`, `TimedOut`, `CrashedBefore`. |
| `GpuProbeResult` (record) | `Outcome` (GpuProbeOutcome); `Device` (IGpuDevice?) - when available; `Explanation` (string) - sentence for Settings/log | - | Result of `DeviceProbe.Run`. |
| `DeviceProbe.SentinelFileName`, `ProbeActivity`, `RunSentinelFileName` (constants) | - | string | File names and the probe's activity text ("GPU check"). |
| `DeviceProbe.Run` | `create` (Func<IGpuDevice?>) - opens the device, null = no adapter; `sentinelPath` (string) - probe sentinel; `timeout` (TimeSpan) | `GpuProbeResult` | If the probe sentinel or the first-run sentinel (ignored when written by this process) exists, returns `CrashedBefore` with the time and activity read from it. Otherwise writes the probe sentinel, runs `create` on a background thread and waits `timeout`; on timeout marks the work abandoned (a late device is disposed), returns `TimedOut` and leaves the sentinel. On completion deletes the sentinel with plain `File.Delete` and returns `Failed` (exception message), `NoAdapter` or `Available`. May throw IOException/UnauthorizedAccessException from the sentinel write or delete (the caller catches them). |
| `DeviceProbe.RunSentinelPath` | `sentinelPath` (string) | string | The first-run sentinel path in the same folder. |
| `DeviceProbe.WriteSentinel` | `sentinelPath` (string); `activity` (string) | void | Creates the folder and writes three lines: UTC time ("O", invariant), activity, process id. |
| `DeviceProbe.ClearSentinel` | `sentinelPath` (string) | bool | Deletes the probe sentinel and the first-run sentinel (both attempted); false if either stays. Used when the user retries the GPU. |
| `DeviceProbe.DeleteSentinel` | `path` (string) | bool | Deletes one file, retrying once after 100 ms on IOException/UnauthorizedAccessException; false when it stays. |
| `DeviceProbe.ReadSentinel` | `path` (string) | (string When, string What, int? Process) | Private. Reads the sentinel; unreadable gives "time unknown"; the time is shown in local time ("g", current culture); missing activity defaults to "GPU check"; process id parsed invariant or null. |

### IGpuDevice.cs

`Olympus.Simulation.Gpu/IGpuDevice.cs` · 85 lines

The small GPU surface the simulation needs (core WebGPU, default limits but the buffer sizes, D177): buffers, pipelines, bindings, device limits, adapter description. Implemented by `DawnGpuDevice` (and by test fakes). Not thread-safe: one caller at a time, enforced by `GpuDeviceFactory.Gate`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IGpuBuffer` (interface) | - | - | A storage/copy buffer whose size is a multiple of 4; `SizeBytes` (ulong) and `Dispose`. |
| `IGpuPipeline` (interface) | - | - | A compiled compute pipeline (group 0, layout from the shader); `CompileMs` (double, shader compile + pipeline creation wall time). |
| `GpuBinding` (readonly record struct) | `Binding` (uint) - binding index; `Buffer` (IGpuBuffer); `OffsetBytes` (ulong, default 0); `SizeBytes` (ulong, 0 = rest of buffer) | - | One storage-buffer binding of group 0. |
| `GpuLimits` (sealed record) | `MaxStorageBufferBindingSize`, `MaxBufferSize` (ulong); `MaxStorageBuffersPerShaderStage`, `MaxComputeInvocationsPerWorkgroup`, `MaxComputeWorkgroupsPerDimension`, `MinStorageBufferOffsetAlignment` (uint) | - | Device limits operators size their dispatches by. `WebGpuDefaults` static property holds the WebGPU spec defaults (128 MiB, 256 MiB, 8, 256, 65535, 256), used by test fakes; a Dawn device has these except its two buffer sizes, which are the adapter's (D177). |
| `GpuAdapterInfo` (sealed record) | `Name`, `Backend`, `Vendor`, `Driver`, `Library` (string); `ShaderF16Offered` (bool) | - | Adapter description shown in Settings and written to study fingerprints. `DisplayName` property: "Name (Backend)" or just the name when the backend is blank. |
| `IGpuDevice` (interface) | - | - | Members: `Adapter`, `Limits`, `IsLost`, `CreateBuffer(sizeBytes, label)` (zeroed buffer rounded up to 4), `Upload<T>(buffer, data, offsetBytes)`, `Download<T>(buffer, destination, offsetBytes)` (submits pending work and blocks), `CreatePipeline(wgsl, entryPoint, label)` (throws `InvalidOperationException` with compiler messages), `Dispatch(pipeline, bindings, x, y, z)` (records), `Submit()`, `WaitIdle()`, `DiscardPending()` (never throws). After a loss every call throws `GpuDeviceLostException`. |

## Olympus.Simulation.Gpu/Operators

| File | Lines |
|---|---|
| [AnalyticProjectorGpu.cs](#analyticprojectorgpucs) | 128 |
| [AnalyticProjectorGpu.Tables.cs](#analyticprojectorgputablescs) | 223 |
| [BackprojectorGpu.cs](#backprojectorgpucs) | 105 |
| [GpuOperator.cs](#gpuoperatorcs) | 155 |
| [GpuPipelineCache.cs](#gpupipelinecachecs) | 26 |
| [OsSartGpu.cs](#ossartgpucs) | 202 |
| [ParallelJosephProjectorGpu.cs](#paralleljosephprojectorgpucs) | 168 |
| [TransportGpu.Batches.cs](#transportgpubatchescs) | 266 |
| [TransportGpu.cs](#transportgpucs) | 110 |
| [TransportGpu.Tables.cs](#transportgputablescs) | 156 |

### AnalyticProjectorGpu.cs

`Olympus.Simulation.Gpu/Operators/AnalyticProjectorGpu.cs` · 128 lines

`AnalyticProjectorGpu` is the GPU twin of the CPU forward projector (`IForwardProjector`): the exact analytic fan-beam line-integral sum over sub-rays and energies, run by `raycast.wgsl`. Detector rows go up in slabs that fit one storage binding; each slab's views are dispatched in chunks sized from the previous chunk's measured time so a submit takes about 20 ms. Rays that overflow the shader's local arrays are recomputed on the CPU. Falls back to the CPU for the basis-lookup option, phantoms with no scene, more than 16 materials, too-deep CSG or a row too big for the device. The compiled pipeline is cached per operator instance.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AnalyticProjectorGpu` (sealed partial class) | `gpu` (GpuDeviceFactory); `cpu` (IForwardProjector) - twin and fallback; `sceneOf` (Func<CompiledPhantom, RayCastScene?>) - scene source | - | Derives from `GpuOperator<IForwardProjector>`. |
| Constants/state | - | - | `WorkgroupChannels` 64, `TargetSubmit` (20 ms, public static), `FirstViews` 2, `OverflowBelow` -1e37 (shader overflow mark is -3e38), `_pipeline` cache, `LastCpuRecomputedRays` and `LastLongestSubmitMs` (statistics of the last projection), `SlabRowLimit` (internal init, tests). |
| `Project` | `request` (ForwardProjectionRequest); `progress` (IProgress<double>?); `cancellationToken` | `Sinogram` | Builds the scene (null when `UseBasisLookup`), then the tables, then goes to the CPU twin when either is null or one row does not fit; otherwise runs `OnGpu` under `GpuOperator.Run` with the CPU twin as fallback. Table building happens before the GPU-availability check. |
| `RowsPerSlab` | `request` | int | Detector rows per slab: minimum of row count, `SlabRowLimit`, max workgroups per dimension and (binding limit / bytes per row). Zero means the CPU runs it. |
| `OnGpu` | `request`; `t` (Tables); `progress`; `cancellationToken` | `Sinogram` | Creates (once) the pipeline for raycast.wgsl, uploads rays/primitives/regions/ints/physics, allocates a params buffer and an output buffer for one slab. For each slab and each chunk of views: checks cancellation, writes view start/row start/row count into the params, uploads params, dispatches (groups over channels x views x rows), waits idle, times it and sizes the next chunk to about 20 ms; reports progress. After each slab downloads the rows and recomputes every value at or below the overflow mark on the CPU (`AnalyticProjector.ProjectRay`, single thread), counting them. |
| `Upload<T>` | `device` (IGpuDevice); `data` (T[]); `label` (string) | `IGpuBuffer` | Creates a buffer of the array's byte size and uploads it. |

### AnalyticProjectorGpu.Tables.cs

`Olympus.Simulation.Gpu/Operators/AnalyticProjectorGpu.Tables.cs` · 223 lines

Partial of `AnalyticProjectorGpu`: builds, once per projection, the flat buffers that `Shaders/raycast.wgsl` reads (sub-ray table, primitives, regions, integer programs/row lists/channel groups, physics table, Params words). Everything is computed in double and rounded to f32 once. Returns null (CPU fallback) when a region's CSG is deeper than the shader's 32-bit stack or more than 16 materials are used. Pure functions, no state.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AnalyticProjectorGpu.MaxMaterials` | - | const int 16 | Most materials a ray can carry on the GPU. |
| Layout constants | - | - | `FloatsPerSubRay` 8, `FloatsPerView` 4, `WordsPerPrimitive` 16, `WordsPerRegion` 16, `ParamWords` 16, `EmptyKind` 3, `MmPerCm` 10, `BoundsMarginMm` 1e-3, `OpShift` 28, op codes (`PushPrimitive` 0, `OpUnion` 1, `OpIntersection` 2, `OpDifference` 3), `MaxStackDepth` 32. |
| `Tables` (private sealed class) | - | - | Holder: `Rays` (float[]), `Primitives`, `Regions`, `Ints`, `Params` (uint[]), `Physics` (float[]) (`SubRays` was written and never read; removed, A10-21). |
| `BuildTables` | `scene` (RayCastScene) - regions with solids/bounds/material keys; `request` (ForwardProjectionRequest) | `Tables?` | Flattens each region's solid (null if too deep), assigns material indices by key, encodes primitives and 16-word region records (xy bounds widened by 1e-3 mm, density scale, material, program start/length, first primitive, primitive count); null above 16 materials. Builds the integer table: programs, then per detector row the active region indices (regions whose z bounds contain the row z) with (offset,count) heads, then each channel's energy group. Builds the physics table: per-channel energy weights, linear attenuation (per mm) per group/material/energy and for the world material, and row z. Builds sub-ray table via `RayTable` and fills the 16 Params words (channels, views, sub-ray counts, energies per channel, material count, view-table offset, offsets of heads/groups/mu/world mu/row z). |
| `RayTable` | `g` (FanBeamGeometry); `o` (ProjectorOptions) | (float[] Table, int SubRays) | Per channel and sub-ray (focal point x detector aperture point): foot point nearest the isocentre and unit direction in the source frame (u toward source, v tangential), segment s-range start/end and weight (focal weight / detector sub-ray count); then (cos, sin) of the view angle per view. |
| `Flatten` | `solid` (RayCastSolid) | (List<RayCastPrimitive>, List<uint>)? | Walks the CSG tree producing the primitive list and a postfix program (push primitive index, or union/intersection/difference opcode in the top 4 bits); tracks stack depth and returns null when it exceeds 32. Local function `Walk` does the recursion and throws `ArgumentException` for an unknown solid type. |
| `Encode` | `p` (RayCastPrimitive) | uint[16] | Primitive as four vec4: the three columns of the local-to-world rotation (rows of its transpose) with the sizes in w, then the centre with the kind in w; non-positive or non-finite sizes become kind 3 (empty). |
| `Positive` | `v` (double) | bool | True for finite values above 0. |
| `F` | `v` (double) | uint | f32 bit pattern of a double (word for the uint buffers). |

### BackprojectorGpu.cs

`Olympus.Simulation.Gpu/Operators/BackprojectorGpu.cs` · 105 lines

GPU twin of the pixel-driven FBP backprojector (`IBackprojector`) running `backproject.wgsl`. Slices go up in slabs that fit one storage binding; views are split into submits of about 2^27 interpolations so no submit is long. The view table (start bin and per-row/per-column bin steps) is computed in double and rounded; the result is scaled by pi/views on the host. Pipeline cached per operator instance.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BackprojectorGpu` (sealed class) | `gpu` (GpuDeviceFactory); `cpu` (IBackprojector) | - | Derives from `GpuOperator<IBackprojector>`. Constants: `WorkgroupEdge` 16, `InterpolationsPerSubmit` 2^27, `ParamWords` 8, `TableFloatsPerView` 4; `SlabSliceLimit` (internal init, tests). |
| `Backproject` | `filtered` (ParallelSinogram); `grid` (ReconstructionGrid); `progress`; `cancellationToken` | `float[]` - slices x matrix x matrix image | Null checks; CPU twin when one slice does not fit, otherwise `Run(OnGpu, CPU)`. |
| `SlabSlices` | `filtered`, `grid` | int | Slices per slab limited by the row count, `SlabSliceLimit`, workgroup limit and the larger of the sinogram slice and image slice bytes against the binding limit. |
| `OnGpu` | `filtered`, `grid`, `progress`, `cancellationToken` | `float[]` | Creates the pipeline once, uploads the view table, then per slab uploads the filtered values and per submit of views writes params (accumulate flag when not the first view chunk), dispatches over (columns/16, rows/16, slices) and waits idle, reporting progress. Downloads each slab's sums and multiplies by pi/views into the result image. |
| `ViewTable` | `filtered`, `grid` | float[] | Per view: u0 = (x0 cos + y0 sin - s0)/ds, the bin step per row (`pixel * sin / ds`) and per column (`pixel * cos / ds`), padded to 4 floats. |

### GpuOperator.cs

`Olympus.Simulation.Gpu/Operators/GpuOperator.cs` · 155 lines

Abstract base `GpuOperator<TCpu>` of every GPU twin: it carries the CPU operator's name and version (same algorithm), reports backend GPU and the API string for the fingerprint, tracks where the last call ran, and wraps each GPU call in the safety net. Per-call outcomes are written to the stage's `ComputeCallLog` so a stage that fell back mid-job is fingerprinted as CPU.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `GpuOperator<TCpu>` (abstract class) | `gpu` (GpuDeviceFactory); `cpu` (TCpu) | - | Implements `IComputeOperator`; null arguments throw. `Gpu` and `Cpu` protected properties. |
| Identity properties | - | - | `Name`/`Version` forward to the CPU operator; `Backend` is GPU; `Api` is "WebGPU, library, adapter"; `IsPlaceholder` false; `LastCallBackend` is CPU when the last call fell back or the GPU is no longer available; `LastCallApi` accordingly. |
| `Run<T>` | `onGpu` (Func<T>); `onCpu` (Func<T>) | `T` | If the GPU is unavailable runs the CPU path. Otherwise takes `Gpu.Gate`, re-checks availability, runs `onGpu` through `Gpu.Guarded(Name, ...)`; on any exception calls `Device.DiscardPending()` and rethrows; always disposes the device if the factory was closed. Cancellation passes through; `GpuCapacityException` runs the CPU twin and keeps the GPU on; any other exception turns the GPU off with a reason and runs the CPU twin. A successful GPU run clears the CPU flag and records the call in `ComputeCallLog`. Progress already reported by the failed GPU attempt is not reset when the call uses the progress overload below. |
| `Run<T>` (progress overload) | `progress` (IProgress<double>?); `onGpu`, `onCpu` (Func<IProgress<double>?, T>) | `T` | The same safety net; both attempts get one never-decreasing wrapper of `progress`, so a CPU rerun after a part-way GPU failure does not take the bar back to 0. The four GPU twins call this one. |
| `OnCpu<T>` | `onCpu` (Func<T>) | `T` | Marks the last call as CPU, records it in the log with the CPU API and runs it. |
| `OnCpuByDesign<T>` | `onCpu` (Func<T>) | `T` | Same but records it with `ComputeCallLog.RecordByDesign` so work that is CPU by design (scatter kernel tables) does not override the stage's GPU calls. |

### GpuPipelineCache.cs

`Olympus.Simulation.Gpu/Operators/GpuPipelineCache.cs` · 26 lines

Internal static cache of compiled pipelines, one per device, shader file and entry point, shared by every operator instance (before WP-50 the Joseph projector cached per device and the other twins per operator instance).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Get` | `device` (IGpuDevice); `shaderFile`; `entryPoint`; `label` | `IGpuPipeline` | Returns the cached pipeline, compiling it from `ShaderSource.Load(shaderFile)` on first use (under a lock on the device's dictionary). |

### OsSartGpu.cs

`Olympus.Simulation.Gpu/Operators/OsSartGpu.cs` · 202 lines

GPU twin of the OS-SART iterative reconstructor (`IOsSartReconstructor`) on top of `ParallelJosephProjectorGpu` and `joseph.wgsl`. It builds view lists per ordered subset, computes row sums A.1 and per-subset column sums on the GPU, then per slab runs iterations of residual and update dispatches per subset (one waited submit each) and optional total-variation smoothing steps. The first slab is one slice; later slabs are sized from the measured submit time (target 30 ms, growth at most 4x, within the memory limit). Slices are independent so slab sizes never change the image.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `OsSartGpu` (sealed class) | `gpu` (GpuDeviceFactory); `cpu` (IOsSartReconstructor) | - | Derives from `GpuOperator<IOsSartReconstructor>`. Constants `MinSumFraction` 1e-3, `TvStepDivisor` 8, `IterationShare` 0.95, public `TargetSubmitMs` 30 and `MaxSlabGrowth` 4. |
| State properties | - | - | `LastLongestSubmitMs` (ms, longest submit of the last run) and `LastSlabs` (slab sizes of the last run). |
| `Reconstruct` | `data` (ParallelSinogram); `grid` (ReconstructionGrid); `settings` (OsSartSettings); `progress`; `cancellationToken` | `float[]` - image per slice | Null checks, `settings.Validate()`, CPU twin when `SlabSlices` is below 1, otherwise `Run(OnGpu, CPU)`. |
| `SlabSlices` | `data`, `grid`, `settings` | int | Slices per slab so the data, projection and image buffers each fit one binding; 0 when the fixed row-sum/column-sum buffers do not fit. |
| `OnGpu` | `data`, `grid`, `settings`, `progress`, `ct` | `float[]` | Builds the full and per-subset view lists, creates a `ParallelJosephProjectorGpu` and buffers, computes row sums and per-subset column sums (projections of ones) with their floors (1e-3 of the maximum), then for each slab uploads data, zeroes the image and runs iterations x subsets of "residual" and "update", waits idle after each subset (cancellation checked between subsets) and runs `SmoothTv` after each iteration when `TvWeight > 0`; downloads each slab, adapts the next slab size with `NextSlab`, reports progress (95% over iterations, then 100%). |
| `NextSlab` | `slices` (int) - last slab; `longestMs` (double); `memoryLimit` (int) | int | Internal static. Slices that fit 30 ms at the measured time per slice, clamped to [1, min(4 x slices, memory limit)]. |
| `SmoothTv` | `projector`; `settings`; `x`, `q` (IGpuBuffer); `slices` (int) | void | For each TV step dispatches `tv_gradient` then `tv_step` (beta = weight/8 x epsilon, eps squared; non-negative clamp on the last step). |
| `MaxOf` | `values` (ReadOnlySpan<float>) | double | Largest value (negative infinity when empty). |

### ParallelJosephProjectorGpu.cs

`Olympus.Simulation.Gpu/Operators/ParallelJosephProjectorGpu.cs` · 168 lines

GPU twin of the CPU `ParallelJosephProjector` matched pair (forward A and transpose A^T) on a parallel-beam sinogram layout, running the entry points of `joseph.wgsl`. The per-view sampling lines come from the CPU projector (`ViewLine`, double, rounded once). It is a helper (not an `IComputeOperator`) used by `OsSartGpu` and tests; it holds two small GPU buffers and must be disposed. Compiled pipelines are cached per device in a static `ConditionalWeakTable`. Calls take `Gpu.Gate`; a lost device throws `GpuDeviceLostException` (no fallback here).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ParallelJosephProjectorGpu` (sealed class) | `gpu` (GpuDeviceFactory); `layout` (ParallelSinogram); `grid` (ReconstructionGrid) | - | Builds the per-view table (columns flag, v00, per-bin step, slope, weight, lo, hi; 8 floats per view) and creates/uploads the table buffer and a 20-word params buffer under the gate. |
| Index constants | - | - | `ParamWords` 20 and the Params word indices `PMatrix`, `PBins`, `PViews`, `PListLen`, `PSlices`, `PListOffset`, `POutOffset`, `PColOffset`, `PNonNeg`, `PLastStep`, `PLambda`, `PRowFloor`, `PColFloor`, `PTvBeta`, `PTvEps2` (the struct order of joseph.wgsl). |
| State properties | - | - | `Matrix`, `Views`, `Bins`; internal `Table` and `ParamBuffer` buffers. |
| `Forward` | `images` (float[]) - slice x row x column; `views` (IReadOnlyList<int>) - view indices | `float[]` - per slice, list entry, bin | A.images over slabs of slices (`ForSlabs`): uploads images, runs "forward", downloads projections. |
| `Back` | `projections` (float[]); `views` | `float[]` - images | A^T.projections over slabs: uploads projections, runs "back", downloads images. |
| `Params` | `listLen` (int); `slices` (int) | uint[20] | Internal. New params array with matrix, bins, views, list length and slice count; the rest zero. |
| `Run` | `entry` (string) - entry point; `p` (uint[]) - params; `bindings` (GpuBinding[]); `x`,`y`,`z` (uint) | void | Internal. Uploads params, prepends binding 0 (params) and, except for "tv_" entry points, binding 1 (view table), dispatches the entry (pipeline from `Pipeline`) and submits without waiting. |
| `GroupsOf` | `n` (int); `group` (uint) | uint | Internal static ceiling division. |
| `Bits` | `v` (double) | uint | Internal static f32 bit pattern for a Params word. |
| `Dispose` | - | void | Disposes the table and params buffers. |
| `Pipeline` | `entry` (string) | `IGpuPipeline` | Gets or compiles (and caches per device) the pipeline for an entry point of joseph.wgsl. |
| `ForSlabs` | `slices` (int); `floatsPerSlice` (int); `slab` (Action<int,int,IGpuBuffer,IGpuBuffer,IGpuBuffer>); `views` (IReadOnlyList<int>) | void | Sizes slabs to the binding (capped at the WebGPU default 128 MiB, D177) and workgroup limits, creates the image, projection and view-list buffers, uploads the list and calls `slab(firstSlice, count, x, q, list)` per slab. |

### SubmitSizer.cs

`Olympus.Simulation.Gpu/Operators/SubmitSizer.cs` · 43 lines

Sizes a GPU operator's submits (units of work per submit) from measured times (D177). A submit's time is taken as max(latency, units × time per unit); the allowed time is max(target, min(ceiling, 1.25 × the fastest submit seen)), and each planned submit is scaled by allowed ÷ measured, growing at most `maxGrowth`-fold. A GPU whose time grows with its units settles at the target; a latency-bound one (the transport on an anatomy grid) fills up to the ceiling instead of shrinking to one unit. Used by `TransportGpu.Batches`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SubmitSizer` (internal sealed class) | `targetMs`, `ceilingMs`, `initial`, `maxGrowth`, `max` (double) | - | Holds the planned size and the fastest submit seen. |
| `Next` | `remaining` (int) | int | Units for the next submit, 1 to `remaining`. |
| `Record` | `count` (int); `ms` (double) | void | Takes a submit's measured time; a short submit at the end of the work that stayed within the target is ignored. |

### TransportGpu.Batches.cs

`Olympus.Simulation.Gpu/Operators/TransportGpu.Batches.cs` · 266 lines

Partial of `TransportGpu` holding the nested `Batches` class: the `IScatterBatchRunner` that runs Monte Carlo batches of a CT scatter run on the GPU. Batches are computed in groups and reduced on the CPU into exact 64-bit sums per (view, round, seed half); the first request computes every view's guaranteed rounds at once, later rounds for the views that just used the previous round. The views' stopping rules run on parallel threads (`ConcurrentViews` = processor count) while all device work is serialised by one lock. Submit size comes from the operator's `SubmitSizer` (D177): about 30 ms, or up to 50 ms when one workgroup's latency sets the submit time.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| Constants | - | - | `HistoriesPerWorkgroup` 64 (one per thread, D181), `TargetSubmitMs` 30, `InitialJobsPerSubmit` 2, `MaxSubmitGrowth` 4, `TallyBudgetBytes` 48 MiB, `UnitsPerBlank` 2^28 (fixed-point units for the brightest bin's blank signal), `GuardSlots` 4, `ClearThreads` 256, `MaxWorkgroupsPerDimension` 65535, `MaxJobsPerSubmit` 1024, `CeilingSubmitMs` 50; field `_submits` (`SubmitSizer`); property `TableBytes` (the larger of the grid and table buffers, bytes). |
| `Batches` (internal sealed class) | `op` (TransportGpu); `grid` (TransportGrid); `views` (IReadOnlyList<MonteCarloScatter>); `seed` (ulong); `options` (CtScatterOptions); `acceptanceGrid` (AntiScatterGrid?); `focusedGrid` (FocusedGridAcceptance?, D181) | - | Builds the guaranteed-round count from the min/max histories per view, calls `Tables`, throws `GpuCapacityException` if the grid or float tables exceed one binding, sizes a group of jobs from the 48 MiB tally budget, allocates params/grid/tables/tally/job buffers and uploads grid and tables. |
| `AddBatches` | `view` (int); `firstBatch` (int); `count` (int); `even`, `odd` (ScatterTally) - receive the sums; `cancellationToken` | void | Under the lock: a request of exactly one round at a round boundary takes the prefetched sums (computing them with `Prefetch` when absent) and records the view's last consumed round; any other range is computed directly. Then adds the even and odd seed-half sums to the tallies. |
| `ConcurrentViews` | - | int | Processor count. |
| `RunBatches` | `view`, `firstBatch`, `count` (int); `cancellationToken` | `ScatterTally[]` | Per-batch tallies for the parity tests. |
| `Dispose` | - | void | Disposes the five GPU buffers. |
| `Prefetch` | `view`, `round` (int); `ct` | void | Computes the requested round (and every guaranteed round of every view that lacks it, or the round for every view that just consumed the previous one) into `_ready`. |
| `AddTo` | `t` (ScatterTally); `s` (Sum); `view` (int) | void | Converts fixed-point units back (divide by the view's scale), adds histories, batches x histories per batch and real collisions. |
| `TallyWords` | `jobs` (int) | ulong | Words of the tally buffer: 2 per bin per job + 1 collision word per job + 4 guard slots. |
| `Compute` | `jobs` (List<(int View,int Batch)>); `target` (Func<...,Sum>); `ct` | void | For each group of jobs: checks cancellation while nothing is recorded, uploads the job list, dispatches `clear`, then dispatches the `main` transport shader in submits of `_submits.Next` batches (recording each submit's measured time with `_submits.Record`, waiting idle each time), downloads the tallies and reduces them. Updates the operator's statistics. |
| `Reduce` | `jobs`, `g0` (int) - group start, `n` (int) - jobs in group, `tally` (uint[]), `target` | void | Adds each job's low/high word pair per bin to its `Sum.Units`, adds collisions and the batch count, and accumulates the guard counters on the operator. |
| `Grid2` | `groups` (uint) | (uint X, uint Y) | Splits a 1-D workgroup count into x,y within 65 535 per dimension. |
| `Sum` (private class) | `bins` (int) | - | Exact sums: `Units` (ulong[]), `Collisions` (long), `Batches` (int). |

### TransportGpu.cs

`Olympus.Simulation.Gpu/Operators/TransportGpu.cs` · 110 lines

`TransportGpu` is the GPU twin of the CPU photon transport (`IPhotonTransport`): it runs the Monte Carlo scatter's batches with `transport.wgsl` while the stopping rule, smoothing and noise proxy stay the CPU's own (`CtScatterSimulation.Run` with a batch-runner factory). Kernel-table generation stays on the CPU by design. Requests the shader does not cover go to the CPU twin. Pipelines (`main`, `clear`, `kat`) are cached per operator instance. Declares statistics `LastHistories`, `LastLongestSubmitMs`, `LastGuardEvents`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TransportGpu` (sealed partial class) | `gpu` (GpuDeviceFactory); `cpu` (IPhotonTransport) | - | Constants `MaxMaterials` 64 and `MaxForcedBins` 16 (public), `SlotsPerVoxel` 4. Grids of up to 64 materials run on the GPU (D177). |
| `Estimate` | `request` (ScatterRequest); `progress`; `cancellationToken` | `CtScatterResult` | CPU twin when `Supports` fails; builds the `TransportGrid` from the phantom (before checking the GPU is available) and uses the CPU twin when it has more than 64 materials; otherwise `Run`: resets the statistics and calls `CtScatterSimulation.Run` with a factory creating a `Batches` runner. |
| `KernelTable` | `spec` (ScatterKernelSpec); `progress`; `cancellationToken` | `ScatterKernelTable` | Runs the CPU twin's kernel-table generation through `OnCpuByDesign`. |
| `Planar` | `request` (PlanarScatterRequest); `cancellationToken` | `ScatterTally` | A radiograph's scatter batches on the GPU (D181): the CPU twin when the options, materials or an acceptance without its `AcceptanceGrid` are not covered; otherwise a `PlanarRunner` under `Run` and the per-batch tallies summed. |
| `Runner` | `grid`, `views`, `seed`, `options`, `acceptanceGrid` | `Batches` | Internal, for tests: a runner that holds the device until disposed. |
| `PlanarRunner` | `mc` (MonteCarloScatter); `seed`; `acceptance` (FocusedGridAcceptance?) | `Batches` | Internal: the runner of one radiograph view (default `CtScatterOptions`), used by `Planar` and the tests. |
| `PhiloxBlocks` | `sextets` (uint[]) - (c0..c3, k0, k1) per test | uint[] - 4 words per test | Internal, for tests: runs the shader's `kat` entry point (Philox known answers) under the gate. |
| `ResetStats` | - | void | Zeroes the three statistics. |
| `Supports` | `request` / `options` (MonteCarloScatterOptions) | bool | Monte Carlo model, no uncollided tally, histories per batch at least 1, 1 to 16 forced bins, grid acceptance present when acceptance is, and matching slots per voxel. |
| `MainPipeline` / `ClearPipeline` | - | `IGpuPipeline` | Lazily compile the `main` and `clear` entry points of transport.wgsl. |

### TransportGpu.Tables.cs

`Olympus.Simulation.Gpu/Operators/TransportGpu.Tables.cs` · 156 lines

Partial of `TransportGpu`: builds the shader inputs for one scatter run. Produces the u32 buffer (voxel words, composition counts/materials, empty-block flags, spectrum ranges), the f32 buffer (per-voxel densities, composition densities, block majorant densities, detector response, spectrum fluence, per-view source/axes/bin geometry, per-material cross-section tables), the 40 Params words and each view's fixed-point scale. All positions are grid-local; values are computed in double and rounded once.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| Constants | - | - | `ParamWords` 40, `VacuumVoxel` 0xFFFFFFFF, `MixedVoxel` 0x80000000, `ParamJobStart` 23, `ParamJobCount` 24, `ParamGroupJobs` 35, `MaterialStride` 25512, `ViewHeader` 24 (source, axes, aperture, area, scale, a focused grid's U and N, spare), `FloatsPerBin` 8, grid modes `GridNone` 0 / `GridArc` 1 / `GridFocused` 2 (Params `gridOn`; a focused grid's table offset, point count and max tan in Params 37–39, its offset ÷ focus in each bin's slot 6; D181). |
| `Tables` | `grid` (TransportGrid); `views` (IReadOnlyList<MonteCarloScatter>); `seed` (ulong); `acceptanceGrid` (AntiScatterGrid?); `focusedGrid` (FocusedGridAcceptance?, one view only) | (uint[] U, float[] F, uint[] Params, double[] Scale) | Static. Requires one spectrum object, bin count and option set across views (else `InvalidOperationException`) and arc detectors when the grid acceptance is on. Encodes voxel words (vacuum, mixed composition, single-material slot with density in F), composition tables, empty-block flags, response on the energy grid, spectrum fluence and energy/CDF arrays, per-view header (source position, axes, aperture, area, scale) and bin centres/normals/focal directions, and each material's eight tables plus S_max padded to the stride. Fills the Params (Philox key from seed and random domain, offsets, cutoff, roulette, grid-acceptance geometry) and checks the count against 40. The view scale is 2^28 over the view's brightest blank bin, rounded to f32. |
| `AddVec` | `f` (List<float>); `v` (Vec3) | void | Appends x, y, z as floats. |
| `Bits` | `v` (double) | uint | f32 bit pattern. |

## Olympus.Simulation.Gpu/Shaders

| File | Lines |
|---|---|
| [backproject.wgsl](#backprojectwgsl) | 56 |
| [joseph.wgsl](#josephwgsl) | 176 |
| [raycast.wgsl](#raycastwgsl) | 302 |
| [ShaderSource.cs](#shadersourcecs) | 16 |
| [transport.wgsl](#transportwgsl) | 687 |

### backproject.wgsl

`Olympus.Simulation.Gpu/Shaders/backproject.wgsl` · 56 lines

Pixel-driven filtered backprojection for parallel projections, f32. One invocation per (column, row, slice) with workgroup 16 x 16 x 1. Bindings: 0 `Params` (matrix, views, bins, slices, viewStart, viewCount, accumulate), 1 `viewTab` (vec4 per view: u0, du per row, du per column), 2 `q` filtered values [slice][view][bin], 3 `img` sums [slice][row][col]. Entry point `main`: for views viewStart..viewStart+viewCount computes u = u0 + row x duRow + col x duCol, skips bins outside [0, bins-1), linearly interpolates between bin floor(u) and the next, accumulates; writes (or adds to, when accumulate is 1) the pixel. The host multiplies by pi/views.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `main` | `gid` (vec3<u32>) - global invocation id | writes `img` | Backprojects the submitted view range for one pixel of one slice as described above. |

### joseph.wgsl

`Olympus.Simulation.Gpu/Shaders/joseph.wgsl` · 176 lines

Parallel-beam Joseph projector, its exact transpose, and the OS-SART steps, in f32. Bindings: 0 `Params` (20 words), 1 `V` per-view lines (columns flag, v00, perBin, slope; weight, lo, hi), 2 `X` images, 3 `Q` projections (or TV gradient), 4 `B` measured data, 5 `R` row sums, 6 `C` column sums, 7 `L` view lists. `project` samples the image along each bin's line with linear interpolation along its major axis; `gather` computes A^T per pixel by gathering the bins whose lines pass within one pixel (tent weight). Views come from a list so one dispatch covers a subset.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `project` | `s` slice, `li` list entry, `b` bin (u32) | f32 | A.x for one ray: bin range test against lo/hi, line range clamped to the image, sums the two interpolated pixels per line, times weight. |
| `gather` | `s`, `row`, `col` (u32) | f32 | A^T.q at one pixel over the list's views (bin range from the pixel's line geometry, tent weight times weight times q). |
| `forward` (entry, 64x1x1) | `gid` | writes `Q` | Q[outOffset + (s*listLen+li)*bins + b] = A.x; dispatch over bins x list x slices. |
| `residual` (entry) | `gid` | writes `Q` | Q = (B - A.x) / R where R exceeds the row floor, else 0. |
| `back` (entry, 16x16x1) | `gid` | writes `X` | X[outOffset + ...] = A^T.q (used for column sums). |
| `update` (entry) | `gid` | writes `X` | x += lambda x A_s^T q / C_s where C_s exceeds the column floor; optional clamp at 0. |
| `tv_gradient` (entry) | `gid` | writes `Q` | Normalised forward-difference gradient per pixel into Q (2 floats per pixel). |
| `tv_step` (entry) | `gid` | writes `X` | x += beta x divergence; on the last step the optional clamp at 0. |

### raycast.wgsl

`Olympus.Simulation.Gpu/Shaders/raycast.wgsl` · 302 lines

Analytic fan-beam ray caster in f32, one invocation per (channel, view, detector row), workgroup 64 x 1 x 1. Bindings: 0 `Params` (16 words), 1 `rayTab` (sub-ray foot points, directions, s-range, weights, then per-view cos/sin), 2 `prims` (rotation rows + sizes, centre + kind), 3 `regions` (xy bounds, density scale, material, program range, primitive range), 4 `ints` (CSG programs, row region lists and heads, channel groups), 5 `phys` (channel energy weights, mu, world mu, row z), 6 `outp` (sinogram slab). For each sub-ray it intersects every active region's primitives (ellipsoid, finite elliptic cylinder, box as one interval each, clipped to the source-detector segment), sorts the interval ends, assigns each piece to the first region in priority order whose CSG program holds at the midpoint, accumulates path length per material, and sums w_s x w_E x exp(-line integral) with air calibration; writes -ln of the intensity. A ray exceeding 64 primitives, 32 regions or 16 materials writes the overflow mark -3e38 for CPU recomputation.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `interval` | `p` (Prim); `F`, `d` (vec3); `sMin`, `sMax` (f32) | vec2 | Interval of the line inside one primitive (kind 0 ellipsoid, 1 cylinder, 2 box, 3 empty), clipped to [sMin, sMax]; (BIG, -BIG) when empty. |
| `meetsBounds` | `r` (Region); `F`, `d`; `sMin`, `sMax` | bool | Conservative xy slab test of the segment against a region's bounds. |
| `holds` | `r` (Region); `base` (u32) - first interval slot of the region; `s` (f32) | bool | Evaluates the region's postfix CSG program at s using a bit stack in one u32 (union, intersection, difference). |
| `main` (entry) | `gid` (vec3<u32>) | writes `outp` | The per-ray algorithm above; marks overflow instead of a value when local arrays would overflow. |

### ShaderSource.cs

`Olympus.Simulation.Gpu/Shaders/ShaderSource.cs` · 16 lines

Internal static helper that reads an embedded WGSL resource.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ShaderSource.Load` | `fileName` (string) - e.g. "backproject.wgsl" | string - shader text | Reads the manifest resource `Olympus.Simulation.Gpu.Shaders.<fileName>` from this assembly; throws `InvalidOperationException` when it is not embedded. Reads the resource again on every call. |

### transport.wgsl

`Olympus.Simulation.Gpu/Shaders/transport.wgsl` · 687 lines

Monte Carlo scatter transport in f32 (the GPU twin of `MonteCarloScatter`). A workgroup of 64 threads runs 64 histories of one batch (one per thread, D181) cooperatively. Bindings: 0 `P` Params (40 words), 1 `U` u32 buffer (voxel words, composition tables, empty-block flags, spectrum ranges), 2 `F` f32 buffer (densities, majorants, response, spectra, views, material tables), 3 `T` atomic u32 tallies ([job][bin][lo/hi], then collisions per job, then 4 guard counters), 4 `J` jobs (view, batch). Histories start at a point source (aperture direction, spectrum energy), are tracked with Woodcock tracking using per-block majorants; each real collision posts to workgroup memory, then the 64 threads compact the open (collision, bin) pairs (in front of the detector face and passed by the grid) and score them one per lane (D177): forced-detection contributions (k random bins per collision, optional anti-scatter grid acceptance, Klein-Nishina and Rayleigh weights, attenuation by an Amanatides-Woo march) into 64-bit fixed-point tallies added atomically (low word with carry into the high word) so sums are exact and order independent; the history then scatters (Compton by Kahn sampling with S(x) rejection, Rayleigh by the F^2 cumulative), with a cutoff and Russian roulette. Random numbers use Philox4x32-10 keyed from (seed, purpose) with counter (block, history, batch, view).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `mulhilo`, `philox`, `rnd` | operands / counter and key / Rng pointer | vec2<u32> / vec4<u32> / f32 | 32x32 multiply with high word, Philox4x32-10 block, next uniform number in (0, 1] from the stream. |
| `elerp`, `xlerp`, `response`, `mat_base`, `set_energy` | table base and energy or x | f32 / u32 / void | Linear interpolation on the energy grid (0.25 keV, 601 points) and x grid (7501 points); detector response; material table offset; fills per-material total attenuation at an energy. |
| `diag` | `i` (u32) | void | Atomically increments one of the 4 guard counters. |
| `cell`, `face`, `voxel_mu`, `track` | position/direction/voxel | i32 / f32 | Voxel index with a boundary tolerance of a few f32 steps; distance to a block face; attenuation of a voxel; Woodcock tracking returning the voxel of the next real collision or -1 (guard 65 536 block steps). |
| `next_face`, `slab`, `exponents` | geometry | f32 / bool / vec2 | Voxel-march helpers and the attenuation exponents at the incident and scattered energies from a collision to a detector bin. |
| `tally_add` | `index` (u32); `value` (f32) | void | Adds a score in 64-bit fixed point (clamped at 1.8e19, guard 3). |
| `sample_kn`, `sample_compton`, `cumulative_at`, `sample_rayleigh`, `rotate` | RNG, energies, tables | f32 | Klein-Nishina sampling, Compton cosine with S(x) rejection, F^2 cumulative lookup, Rayleigh cosine sampling, rotation of a direction by a polar cosine and azimuth. |
| `perm_get`, `perm_set`, `draw_bins` | sparse permutation / `lid`, `k`, RNG | u32 / void | Partial Fisher-Yates draw of k forced-detection bins stored in workgroup memory. |
| `grid_table`, `bin_geometry`, `bin_open` | tan Δ / point, view and bin offsets | f32 / `BinGeometry` / bool | A focused grid's table lookup; a score's direction, distance, face cosine and grid acceptance (arc: geometric limit; focused: the table at tan Δ, D181); whether a bin can score (phase B's compaction, D177). |
| `score_one` | `tallyBase`, `vb`, `c`, `bin`, `k` (u32) | void | Forced-detection score of posted collision c towards one bin. |
| `start_history`, `interact` | history pointer, view/batch/index, attenuation | bool / void | Starts a history at the source (false when it misses the grid); performs the pending interaction (process choice, angle, azimuth, cutoff, roulette). |
| `main` (entry, 64x1x1) | workgroup id, number of workgroups, local index | updates `T` | Rounds of phase A (each thread tracks to its next collision and posts), barrier, phase B (collisions scored cooperatively), barrier, uniform exit when nothing was posted. |
| `clear` (entry, 256x1x1) | `gid`, `nwg` | zeroes `T` | Clears the tally buffer. |
| `kat` (entry, 64x1x1) | `gid` | writes `T` | Philox known-answer check used by tests. |

