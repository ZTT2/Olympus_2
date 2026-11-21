# Code review notes: Simulation libraries (CPU and GPU)

Part of the [code review of 20 November 2026](README.md). Commit `0d8c37f`, version 2.9.3. Notes only: no code was changed.

Each finding: category, severity (P1 data loss or wrong regulated result or access failure; P2 wrong result or failed operation under stated conditions, or a significant maintainability or speed cost; P3 minor), where, evidence, why it matters, direction, confidence. A **Verification** line means a second, stronger model re-traced the claim against the code.

## A10: `Olympus.Simulation.Gpu`, `Olympus.Simulation.Gpu/Operators`, `Olympus.Simulation.Gpu/Shaders`, `Olympus.Simulation/Compute`, `Olympus.Simulation/Criteria`, `Olympus.Simulation/Geometry`, `Olympus.Simulation/Io`, `Olympus.Simulation/Materials`, `Olympus.Simulation/Numerics`, `Olympus.Simulation/Random`, `Olympus.Simulation/Raster`

Slice: 47 files (Olympus.Simulation.Gpu core, operators and shaders; Olympus.Simulation Compute, Criteria, Geometry, Io, Materials, Numerics, Random, Raster). All read in full. Nothing could be built or run; every claim below comes from reading and grepping the snapshot at /home/claude/oly/src.

### A10-01 · BUG · P2 · DeviceProbe.Run deletes its sentinel with a plain File.Delete after the device is already open
- Where: `Olympus.Simulation.Gpu/DeviceProbe.cs:98` (compare `DeleteSentinel` at :135-150); caller `Services/Simulation/ComputeSetup.cs:219-224`
- Evidence: `File.Delete(sentinelPath);` runs after `finished.Wait` with `device` already created. `DeleteSentinel` exists precisely because "a virus scanner may hold a new file" (retry once) but is not used here. A second, smaller inconsistency: `WriteSentinel` at :59 also throws on an unwritable folder, while `GpuDeviceFactory.TryWriteSentinel` (DeviceFactory.cs:161-171) treats the same failure as non-fatal.
- Why it matters: a transient IOException/UnauthorizedAccessException on the just-written `gpu-probe.sentinel` escapes `Run`. `ComputeSetup.RunProbe` catches it and reports `Failed`, so the successfully opened `DawnGpuDevice` (native device, queue, instance) is never disposed and the GPU stays off for the session. The undeleted sentinel then makes the next start report `CrashedBefore` ("The last GPU check did not finish ... may have crashed Olympus") and keep the GPU off until the user clicks Try the GPU Again. One locked file cascades to a false crash verdict.
- Direction: delete with `DeleteSentinel` (retry) and treat a failed delete as non-fatal (log it, keep `Available`); or dispose the device in a `try/catch` around the delete. Optionally make the initial `WriteSentinel` failure non-fatal like the operator guard.
- Confidence: medium (traced the code path; I did not reproduce an AV lock, I rely on the code's own comment that it happens).
- **Verification:** PLAUSIBLE, severity P3. `Olympus.Simulation.Gpu/DeviceProbe.cs:98` uses a bare `File.Delete(sentinelPath)` after the device has been created. If it throws, `device` (set at :70) is never returned or disposed, `ComputeSetup.RunProbe` (Services/Simulation/ComputeSetup.cs:217-224) catches IOException or UnauthorizedAccessException and reports Failed, and the sentinel left behind gives `CrashedBefore` on the next start (:51-57). The retrying `DeleteSentinel` (:135-150) exists but is not used here. **Correction:** the effect is bounded. Jobs run on the CPU with correct results, and Try the GPU Again clears the sentinel (`ClearSentinel`, :132), so P3 rather than P2. The direction is right: use `DeleteSentinel` and treat a failed delete as non-fatal.

### A10-02 · BUG · P2 · Any exception inside a GPU call, including caller/validation errors, turns the GPU off for the whole session
- Where: `Olympus.Simulation.Gpu/Operators/GpuOperator.cs:91-95`; `Operators/TransportGpu.cs:46-52`; (verified outside slice) `Olympus.Simulation/Physics/Transport/CtScatterSimulation.cs:262-264`
- Evidence: `catch (Exception e) { Gpu.TurnOff(e is GpuDeviceLostException ? ... : $"The GPU failed: {e.Message} ..."); return OnCpu(onCpu); }`. In `TransportGpu.Estimate` the whole `CtScatterSimulation.Run(...)` (which throws `ArgumentException("Ratio smoothing needs the unit's kernel table.")` and `ArgumentOutOfRangeException` for bad options before any GPU use) is the `onGpu` lambda.
- Why it matters: a request with `RatioSmoothing` and no kernel table (or any other bad argument, or a throwing `IProgress` callback, or the `InvalidOperationException("The GPU transport needs one spectrum ...")` thrown by `Tables`) is classified as a GPU failure. The GPU is switched off, the user sees the "GPU turned off" notice, every later job in the session runs on the CPU, and then the CPU twin throws the same argument exception anyway. OsSartGpu avoids this by calling `settings.Validate()` before `Run`; TransportGpu and AnalyticProjectorGpu do not.
- Direction: validate the request before `Run` (as OsSartGpu does) and/or let `Run` rethrow exceptions that are not device faults (`ArgumentException`, `InvalidDataException`, exceptions from the progress callback) without calling `TurnOff`; keep the catch-all only for `GpuDeviceLostException`, `InvalidOperationException` from `CreatePipeline`/bind groups and similar device errors.
- Confidence: medium (traced for TransportGpu with RatioSmoothing and a null table; I did not check whether the pipeline always supplies the table).
- **Verification:** REFUTED, severity none. the catch-all in `GpuOperator.cs:91-95` is documented design (class doc :6-8 and Run doc :47-50: "any other failure ... turns the GPU off for the session"). The claimed triggers cannot happen in production. `CtAcquisitionPipeline.Scatter.cs:154` always passes `run.KernelTable(centre)` when `UsesKernelInScatterStage` (:190-191) is true, and that is exactly the case where Monte Carlo ratio smoothing is on, so the `ArgumentException` at `CtScatterSimulation.cs:264` is unreachable from the pipeline. `SparseViews` and `BatchesPerRound` come only from the built-in recipes (no production setter found). The "one spectrum" `InvalidOperationException` in `TransportGpu.Tables.cs:41` checks an invariant that `CtScatterSimulation.Run` builds itself. **Correction:** as hardening, validating before `Run` the way OsSart does is reasonable. As a production bug it does not hold.

### A10-03 · BUG · P3 · The first-run crash sentinel is left behind when the app exits during a long first GPU job, so the next start disables the GPU
- Where: `Olympus.Simulation.Gpu/DeviceFactory.cs:96-110`; `DeviceProbe.cs:51-58`
- Evidence: `Guarded` writes the sentinel and deletes it only in `finally`; `DeviceProbe.Run` ignores a first-run sentinel only when `process == Environment.ProcessId`.
- Why it matters: the first GPU run of the transport operator takes minutes. If the user quits Olympus (or the process is killed, or power fails) while it runs, the background thread never reaches `finally`; the next process has a different PID and reports "may have crashed Olympus", keeping the GPU off until a manual retry. A deliberate quit is therefore treated as a driver crash.
- Direction: clear the first-run sentinel on orderly shutdown (cancel the job, or delete in an app-exit hook), or store a "clean exit" marker next to it.
- Confidence: low-medium (I did not check the app's shutdown path; grep found `ClearSentinel` only in `ComputeSetup.TryAgain`).

### A10-04 · BUG · P3 · A GPU call that fails part-way reports progress from 0 again when the CPU twin reruns it
- Where: `Operators/GpuOperator.cs:52-104` with `AnalyticProjectorGpu.cs:107`, `BackprojectorGpu.cs:82`, `OsSartGpu.cs:157`, `TransportGpu.Batches` (via `CtScatterSimulation`)
- Evidence: `onGpu` reports to `progress` as it goes; on failure `OnCpu(onCpu)` calls `Cpu.Project/Backproject/Reconstruct/Estimate(request, progress, ...)` with the same `progress`.
- Why it matters: after, say, 70 % on the GPU, a device loss makes the bar jump back to 0 (the same applies to the transport runner). Consumers that assume a never-decreasing series (see `ChunkProgress`, which exists to guarantee exactly that) see it go backwards.
- Direction: wrap the progress passed to the GPU attempt so `Run` can tell the CPU rerun to report as `max(previous, new)`, or restart with a fresh scale mapped over the remaining range.
- Confidence: medium (traced; UI effect not checked).

### A10-05 · BUG · P3 · StageResultFormat bounds element counts by 2^31 instead of the payload, and verifies the checksum only after parsing
- Where: `Olympus.Simulation/Io/StageResultFormat.cs:39,143-154,226-231,241-246`; caller `Services/Simulation/DiskStageCache.cs:307`
- Evidence: `Count` accepts anything up to `int.MaxValue - 1024`; `ReadDoubles` does `new double[Count(r)]` (up to 16 GiB) before reading; the SHA-256 is compared only at the end (line 154).
- Why it matters: a bit flip in a count field of a damaged cache file allocates a huge array and throws `OutOfMemoryException`, which `DiskStageCache` does not catch (it handles `OsimFormatException`, `InvalidDataException`, `JsonException`, `ArgumentException`, `EndOfStreamException`), instead of the intended `InvalidDataException`/cache miss. The header comment claims `MaxPayloadBytes` "bounds every allocation made from header values", but counts inside the payload are not bounded by it.
- Direction: when the stream is seekable (the writer requires it) verify the SHA-256 first, or bound every count by the bytes remaining in the declared payload (track consumed bytes in `HashingStream`).
- Confidence: medium (traced; not reproduced with a corrupted file).

### A10-06 · BUG · P3 · Transform3.FromAxisAngle with a zero axis returns a scaled identity that is not a rotation
- Where: `Olympus.Simulation/Geometry/Transform3.cs:28-37`
- Evidence: `Vec3 k = axis.Normalized();` returns Zero for a zero axis, so every term with `k` vanishes and the matrix is `cos(angle) * I`.
- Why it matters: for an angle other than 0 the result is non-orthogonal while the type promises "R orthogonal" and `Inverse()` simply transposes it, so points shrink silently. Not shown to be reachable from callers.
- Direction: throw `ArgumentException` for a zero-length axis (or document and return identity).
- Confidence: low (did not grep all callers).

### A10-07 · BUG · P3 · VoxelGridGeometry.Covering silently yields a wrong grid for an empty, non-finite or enormous box
- Where: `Olympus.Simulation/Raster/VoxelGridGeometry.cs:18-25`
- Evidence: `Math.Max(1, (int)Math.Ceiling((hi - lo) / spacingMm - 1e-9))` casts a double to int unchecked; for `Box3.Empty` (hi-lo = -inf) or a count above int range the cast gives int.MinValue so `Max` returns 1; for an empty box the centre is NaN so the origin is NaN. `Validate()` cannot catch a NaN origin or a clipped count.
- Why it matters: a one-voxel grid (or a NaN origin) is produced instead of an error, and `PhantomRasterizer` then rasterises garbage without complaint.
- Direction: reject `box.IsEmpty`, non-finite extents and `spacingMm <= 0` explicitly, and compute the count in `long` with a range check.
- Confidence: low (inferred from the cast semantics; callers may never pass such a box).

### A10-08 · PERF · P2 · Fft.Transform recomputes the twiddle table and InverseReal copies both arrays on every call, and the callers call it per detector row
- Where: `Olympus.Simulation/Numerics/Fft.cs:26-34` (table), `:81-84` (copies); callers (outside slice) `Physics/Ct/FbpFilter.cs:70-72`, `Physics/Ct/SiemensStyleIr.Admire.cs:236-238`, `Physics/Transport/ScatterSmoothing.cs:157-159`
- Evidence: each `Transform` allocates `cos`/`sin` arrays of n/2 and evaluates `Math.Cos`/`Math.Sin` for every k; `InverseReal` does `re.ToArray()` and `im.ToArray()`. `FbpFilter.Apply` runs `ForwardReal` then `InverseReal` for every (row, view) pair (`rows = RowZMm.Count * Views`).
- Why it matters: for a 1000-view, 64-row reconstruction that is about 128 000 transforms, each paying n/2 trig evaluations plus four allocations (two for the table, two for the copies) on top of the n log n butterflies; the trig and allocation cost is of the same order as the FFT itself and creates GC pressure in every parallel worker.
- Direction: cache twiddles per size (a static `ConcurrentDictionary<int, (double[] Cos, double[] Sin)>` or an `FftPlan` object created once per filter; the inverse uses the negated sine), and give `InverseReal` an in-place/scratch overload so the per-row buffers owned by the callers are reused.
- Confidence: medium (counted from the code; not profiled).

### A10-09 · PERF · P2 · CSG solids allocate two List<Interval> per node per ray, bypassing the pooled hit list the projector passes in
- Where: `Olympus.Simulation/Geometry/Csg.cs:68-74`, `:91-97`, `:114-120`; pooled caller `Physics/Ct/AnalyticProjector.Trace.cs:22` (`r.Solid.Intersect(ray, s.Hits)`)
- Evidence: `var a = new List<Interval>(); var b = new List<Interval>(); left.Intersect(ray, a); right.Intersect(ray, b);` in `Union`, `Intersection` and `Difference`.
- Why it matters: the CPU analytic projector traces channels x views x rows x sub-rays rays (hundreds of millions for a study) and passes a per-thread pooled list precisely to avoid allocation; every region whose solid is a CSG node then allocates two lists (plus more for nested nodes) per ray, which is heavy GC churn on the CPU path and on the reference path the GPU is compared with.
- Direction: take scratch lists from a `[ThreadStatic]` pool (depth-indexed) or add an `Intersect(in Ray, List<Interval> into, IntervalScratch scratch)` overload so nodes reuse them.
- Confidence: medium-low (did not measure how many phantom regions are CSG).

### A10-10 · PERF · P3 · The GPU twins build their (large) inputs before checking that the GPU is usable, so a switched-off GPU doubles the work
- Where: `Operators/TransportGpu.cs:44-45` (`TransportGrid.FromPhantom` before `Run`); `Operators/AnalyticProjectorGpu.cs:52-54` (`sceneOf` + `BuildTables` before `Run`)
- Evidence: the CPU decision (`!Gpu.IsAvailable`) is only taken inside `GpuOperator.Run`, after the grid or tables exist; the CPU twin (`CpuPhotonTransport.Estimate`, `AnalyticProjector`) then builds its own copy.
- Why it matters: once the GPU is turned off (device lost, or the user chose CPU only) every remaining rotation/projection of the same job rasterises the transport grid (or builds the ray tables) twice, and the same happens after a mid-job fallback. The work is wasted, not wrong.
- Direction: test `Gpu.IsAvailable` (and `RowsPerSlab(...) >= 1` first for the projector, which is cheap) before building anything; build the grid inside the GPU lambda or share it with the CPU twin.
- Confidence: high that the order is as described; the cost of `FromPhantom` was not measured.

### A10-11 · PERF · P3 · Read-backs make two or three extra full-size copies
- Where: `DeviceDawn.cs:137-140`; `Operators/BackprojectorGpu.cs:62,84-87`
- Evidence: `byte[] copy = new byte[bytes]; ... span[..bytes].CopyTo(copy); ... copy.CopyTo(MemoryMarshal.AsBytes(destination));` and the backprojector downloads into a separate `sums` array and then scales into `image`.
- Why it matters: a slab read-back can be up to the 128 MiB binding limit, so each download allocates a large-object-heap array of that size, copies it twice, and the backprojector holds a further slab-size `sums` array for the whole call.
- Direction: copy straight into the destination from inside the mapped-range callback (pin `destination` with `fixed` and capture the address as `nint`, since a `Span` cannot be captured); download directly into the image slice and scale in place.
- Confidence: medium (the lambda cannot capture a Span, so a pinned pointer is the fix; not measured).

### A10-12 · PERF · P3 · A new bind group and entries array is created for every dispatch and never reused
- Where: `DeviceDawn.cs:217-226`
- Evidence: `Dispatch` allocates `BindGroupEntry[]` and calls `_device.CreateBindGroup` each time; the bind group is not disposed (WebGPUSharp releases native handles on finalisation).
- Why it matters: OS-SART issues 2 dispatches per subset per iteration plus 2 per TV step, the analytic projector one per chunk of views, with identical buffer sets each time (only the params contents change), so thousands of identical native bind groups accumulate until the GC finalises them.
- Direction: cache the bind group per (pipeline, binding list) inside `DawnGpuDevice` (or let `ParallelJosephProjectorGpu`/operators hold a prepared binding object).
- Confidence: low-medium (not measured; Dawn may be cheap here).

### A10-13 · PERF · P3 · Every entry point recompiles the whole shader module, and the shader text is re-read from the resource each time
- Where: `DeviceDawn.cs:185-208` (`CompileLocked` creates a module per call); `Shaders/ShaderSource.cs:9-15`; callers `ParallelJosephProjectorGpu.cs:157-163` (6 entry points of joseph.wgsl), `TransportGpu.cs:77,108,110` (`main`, `clear`, `kat` of the 687-line transport.wgsl)
- Evidence: `IGpuDevice.CreatePipeline(wgsl, entryPoint, label)` takes the source string, so each pipeline parses, validates and translates the module again; `ShaderSource.Load` reads the embedded stream every time.
- Why it matters: avoidable start-up cost (the transport shader "compiles in a few seconds" per the code's own comment, multiplied by entry points) on a path that runs inside the 30 s compile timeout.
- Direction: cache `ShaderModule` by source text inside the device and create several pipelines from one module; cache `ShaderSource.Load` results in a static dictionary.
- Confidence: low (the dominant cost may be backend pipeline compilation, which is per entry point anyway).

### A10-14 · PERF · P3 · RowCandidates copies its candidate list for every voxel row
- Where: `Olympus.Simulation/Raster/PhantomRasterizer.cs:307-313`
- Evidence: `return _scratch.ToArray(); // a copy: the scratch list is reused inside the row`, called for every corner row and every voxel row of every slab.
- Why it matters: one array per row (about 2 x ny x depth per slab) only because `Supersample` reuses the same `_scratch` list.
- Direction: give `Supersample` its own scratch list and return a span of the row list directly.
- Confidence: high (small cost).

### A10-15 · PERF · P3 · .osim read and write convert one float at a time, while the stage file format copies in bulk
- Where: `Olympus.Simulation/Io/OsimReader.cs:57`; `Io/OsimWriter.cs:41-43`; contrast `Io/StageResultFormat.cs:205,223`
- Evidence: `BinaryPrimitives.ReadSingleLittleEndian(buffer.AsSpan(i * 4))` / `WriteSingleLittleEndian` in a per-sample loop; `StageResultFormat` uses `MemoryMarshal.AsBytes(...)` and `ReadExactly` directly (and refuses big-endian machines).
- Why it matters: payloads up to 2 GiB (about 500 million samples) go through a per-element loop; two ways of serialising float arrays in one library.
- Direction: on little-endian hosts read/write with `MemoryMarshal.AsBytes` (as the stage file does) and keep the per-element path only for big-endian.
- Confidence: medium.

### A10-16 · CONSISTENCY · P3 · Compiled pipelines are cached in three different ways and never released
- Where: `Operators/ParallelJosephProjectorGpu.cs:30,157-163` (static `ConditionalWeakTable` per device, dictionary per entry point); `AnalyticProjectorGpu.cs:36,68`, `BackprojectorGpu.cs:28,53`, `TransportGpu.cs:24,108-110` (a field per operator instance); `DeviceDawn.cs:376-379` (`DawnPipeline.Dispose` does nothing)
- Evidence: `Operators(cpu)` creates fresh operator instances on each call, so their `_pipeline` fields start empty, while the Joseph pipelines survive for the device's life.
- Why it matters: the same concept (compile once per device and entry point) has two behaviours; whether a shader recompiles depends on how often `GpuDeviceFactory.Operators` is called (the app resolves once per runner today, `SimulationJobRecords.cs:99`, so this is latent).
- Direction: one pipeline cache owned by `GpuDeviceFactory`/`IGpuDevice` keyed by (shader file, entry point), used by every operator.
- Confidence: medium.

### A10-17 · CONSISTENCY · P3 · The submit-time governor and the slab-sizing rule are written four times with different constants
- Where: governors: `AnalyticProjectorGpu.cs:28,96-104` (20 ms, chunk of views); `OsSartGpu.cs:33,173-178` (30 ms, `NextSlab`); `TransportGpu.Batches.cs:17,204-219` (30 ms, `_jobsPerSubmit`); `BackprojectorGpu.cs:23` (fixed 2^27 interpolations). Slab sizing: `AnalyticProjectorGpu.cs:58-63`, `BackprojectorGpu.cs:43-48`, `OsSartGpu.cs:56-64`, `ParallelJosephProjectorGpu.cs:166-169`.
- Evidence: each file repeats `Math.Min(Math.Min(count, limit), MaxComputeWorkgroupsPerDimension)` and `MaxStorageBufferBindingSize / bytesPerUnit`; each comment cites the same 50 ms plan limit but the targets are 20, 30 and 30 ms.
- Why it matters: one rule (keep a submit well under the display-driver timeout, never exceed the binding limit) must be changed in four places; the divergent targets look accidental.
- Direction: a small `SubmitGovernor` (target ms, growth cap, `Next(count, ms)`) and a `GpuLimits.SlabCount(units, bytesPerUnit)` helper.
- Confidence: medium.

### A10-18 · CONSISTENCY · P3 · Small helpers and tolerances are duplicated between files
- Where: f32-bits helper `AnalyticProjectorGpu.Tables.cs:222` (`F`), `ParallelJosephProjectorGpu.cs:148` (`Bits`), `TransportGpu.Tables.cs:155` (`Bits`); primitive validity `AnalyticProjectorGpu.Tables.cs:220` (`Positive`) vs `Geometry/Solids.cs:145` (`SolidMath.IsPositive`); `FractionSumTolerance` in `Materials/MaterialMixing.cs:16` and `Materials/PhantomMaterial.cs:57` (and `Stoichiometry.cs:29` uses the latter); create-and-upload buffer helper only in `AnalyticProjectorGpu.cs:123-128` while the other operators repeat `CreateBuffer` + `Upload`.
- Evidence: identical bodies (`BitConverter.SingleToUInt32Bits((float)v)`, `v > 0.0 && double.IsFinite(v)`, `1e-6`).
- Why it matters: the encoder's notion of an empty primitive must equal the CPU solid's `_valid`; today they match by copy, not by construction.
- Direction: one shared `GpuBits`/`Float32` helper in the Gpu assembly, let `RayCastPrimitive` carry the validity computed by the CPU solid, and one tolerance constant.
- Confidence: high (exact duplicates).

### A10-19 · CONSISTENCY · P3 · Layout constants mirrored between C# and WGSL are only checked in one place
- Where: `Operators/TransportGpu.Tables.cs:20,126,144` (`MaterialStride` 25512, padding loop, Params length check); `Operators/TransportGpu.Batches.cs:10` (`HistoriesPerWorkgroup` 256) vs `Shaders/transport.wgsl:44-46,54-62,402` (`E_COUNT` 601, `X_COUNT` 7501, `T_*` offsets, `HISTORIES_PER_WG`); `ParallelJosephProjectorGpu.cs:18` (20 words) vs joseph.wgsl `Params`; `AnalyticProjectorGpu.Tables.cs:18` (16 words) vs raycast.wgsl `Params`.
- Evidence: `while (f.Count - start < MaterialStride) f.Add(0f);` pads but never checks the table did not already exceed the stride; the transport Params length is asserted (`p.Length != ParamWords`) but the joseph/raycast/backproject ones are not; the numbers 601/7501 only equal `TransportMaterial.EnergyCount`/`XCount` by today's values (I verified they match: 5 x 601 + 3 x 7501 + 1 = 25 509, rounded to 25 512).
- Why it matters: if the energy grid or x grid changes, material tables misalign silently (wrong physics, no error) until a parity test fails.
- Direction: assert `f.Count - start == MaterialStride` after padding, and generate a `const` header from the C# constants when loading the shader (`ShaderSource.Load` prepends it) so the two sides cannot drift.
- Confidence: medium (current values are consistent; the risk is future drift).

### A10-20 · SPAGHETTI · P3 · Three setup methods are 85-110 lines doing several unrelated jobs
- Where: `Operators/TransportGpu.Tables.cs:34-146` (`Tables`, 112 lines: validation, voxel words, spectrum, per-view geometry, material tables, Params); `Operators/OsSartGpu.cs:66-167` (`OnGpu`, 101 lines: view lists, row sums, column sums, slab loop, progress); `Operators/AnalyticProjectorGpu.Tables.cs:37-123` (`BuildTables`, 86 lines: regions, row lists, physics, params).
- Evidence: each method builds 4-6 separate buffers in sequence with shared running offsets (`oCount`, `oMat`, ... ; `rowHeadOffset`, `groupOffset`, ...).
- Why it matters: the offsets form a hidden contract with the shader; splitting into `EncodeVoxels`, `EncodeSpectrum`, `EncodeViews`, `EncodeMaterials` (each returning its offset) would make the layout checkable and testable.
- Direction: split by buffer section and return a small layout record that also feeds the Params words.
- Confidence: medium.

### A10-21 · DEAD · P3 · Members with no production caller or reader
- Where (all grepped across `/home/claude/oly/src` with `grep -rn --include=*.cs`; "tests only" = referenced only under `Tests/`): `Operators/AnalyticProjectorGpu.Tables.cs:33,121` (`Tables.SubRays` is set, never read); `Compute/RayCastScene.cs:86` (`SameAs`, tests only: `RayCastSceneTests.cs:34`); `Operators/ParallelJosephProjectorGpu.cs:83,101` (`Forward`, `Back`: tests only, `OsSartGpuTests.cs`; OsSartGpu uses `Params`/`Run` directly, and the class doc says "for the iterative engine (step 8.10)"); `Random/Philox.cs:156` (`PhiloxStream.NextFloat`: no callers at all); `Raster/VoxelGrid.cs:110-139` (`WriteTo`, `ToBytes`: tests only, and no reader exists); `Raster/VoxelGrid.cs:80,96` (`HasDensityScale`, `LabelVolumeMm3`: tests only); `Materials/MaterialMixing.cs:55,65,74,51` (`PartialVolumeSignal`, `MixtureRelaxationTimeMs`, `PathSpeedOfSound`, `RelativeElectronDensity`: tests only); `Materials/PhantomMaterial.cs:128` (`NeedsFit`: tests only).
- Evidence: grep results listed above; `HasPendingWork`, `Runner` and `PhiloxBlocks` are deliberate test hooks and are not counted.
- Why it matters: speculative MR/ultrasound mixing rules, an unreadable voxel-grid dump and a second projector API add surface to maintain and test with no feature behind them.
- Direction: delete or move the test-only members next to their tests; keep `VoxelGrid.WriteTo` only if a reader/hash consumer is planned.
- Confidence: high for `SubRays` and `NextFloat`; medium for the rest (they may be intended for planned features).

#### Files with no findings
- `Olympus.Simulation.Gpu/DeviceErrors.cs`
- `Olympus.Simulation.Gpu/IGpuDevice.cs`
- `Olympus.Simulation.Gpu/Shaders/backproject.wgsl`
- `Olympus.Simulation.Gpu/Shaders/joseph.wgsl` (Params order and binding use checked against `ParallelJosephProjectorGpu`/`OsSartGpu`: consistent)
- `Olympus.Simulation.Gpu/Shaders/raycast.wgsl` (Params/Region layout checked against `AnalyticProjectorGpu.Tables.cs`: consistent)
- `Olympus.Simulation/Compute/ChunkProgress.cs`
- `Olympus.Simulation/Compute/ComputeCallLog.cs`
- `Olympus.Simulation/Compute/ComputeOptions.cs`
- `Olympus.Simulation/Compute/CpuOperators.cs`
- `Olympus.Simulation/Compute/Operators.cs`
- `Olympus.Simulation/Criteria/CriteriaTable.cs`
- `Olympus.Simulation/Geometry/Primitives.cs`
- `Olympus.Simulation/Geometry/Solids.cs`
- `Olympus.Simulation/Io/OsimFormat.cs`
- `Olympus.Simulation/Materials/BuiltInMaterials.cs` (compositions sum to 1 and densities match NIST Table 2 as quoted)
- `Olympus.Simulation/Materials/CtPhantomMaterials.cs`
- `Olympus.Simulation/Materials/PhantomMaterialLibrary.cs`
- `Olympus.Simulation/Materials/Stoichiometry.cs`
- `Olympus.Simulation/Numerics/Interp.cs`
- `Olympus.Simulation/Raster/CompiledPhantom.cs`

(The remaining files appear in at least one finding above, as a location or as supporting evidence: DeviceDawn.cs, DeviceFactory.cs, DeviceProbe.cs, AnalyticProjectorGpu.cs, AnalyticProjectorGpu.Tables.cs, BackprojectorGpu.cs, GpuOperator.cs, OsSartGpu.cs, ParallelJosephProjectorGpu.cs, TransportGpu.Batches.cs, TransportGpu.Tables.cs, TransportGpu.cs, ShaderSource.cs, transport.wgsl, RayCastScene.cs, Csg.cs, Transform3.cs, OsimReader.cs, OsimWriter.cs, StageResultFormat.cs, MaterialMixing.cs, PhantomMaterial.cs, Fft.cs, Philox.cs, PhantomRasterizer.cs, VoxelGrid.cs, VoxelGridGeometry.cs.)

#### Not covered
- None. All 47 files in the slice were read in full.

## A11: `Olympus.Simulation/Phantoms`, `Olympus.Simulation/Phantoms/BuiltIns`, `Olympus.Simulation/Phantoms/Generators`, `Olympus.Simulation/Pipeline`, `Olympus.Simulation/Reference`, `Olympus.Simulation/Truth`

Slice: 44 files (Phantoms, Pipeline, Reference, Truth of Olympus.Simulation). All 44 were read in full. Greps below were run over /home/claude/oly/src (`*.cs`, `*.axaml`).

### A11-01 · BUG · P2 · Iterative (SAFIRE/ADMIRE-style) result is served from cache after an mAs change when quantum noise is off
- Where: `Olympus.Simulation/Pipeline/CtAcquisitionPipeline.cs:134-143` (noise key), `:153-155` (reconstruct key); `Olympus.Simulation/Pipeline/CtAcquisitionPipeline.Iterative.cs:146` (variance map)
- Evidence: noise key adds `mAs`, `seed`, `sliceMm`, `electronicCounts` only `if (request.Recipe.QuantumNoise)`; reconKey = upstream noiseKey + calibration + kernel + MethodText + matrix + fov + bhc + scatterCorrection + unit + operator (no mAs). `ReconstructIterative` does `NoiseVarianceMap.FanVariance(run.NoiseFreeMean!, run.Quanta!, run.NoiseSettings!, ...)` where `NoiseSettings` carries `request.MAs`, slice thickness, seed and electronic noise regardless of `QuantumNoise`.
- Why it matters: the comment in `Run` says "with it off an mAs-only change reuses the reconstruction". That is true for FBP/OS-SART, but the iterative engine feeds that per-ray variance into the edge-preserving prior (`EdgePreservingPrior` uses sigma_ij from the noise map; the Huber knee is expressed in noise SDs, see `SiemensStyleIr.Kernel.cs:24-34`). Input: SAFIRE/ADMIRE-style, QuantumNoise = false (e.g. the Ground-truth reference recipe, `GroundTruth.ReferenceRecipe`), run at 100 mAs then at 400 mAs: reconKey is identical, so the second run returns the 100 mAs image (different knee, hence different edge smoothing) while its fingerprint says 400 mAs.
- Direction: in `Run`, when `IsIterative(recipe)` add mAs, seed-independent noise inputs (mAs, slice thickness, electronic noise) to the reconstruct key (e.g. a `StageKey.Add("irNoiseMap", ...)` part computed from `noiseSettings`), or add them to `MethodText` for iterative methods only. Keep FBP keys unchanged.
- Confidence: medium. I traced the keys and the variance input; I did not trace inside `SupportGrid.ReconstructSafireMu` to measure how much the output changes (the prior code reads `variance` per pair, so a change is expected, size unknown).
- **Verification:** CONFIRMED, severity P2. `Olympus.Simulation/Pipeline/CtAcquisitionPipeline.cs:134-140` adds mAs, seed, sliceMm and electronic noise to the noise key only when `QuantumNoise` is on. `reconKey` (:153-155) has upstream noiseKey, calibration, kernel, `MethodText`, matrix, fov, bhc, scatter correction, unit and operator. `MethodText` for SAFIRE/ADMIRE (CtAcquisitionPipeline.Iterative.cs:64-65) holds the profile, strength, κ, loops, table and sub-slices, but no mAs. `ReconstructIterative` (:146) builds the variance with `NoiseVarianceMap.FanVariance(..., run.NoiseSettings!)`, which scales by `MAs * SliceThicknessMm` (NoiseVarianceMap.cs:68). The comment at Iterative.cs:148-150 itself says a uniform σ² scale moves the prior's knee. The cache is the shared `DiskStageCache.For(store)` (DiskStageCache.cs:80-83, used by SimulationJobRecords.cs:101), so it is shared across studies. **Correction:** none. How much the image changes is unquantified; the in-code note suggests only the knee moves, so the effect is mostly on edges.

### A11-02 · BUG · P2 · Cached volume can carry a stale SliceThickness (written to DICOM) because the reconstruct key omits OutputSliceThicknessMm
- Where: `Olympus.Simulation/Pipeline/CtAcquisitionPipeline.cs:153-155` and `:210`; `CtAcquisitionPipeline.Scatter.cs:100-101` (`SliceProfileText`); consumer `Services/Dicom/DicomSimulationWriter.cs:264` (outside slice)
- Evidence: `SliceThicknessMm = run.OutputSliceThicknessMm,` is stored in the `CtImageVolume` that the stage caches under reconKey; the thickness reaches the key chain only through `SliceProfileText` (`"centre-row"` when samples <= 1), the scatter key (only when scatter is on) and the noise key (only when noise is on). `DicomSimulationWriter` does `ds.AddOrUpdate(DicomTag.SliceThickness, Ds(v.SliceThicknessMm))`.
- Why it matters: recipe with `SliceProfileSamples = 1` (the Preview recipe), scatter Off, noise off (the reference recipe is exactly this): changing the slice thickness 5 -> 3 mm gives the same primary, detector, noise and reconstruct keys, so the cached volume with SliceThickness 5 is returned and exported/shown as 5 mm. Pixels are right (FBP of a centre row does not depend on thickness); the metadata is wrong.
- Direction: add `run.OutputSliceThicknessMm` to the reconstruct key (it is a property of the output, like matrix/fov), or stamp the thickness onto the returned volume after the cache read (`volume with { SliceThicknessMm = ... }`).
- Confidence: medium. Traced key chain and writer; did not run it.
- **Verification:** CONFIRMED, severity P3. `CtAcquisitionPipeline.cs:210` stores `SliceThicknessMm = run.OutputSliceThicknessMm` in the cached volume. With `SliceProfileSamples = 1` (Preview, SimulationRecipe.cs:82), `SliceProfileText` is `"centre-row"` (Scatter.cs:100-101), and Preview's `CentralSliceOnly` keeps `rowsZMm` the same. With scatter off the scatter key adds nothing, and with noise off `sliceMm` is not in the noise key (:136-138). The calibration, kernel and BHC keys (:250-262; ReconKernel.cs:33-34) hold no thickness. The DICOM writer stamps `v.SliceThicknessMm` (DicomSimulationWriter.cs:264), and DiskStageCache round-trips it (:243, :267). **Correction:** the pixels are right and only the metadata is wrong, under narrow conditions (Preview with noise off), so P3 rather than P2. The fix as proposed (stamp the thickness after the cache read, or key on it) is right.

### A11-03 · BUG · P2 · Invalid recipe/kernel combinations are rejected only after the expensive stages have run
- Where: `CtAcquisitionPipeline.cs:147` (`KernelWindow(run)`), `:151` (`PlanIterative(run)`); `CtAcquisitionPipeline.Iterative.cs:84-85`; `CtAcquisitionPipeline.Scatter.cs:226-227` (`CorrectScatter` option check)
- Evidence: `if (!UsesSiemensStyleKernel(run, out ...)) throw new ArgumentException($"{MethodName(...)} needs a Siemens-style kernel ...")` is reached at line 151, after stages 1-5 (primary projection, Monte Carlo scatter, detector, noise) have been computed. `CorrectScatter` throws `ArgumentOutOfRangeException` for `Iterations < 1` or `MinCorrectedFraction` outside (0,1) inside the reconstruct stage, again after the scatter stage.
- Why it matters: a SAFIRE/ADMIRE recipe with a generic kernel (or a bad `ScatterCorrection` option) with the Realistic recipe spends minutes of Monte Carlo before failing with the argument exception. Inputs that are known invalid from the request alone should fail in the `RunContext` constructor, like kV, mAs and the ADMIRE slice-thickness check already do (`CtAcquisitionPipeline.Run.cs:31-38`, `:41`).
- Direction: add a `Validate()` step at the top of `Run`/`RunContext` ctor: iterative method needs `SiemensStyleKernel`; non-OS-SART needs `IKernelWindow` or `SiemensStyleKernel`; scatter-correction options range; `SliceProfileSamples >= 1`.
- Confidence: medium. Traced the order in `Run`; I did not check whether the study UI already prevents these combinations before calling the pipeline.
- **Verification:** REFUTED, severity none. The order in `CtAcquisitionPipeline.Run` is as claimed: `PlanIterative` (and its throw at `CtAcquisitionPipeline.Iterative.cs:84-85`) runs at `CtAcquisitionPipeline.cs:151`, after the primary (110), scatter calibration (115), scatter (122), detector (129) and noise (142) stages, and `CorrectScatter`'s option check (`CtAcquisitionPipeline.Scatter.cs:226-227`) runs inside stage 6. But every production request comes from `SimulationRequestMapper.Request` (`Services/Simulation/SimulationRequestMapper.cs:87`), which throws `InvalidOperationException(IterativeMethods.Problem(...))` before building the request; `IterativeMethods.Problem` (`Models/Simulation/IterativeMethods.cs:71-80`) refuses an iterative method with a generic kernel, and `StudyScreenViewModel.Job.cs:95` shows the same message on Acquire before enqueueing. The kernel can only be generic or Siemens-style (`KernelOf` -> `KernelCatalogue.TryResolve`, mapper:199-206), so "not generic" means Siemens-style. `WithReconstruction` (mapper:108-124) also goes through `Request`. The scatter-correction options are never user-set: the mapper copies `SimulationRecipe.Realistic.ScatterCorrection with { Enabled = ... }` (mapper:188), i.e. Iterations 3, MinCorrectedFraction 0.01 (`Physics/Ct/ScatterCorrection.cs:10,16`). **Correction:** The claim's own open question (does the UI prevent it?) is answered: yes, at mapper:87 and Job.cs:95. An early `Validate()` in `RunContext` would be API hygiene (fail-fast for library callers), not a production bug fix; at most P3.

### A11-04 · BUG · P2 · CNR "not measurable without noise" test uses the ROI SD of the image, which is never ~0 on a real noise-free reconstruction
- Where: `Olympus.Simulation/Truth/AcrCtMetrics.cs:66-67` (`NoNoiseSdHu = 1e-6`) and `:136-138`; compare `Truth/LowContrastDetectability.cs:74`
- Evidence: `else if (!(Read(m, background).SdHu > NoNoiseSdHu)) metrics.Add(Missing("cnr", ..., NotMeasurableNoNoise, ...))`. In `LowContrastDetectability` the equivalent test is on the measured-minus-reference difference over the whole plane: `Math.Sqrt(sum2 / plane) > AcrCtMetrics.NoNoiseSdHu`.
- Why it matters: the CNR check looks at the pixel SD of the background ROI of the measured image. A noise-free reconstruction still has structure in a 100 mm² ROI (BHC residual, rod-edge ripple, rings), typically 0.01-1 HU, far above 1e-6 HU, so the CNR row is shown as (rod - bg) / 0.05 = hundreds, while the d' rows of the same run say "noise is off". Only the painted test volumes (`GroundTruthTests.A_noise_free_image_has_no_CNR_and_no_verdict`, SD exactly 0) take the missing branch. Also `trueCnr` is guarded by `tn > 0` but `cnr` is not.
- Direction: decide "no noise" the way `LowContrastDetectability` does, from the difference to the reference when it exists (`TrueNoise(background)` is 0 / NaN), and pass an explicit `QuantumNoise` flag in `AcrMetricInputs` for the no-reference case; share one `NoiseIsOff(m, reference)` helper between both files.
- Confidence: low-medium. Reasoned from the code and the tests (which use exactly flat images); I did not measure the SD of a real noise-free pipeline image.
- **Verification:** PLAUSIBLE, severity P3. `AcrCtMetrics.cs:136` decides "noise is off" from the measured image's background-ROI pixel SD (`Read(m, background).SdHu > NoNoiseSdHu`, `NoNoiseSdHu = 1e-6` at :67), while `LowContrastDetectability.cs:68-74` decides it from the RMS of measured minus reference over the whole plane. The reference is the same request with scatter and noise off (`Truth/GroundTruth.cs:36-40`), so for a study run with noise and scatter off the d' rows say "Not measurable - noise is off" while the CNR test needs a background SD at or below 1e-6 HU. The only tests of the missing branch use painted, exactly flat images (`Tests/Olympus.Simulation.Tests/GroundTruthTests.cs:73-81`, `StudyFlowTests.cs:69-71`), and the production caller is `GroundTruthTabViewModel.cs:348`. What I cannot settle by reading: the actual background SD of a real noise-free FBP/IR reconstruction; it is almost certainly above 1e-6 HU (float32 HU, finite views, ring/aliasing structure), in which case CNR is reported as (rod - bg)/tiny SD with an ACR verdict. **Correction:** "`cnr` is not guarded" is wrong: `cnr` is computed only in the `else` branch after the SD test (:136-142). Impact is a misleading CNR/verdict on a simulated teaching set-up, not a recorded result of a real device, hence P3 rather than P2. Fix direction (share a `NoiseIsOff` rule with LCD, use the reference difference when available) is sound.

### A11-05 · BUG · P3 · "Central row only" note on the wire-width metric is driven by a caller flag that is false for the default recipe
- Where: `Truth/AcrCtMetrics.cs:43-44` (`SliceProfileModelled`), `:197`; caller (outside slice) `ViewModels/Simulation/GroundTruthTabViewModel.cs:349`
- Evidence: the caller passes `request.Recipe.SliceProfileSamples > 1`. `SliceProfileSamples` is `int?`, null by default (Realistic recipe, `SimulationRecipe.cs:94`), and null means "the detector rows the slice covers, round(thickness/row width)" (`Scatter.cs:97-98`). `null > 1` is false.
- Why it matters: for Realistic with 5 mm slices (8 sampled rows) the Ground-truth tab appends ". This recipe images each slice from its central row, so the wire count reads narrower (approximate model)" although the slice profile is modelled.
- Direction: expose the effective count from the pipeline (make `SliceProfileSamples(run)` a public static `CtAcquisitionPipeline.EffectiveSliceProfileSamples(recipe, sliceThicknessMm, rowWidthMm)`) and compute `SliceProfileModelled` from it; the flag in `AcrMetricInputs` then keeps its documented meaning.
- Confidence: medium-high on the null comparison; I did not run the tab.

### A11-06 · PERF · P3 · Bar-pattern measurement recomputes the Hann window and trigonometry inside a 951 x 601 loop, per pattern, twice per refresh
- Where: `Truth/BarPatternMeasure.cs:128-145` (`DominantLpPerCm`), `:83-96` (`Measure`)
- Evidence: for each of 951 scan frequencies and 601 samples: `u = -BarHalfWindowMm + k * BarStepMm, hann = 0.5 * (1 + Math.Cos(...))` and `Math.Cos`/`Math.Sin(2 * Math.PI * f * u)` are evaluated. `Measure` also takes 601 x 301 bilinear samples per pattern.
- Why it matters: 8 patterns x 951 x 601 x 3 trig calls ~ 14 M per image, 28 M for measured + reference, on every Ground-truth measurement (each ROI-preset change, `GroundTruthTabViewModel.MeasureAsync`). Off the UI thread (it runs in `Task.Run`), but it is the dominant cost of `AcrCtMetrics.Compute`.
- Direction: precompute `u[k]`, `hann[k]` and the mean-removed profile once per call; compute the 951 frequencies with a rotating phasor (`cos/sin` recurrence) or an FFT/Goertzel; reduce the along-bar averaging to the pixel pitch (about 0.1 mm instead of 0.02 mm).
- Confidence: high for the repeated work; the wall-time estimate is mine, not measured.

### A11-07 · BUG · P3 · CTDI hole named "12" sits at the display bottom (6 o'clock); frame mix-up between `HoleCentreMm` and `Build`
- Where: `Phantoms/BuiltIns/CtdiPhantoms.cs:74-75` and `:97-99`; `Physics/Ct/Dose.cs:205` (outside slice); doc `Phantoms/PhantomDefinition.cs:7-9`
- Evidence: `1 => (0.0, -d), // 12 o'clock: anterior, −y` (comment and test say "scanner frame"), but `Build` uses these numbers directly as phantom-frame centres: `TransformSpec.At(x, y, 0.0)` for region `hole/12`. The phantom frame is y-up/anterior (`PhantomRegion` doc, `PhantomPlacement.ToTransform` flips y), so `hole/12` ends at scanner y = +d (posterior, image bottom). The dose code uses `HoleCentreMm` as a scanner-frame position, where -y is anterior.
- Why it matters: region ids `hole/12` and `hole/6` are swapped relative to the image and to `ACR`'s clock convention (`ClockDeg`: 12 -> +y). Geometry is mirror-symmetric, so CTDI numbers and images are unaffected today (greps for `"hole/` and `HoleCentreMm` show no lookup by name outside tests); any future ROI or table that names a hole by its position would be wrong by 180 degrees.
- Direction: keep `HoleCentreMm` in one named frame (phantom frame, +y anterior) and have the dose code convert; or have `Build` negate y. Update the test comment.
- Confidence: medium. Traced the frames; no behavioural symptom found.

### A11-08 · BUG · P3 · Two different floats can produce the same generated region id; the form accepts them and `Build` then throws a non-friendly exception
- Where: `Phantoms/Generators/GeneratorCommon.cs:53` (`Num` = `"0.###"`), `Generators/GeneratorParameters.cs:62` (distinct check), `Generators/ParametricPhantoms.cs:63-64`
- Evidence: `list.Distinct().Count() == list.Count` is checked on raw doubles; ids are `bars-{Num(f)}lpcm` and `rod-{Num(d)}mm-k`.
- Why it matters: bar frequencies `10, 10.0001` (or rod diameters `3, 3.0004`) pass `Problems`, then `phantom.Validate()` throws `InvalidDataException("Region id ... appears twice")`, while `Build` documents only `ArgumentException`. The user sees a different (or no) message than the per-field sentences.
- Direction: in `GeneratorParameter.Problem` compare `Num`-rounded values (or require a minimum difference of 0.001), or format ids with `R`.
- Confidence: medium. Traced; the UI catch list was not checked.

### A11-09 · BUG · P3 · Cylinder-phantom hole diameter range allows a hole that breaks through the PMMA surface
- Where: `Phantoms/Generators/ParametricPhantoms.cs:101` (`MaxHoleMm = 20`) with `BuiltIns/CtdiPhantoms.cs:47` (`PeripheralDepthMm = 10`)
- Evidence: comment says "holes that leave PMMA around them at the smallest diameter"; peripheral hole centre is 10 mm below the surface, so a 20 mm hole has its edge exactly on the surface (wall 0 mm); this is valid for any phantom diameter in 100-500 mm.
- Why it matters: a tangent surface: the air cavity touches the outside air; the analytic projector then has coincident/tangent surfaces (grazing rays are numerically unstable) and the "chamber hole" is no longer an enclosed cavity.
- Direction: `MaxHoleMm` below `2 * PeripheralDepthMm` (e.g. 16 mm) or derive the limit from the depth constant.
- Confidence: medium. Geometry traced; the projector's tangent handling not checked.

### A11-10 · BUG · P3 · `SimulationJson.CheckSchemaVersion` leaks `JsonException` and `InvalidOperationException` while its contract is `InvalidDataException`
- Where: `Phantoms/SimulationJson.cs:26-29` (called from `PhantomJson.Read` and `SimulatedUnitJson.Read`, `SimulationJson.cs:131-137`, `SimulatedUnitDefinition.cs:157-163`)
- Evidence: `JsonDocument.Parse(json, ...)` is outside the try/catch that `Read<T>` has; `v.TryGetInt32(out int found)` on a non-number token (`"schemaVersion": "1"` or `null`) throws `InvalidOperationException`.
- Why it matters: callers (`PhantomsTabViewModel.Readable`, `NewStudyViewModel.Readable`) catch `InvalidDataException` and `JsonException` but not `InvalidOperationException`, so a saved phantom or unit JSON whose `schemaVersion` is a string crashes the list load instead of being skipped.
- Direction: check `ValueKind == JsonValueKind.Number` before `TryGetInt32`, and wrap `JsonDocument.Parse` so both failures become `InvalidDataException` like `Read<T>`.
- Confidence: medium-high (documented BCL behaviour); callers' catch lists read for two sites only.

### A11-11 · PERF · P3 · Per-run hashing and phantom compilation repeated several times
- Where: `Pipeline/CtAcquisitionPipeline.cs:295,298,300` (`PhantomHash`, `UnitHash`, `CalibrationPhantom`); `CtAcquisitionPipeline.Scatter.cs:328` (`KernelSpec`), `:339` (`KernelKeysText`), `:153` vs `:322` (`PlacedAt` vs `ExtentAt`), `:89` (`Array.IndexOf` per row)
- Evidence: `UnitHash` (JSON-serialise the unit + SHA-256) is called for the primary key, reconKey, `SpectrumKey`, `Beam`, `KernelSpec` (once per rotation, and `KernelKeysText` runs three times per run), `WaterCheck`, `CalibrationKey`; `CalibrationKey` re-serialises and hashes the constant `water-200@1` phantom on every call; `PlacedAt(centre)` compiles the phantom again in `ComputeScatter` although `ExtentAt(centre)` already compiled the same placement; `ProjectSharingZInvariantRows` does `Array.IndexOf(cast, ...)` for every row.
- Why it matters: small per call but multiplied by rotations x call sites; compiling a 200+ region phantom twice per rotation is the largest. None is a correctness issue.
- Direction: memoise `UnitHash` and the calibration phantom hash in `RunContext`/static `Lazy`; cache `PlacedAt` per centre in `RunContext`; `Array.BinarySearch` (or a dictionary) in the copy loop.
- Confidence: medium (costs not measured; I did not read `ScatterKernelSpec.Key`, which may be expensive and make `KernelKeysText` repeats more costly).

### A11-12 · CONSISTENCY · P3 · OS-SART reconstruct and HU-calibration keys include a reconstruction kernel that OS-SART does not use
- Where: `Pipeline/CtAcquisitionPipeline.ReconKernel.cs:33-34`; `CtAcquisitionPipeline.cs:153,261`; `CtAcquisitionPipeline.Run.cs:188`
- Evidence: `ReconKernelKey` returns `run.Request.Kernel.KeyText()` for any non-Siemens kernel, including OS-SART runs; `KernelFingerprint()` returns null for OS-SART; `VolumeKernelName` returns "" for OS-SART; but `Fingerprint().Kernel = Request.Kernel.Name`.
- Why it matters: changing only the (ignored) kernel in the UI invalidates the OS-SART reconstruct and calibration entries (full recompute), and the fingerprint records a kernel name for a run that applied none.
- Direction: `ReconKernelKey` returns `"none"` and `Fingerprint.Kernel` an empty string when `Method == OsSart`.
- Confidence: high.

### A11-13 · CONSISTENCY · P3 · Binary table container read/write code duplicated between xcom.bin and scattering-factors.bin
- Where: `Reference/CrossSectionFormat.cs:47-87,136-164`; `Reference/ScatteringFactorFormat.cs:33-74,113-118`
- Evidence: both files carry the same header scheme (magic, uint16 version, count, SHA-256, payload and compressed length, Brotli quality 11 / window 22), the same SHA check and decompress-length check, and the same `ReadDoubles`/`Doubles` loop. Neither validates `payloadLength`/`compressedLength` before `new byte[payloadLength]` / `ReadBytes`.
- Why it matters: a fix to one (for example a bounds check on the two lengths, which a damaged file can set to a huge or negative value) has to be copied; the two layouts have already drifted (`Compress`/`Decompress` helpers in one, inline in the other).
- Direction: one `BrotliPayloadContainer` (`Write(magic, version, header strings, payload)` / `Read`) used by both formats, with length sanity checks.
- Confidence: high for the duplication; the resources are embedded and checksummed, so the missing length check is theoretical.

### A11-14 · DEAD · P3 · Unreferenced members in Reference
- Where: `Reference/ScatteringFactorTables.cs:67` (`MomentumTransfer`); `Reference/Sources.cs:149` (`Sources.List`); `Reference/CrossSectionTables.cs:119` (`ElementCrossSections.AtomicWeightSource`)
- Evidence: `grep -rn "MomentumTransfer" /home/claude/oly/src --include=*.cs` returns only the definition; `grep "Sources\.List"` returns nothing (tests included); `AtomicWeightSource` appears only in its own definition and a `cref` in its doc.
- Why it matters: dead public API (the Monte Carlo scatter evidently computes x = sin(theta/2)/lambda elsewhere, a second implementation of the same formula).
- Direction: delete the three members, or make the MC code call `MomentumTransfer` so there is one formula.
- Confidence: high for the greps (whole `src` tree, `*.cs` and `*.axaml`); `Sources.Get` is only used by tests, left alone.

### A11-15 · BUG · P3 · Slice-width measure reports "0 wires / 0.0 mm" instead of "not measurable" when its sample lines leave the image
- Where: `Truth/SliceWidthMeasure.cs:54-59`
- Evidence: `CtImageMeasure.Sample` returns NaN outside the image; `bg` and every `bright[i]` become NaN, `top` is NaN, `bright.Count(b => b >= BrightFraction * top)` is 0, so `new SliceWidthReading(ramp, 0, 0.0)`.
- Why it matters: with a small display FOV or an offset phantom (placement offset is user-editable) the ramp at y = +-44.3 mm falls outside the image; `AcrCtMetrics.SliceWidth` then shows mean 0 and judged |0 - nominal|, which fails the criterion rather than saying the ramp is not in the image.
- Direction: return `double.NaN` width (or throw) when `bg` or `top` is NaN and have `AcrCtMetrics.SliceWidth` map it to `Missing("... ramp outside the image")`.
- Confidence: medium (traced; not run).

### A11-16 · BUG · P3 · `SameGrid` ignores slice z and first-pixel origin, yet reference slices are addressed by the measured volume's index
- Where: `Truth/AcrCtMetrics.cs:209-211`, `:176` (`DifferenceSd(m, noiseAt.slice, reference, noiseAt.slice, ...)`); `TrueMean`/`TrueNoise` at `:87-89` look the slice up per volume (consistent) but `Resolution` does not
- Evidence: `SameGrid` compares Rows, Columns, spacing (tolerance 1e-4 mm) and `SliceCount` only.
- Why it matters: a reference of the same size but different slice centres (e.g. a measured volume read back from DICOM in another order) would be accepted and the true noise taken from the wrong slice; with the current flow (reference made from the same request) it is identical.
- Direction: add `FirstPixelCentreMm` and slice-centre comparison to `SameGrid`, and in `Resolution` use `NearestSlice(reference, ...)` for the reference index as the other metrics do.
- Confidence: low (no failing flow found; defensive).

### A11-17 · CONSISTENCY · P3 · Module-1 insert angles are literal degrees while every other module uses `ClockDeg`
- Where: `Phantoms/BuiltIns/AcrCt464.cs:101-104,108` (`135.0, 45.0, 225.0, 315.0, 180.0`) vs `:122-126`, `:151`, `:171` (`ClockDeg(...)`)
- Evidence: `new RingInsert("polyethylene", 135.0, ...)` while the form labels say "10:30", "1:30", "7:30", "4:30" (`ParametricPhantoms.cs:142-145`).
- Why it matters: two conventions for one concept in the same file; the clock labels in the form and the angles must be kept in step by hand.
- Direction: `ClockDeg(10.5)`, `ClockDeg(1.5)`, `ClockDeg(7.5)`, `ClockDeg(4.5)`, `ClockDeg(9)`.
- Confidence: high. The JSON round trip test (regenerating `acr-ct-464.json`) would show any rounding change; `ClockDeg(10.5)` is exactly 135.

### A11-18 · CONSISTENCY · P3 · Low-contrast d' swallows every `ArgumentException` of the TTF as "no contrast" and always reports 6 mm and 25 mm rods
- Where: `Truth/LowContrastDetectability.cs:97-104`, `:27`
- Evidence: `catch (ArgumentException) { why = "The 25 mm rod has no contrast on the noise-free reference"; ... }`; `Mtf.RodEdge` also throws `ArgumentException` for "No pixel lies within the ESF range" (rod outside the image), `CheckImage` errors, and `ArgumentOutOfRangeException` (an `ArgumentException`) for an ESF range of fewer than 4 bins.
- Why it matters: misleading diagnostics (rod outside a small FOV is reported as "no contrast"); the "6 mm" row is reported for a parametric copy whose rod list has no 6 mm cluster (`RodDiametersMm` is hard-coded `[6, 25]`).
- Direction: catch a dedicated exception type (or test `Esf` contrast first) and take the diameters from the phantom's rod regions.
- Confidence: medium-high.

#### Files with no findings
- `Olympus.Simulation/Phantoms/Generators/BarPatternGenerator.cs`, `BeadGenerator.cs`, `InsertRingGenerator.cs`, `LowContrastRodGenerator.cs`, `WireRampGenerator.cs` (generators are straightforward; an empty pattern/cluster list makes `Min` throw `InvalidOperationException`, not reachable from the form)
- `Olympus.Simulation/Phantoms/PhantomPlacement.cs`, `SolidSpec.cs`, `VersionedRegistry.cs`
- `Olympus.Simulation/Pipeline/CtAcquisitionPipeline.IterativeLoops.cs`, `CtAcquisitionPipeline.Reconstruction.cs`, `PhysicsDataVersion.cs`, `SimulationFingerprint.cs`, `SimulationRecipe.cs`, `StageCache.cs`
- `Olympus.Simulation/Reference/EdgeSegmentedCurve.cs`
- `Olympus.Simulation/Truth/CtImageMeasure.cs`, `Detectability.cs`, `Fourier2D.cs`, `GroundTruth.cs`, `Mtf.cs`, `Nps.cs`, `TruthRois.cs`

#### Not covered
(none: all 44 files read in full)

## A12: `Olympus.Simulation/Physics/Ct`, `Olympus.Simulation/Physics/Ct/ReconKernels`

Slice: 45 files under Olympus.Simulation/Physics/Ct. All 45 files were read in full.

### A12-01 · PERF · P3 · Basis grid sizes recomputed with Math.Round on every sub-ray
- Where: `Olympus.Simulation/Physics/Ct/AnalyticProjector.Basis.cs:37-38,74,111`
- Evidence: `public int NA => (int)Math.Round((AMaxMm - AMinMm) / AStepMm) + 1;` read as `t.NA`/`t.NB` inside `BasisTransmission` (per sub-ray); `BuildBasis` recomputes `na`, `nb` itself.
- Why it matters: two Math.Round plus a division per sub-ray lookup in the projector's hottest path (views x channels x sub-rays); the same constants are derived in three places.
- Direction: make `NA`/`NB` `const int` (or `init` fields set once in `BuildBasis`) and use them everywhere.
- Confidence: high (cost is small; not measured).

### A12-02 · BUG · P3 · FreeInAir passes the hole DIAMETER where `Source` expects an object RADIUS
- Where: `Olympus.Simulation/Physics/Ct/Dose.cs:245` (compare `Dose.cs:226`, `:266`)
- Evidence: `Source(beam, totalCollimationMm, CtdiPhantoms.HoleDiameterMm, o.SpectrumBins);` whereas the phantom runs pass `diameter / 2.0`.
- Why it matters: the fan is clipped to a 12.7 mm + 5 mm radius instead of 6.35 mm + 5 mm, so the free-in-air run follows a wider fan than intended and `reference` (the normalisation bin) is computed on a different bin grid. Only harmful if `ScatterSource` normalisation depends on the fan half-width; otherwise just statistical efficiency.
- Direction: pass `CtdiPhantoms.HoleDiameterMm / 2.0` (or name the parameter so the intent is clear); add a test that free-in-air CTDI is independent of the clip radius.
- Confidence: low (did not trace `ScatterSource`/`ScatterSpectrum.ByFanAngle` normalisation).

### A12-03 · BUG · P3 · CTDI table cache key omits several `DoseSimulationOptions` fields
- Where: `Olympus.Simulation/Physics/Ct/CtdiTable.cs:56`
- Evidence: key contains `batches={options.Batches}x{options.Transport.HistoriesPerBatch}` and seed/voxel/bins, but not `Transport.CutoffKeV`, `RouletteWeightFraction`, `RouletteSurvival`, `FullRotation`, `PrimaryOnly` (defined in `Physics/Transport/DoseSimulation.cs:6-30`).
- Why it matters: a table computed with a non-default cut-off, a stationary exposure or primary-only transport is returned from cache for a request with different settings (and vice versa), silently giving wrong CTDI estimates. Today callers appear to use defaults, so this is latent.
- Direction: serialise the whole `DoseSimulationOptions` (excluding thread counts / `BatchesPerWave`, which do not change the result) into the key, or reject non-default Transport options in `GetOrCompute`.
- Confidence: medium (checked the option record; did not audit every caller for non-default Transport).

### A12-04 · CONSISTENCY · P3 · keV/g to mGy constant defined twice
- Where: `Olympus.Simulation/Physics/Ct/Dose.cs:162` and `Olympus.Simulation/Physics/Ct/DetectorQuanta.cs:154`
- Evidence: `MGyPerKeVPerGram = 1.602176634e-10` and `KevPerGramToMilliGray = 1.602176634e-10`.
- Why it matters: two names for one physical constant; one could be edited without the other.
- Direction: keep `TubeOutput.KevPerGramToMilliGray` and have `CtdiDose` use it.
- Confidence: high.

### A12-05 · BUG · P3 · Directory CTDI cache: Put can lose an expensive result, shared .tmp name
- Where: `Olympus.Simulation/Physics/Ct/CtdiTable.cs:108-115` (Put), `:101` (TryGet), `:145-147` (GetOrCompute)
- Evidence: `File.WriteAllText(tmp, ...); File.Move(tmp, path, overwrite: true);` with `tmp = path + ".tmp"`, no try/catch; `TryGet` catches only Json/IO/NotSupported (not `UnauthorizedAccessException`).
- Why it matters: if the cache folder is read-only/locked, `Put` throws after the full Monte Carlo table has been computed and the result is discarded; two processes computing the same key write the same `.tmp` concurrently and one can fail the move. An unreadable file raises `UnauthorizedAccessException` out of `TryGet` instead of being treated as a miss.
- Direction: in `GetOrCompute` treat cache write failures as non-fatal (return the table), catch `UnauthorizedAccessException` in TryGet, and use a unique temp name (`path + "." + Guid.NewGuid() + ".tmp"`).
- Confidence: medium (not traced how `SimulationJobs`/`SimulationDoseTables` handle exceptions from `Put`).

### A12-06 · PERF · P3 · Detector response computed twice per energy; CtNumberFit recomputes water mu for every fraction
- Where: `Olympus.Simulation/Physics/Ct/DetectorQuanta.cs:81,125`, `Olympus.Simulation/Physics/Ct/Detector.cs:107-127`; `Olympus.Simulation/Physics/Ct/CtNumberReference.cs:85,108,116`
- Evidence: `Response(keV)` runs `MeanEscape` (400 x 2 E2 evaluations) and `KEdgeKeV` (LINQ `FirstOrDefault`, called twice); `DetectorQuanta.Build` and `DetectedSpectrum` each call `Response` once per beam energy (ProjectorSpectrum.Detected calls the lambda once per energy, not per channel); `FitBoneMimic` calls `HuOf` three times per fraction and each re-integrates the water mu of its spectrum, plus `DensityForHu` once more.
- Why it matters: repeated work only (about 2 x 150 energies x 800 E2 per setup), small in absolute terms.
- Direction: memoise `Response` per energy on the detector instance; hoist the water mu of s80/s120/s140 out of the fraction loop; call `KEdgeKeV` once in `Response`.
- Confidence: high (small gain; not measured).

### A12-07 · PERF · P3 · ImageForwardProjector recomputes the source position (cos/sin) for every channel
- Where: `Olympus.Simulation/Physics/Ct/ImageForwardProjector.cs:33-37`
- Evidence: inside `for (int c ...)`: `var from = geometry.SourcePosition(view, 0.0); var to = geometry.DetectorPoint(view, geometry.ChannelAngleRad(c), 0.0);`
- Why it matters: `from` and the view's cos/sin do not depend on the channel; with ~900 channels x 1000 views x slices this repeats ~1e6 trig evaluations per projection (used inside every bone-BHC pass and the iterative engine).
- Direction: hoist `from` out of the channel loop and precompute the per-channel `ChannelAngleRad`/cos/sin tables once per call.
- Confidence: high (small gain; not measured).

### A12-08 · CONSISTENCY · P3 · `ProjectorSpectrum.EnergyIntegrating` and `Detected` are two copies of the same keep/normalise pipeline; `Sinogram` lives in `ProjectorSpectrum.cs`
- Where: `Olympus.Simulation/Physics/Ct/ProjectorSpectrum.cs:85-94` vs `:101-116`; `Sinogram` declared at `:131`
- Evidence: both build `all` per channel, `keep = Enumerable.Range(0, energies.Count).Where(i => all.Any(w => w[i] > 0.0))`, then `new ProjectorSpectrum(keep.Select(i => energies[i]).ToArray(), all.Select(w => Normalised(keep.Select(i => w[i]).ToArray(), nameof(beam))).ToArray())`.
- Why it matters: the only difference is the per-bin weight (`EnergyIntegratingWeights()` vs `Fluence * signalPerPhoton(E)`); a fix to the dropping or normalising rule must be made twice. The unrelated `Sinogram` class is hard to find inside a spectrum file.
- Direction: implement `EnergyIntegrating` as `Detected(beam, e => e)` if `XraySpectrum.EnergyIntegratingWeights()` is E x Fluence (not verified), or extract a private `FromChannelWeights(energies, all)`; move `Sinogram` to its own file.
- Confidence: medium (did not read `XraySpectrum.EnergyIntegratingWeights`).

### A12-09 · CONSISTENCY · P3 · 1000.0 (HU scale) and mm-per-cm constants redefined in many files
- Where: HU scale: `HuCalibration.cs:13`, `CtNumberReference.cs:28`, `BoneBhc.cs:39` (private), `IrStrengthCalibration.cs:132` (literal `1000.0 / muWater`); outside the slice also `SizeDose.cs:65`, `ScatterSmoothing.cs:201`. mm per cm (`10.0`): `AnalyticProjector.cs:42`, `BoneBhc.cs:38`, `Detector.cs:62`, `DetectorQuanta.cs:33`, `Dose.cs:46`, `Grid.cs:27`, `FbpKernel.cs:39` (public `FbpKernel.MmPerCm`, also used as the general constant by `IrStrengthFit.cs:37`, `IrStrengthTable.cs:205`, `IrStrengthCalibration.cs:119`). Grep `MmPerCm\s*=` in Olympus.Simulation found 16 definitions.
- Evidence: e.g. `private const double HuScale = 1000.0;` (BoneBhc) next to `public const double HuScale = 1000.0;` (HuCalibration).
- Why it matters: copy-pasted unit constants; the public `FbpKernel.MmPerCm` leaks a kernel class into unrelated calibration code.
- Direction: one `Units` static class (`MmPerCm`, `HuScale`) in Olympus.Simulation and use it everywhere.
- Confidence: high.

### A12-10 · CONSISTENCY · P3 · Bracket/bisect/interpolate loop copy-pasted between `Solve` and `WaterCheck`
- Where: `Olympus.Simulation/Physics/Ct/IrStrengthCalibration.Solve.cs:185-203` and `:257-281`
- Evidence: both grow `hi` by `BracketGrowth` until `rHi <= t`, run `for (i < bisections) { mid ... (lo,rLo)/(hi,rHi) }` and finish with `rLo > rHi ? lo + (rLo - t)/(rLo - rHi)*(hi - lo) : 0.5*(lo + hi)`.
- Why it matters: a fix to the bracketing (the water check already had a past review finding, 5B finding 4) must be made twice.
- Direction: extract `Bracket(probe, lo, rLo, hi, rHi, target, ct)` and `Bisect(...)` returning the final kappa; call from both.
- Confidence: high.

### A12-11 · CONSISTENCY · P3 · Duplicated noise-probe helpers (Fbp helper, ROI/ratio code) and hard-coded kappa range message
- Where: `IrStrengthCalibration.Admire.cs:167-168` and `IrStrengthCalibration.Solve.cs:110-111` (identical private `Fbp` helper); `IrStrengthCalibration.Solve.cs:82` vs `IrStrengthCalibration.Admire.cs:137`.
- Evidence: `PixelDrivenBackprojection.Backproject(RampFilter.Apply(data, kernel, maxThreads, ct), grid, maxThreads, null, ct)` appears twice verbatim; the SAFIRE probe throws `"κ must lie in [0, 2]"` with a hard-coded 2 while testing `SiemensStyleIrSettings.MaxKappa`.
- Why it matters: the message goes stale if `MaxKappa` changes; two private copies of the same reconstruction step.
- Direction: one `Fbp.ReconstructParallel(ParallelSinogram, kernel, grid, ...)` next to `Fbp.ReconstructMu` and interpolate `MaxKappa` in the message.
- Confidence: high.

### A12-12 · PERF · P3 · JosephResponse cache is unbounded, keyed by the raw pixel size, and `GetOrAdd` can run `Measure` concurrently
- Where: `Olympus.Simulation/Physics/Ct/JosephResponse.cs:40,60`
- Evidence: `private static readonly ConcurrentDictionary<double, JosephResponse> Cache = new(); ... Cache.GetOrAdd(pixelSpacingMm, Measure)`; each entry holds 181 tables of 513 doubles (~0.74 MB).
- Why it matters: pixel sizes derived from FOV/matrix (arbitrary doubles) each add an entry for the process lifetime, and two threads asking for the same new size both run the ~12 M-cosine `Measure` (the factory is not locked).
- Direction: use `Lazy<JosephResponse>` values (or lock per key) and bound or round the key (e.g. to 1e-6 mm), or evict least-recently-used entries.
- Confidence: medium (entry count in practice depends on the pixel sizes the app uses; not measured).

### A12-13 · BUG · P3 · Scatter kernel cache: narrow exception filter and shared .tmp name (same pattern as the CTDI cache)
- Where: `Olympus.Simulation/Physics/Ct/KernelScatter.cs:231` (TryGet), `:238-245` (Put), `:177` (Read)
- Evidence: `catch (Exception e) when (e is InvalidDataException or EndOfStreamException or IOException)`; `byte[] payload = r.ReadBytes(r.ReadInt32());` is read before the checksum is verified; `Put` writes `path + ".tmp"` and does not guard failures.
- Why it matters: a header with a negative or absurd payload length (truncated/corrupted file) throws `ArgumentOutOfRangeException`/`OutOfMemoryException` out of `TryGet` instead of being treated as a miss; two processes generating the same key share one `.tmp` file; a failing `Put` after a minutes-long Monte Carlo generation throws the table away.
- Direction: validate the length against `stream.Length` before allocating, catch `ArgumentException`/`UnauthorizedAccessException` as a miss, unique temp names, and make `GetOrGenerate` tolerate a failed `Put`.
- Confidence: medium (did not test the .NET behaviour of `ReadBytes` on oversize counts).

### A12-14 · CONSISTENCY · P3 · Two near-identical cache implementations (CTDI tables and scatter kernel tables)
- Where: `Olympus.Simulation/Physics/Ct/CtdiTable.cs:70-118` and `Olympus.Simulation/Physics/Ct/KernelScatter.cs:205-248`
- Evidence: both have a `ConcurrentDictionary<string, T>` memory cache and a directory cache with `Convert.ToHexStringLower(SHA256.HashData(UTF8(key)))`, `.tmp` + `File.Move(overwrite: true)` and a "damaged file is ignored" catch.
- Why it matters: the bugs in -05 and -13 live in both copies; any third table would add a third copy.
- Direction: one generic `MemoryTableCache<T>` and `DirectoryTableCache<T>(extension, read, write)` in Physics.
- Confidence: high.

### A12-15 · PERF · P3 · Water-projection tables built twice in `Generate`; EstimateView recomputes thickness per bin twice
- Where: `Olympus.Simulation/Physics/Ct/KernelScatter.Generate.cs:186,194`; `KernelScatter.Estimate.cs:139-140,164-165`
- Evidence: `WaterProjectionTables(spectrum, spec.Response, n1)` is called once for the provisional `symmetric` table and again for the final table; `EstimateView(table, p)` calls `MaxWaterEquivalentMm` (one `WaterEquivalentMm` per bin) and then `EstimateView(..., amplitude)` repeats the same -ln and `WaterEquivalentMm` per bin for every view.
- Why it matters: redundant work (the first: bins x 401 x energies exps per call; the second: once per view, 1000s of views).
- Direction: compute the tables once and pass the same array to both tables; let the amplitude overload take a precomputed `wet[]` (or return it from a shared helper).
- Confidence: high.

### A12-16 · CONSISTENCY · P3 · `EstimateView` uses an unconfigured `Parallel.For` while every other parallel loop in the slice honours the thread cap and cancellation
- Where: `Olympus.Simulation/Physics/Ct/KernelScatter.Estimate.cs:172`
- Evidence: `Parallel.For(0, n, b => { ... });` with no `ParallelOptions`.
- Why it matters: the caller's `maxThreads` setting (and cancellation) is ignored for the O(n^2) per-view superposition; if the caller already parallelises over views this also nests an unbounded parallel loop.
- Direction: pass `ParallelOptions` (max threads, cancellation token) into `EstimateView` like `RampFilter.Apply` and the projectors do.
- Confidence: low (did not check the callers in the pipeline to see how they bound parallelism).

### A12-17 · CONSISTENCY · P3 · Noise preamble (validation + per-channel incident/air quanta) duplicated between `QuantumNoise.Apply` and `NoiseVarianceMap.FanVariance`, and the two validate differently
- Where: `Olympus.Simulation/Physics/Ct/Noise.cs:45-58` and `Olympus.Simulation/Physics/Ct/NoiseVarianceMap.cs:64-75`
- Evidence: both compute `incident[c] = quanta.IncidentPhotonsPerMasPerMm(c) * scale; airQuanta[c] = incident[c] * quanta.QuantaPerIncidentPhoton(c, 0.0);`; `Apply` rejects negative `ElectronicNoiseSigmaCounts` and >= 2^20 rows, `FanVariance` checks neither.
- Why it matters: the variance map must describe exactly the noise `Apply` generates; two copies of the setup can drift, and `FanVariance` silently squares a negative sigma.
- Direction: one `NoiseModel.Prepare(quanta, settings)` returning `(incident, airQuanta)` with the shared validation, used by both.
- Confidence: high.

### A12-18 · PERF · P3 · `NoiseMapPlan.Slice` allocates a fresh `Workspace` (about 5 x 2 FFT-length arrays plus ray tables) per thread for every 32-view block of every slice
- Where: `Olympus.Simulation/Physics/Ct/NoiseVarianceMap.cs:229` (`Parallel.For(0, count, po, () => new Workspace(this), ...)`), `:241-262`
- Evidence: the thread-local initialiser runs for each `Parallel.For` call; `Slice` calls it once per block (`for (int j0 = 0; j0 < _views; j0 += block)`), and `Compute` calls `Slice` once per row.
- Why it matters: each workspace holds 10 arrays of `_fftLength` doubles (about 4096 x 8 B each for a 1000-bin row) plus the key/weight tables; with 16+ blocks per slice, many threads and several slices this is tens to hundreds of MB of short-lived garbage per map, on a path that runs for every iterative reconstruction.
- Direction: keep a `ConcurrentBag<Workspace>` / `ThreadLocal<Workspace>` on the plan and reuse across blocks and slices.
- Confidence: medium (sizes estimated from the code, not measured).

### A12-19 · DEAD · P3 · `NoiseMapPlan.Slice` doc says it "adds" the slice but it overwrites
- Where: `Olympus.Simulation/Physics/Ct/NoiseVarianceMap.cs:218,236-237`
- Evidence: summary "Adds slice row's variance map to image" while the code does `image[dst + i] = (float)(acc[i] * _scale2);`.
- Why it matters: misleading if a caller ever passes a non-zero image.
- Direction: fix the comment ("writes").
- Confidence: high.

### A12-20 · CONSISTENCY · P3 · `ForwardView` and `BackView` re-derive the line parameters that `ViewLine` returns
- Where: `Olympus.Simulation/Physics/Ct/OsSartProjector.cs:79-90` and `:123-130` vs `:69-76`
- Evidence: all three compute `columns/major/minor/slope/weight/perBin/v00` with the same expressions. The `ViewLine` doc says `ForwardView` and `BackView` "use it", but neither calls it. The GPU twin (`Olympus.Simulation.Gpu/Operators/ParallelJosephProjectorGpu.cs`) uploads `ViewLine` (grep: `ViewLine(` is used only in `OsSartProjector.cs` and that GPU file).
- Why it matters: a change to the geometry in one copy leaves the CPU path and the GPU path disagreeing without a compile error.
- Direction: call `ViewLine(view)` from both methods. The `Lo/Hi` early-out can use its `Lo`/`Hi`. (The file also declares `ParallelJosephProjector`, so its name does not match its class.)
- Confidence: high.

### A12-21 · CONSISTENCY · P3 · Scan-then-bisect search written three times in `KernelCalibrator`
- Where: `Olympus.Simulation/Physics/Ct/ReconKernels/KernelCalibrator.cs:200-218` (`FirstBelow`), `:357-380` (`StopOf`), `:333-340` (`LargestScale`)
- Evidence: `FirstBelow` and `StopOf` both step `f` by `ScanStepLpPerCm`, remember `prev`, then run `Bisections` halvings. `LargestScale` repeats the halving loop.
- Why it matters: a change to the step, the tolerance or the tie rule (`>=` vs `>`) has to be made in three places. `StopOf` also needs the running peak, so it cannot just call `FirstBelow`.
- Direction: add one `FirstWhere(Func<double,bool> pred, double max)` that returns the bracketed boundary, and use it in `FirstBelow` and `StopOf`. The peak in `StopOf` can be computed in a second short pass up to the returned stop.
- Confidence: high.

### A12-22 · PERF · P3 · `PixelLimitedKernel.For` repeats a 2000-sample search on every call
- Where: `Olympus.Simulation/Physics/Ct/ReconKernels/PixelLimitedKernel.cs:79` (constructor search at `:38-40`)
- Evidence: `For` builds a new instance each call and its constructor loops `SearchSamples` = 2000 times over `KernelCalibration.WindowGain` times the system MTF. Callers (grepped, outside tests): `SiemensStyleIr.EngineKernel` (`SiemensStyleIr.Kernel.cs:14`), which `:21`, `:50`, `:56`, `:67`, `SupportGrid.cs:80,106`, `IrStrengthCalibration.Solve.cs:34`, `IrStrengthCalibration.Admire.cs:63` and `CtAcquisitionPipeline.Iterative.cs:106` call again for the same (kernel, pixel).
- Why it matters: small per call, but repeated on every note, key, kappa and engine lookup for the same pair. I did not time it.
- Direction: memoise on (`kernel.Key`, pixel) with a `ConcurrentDictionary`, as `IterativeKernel.For` does.
- Confidence: medium (cost not measured).

### A12-23 · PERF · P3 · OS-SART recomputes `c.Max()` per subset, iteration and slice
- Where: `Olympus.Simulation/Physics/Ct/OsSart.cs:165`
- Evidence: `colFloor = MinSumFraction * c.Max()` over `colSum[k]`, which is fixed once the column sums are built, inside the iteration loop.
- Why it matters: one extra O(pixels) pass per subset update, next to a forward and a back projection of the subset. Negligible but free to remove.
- Direction: compute `colFloor[k]` next to `colSum[k]` when the sums are built.
- Confidence: high.

### A12-24 · DEAD · P3 · `IterativeKernel.FormulaWindowGain` is used only by a test
- Where: `Olympus.Simulation/Physics/Ct/ReconKernels/IKernel.cs:156`
- Evidence: grepped the repo for `FormulaWindowGain`: the definition and `Tests/Olympus.Simulation.Tests/SiemensStyleIrTests.cs:75` only (an equality check against `WindowGain` at low frequency).
- Why it matters: a public production member that exists for a test. Harmless; flag only if the project wants test-only members kept out of the API.
- Direction: keep if the test is wanted, otherwise make it `internal` or delete both.
- Confidence: high.

#### Files with no findings
- AdmireStart.cs
- AnalyticProjector.Trace.cs
- Blur.cs
- Bowtie.cs
- CtImageVolume.cs
- EdgePreservingPrior.cs
- FanBeamGeometry.cs
- Fbp.cs
- FbpBackprojection.cs
- FbpFilter.cs
- FbpRebinning.cs
- KernelScatter.Length.cs
- RebinWeights.cs
- IReconKernel.cs
- KernelCalibration.cs
- KernelCatalogue.cs
- KernelName.cs

#### Not covered
Nothing. All 45 files were read in full. dotnet is not available, so nothing was compiled or run.

### A12-25 · PERF · P3 · FanToParallelRebinning.Rebin rebuilds the tap table on every call
- Where: `Olympus.Simulation/Physics/Ct/FbpRebinning.cs:130` (`FanToParallelTaps w = Taps(geometry);`), builder at `:98-126`
- Evidence: `Taps` allocates a `List<Sample>` of 2 x channels, sorts it, then builds three arrays through `taps.Select(...).ToArray()`; `Rebin` calls it unconditionally. The file's own summary says the taps depend only on the geometry.
- Why it matters: every reconstruction of the same unit (kernel changes, Reconstruct..., parameter sweeps, the noise and blur models that call `Taps` separately) repeats the same build. Small next to back-projection, so P3.
- Direction: memoise `Taps` per `FanBeamGeometry` (a small `ConditionalWeakTable` or a field on the geometry), or let callers pass a `FanToParallelTaps`.
- Confidence: medium (added by the lead reviewer; cost not measured).

## A13: `Olympus.Simulation/Physics/Ct`, `Olympus.Simulation/Physics/Ct/ReconKernels`, `Olympus.Simulation/Physics/Transport`, `Olympus.Simulation/Physics/Xray`

Slice: 36 files (Physics/Ct ReconKernels subset, Ct IR/scatter/quadrature/support files, Transport, Xray). All files were read in full. Static analysis only (no build/run). "grep" below means `grep -rn` over `/home/claude/oly/src` (`*.cs`, `*.axaml`), tests included unless stated.

### A13-01 · BUG · P2 · ADMIRE-style reconstruction aborts on any slice that contains no object ray
- Where: `Olympus.Simulation/Physics/Ct/SiemensStyleIr.Admire.cs:106` (thrown); reached from `Olympus.Simulation/Physics/Ct/SupportGrid.cs:87` per output slice, which is called by `Olympus.Simulation/Pipeline/CtAcquisitionPipeline.Iterative.cs:158`
- Evidence: `if (objectVariance.Count == 0) throw new ArgumentException("A slice of the sinogram has no object ray.", nameof(data));`
- Why it matters: `AdmireRayWeights` counts only rays with line integral > 0.02. `SupportGrid.ReconstructAdmireMu` calls it once per output slice, so a slice whose plane misses the phantom (slice z beyond the phantom's end, an air-only module, a thin slice in a short phantom) throws and the whole multi-slice run fails, while the SAFIRE-style path (`ReconstructSafireMu`, `SupportGrid.For` returns the field when the support radius is 0) handles the same slice without error. The weights of an air-only slice are simply all 1 (no noise-weighting information is needed).
- Direction: when a slice has no object ray return weight 1 for that group (or skip the slice and emit the air image) instead of throwing; keep the throw only for a layout error.
- Confidence: medium. Traced the call chain and the throw; did NOT verify whether the pipeline/UI already prevents slice positions outside the phantom before this stage.
- **Verification:** CONFIRMED, severity P2. `SiemensStyleIr.Admire.cs:101-106` groups the rays per output slice and throws `ArgumentException("A slice of the sinogram has no object ray.")` when no ray in the group has line integral > `ObjectLineIntegral` (0.02, :52). `SupportGrid.ReconstructAdmireMu` (`SupportGrid.cs:81-90`) runs per output slice and calls `AdmireRayWeights` on that slice's rebinned stack at :87; it is reached from `CtAcquisitionPipeline.Iterative.cs:157-158` whenever the engine profile is ADMIRE-style. The SAFIRE path (`SupportGrid.cs:107-114`) has no such check, and `SupportGrid.For` (:34-41) simply returns the field when the support radius is 0, so an air-only slice is fine there. No test or comment treats the throw as intended for real runs (grep of "no object ray" finds only the throw). **Correction:** none on the mechanism. The weight-1 fallback for an object-free group is a sound fix; a Set-up warning for slices outside the phantom would also help FBP users.

### A13-02 · BUG · P2 · CPU scatter run ignores the thread cap for the number of concurrently running views
- Where: `Olympus.Simulation/Physics/Transport/ScatterBatchRunner.cs:36`; used at `Olympus.Simulation/Physics/Transport/CtScatterSimulation.cs:297-300`; cap set at `Olympus.Simulation/Compute/CpuOperators.cs:65`
- Evidence: `public int ConcurrentViews => Environment.ProcessorCount;` versus `Transport = request.Options.Transport with { MaxDegreeOfParallelism = maxThreads }`
- Why it matters: `CpuOperators.Estimate` passes the user's thread limit only into `MonteCarloScatterOptions.MaxDegreeOfParallelism` (threads per view's batches). `CtScatterSimulation.Run` then runs `ProcessorCount` views at once through `ForEachView`, each with its own `Parallel.For` limited to `maxThreads`. With maxThreads = 2 on a 16-core machine up to 32 threads run, so a "use at most N threads" setting is not honoured (laptop stays pegged, other work starved). The option's own doc says "At most this many threads".
- Direction: give `CpuScatterBatchRunner` the options (or maxThreads) and return `Math.Min(Environment.ProcessorCount, cap)` views, with the per-view batch parallelism divided accordingly (e.g. cap / concurrentViews, at least 1).
- Confidence: high for the mismatch (traced). Note the `IScatterBatchRunner.ConcurrentViews` doc and `Tests/Olympus.Simulation.Tests/CpuScatterConcurrencyTests.cs:31` make "every core" deliberate (it fixed idle cores); the gap is that the cap is not consulted. The GPU runner (`Olympus.Simulation.Gpu/Operators/TransportGpu.Batches.cs:122`) has the same `ProcessorCount` for CPU-side smoothing. User-visible effect depends on how `maxThreads` is exposed in settings, which I did not check.
- **Verification:** REFUTED, severity none. The mismatch exists in the library: `CpuScatterBatchRunner.ConcurrentViews => Environment.ProcessorCount` (`ScatterBatchRunner.cs:36`) and `ForEachView` runs that many views (`CtScatterSimulation.cs:297-300,314-318`), while the cap only reaches each view's batches (`CpuOperators.cs:65`, applied in `MonteCarloScatter.cs:76`). But no production caller ever sets a cap: every `ComputeOptions` built in the app passes `MaxThreads = 0` ("all cores"): `ComputeOptions.Default` (`Olympus.Simulation/Compute/ComputeOptions.cs:52`), `Services/Simulation/ComputeSetup.cs:100`, `Services/Simulation/SimulationJobs.cs:474`, `Services/Simulation/SimulationEstimates.cs:263`. There is no thread-limit setting in Services/ViewModels/Views. **Correction:** The claim's own unknown ("how maxThreads is exposed in settings") is the decisive point: it is not exposed. Latent API inconsistency only; worth fixing if a thread-limit setting is ever added.

### A13-03 · CONSISTENCY · P2 · The photon-transport loop is duplicated between the scatter and dose simulations (and their options)
- Where: `Physics/Transport/MonteCarloScatter.History.cs:50-119` vs `Physics/Transport/DoseSimulation.cs:143-223`; also `MonteCarloScatter.History.cs:7-25` vs `DoseSimulation.cs:226-234`; options `ScatterTally.cs:20-45` (`MonteCarloScatterOptions`) vs `DoseSimulation.cs:6-34` (`DoseSimulationOptions`)
- Evidence: both `Transport` methods contain the same sequence: clip, `SetEnergy`, `Grid.Track`, `VoxelPairs`, the coherent/incoherent/total accumulation loop (`s.PairCoh[j] = s.PairDensity[j] * m.Coherent(e); ... tot += s.PairDensity[j] * s.MassAtt[...]`), the `pick < inc` process/material selection loop, `SampleCompton`/`SampleRayleigh`, `MonteCarloScatter.Rotate`, cut-off and roulette. `SetEnergy`, `Scratch`, `EntryNudgeMm`, `CancelCheckInterval` and the source-sampling block of `RunBatch` are copied too. A GPU twin exists as a third copy.
- Why it matters: any physics fix (selection of material for the interaction, roulette, cut-off, energy-table handling, survival biasing) must be made in two or three places; the two engines can drift so that the dose run and the scatter run no longer transport the same physics (the stated design goal is "the same transport engine").
- Direction: extract a shared tracker (e.g. `PhotonWalker` with a generic struct scoring hook: `OnCollision`, `OnEscape`) owning `Scratch`, `SetEnergy`, interaction selection and roulette; share one options base (`HistoriesPerBatch`, `CutoffKeV`, roulette, `MaxDegreeOfParallelism`).
- Confidence: high that the code is duplicated (read both); the differences (forced detection and photoelectric deposit) are the only scoring hooks I saw. The GPU copy was not read.

### A13-04 · BUG · P3 · `SliceNoiseVariance` divides before validating its divisor
- Where: `Olympus.Simulation/Physics/Ct/SupportGrid.cs:143-144`
- Evidence: `int rowLength = ..., rows = fanVariance.Values.Length / rowLength, slices = rows / subSlicesPerSlice, ...; if (subSlicesPerSlice < 1 || rows % subSlicesPerSlice != 0) throw ...`
- Why it matters: `subSlicesPerSlice == 0` raises `DivideByZeroException` at the `slices` initialiser instead of the intended `ArgumentOutOfRangeException`; an empty variance sinogram (`rowLength` 0) also divides by zero. The only caller (line 86) passes an already validated count, so it is latent. Also the multi-slice averaging the method supports is never used: its sole caller hands it one slice's stack (`rows == subSlicesPerSlice`, `slices == 1`; grep `SliceNoiseVariance`: only SupportGrid.cs:86 and its definition).
- Direction: validate first, then compute; consider simplifying to "average the stack into one row" for a single slice.
- Confidence: high (trivial ordering), low impact.

### A13-05 · BUG · P3 · `SiemensStyleIrSettings.KeyText` always embeds the built-in strength table, but `EffectiveKappa` accepts another table
- Where: `Olympus.Simulation/Physics/Ct/SiemensStyleIr.cs:84` (key) vs `:69-77` (`EffectiveKappa(kernel, pixelSpacingMm, table)`)
- Evidence: `... : $"{IrStrengthTable.BuiltIn.KeyAtVersion}x{KappaScale:R}")}` 
- Why it matters: two settings objects that produce different kappa because a caller supplied a different `IrStrengthTable` give the same key, so a cache keyed by `KeyText` would return a stale image. In production the pipeline builds its own method key (`CtAcquisitionPipeline.Iterative.cs:62-66`) and nothing outside tests calls `KeyText` on this record (grep `settings.KeyText`, `SiemensStyleIrSettings(...).KeyText`: only `Tests/Olympus.Simulation.Tests/SiemensStyleIrTests.cs`, `AdmireStyleIrTests.cs`), so today it is a trap for the next user, and the method is effectively dead.
- Direction: either delete it, or take the table as a parameter (`KeyText(IrStrengthTable? table = null)`) and have the pipeline use it instead of its own string.
- Confidence: high on the code, medium on "dead" (tests only; `tools/` not checked).

### A13-06 · BUG · P3 · `TungstenSpectra.Parse` documents `InvalidDataException` but non-numeric cells throw `FormatException`
- Where: `Olympus.Simulation/Physics/Xray/TungstenSpectra.cs:76` and `:82`
- Evidence: `int kvp = int.Parse(cells[0], ...); row[i] = double.Parse(cells[i + 1], ...)`
- Why it matters: the doc comment (line 62) promises `InvalidDataException` on a malformed file; a non-numeric or empty cell (e.g. trailing comma gives 152 cells so that one is caught, but "1.2e" or an empty field is not) throws a raw `FormatException` without the line number. Embedded resource only, so low impact.
- Direction: use `TryParse` and throw `InvalidDataException` with the line number, as the other checks do.
- Confidence: high; low impact.

### A13-07 · DEAD · P3 · `SizeDose.cs` (SSDE and water-equivalent diameter) has no production caller
- Where: `Olympus.Simulation/Physics/Ct/SizeDose.cs:1-134` (`SsdeRegion`, `SsdeConversion`, `SizeDose`)
- Evidence: grep `SizeDose|SsdeConversion|SsdeRegion` outside `SizeDose.cs` returns only `Tests/Olympus.Simulation.Tests/SizeDoseTests.cs`.
- Why it matters: 134 lines of regulated-dose formulas (AAPM 204/220/293 coefficients) that are maintained and tested but not wired into any result, report or UI; a reader assumes the app reports SSDE. If SSDE is planned, the missing wiring is the issue; if not, it is dead code with copy-pasted physics constants.
- Direction: confirm with the owner whether the "plan step 5.4b" consumer exists; wire it or remove the file (keep the tests' coefficients as a reference table if wanted).
- Confidence: medium-high (grep over src for `.cs`/`.axaml`; did not search `tools/` or docs).

### A13-08 · DEAD · P3 · Members with no (or test-only) callers
- Where (zero references anywhere in `src`, tests and `tools` included): `Physics/Transport/TransportMaterial.cs:113` `TotalAtGridPoint`; `TransportMaterial.cs:110` `Photoelectric(double)` (the only `.Photoelectric(` hit is `tools/XsecGen`, another class); `Physics/Xray/TungstenSpectra.cs:35` `Source`; `Physics/Transport/DoseTally.cs:262` `MeanVoxelEnergy`.
- Where (test-only): `Physics/Ct/ReconKernels/SiemensStyleKernels.cs:166` `OfferedFamilies`; `Physics/Ct/ScatterCorrection.cs:94` `AddScatter`; `Physics/Transport/CtScatterSimulation.cs:131,154` `MaxSigmaBins`, `ScatterToPrimary`; `Physics/Transport/TransportGrid.cs:255` `MaterialMassG`; `Physics/Transport/ScatterDetector.cs:38` `PlanarScatterDetector`; `Physics/Ct/SiemensStyleIr.cs:83` `SiemensStyleIrSettings.KeyText` (see -05); `Physics/Xray/XraySpectrum.cs:93` `Filter(int z, ...)` with `FilterMaterials.Element` (only `XraySpectrumTests`).
- Evidence: e.g. `grep -rn "TotalAtGridPoint" src` returns only its definition; `grep -rn "MeanVoxelEnergy" src` likewise.
- Why it matters: untested surface that must be kept compiling and understood; `TotalAtGridPoint`/`Photoelectric` are public-looking accessors suggesting the transport uses photoelectric data that it does not (it uses `Total - Coherent - Incoherent` implicitly).
- Direction: delete the zero-reference members; for the test-only ones decide per member whether they are test seams (keep, say so in the doc) or dead.
- Confidence: high for the zero-reference group (grep of the whole repo); medium for test-only ones, which may be deliberate seams.

### A13-09 · CONSISTENCY · P3 · Same `MmPerCm = 10.0` constant defined in seventeen places
- Where (in this slice): `Physics/Xray/XraySpectrum.cs:17` (public), `Physics/Ct/SizeDose.cs:68`, `Physics/Ct/SpectralQuadrature.cs:47`, `Physics/Ct/WaterBeamHardeningCorrection.cs:20`, `Physics/Transport/CtScatterSimulation.cs:336`; elsewhere: `Physics/Ct/FbpKernel.cs:39` (public), `Truth/Fourier2D.cs:29` (public), `Physics/Ct/Dose.cs:46`, `Detector.cs:62`, `DetectorQuanta.cs:33`, `Grid.cs:27`, `BoneBhc.cs:38`, `AnalyticProjector.cs:42`, `Pipeline/CtAcquisitionPipeline.Run.cs:219`, `Phantoms/Generators/BarPatternGenerator.cs:20`, `Truth/BarPatternMeasure.cs:49`, `Olympus.Simulation.Gpu/.../AnalyticProjectorGpu.Tables.cs:20` (grep `const double MmPerCm`: 17 non-test definitions, 3 public).
- Evidence: `private const double MmPerCm = 10.0;` repeated; `SystemMtf.cs` already uses `FbpKernel.MmPerCm`, so both styles exist even in one namespace; three of them are public.
- Why it matters: the unit conversion is one fact; three public copies invite callers to pick any, and an Xray file referencing `FbpKernel` is a layering oddity.
- Direction: one `Units.MmPerCm` (or `PhysicalConstants`) in `Olympus.Simulation`, replace all copies.
- Confidence: high (grep).

### A13-10 · CONSISTENCY · P3 · Three copies of "linear lookup on the 0.25 keV transport grid" with different guards
- Where: `Physics/Transport/TransportMaterial.cs:232-240` (`Lerp`, private), `Physics/Transport/DoseTally.cs:129-137` (`AirKermaFactors.At`), `Physics/Transport/MonteCarloScatter.cs:149-155` (`ResponseAt`)
- Evidence: `double t = keV / ResponseStepKeV; int i = (int)t; if (i >= _response.Length - 1) return _response[^1]; return _response[i] + (t - i) * (...)` (ResponseAt, no `t <= 0` guard) versus `if (t <= 0.0) return a[0];` in the other two.
- Why it matters: a negative energy gives `i` negative and an `IndexOutOfRangeException` in `ResponseAt` only; the three must stay in step if the grid changes.
- Direction: one `TransportEnergyGrid.Lerp(double[] table, double keV)` next to `EnergyStepKeV`/`EnergyCount`.
- Confidence: high for duplication; the negative-energy case cannot occur from current callers (energies are positive spectrum bins).

### A13-11 · CONSISTENCY · P3 · `CtScatterSimulation.Kernel` repeats `Run`'s per-view setup and the transmission formula
- Where: `Physics/Transport/CtScatterSimulation.Kernel.cs:26-44` vs `Physics/Transport/CtScatterSimulation.cs:267-286` and `:343-344`
- Evidence: both build `ArcScatterDetector`, probe `det.Source(ScatterSpectrum.Uniform(spectrumAtFanAngle(0.0)))`, call `ScatterSpectrum.ByFanAngle(...)` on the first view, construct `MonteCarloScatter`, and both compute `primary.Select((p, b) => blank[b] > 0 ? p / blank[b] : 1.0)`.
- Why it matters: a change to detector/spectrum construction (e.g. aperture handling) must be applied twice; the two paths feed the same `CtScatterResult` and must stay comparable.
- Direction: extract `CreateViews(...)` returning `(detectors, runs, sparse)` and a `PrimaryTransmission(mc)` helper used by both.
- Confidence: high.

### A13-12 · CONSISTENCY · P3 · `SupportGrid.ReconstructAdmireMu` takes `cancellationToken` before `progress`, the neighbouring APIs the other way round
- Where: `Olympus.Simulation/Physics/Ct/SupportGrid.cs:68-70` vs `:98-99` and `Olympus.Simulation/Physics/Ct/SiemensStyleIr.Admire.cs:133-135`; call sites `Olympus.Simulation/Pipeline/CtAcquisitionPipeline.Iterative.cs:158-159`
- Evidence: `..., int maxThreads = 0, CancellationToken cancellationToken = default, IProgress<double>? progress = null)` vs `..., int maxThreads = 0, IProgress<double>? progress = null, CancellationToken cancellationToken = default)`
- Why it matters: two sibling entry points of one class, called on adjacent lines, with opposite order of the same two trailing parameters; easy to mis-order in a new caller (the types differ so it fails to compile rather than misbehaving, but it is friction).
- Direction: use the `(maxThreads, progress, cancellationToken)` order everywhere.
- Confidence: high.

### A13-13 · PERF · P3 · The engine's pixel-limited kernel window is rebuilt several times per reconstruction and per slice
- Where: `Physics/Ct/SiemensStyleIr.Kernel.cs:14` (`EngineKernel`), callers `SiemensStyleIr.Kernel.cs:21,50,56,67`, `SiemensStyleIr.cs:75,151,153,173`, `SiemensStyleIr.Admire.cs:77,121`; per-slice repetition from `Physics/Ct/SupportGrid.cs:107-112` (`ReconstructSafireMu` calls `SiemensStyleIr.ReconstructMu` once per slice, which runs `Plan`, `PlanFor`, `IKernelFor` again); constructor cost `Physics/Ct/ReconKernels/PixelLimitedKernel.cs:34-39`
- Evidence: `EngineKernel(...) => PixelLimitedKernel.For(...)` returns `new PixelLimitedKernel(kernel, pixelMm)` when limited, and that constructor does up to 2000 `ReachedMtf` evaluations plus a taper; `PlanFor` alone calls `EngineRho50LpPerCm`, `LimitedNote`, `NoiseRatioBasis` (three constructions) and `ReconstructMu` adds `IKernelFor` and `EffectiveKappa`.
- Why it matters: for a limited kernel on fine pixels each slice repeats ~5 identical searches and the loop plan (cheap next to a reconstruction, but pure repeated work; the SupportGrid already computes `engineKernel` once for the noise map and does not pass it on).
- Direction: resolve the window once (e.g. store it in `IrLoopPlan`, or pass `IKernelWindow` into `PlanFor`/`ReconstructMu`) and reuse across slices; compute the plan once in `SupportGrid.ReconstructSafireMu`.
- Confidence: medium-low: traced the calls; did not measure, and the unlimited case returns the kernel itself without work.

### A13-14 · PERF · P3 · Scatter correction estimates coarse views one after another although parallelism options exist
- Where: `Olympus.Simulation/Physics/Ct/ScatterCorrection.cs:48-52`
- Evidence: `for (int i = 0; i < estimated.Length; i++) { ...; coarse[i] = EstimateScatter(table, KernelScatter.CoarseTransmission(...), o); }` while the following `Parallel.For` uses `po`.
- Why it matters: about views/ViewStride (e.g. 145 for 1160 views) independent `EstimateScatter` calls, each `Iterations` (3) kernel superpositions, run on one thread before the parallel interpolation; `MaxDegreeOfParallelism` only speeds up the cheap part.
- Direction: `Parallel.For(0, estimated.Length, po, i => ...)` (each iteration writes its own `coarse[i]`).
- Confidence: medium (did not read `KernelScatter.EstimateView` to size the cost; the loop is independent per view).

### A13-15 · PERF · P3 · Stopping-rule sigma ladder recomputes smoothing and the full noise proxy for each step of every round
- Where: `Physics/Transport/CtScatterSimulation.cs:372-380`, `Physics/Transport/ScatterSmoothing.cs:126-128`
- Evidence: inner `for (double trial = ...; ; trial = Math.Min(cap, trial + SigmaLadderStepBins))` calls `Smooth` twice and `ScatterSmoothing.NoiseProxyHu(...)` each iteration; `NoiseProxyHu` recomputes `RampFilter.Response(nc, channelSpacingMm, ProxyKernel)` and allocates `signal/re/im` and the row lines on every call, then runs 2*n2-1 FFT pairs.
- Why it matters: up to cap/0.25 (8-32) evaluations per round per view; the ramp response is identical for every call of a run, and the proxy falls monotonically with sigma, so a bisection (or starting from the previous round's sigma) needs ~5 evaluations.
- Direction: cache the response per (nc, spacing) in the run, and bisect the ladder (or warm-start from the last sigma).
- Confidence: low-medium (not measured; MC batches may dominate).

### A13-16 · PERF · P3 · Spectral quadrature node-count check recomputes the full-grid reference integrals for every node count
- Where: `Physics/Ct/SpectralQuadrature.cs:98-102` and `:107-117`
- Evidence: `worst = Math.Max(worst, Math.Abs(LineIntegral(nodeMu, nodeW, l) - LineIntegral(mu[p], w, l)));`
- Why it matters: `LineIntegral(mu[p], w, l)` depends only on the channel and path, not on the trial node count, but is recomputed (4 paths x ~41 lengths x the kept energies exp calls) for up to 5 trial counts and every channel (`Reduce` runs per channel). Roughly 5x more exp work than needed on a step "pulled forward for Preview speed".
- Direction: compute the reference line integrals per channel once (array `[path][length]`) before the loop over node counts.
- Confidence: medium.

### A13-17 · PERF · P3 · `TransportGrid.FromPhantom` makes one composition per mixed voxel (no dedupe) and allocates a closure per slot
- Where: `Physics/Transport/TransportGrid.cs:173-189` versus the deduplicating `FromFunction` at `:214-219`
- Evidence: `composition[mixedIndex[n]] = compositions.Count; compositions.Add(pairs.ToArray());` and `pairs.FindIndex(p => p.Item1 == labelMaterial[l])`
- Why it matters: the composition tables (`_compMaterial`, `_compDensity` at SlotsPerVoxel entries each, also uploaded to the GPU) grow with the number of boundary voxels instead of the number of distinct (material, density) mixes; most mixed voxels of a cylinder boundary repeat only a few fractions. Allocation per (voxel, slot) comes from the lambda capture.
- Direction: dedupe on the (material, quantised density) tuple like `FromFunction`; replace `FindIndex` with a small loop.
- Confidence: low-medium (not measured; depends on `MixedVoxel` fraction quantisation).

### A13-18 · PERF · P3 · Hot-loop material lookup goes through `IReadOnlyList<TransportMaterial>`
- Where: `Physics/Transport/TransportGrid.cs:103` (`Materials`), used per collision at `Physics/Transport/MonteCarloScatter.History.cs:73,93,116,166,175` and `Physics/Transport/DoseSimulation.cs:171,192,220`
- Evidence: `TransportMaterial m = Grid.Materials[s.PairMaterial[j]];`
- Why it matters: an interface-dispatched indexer (the backing store is an array) executed several times per real collision in the innermost loop of both Monte Carlo engines.
- Direction: keep the array in a private field and expose it as `ReadOnlySpan<TransportMaterial>`/`internal TransportMaterial[]` for the engines.
- Confidence: low (not profiled; the JIT may not devirtualise `IReadOnlyList<T>` over an array).

### A13-19 · PERF · P3 · HVL helpers recompute kerma weights and attenuation tables per bisection call
- Where: `Physics/Xray/XraySpectrum.cs:133-147`
- Evidence: `Hvl2Mm` calls `KermaFractionThicknessMm` twice and each call runs `AirKermaPerBin()` and `LinearAttenuationPerMm(material)` (XCOM lookups for every bin); `HomogeneityCoefficient` calls `Hvl1Mm` and `Hvl2Mm`, so HVL1 is solved twice.
- Why it matters: 4 full table builds plus 3 bisections for one coefficient; small, but these are called from display code that can run on every parameter change.
- Direction: `KermaFractionThicknessMm(material, params double[] fractions)` building the tables once.
- Confidence: low-medium (callers not traced beyond tests/`Hvl1Mm`).

### A13-20 · CONSISTENCY · P3 · `SubRayPattern` ctor parameter is named for the channel pitch but callers pass the detector aperture
- Where: `Physics/Ct/SubRayPattern.cs:28` (parameter `channelPitchRad`, doc "Creates the pattern for a channel pitch (rad)"); callers `Physics/Ct/AnalyticProjector.cs:71` and `Olympus.Simulation.Gpu/Operators/AnalyticProjectorGpu.Tables.cs:132` pass `geometry.DetectorApertureRad`
- Evidence: `new SubRayPattern(_options.DetectorSubRays, _options.FocalSpotSubRays, geometry.DetectorApertureRad, geometry.FocalSpotFwhmMm)`
- Why it matters: the type doc and `SystemMtf` model a box of the aperture width; the ctor name/doc say pitch. A future caller passing the pitch (the name invites it) silently produces a wrong sub-ray MTF whenever aperture != pitch (the generic unit has 0.577 mm aperture vs 0.5 mm-class pitch).
- Direction: rename to `apertureRad` and fix the doc.
- Confidence: high (naming/doc only; behaviour of current callers is consistent with the class doc).

### A13-21 · DEAD · P3 · Stale doc comments name only aluminium and copper
- Where: `Physics/Xray/FilterMaterials.cs:49`; `Physics/Xray/XraySpectrum.cs:93`
- Evidence: `/// <summary>The pure-element filter of atomic number z (aluminium or copper); throws for any other element.</summary>` above a switch that also returns tungsten (74) and lead (82).
- Why it matters: callers reading the doc believe `Filter(74, ...)` throws; the file header says Al, Cu, W, Pb.
- Direction: update both summaries to the four elements.
- Confidence: high.

#### Files with no findings
- `Olympus.Simulation/Physics/Ct/ReconKernels/ResolutionIndex.cs`
- `Olympus.Simulation/Physics/Ct/ReconKernels/SiemensStyleKernel.cs`
- `Olympus.Simulation/Physics/Ct/ReconKernels/SiemensStyleTable.cs`
- `Olympus.Simulation/Physics/Ct/ReconKernels/SystemMtf.cs`
- `Olympus.Simulation/Physics/Ct/SiemensStyleIr.Operators.cs`
- `Olympus.Simulation/Physics/Ct/SiemensStyleIrNames.cs`
- `Olympus.Simulation/Physics/Ct/ZInvariantRows.cs`
- `Olympus.Simulation/Physics/Transport/GridAcceptance.cs`
- `Olympus.Simulation/Physics/Transport/ScatterSource.cs`
- `Olympus.Simulation/Physics/Transport/TransportGrid.Tracking.cs`

#### Not covered
Nothing: all 36 files in the bundle were read in full. Callers and neighbours (GPU twins, `KernelScatter*`, `IrStrengthTable`, `tools/`) were only grepped, not reviewed.

