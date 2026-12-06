# Olympus.Simulation (pure simulation library)

Part of the [Olympus architecture](../../architecture.md) file and function reference (§14). Written from the source at commit `0d8c37f` (version 2.9.3) on 20 November 2026.

Geometry, materials and cross-sections, phantoms, rasterisation, CT and X-ray physics, photon transport, reconstruction kernels and iterative methods, the acquisition pipeline, ground truth and pass criteria. No Avalonia, SQLite or fo-dicom.

Every file has an overview and a table of its members with inputs, outputs and behaviour. Views (`.axaml`) list their regions and controls instead.

## Contents

- [Olympus.Simulation/Compute](#olympussimulationcompute) (6 files)
- [Olympus.Simulation/Criteria](#olympussimulationcriteria) (1 files)
- [Olympus.Simulation/Geometry](#olympussimulationgeometry) (4 files)
- [Olympus.Simulation/Io](#olympussimulationio) (4 files)
- [Olympus.Simulation/Materials](#olympussimulationmaterials) (6 files)
- [Olympus.Simulation/Numerics](#olympussimulationnumerics) (2 files)
- [Olympus.Simulation/Phantoms](#olympussimulationphantoms) (6 files)
- [Olympus.Simulation/Phantoms/BuiltIns](#olympussimulationphantomsbuiltins) (2 files)
- [Olympus.Simulation/Phantoms/Generators](#olympussimulationphantomsgenerators) (8 files)
- [Olympus.Simulation/Physics/Ct](#olympussimulationphysicsct) (51 files)
- [Olympus.Simulation/Physics/Ct/ReconKernels](#olympussimulationphysicsctreconkernels) (12 files)
- [Olympus.Simulation/Physics/Mr](#olympussimulationphysicsmr) (8 files)
- [Olympus.Simulation/Physics/Radiography](#olympussimulationphysicsradiography) (18 files)
- [Olympus.Simulation/Physics/Transport](#olympussimulationphysicstransport) (15 files)
- [Olympus.Simulation/Physics/Xray](#olympussimulationphysicsxray) (3 files)
- [Olympus.Simulation/Pipeline](#olympussimulationpipeline) (13 files)
- [Olympus.Simulation/Random](#olympussimulationrandom) (1 files)
- [Olympus.Simulation/Raster](#olympussimulationraster) (4 files)
- [Olympus.Simulation/Reference](#olympussimulationreference) (6 files)
- [Olympus.Simulation/Truth](#olympussimulationtruth) (11 files)

## Olympus.Simulation/Compute

| File | Lines |
|---|---|
| [ChunkProgress.cs](#chunkprogresscs) | 26 |
| [ComputeCallLog.cs](#computecalllogcs) | 67 |
| [ComputeOptions.cs](#computeoptionscs) | 88 |
| [CpuOperators.cs](#cpuoperatorscs) | 148 |
| [Operators.cs](#operatorscs) | 128 |
| [ParallelLimits.cs](#parallellimitscs) | 15 |
| [RayCastScene.cs](#raycastscenecs) | 91 |

### ChunkProgress.cs

`Olympus.Simulation/Compute/ChunkProgress.cs` · 26 lines

Internal helper that turns "one chunk finished" calls from parallel workers into a monotonic 0..1 progress series. It counts completed chunks under a lock and only reports when the fraction rises. It reports nothing when no progress sink was supplied.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ChunkProgress(progress, chunks)` | `IProgress<double>?`, total chunk count | instance | Primary constructor; stores the sink and total. |
| `ChunkDone()` | none | void | Increments the done count under the lock, computes `min(1, done/chunks)` and reports it only if it exceeds the last reported value. |
| private state | `_gate`, `_done`, `_reported` | n/a | Lock, completed count and last reported fraction. |

### ComputeCallLog.cs

`Olympus.Simulation/Compute/ComputeCallLog.cs` · 67 lines

Ambient (AsyncLocal) log that records which backend and API each operator actually ran on during a scope. `Begin` opens a scope nested in any outer one; operators call `Record` or `RecordByDesign`; the scope owner asks `Ran`. A CPU fallback record that is not by-design is not overwritten by a later GPU record for the same operator.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Begin()` | none | `ComputeCallLog` | Creates a log chained to the current one and makes it current. |
| `Record(op, backend, api)` | operator, backend, API text | void | Stores the call in the current log (no-op when none); keeps an existing non-by-design CPU record. |
| `RecordByDesign(op, api)` | operator, API text | void | Records a CPU run that is intended (not a fallback); only added if the operator is not yet recorded. |
| `Ran(op)` | operator | `(ComputeBackend, string)?` | Returns the recorded backend and API, or null. |
| `Dispose()` | none | void | Restores the outer log as current if this one is current. |
| private state | `CurrentLog`, `_outer`, `_calls`, `_gate`, private constructor | n/a | AsyncLocal slot, parent, reference-keyed dictionary and lock. |

### ComputeOptions.cs

`Olympus.Simulation/Compute/ComputeOptions.cs` · 88 lines

Defines the compute policy and backend enums, the GPU factory interface, the options record, the set of operators, and the resolver that picks CPU or GPU operators. `ComputeResolver.Resolve` always builds the CPU set first and lets the GPU factory wrap it.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ComputePolicy` | n/a | enum | `Auto`, `CpuOnly`, `GpuRequired`. |
| `ComputeBackend` | n/a | enum | `Cpu`, `Gpu`. |
| `IGpuDeviceFactory.Name`, `.IsAvailable` | none | string, bool | Display name and whether the GPU can be used now. |
| `IGpuDeviceFactory.Operators(cpu)` | CPU `OperatorSet` | `OperatorSet` | Returns the set with GPU twins wrapped around the CPU operators. |
| `ComputeOptions` record | `Policy`, `Gpu`, `MaxThreads`; init `ScatterKernels` | record | Options carrier; `Default` is Auto, no GPU, 0 threads. |
| `OperatorSet` record | five operators; init `OsSart` | record | The operators of one run; `OsSart` defaults to `new CpuOsSart(0)`. |
| `ComputeResolver.Resolve(options)` | `ComputeOptions` | `OperatorSet` | Uses GPU when policy is not CpuOnly and the factory is available; throws `InvalidOperationException` for GpuRequired without a GPU; otherwise CPU operators. |

### CpuOperators.cs

`Olympus.Simulation/Compute/CpuOperators.cs` · 148 lines

The CPU implementations of every operator interface, each a thin adapter over the existing physics code with `maxThreads` injected. The abstract base supplies backend, API text and placeholder flag.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `CpuOperator` (abstract) | n/a | base | `Backend` is Cpu, `ManagedApi`/`Api` give ".NET version (TPL)", `IsPlaceholder` false; `Name`, `Version` abstract. |
| `CpuForwardProjector(maxThreads)` | thread cap | instance | Name "analytic-projector". |
| `CpuForwardProjector.Project(request, progress, ct)` | request, progress, token | `Sinogram` | Builds an `AnalyticProjector` with the thread cap and projects the requested rows. |
| `CpuPhotonTransport(maxThreads, kernels)` | thread cap, kernel cache | instance | Name "woodcock-forced-detection-scatter". |
| `CpuPhotonTransport.Estimate(request, progress, ct)` | `ScatterRequest`, progress, token | `CtScatterResult` | Rasterises a `TransportGrid`, then runs the Monte Carlo or Kernel scatter model; throws for Off or a Kernel request without a table. |
| `CpuPhotonTransport.KernelTable(spec, progress, ct)` | `ScatterKernelSpec`, progress, token | `ScatterKernelTable` | Gets or generates the kernel table through the cache. |
| `CpuDetectorResponse(maxThreads)` | thread cap | instance | Name "energy-integrating-detector". |
| `CpuDetectorResponse.Apply(signal, request, ct)` | sinogram, `DetectorRequest`, token | `DetectedSinogram` | Pairs the signal with `DetectorQuanta` built for the beam and detector. |
| `CpuQuantumNoise(maxThreads)` | thread cap | instance | Name "poisson-quantum-electronic-noise". |
| `CpuQuantumNoise.Apply(signal, settings, ct)` | detected sinogram, settings, token | `Sinogram` | Applies `QuantumNoise.Apply` to the mean with its quanta. |
| `CpuOsSart(maxThreads)` | thread cap | instance | Name "os-sart-joseph". |
| `CpuOsSart.Reconstruct(data, grid, settings, progress, ct)` | sinogram, grid, settings, progress, token | `float[]` | Delegates to `OsSart.ReconstructMu`. |
| `CpuBackprojector(maxThreads)` | thread cap | instance | Name "pixel-driven-linear". |
| `CpuBackprojector.Backproject(filtered, grid, progress, ct)` | filtered sinogram, grid, progress, token | `float[]` | Delegates to `PixelDrivenBackprojection.Backproject`. |
| `Name`, `Version` overrides | none | string | Per-operator constants ("1" for all). |

### Operators.cs

`Olympus.Simulation/Compute/Operators.cs` · 128 lines

Operator contracts and request/result records shared by the CPU and GPU implementations. Each operator exposes its name, version, backend and API; the last-call properties default to the static ones and are overridden by GPU twins to report what actually ran.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IComputeOperator` | n/a | interface | `Name`, `Version`, `Backend`, `Api`, `IsPlaceholder`; default `LastCallBackend`, `LastCallApi` return the static values. |
| `ForwardProjectionRequest` | phantom, materials, geometry, spectrum, options, row z list | record | Input of the analytic projector. |
| `IForwardProjector.Project` | request, progress, token | `Sinogram` | Forward-projects the requested rows. |
| `ScatterModel` | n/a | enum | `Off`, `Kernel`, `MonteCarlo`. |
| `ScatterRequest` | phantom, materials, geometry, rows, row width, spectrum function, response, acceptance, model, options, voxel size, seed, table; init `SliceThicknessMm`, `AcceptanceGrid` | record | Input of the scatter estimate. |
| `IPhotonTransport.Estimate`, `.KernelTable` | request/spec, progress, token | `CtScatterResult`, `ScatterKernelTable` | Scatter estimate and kernel generation. |
| `PlanarScatterRequest(scatter, seed, batches)` | init `AcceptanceGrid` (`FocusedGridAcceptance?`) | record | A radiograph's Monte Carlo scatter: batches 0 … n − 1 of one `MonteCarloScatter` (view 0); `RunOnCpu(ct)` is `MonteCarloScatter.Run` (D181). |
| `IPhotonTransport.Planar` | request, token | `ScatterTally` | The summed tally of a radiograph's scatter batches; default method runs `RunOnCpu`, the GPU twin overrides it (D181). |
| `DetectorRequest`, `DetectedSinogram` | beam, geometry, detector, grid; mean, quanta | records | Detector input and output. |
| `IDetectorResponse.Apply` | sinogram, request, token | `DetectedSinogram` | Applies the detector response. |
| `INoiseOperator.Apply` | detected sinogram, settings, token | `Sinogram` | Adds quantum and electronic noise. |
| `IOsSartReconstructor.Reconstruct` | sinogram, grid, settings, progress, token | `float[]` | OS-SART reconstruction of mu. |
| `IBackprojector.Backproject` | filtered sinogram, grid, progress, token | `float[]` | Pixel-driven backprojection. |

### ParallelLimits.cs

`Olympus.Simulation/Compute/ParallelLimits.cs` · 15 lines

Internal helper: the one rule for a thread limit in the simulation library (0 or less means every core), used by every parallel loop that takes a limit (WP-60, S12-6). The limit sets how many threads run; no result depends on it.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Threads(maxThreads)` | int | int | `maxThreads` when positive, else `Environment.ProcessorCount`. |
| `Options(maxThreads, cancellationToken)` | int, token (default none) | `ParallelOptions` | `MaxDegreeOfParallelism = Threads(maxThreads)` and the token. |

### RayCastScene.cs

`Olympus.Simulation/Compute/RayCastScene.cs` · 91 lines

Flattened, GPU-encodable view of a compiled phantom: regions in priority order, each a tree of primitives joined by CSG nodes. `RayCastScene.Of` returns null when any region uses a solid kind the GPU encoder does not know, so the caller falls back to the CPU.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RayCastPrimitiveKind`, `RayCastOperation` | n/a | enums | Ellipsoid/Cylinder/Box; Union/Intersection/Difference. |
| `RayCastSolid`, `RayCastPrimitive`, `RayCastNode`, `RayCastRegion` | kind, transform, size; operation, children; solid, bounds, material key, density scale | records | Scene tree and region data. |
| `RayCastScene(Regions, WorldMaterialKey)` | list, string | record | The scene. |
| `RayCastScene.Of(phantom)` | `CompiledPhantom` | `RayCastScene?` | Converts every region by priority; null if any solid is unsupported. |
| `Solid(solid)` (private) | `ISolid` | `RayCastSolid?` | Maps Box, EllipticCylinder, Ellipsoid and the CSG classes; null otherwise. |
| `Node(operation, operands)` (private) | operation, operand pair | `RayCastNode?` | Converts both operands; null if either fails. |
| `SameAs(other)` | scene | bool | Equal world material and sequence-equal regions. |

## Olympus.Simulation/Criteria

| File | Lines |
|---|---|
| [CriteriaTable.cs](#criteriatablecs) | 167 |

### CriteriaTable.cs

`Olympus.Simulation/Criteria/CriteriaTable.cs` · 167 lines

Acceptance-criteria data model and loader. A `CriteriaTable` (for example ACR CT 2017) holds per-test limits by protocol family; `Evaluate` classifies a measured value as pass, pass outside the "should" band, fail, or no limit. `CriteriaTables` loads all embedded JSON tables lazily once.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ProtocolFamily` | n/a | enum | AdultHead, AdultAbdomen, PediatricHead, PediatricAbdomen, HighResolutionChest. |
| `CriteriaLimit` properties | `Test`, `Families`, `Min`, `Max`, `ShouldMin`, `ShouldMax`, `Source` | record | One limit; empty `Families` means all. |
| `CriteriaLimit.AppliesTo(family)` | `ProtocolFamily` | bool | True when no families are listed or the family is listed. |
| `CriteriaOutcome`, `CriteriaVerdict` | n/a; outcome, limit text, source | enum, record | Result of an evaluation. |
| `CriteriaTable` properties | `Key`, `Version`, `Name`, `Source`, `Limits`, `KeyAtVersion` | record | Table data; `KeyAtVersion` is "key@version" (not serialised). |
| `CriteriaTable.LimitFor(test, family)` | test name, family | `CriteriaLimit?` | First limit for the test that applies to the family. |
| `CriteriaTable.Evaluate(test, family, value)` | test, family, measured value | `CriteriaVerdict` | NoLimit if none; Fail for NaN or outside Min/Max; PassOutsideShould when outside the should band; else Pass. Builds the limit text. |
| `CriteriaTable.RangeText(min, max)` | nullable bounds | string | "lo to hi", "≥ lo", "≤ hi" or empty. |
| `CriteriaTable.Number(v)` (private) | double | string | Formats with up to two decimals in current culture, using a true minus sign. |
| `CriteriaTable.Read(json)` | JSON text | `CriteriaTable` | Deserialises (camelCase, string enums); wraps JSON errors and empty results in `InvalidDataException`. |
| `CriteriaTables.AcrCt2017`, `.AcrCt2004` | n/a | const string | Keys "acr-ct-2017@1", "acr-ct-2004@1". |
| `CriteriaTables.All` | none | `IReadOnlyList<CriteriaTable>` | All embedded tables, newest key and version first. |
| `CriteriaTables.Get(keyAtVersion)` | "key@version" | `CriteriaTable` | Finds a table or throws `KeyNotFoundException`. |
| `CriteriaTables.Load()` (private) | none | list | Reads every embedded `Olympus.Simulation.Resources.criteria.*` resource in name order and sorts. |

## Olympus.Simulation/Geometry

| File | Lines |
|---|---|
| [Csg.cs](#csgcs) | 122 |
| [Primitives.cs](#primitivescs) | 92 |
| [Solids.cs](#solidscs) | 178 |
| [Transform3.cs](#transform3cs) | 103 |

### Csg.cs

`Olympus.Simulation/Geometry/Csg.cs` · 122 lines

Constructive solid geometry on ray intervals. `IntervalOps` merges sorted interval lists; `Union`, `Intersection` and `Difference` are `ISolid`s that combine two child solids by running the child intersections and applying the interval operation.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IntervalOps.Union(a, b, into)` | two sorted lists, output list | void | Merge-sweeps both lists and appends merged overlapping intervals. |
| `IntervalOps.Intersection(a, b, into)` | same | void | Two-pointer sweep appending overlaps with positive length. |
| `IntervalOps.Difference(a, b, into)` | same | void | For each interval of `a`, appends the parts not covered by `b`. |
| `Union(left, right)` | solids | instance | Solid for A or B; `Operands` (internal) exposes the pair. |
| `Union.Bounds`, `.Contains(p)` | none; point | `Box3`, bool | Union of bounds; either contains. |
| `Union.Intersect(ray, into)` | ray, list | void | Intersects both children into temporary lists and unions them. |
| `Intersection(left, right)` | solids | instance | Solid for A and B. |
| `Intersection.Bounds`, `.Contains(p)`, `.Intersect(ray, into)` | as above | `Box3`, bool, void | Intersected bounds; both contain; interval intersection. |
| `Difference(left, right)` | solids | instance | Solid for A minus B. |
| `Difference.Bounds`, `.Contains(p)`, `.Intersect(ray, into)` | as above | `Box3`, bool, void | Bounds of left; left and not right; interval difference. |

### Primitives.cs

`Olympus.Simulation/Geometry/Primitives.cs` · 92 lines

Basic double-precision geometry value types and the solid interface.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Vec3` | X, Y, Z | struct | Vector value; `Zero`, `+`, binary `-`, unary `-`, `*` by scalar (both orders). |
| `Vec3.Dot(o)`, `.Cross(o)` | vector | double, `Vec3` | Dot and cross product. |
| `Vec3.Length`, `.Normalized()` | none | double, `Vec3` | Euclidean length; unit vector, or Zero for zero length. |
| `Ray` / `Ray.At(t)` | origin, direction; t | struct / `Vec3` | Ray and the point at parameter t. |
| `Interval` | TEnter, TExit | struct | `Empty`, `IsEmpty`, `Length` (0 when empty). |
| `Box3` | Min, Max | struct | Axis-aligned box; `Empty` and `IsEmpty`. |
| `Box3.Union(o)`, `.Intersect(o)`, `.Contains(p)` | box or point | `Box3`, bool | Bounding union (handles empties), intersection (Empty if disjoint), inclusive containment. |
| `ISolid` | n/a | interface | `Intersect(in Ray, List<Interval>)`, `Contains(Vec3)`, `Bounds`. |

### Solids.cs

`Olympus.Simulation/Geometry/Solids.cs` · 178 lines

The three primitive solids (ellipsoid, elliptic cylinder, box), each with a placement transform and a validity flag (any non-positive or non-finite size makes it empty), plus internal math helpers.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Ellipsoid(centre, semiAxesMm, transform?)` | centre, semi-axes, optional transform | instance | Places the shape at the centre under the transform; computes validity. |
| `Ellipsoid.Bounds`, `.Shape` (internal), `.Contains(p)` | none; none; point | `Box3`, tuple, bool | World bounds (Empty when invalid), shape for GPU encoding, inside test via scaled local point. |
| `Ellipsoid.Intersect(ray, into)` | ray, list | void | Scales the local ray to the unit sphere and adds the quadratic chord. |
| `EllipticCylinder(a, b, halfLength, transform?)` | semi-axes, half length, transform | instance | Cylinder along local Z. |
| `EllipticCylinder.Bounds`, `.Shape`, `.Contains(p)` | as above | `Box3`, tuple, bool | As ellipsoid, with the Z half-length. |
| `EllipticCylinder.Intersect(ray, into)` | ray, list | void | Clips the elliptical quadratic chord to the Z slab; handles rays parallel to the axis. |
| `Box(halfSizesMm, transform?)` | half sizes, transform | instance | Axis-aligned box in local frame. |
| `Box.Bounds`, `.Shape`, `.Contains(p)` | as above | `Box3`, tuple, bool | World bounds, shape, inside test. |
| `Box.Intersect(ray, into)` | ray, list | void | Slab method on three axes; adds the overlap if positive and finite. |
| `SolidMath.IsPositive(v)` | double | bool | True for finite positive values. |
| `SolidMath.Slab(o, d, half, out lo, out hi)` | origin, direction component, half size | bool | Parameter range inside a slab; for d = 0 returns whether the origin lies inside, with infinite range. |
| `SolidMath.AddQuadraticChord(a, b, c, clipLo, clipHi, into)` | quadratic terms, clip range, list | void | Solves for the chord, clips, and appends it if positive (NaN-safe). |

### Transform3.cs

`Olympus.Simulation/Geometry/Transform3.cs` · 103 lines

Rigid transform (3x3 rotation plus translation) and an internal helper that caches both directions for a solid's placement.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Transform3(m00..m22, translation)` | nine matrix entries, `Vec3` | instance | Stores the matrix and translation. |
| `Translation` | none | `Vec3` | The translation part. |
| `Identity`, `FromTranslation(t)` | none; `Vec3` | `Transform3` | Identity; pure translation. |
| `FromAxisAngle(axis, angle, translation)` | axis, radians, translation | `Transform3` | Rodrigues rotation about the normalised axis plus translation; throws `ArgumentException` for a zero or non-finite axis. |
| `TransformPoint(p)`, `TransformVector(v)` | `Vec3` | `Vec3` | Applies rotation and translation; rotation only. |
| `Inverse()` | none | `Transform3` | Transposes the rotation and negates the rotated translation (assumes orthogonal). |
| `operator *(a, b)` | two transforms | `Transform3` | Composition (b applied first). |
| `Placement(localToWorld)` (internal) | transform | instance | Stores the transform and its inverse. |
| `Placement.LocalToWorld` | none | `Transform3` | The forward transform. |
| `Placement.ToLocal(ray)`, `.ToLocal(point)` | ray; point | `Ray`; `Vec3` | World to local. |
| `Placement.WorldBounds(localMin, localMax)` | local corners | `Box3` | Bounding box of the eight transformed corners. |

## Olympus.Simulation/Io

| File | Lines |
|---|---|
| [OsimFormat.cs](#osimformatcs) | 120 |
| [OsimReader.cs](#osimreadercs) | 75 |
| [OsimWriter.cs](#osimwritercs) | 46 |
| [StageResultFormat.cs](#stageresultformatcs) | 287 |

### OsimFormat.cs

`Olympus.Simulation/Io/OsimFormat.cs` · 120 lines

Constants, limits and helpers for the `.osim` sinogram file (44-byte header, UTF-8 metadata JSON, float32 payload), plus the in-memory data record. Reader and writer share the limits and the CRC-32.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| constants and `Magic` | n/a | n/a | Signature, `CurrentVersion` 1, `HeaderSize` 44, limits on views, rows, channels, payload (2 GiB) and metadata (16 MiB), `SampleBytes` 4. |
| `OsimFormat.PayloadBytes(views, rows, channels)` | three counts | `long` | Validates each count range and the total size; returns payload bytes or throws `OsimFormatException`. |
| `BuildTable()` (private), `Crc32(data)` | none; bytes | table; `uint` | Builds the reflected CRC-32 table; computes the CRC-32 of the data. |
| `OsimFormatException(message)` | text | exception | Format or validation error. |
| `OsimData` record | views, rows, channels, metadata JSON, samples | record | Parsed file content. |
| `OsimData.FromSinogram(sinogram, metadataJson)` | `Sinogram`, JSON | `OsimData` | Copies the sinogram values into a record. |
| `OsimData.ToSinogram(rowZMm)` | row positions | `Sinogram` | Builds a sinogram, checking the row count and sample count, and copies values in. |

### OsimReader.cs

`Olympus.Simulation/Io/OsimReader.cs` · 75 lines

Reads and validates a `.osim` stream: signature, version, header and metadata checksums, declared sizes, truncation and trailing bytes, then streams the float samples in chunks.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `OsimReader.Read(input)` | stream | `OsimData` | Parses the header, validates limits and lengths (up front when seekable), verifies CRCs, reads samples chunk by chunk, rejects trailing bytes; throws `OsimFormatException`. |
| `TryFill(input, into)` (private) | stream, span | bool | Reads until the span is full; false on early end. |

### OsimWriter.cs

`Olympus.Simulation/Io/OsimWriter.cs` · 46 lines

Writes an `OsimData` to a stream in the `.osim` layout.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `OsimWriter.Write(output, data)` | stream, data | void | Validates sizes against the declared dimensions, builds the header with both CRCs, writes header, metadata and samples in chunks. |

### StageResultFormat.cs

`Olympus.Simulation/Io/StageResultFormat.cs` · 287 lines

Binary cache format (`.ostage`) for intermediate pipeline results: 56-byte header (signature, version, kind, payload length, SHA-256 of payload) followed by a kind-specific payload. Supported kinds are detected sinogram, scatter stage result, scatter kernel calibration, reconstruction kernel calibration state and IR water check. Little-endian machines only; the writer needs a seekable stream because the header is written last.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| constants | n/a | n/a | `CurrentVersion` 1, `MaxPayloadBytes` 8 GiB, element cap `int.MaxValue - 1024`, header and hash sizes, kind ids 1-5, `Magic`. |
| `Supports(value)` | object | bool | True for the five supported types. |
| `Write(output, value)` | stream, object | void | Reserves the header, writes the payload through a hashing stream, then seeks back and writes the final header. |
| `Read(input)` | stream | `object` | Validates the header, reads the payload through a hashing stream by kind, rejects trailing bytes, verifies the SHA-256; throws `InvalidDataException`. |
| `ReadScatter(r)` (private) | reader | `ScatterStageResult` | Reads signal and per-rotation scatter estimates. |
| `WriteEstimate(w, e)`, `ReadEstimate(r)` (private) | writer/reader, estimate | void / `CtScatterResult` | Serialise a scatter estimate; the reader maps invalid data to `InvalidDataException`. |
| `WriteSinogram(w, s)`, `ReadSinogram(r)` (private) | writer/reader | void / `Sinogram` | Row positions, views, channels, length and raw float bytes; the reader checks the size matches. |
| `WriteDoubles(w, values)`, `ReadDoubles(r)` (private) | writer/reader | void / `double[]` | Length-prefixed raw double arrays. |
| `WriteJagged(w, rows)`, `ReadJagged(r)` (private) | writer/reader | void / `double[][]` | Count followed by each double array. |
| `Count(r)` (private) | reader | int | Reads a count and rejects negative or oversize values. |
| `HashingStream` (nested, private) | inner stream, `IncrementalHash` | `Stream` | Forwards reads and writes while appending the bytes to the hash; seek, length and position are unsupported. Overrides `Flush`, `Seek`, `SetLength`, both `Read` and both `Write` overloads. |

## Olympus.Simulation/Materials

| File | Lines |
|---|---|
| [BuiltInMaterials.cs](#builtinmaterialscs) | 94 |
| [CtPhantomMaterials.cs](#ctphantommaterialscs) | 145 |
| [MaterialMixing.cs](#materialmixingcs) | 34 |
| [PhantomMaterial.cs](#phantommaterialcs) | 155 |
| [PhantomMaterialLibrary.cs](#phantommateriallibrarycs) | 31 |
| [Stoichiometry.cs](#stoichiometrycs) | 37 |

### BuiltInMaterials.cs

`Olympus.Simulation/Materials/BuiltInMaterials.cs` · 94 lines

Fourteen built-in X-ray materials (water, dry air, PMMA, polyethylene, ICRU-44 soft tissue, muscle, adipose, cortical bone, lung, brain, blood, for tubes PVC and radiopaque PVC, D237, and copper for leads and snaps, D247) with sourced element mass fractions and densities.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Water`, `Air`, `Pmma`, `Polyethylene`, `SoftTissue`, `Muscle`, `Adipose`, `CorticalBone`, `Lung`, `Brain`, `Blood` | n/a | `PhantomMaterial` | Static material instances built with `Make` from NIST Table 2 / ESTAR fractions. |
| `Pvc`, `RadiopaquePvc`, `StripeBariumSulfateWeightFraction`, `BariumSulfateDensity` | n/a | `PhantomMaterial`, constants | PVC (NIST Table 2, 1.406 g/cm³) and PVC with 35 wt % BaSO4 (the catheter patents' ranges; BaSO4 4.5 g/cm³, PubChem), 1.85 g/cm³: a tube's wall and radiopaque line (D237). |
| `Copper` | n/a | `PhantomMaterial` | Copper, 8.96 g/cm³ (NIST Table 1): lead wires, pad connectors, and the stand-in for an ECG snap's brass (D247). |
| `All` | n/a | `IReadOnlyList<PhantomMaterial>` | All fourteen in a fixed order. |
| `Find(key)` | key | `PhantomMaterial?` | Looks a material up by key, or null. |
| `Make(key, name, variant, density, source, fractions)` (private) | descriptive fields, (Z, weight) pairs | `PhantomMaterial` | Builds a material with the density tagged with the same source. |

### CtPhantomMaterials.cs

`Olympus.Simulation/Materials/CtPhantomMaterials.cs` · 145 lines

CT test-object materials: water-equivalent epoxy, bone mimic, low-density polyethylene, two ACR module 2 water-like materials, polystyrene, aluminium 6061, steel BB and tungsten carbide, with density constants and fit targets.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| constants | n/a | double / string | Target HU values, bone-mimic fraction and density, material densities and the fit-description text. |
| `SolidWater`, `BoneMimic`, `Ldpe`, `AcrModule2Background`, `AcrModule2Rod`, `Polystyrene`, `Aluminium6061`, `SteelBb`, `TungstenCarbide` | n/a | `PhantomMaterial` | Static material instances with sourced composition and density (fitted where noted). |
| `All` | n/a | `IReadOnlyList<PhantomMaterial>` | All nine. |
| `BoneMimicComposition(hydroxyapatiteFraction)` | mass fraction of hydroxyapatite | `IReadOnlyDictionary<int, double>` | Mixes hydroxyapatite and epoxy compositions at the given fraction. |
| `WaterLike(key, name, targetHu, target)` (private) | key, name, target HU, text | `PhantomMaterial` | Water composition with density scaled to reach the HU target. |

### MaterialMixing.cs

`Olympus.Simulation/Materials/MaterialMixing.cs` · 34 lines

Mixture rules for attenuation. The electron-density, MR partial-volume, ultrasound path and fraction-validation rules only tests call, so they moved to test support (WP-61, unchanged): static extension members in `Tests/Olympus.Simulation.Tests/TestSupport/MaterialMixingRules.cs` (`AvogadroPerMol` is a property there).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MassAttenuation(fractions, keV, tables)` | fractions, energy, tables | double | Mass-fraction-weighted total mu/rho. |
| `MassAttenuation(fractions, keV, process, tables)` | plus `PhotonProcess` | double | Same for one interaction process. |
| `MassEnergyAbsorption(fractions, keV, tables)` | fractions, energy, tables | double | Weighted mu_en/rho. |
| `MassAttenuation(material, keV)` | material, energy | double | Uses the loaded tables. |
| `LinearAttenuationPerCm(massAtt, density)` | two doubles | double | Product. |
| `LinearAttenuationPerCm(material, keV)` | material, energy | double | Mass attenuation times the material's density. |

### PhantomMaterial.cs

`Olympus.Simulation/Materials/PhantomMaterial.cs` · 155 lines

Material domain types and the validated `PhantomMaterial` class (key, composition, sourced density, optional MR and acoustic properties, optional fit record).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Modality`, `MaterialProperty` | n/a | enums | Imaging modality; property kinds that can be missing. |
| `MaterialFit(Target, IsFitted)` | text, bool | record | Whether a property is fitted to a target. |
| `Sourced<T>(Value, Source)` | value, `SourceId` | struct | A value tagged with its reference. |
| `MrRelaxation`, `AcousticProperties` | field strength, T1, T2; speed, attenuation, density | records | Optional MR and acoustic data. |
| `PhantomMaterial(...)` | key, names, mass fractions, composition source, density, optional MR, acoustic, fit | instance | Validates key format, element range, fraction range and sum, and density; stores a sorted copy of the fractions. |
| `FractionSumTolerance` | n/a | const | 1e-6. |
| properties | n/a | n/a | `Key`, `DisplayName`, `VariantName`, `MassFractions`, `CompositionSource`, `DensityGPerCm3`, `MrRelaxation`, `Acoustic`, `Fit`. |
| `NeedsFit` | none | bool | True when a fit record exists with `IsFitted` false. |
| `MissingProperties(modality)` | `Modality` | list | X-ray: none; MR: missing T1/T2; ultrasound: missing speed, attenuation, density; throws for unknown modality. |
| `ToString()` | none | string | "Name (variant)" or the name. |

### PhantomMaterialLibrary.cs

`Olympus.Simulation/Materials/PhantomMaterialLibrary.cs` · 31 lines

Key-indexed lookup of all built-in and CT-phantom materials, with optional user overrides replacing built-ins by key.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PhantomMaterialLibrary(overrides?)` | optional materials | instance | Adds all built-ins, then overrides by key. |
| `BuiltIn` | n/a | library | Shared default instance. |
| `Keys` | n/a | `IReadOnlyList<string>` | Sorted keys. |
| `Contains(key)` | key | bool | Whether the key exists. |
| `Resolve(key)` | key | `PhantomMaterial` | Returns the material or throws `KeyNotFoundException` listing known keys. |

### Stoichiometry.cs

`Olympus.Simulation/Materials/Stoichiometry.cs` · 37 lines

Helpers that build element mass-fraction tables from chemical formulas and from mixtures.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MassFractions(formula)` | (Z, atom count) pairs | `IReadOnlyDictionary<int, double>` | Weights atoms by atomic weight and normalises; atom counts must be positive. |
| `Mix(parts)` | (fractions, mass fraction) pairs | `IReadOnlyDictionary<int, double>` | Combines compositions by mass share; shares must sum to 1. |

## Olympus.Simulation/Numerics

| File | Lines |
|---|---|
| [Fft.cs](#fftcs) | 103 |
| [Interp.cs](#interpcs) | 57 |

### Fft.cs

`Olympus.Simulation/Numerics/Fft.cs` · 103 lines

Radix-2 in-place complex FFT on split real/imaginary spans, plus real-signal wrappers. Lengths must be powers of two; the inverse is scaled by 1/n.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IsPowerOfTwo(n)` | int | bool | True for positive powers of two. |
| `Transform(re, im, inverse)` | real and imaginary spans, direction flag | void | Validates lengths, bit-reverses, builds a twiddle table, runs the butterflies, scales by 1/n when inverse. |
| `ForwardReal(signal, re, im)` | real signal, output spans | void | Copies the signal into `re`, clears `im`, forward transform. |
| `InverseReal(re, im, signal)` | spectrum spans, output span | void | Copies the spectrum, inverse transforms and writes the real part to `signal`. |
| `BitReverse(re, im)` (private) | spans | void | In-place bit-reversal permutation. |

### Interp.cs

`Olympus.Simulation/Numerics/Interp.cs` · 57 lines

One-dimensional table interpolation with clamping at the ends.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Linear(xs, ys, x)` | ascending grid, values, x | double | Linear interpolation; clamps outside the grid. |
| `LogLog(xs, ys, x)` | positive grid, values, x | double | Power-law interpolation between nodes (linear when a value is not positive); throws for a non-positive grid. |
| `Bracket(xs, ys, x, out lo, out clamped)` (private) | grid, values, x | bool | Validates input, returns the lower node index for interior points, or the clamped or exact-node value (false). |

## Olympus.Simulation/Phantoms

| File | Lines |
|---|---|
| [PhantomDefinition.cs](#phantomdefinitioncs) | 90 |
| [PhantomPlacement.cs](#phantomplacementcs) | 43 |
| [SimulatedUnitDefinition.cs](#simulatedunitdefinitioncs) | 164 |
| [SimulationJson.cs](#simulationjsoncs) | 138 |
| [SolidSpec.cs](#solidspeccs) | 108 |
| [VersionedRegistry.cs](#versionedregistrycs) | 90 |

### PhantomDefinition.cs

`Olympus.Simulation/Phantoms/PhantomDefinition.cs` · 90 lines

Data model of a synthetic phantom: regions (solid + material key + priority; optional generated flag, minimum feature size and density scale), the generator recipe of a parameter copy, modules and the definition with identity, description, world material and validation. Serialised by `PhantomJson`; consumed by the rasteriser/projector (`CompiledPhantom`), the pipeline hash and the truth code.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PhantomRegion` (sealed record) | `Id`, `Solid` (`SolidSpec`), `MaterialKey`, `Priority` | - | One solid; higher priority wins where solids overlap, later on a tie; frame is the phantom frame in mm |
| `PhantomRegion` State properties | - | - | `IsGenerated` (read-only generated region), `MinFeatureMm` (double?), `DensityScale` (double?, multiplier on material density) |
| `PhantomRegion.EffectiveDensityScale` | - | double | `DensityScale ?? 1.0` (not serialised) |
| `PhantomGeneratorRecipe` (record) | `BasedOn` (string key@version), `Values` (dictionary id -> invariant text) | - | How a copy was made |
| `PhantomModule` (record) | `Name`, `Regions` | - | A named group of regions |
| `PhantomDefinition` (sealed record) | `SchemaVersion`, `Key`, `Version`, `Name`, `Description`, `Modules` | - | The phantom; init properties `WorldMaterialKey` (default "air-dry") and `Generator` (recipe or null) |
| `PhantomDefinition.KeyAtVersion` | - | string | `key@version` (not serialised) |
| `PhantomDefinition.AllRegions` | - | `IEnumerable<PhantomRegion>` | Every region, module by module (not serialised) |
| `PhantomDefinition.Validate` | - | void | Checks key/version (`RegistryKeys.CheckKey`), name, at least one module, region ids present and unique, solid and material key present, minimum feature > 0, density scale > 0; throws `InvalidDataException` |
| `PhantomDefinition.ValidateMaterials` | `library` (`PhantomMaterialLibrary`) | void | Throws `KeyNotFoundException` naming the key and region when the world or a region material is unknown |

### PhantomPlacement.cs

`Olympus.Simulation/Phantoms/PhantomPlacement.cs` · 43 lines

Placement of a phantom for one simulated study (offset, rotation about z, head-first/feet-first) and the single place where the phantom frame (x right, y up/anterior) becomes the scanner frame (DICOM patient LPS, +y posterior): `ToTransform` applies the y flip, then the rotation, then the offset. Used by the pipeline (cache key, compile), the Truth code and the DICOM writer.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PatientOrientation` (enum) | - | - | `HeadFirst`, `FeetFirst`; both give the same transform (only the PatientPosition tag differs) |
| `PhantomPlacement` (sealed record) | `OffsetXMm`, `OffsetYMm`, `OffsetZMm`, `RotationZDeg`, `Orientation` | - | Placement; `Default` is centred, unrotated, head first |
| `PhantomPlacement.ToTransform` | - | `Transform3` | T(offset) * Rz(rotation, degrees to radians) * flip(x, -y, z); orthogonal but a reflection |

### SimulatedUnitDefinition.cs

`Olympus.Simulation/Phantoms/SimulatedUnitDefinition.cs` · 164 lines

Data model and validation of a modelled imaging unit (CT): technique defaults, gantry geometry, detector layout (with optional aperture), x-ray source, filtration, bowtie filters, optional kernel families. Read and written by `SimulatedUnitJson`; registry entries come from the embedded `Resources/units/*.json`; consumed by the pipeline (`UnitHash`, `FanBeamGeometry.FromUnit`, `CtBeam.ForUnit`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulatedUnitModality` (enum) | - | - | `Ct` (JSON "CT") |
| `SimulatedUnitDefinition` (sealed record) | `SchemaVersion`, `Key`, `Version`, `Name`, `Description`, `Modality`, `Ct` | - | The unit; `KeyAtVersion` is `key@version` (not serialised) |
| `SimulatedUnitDefinition.MinApertureMm`, `MaxApertureOverPitch` | - | - | 0.1 mm and 2.5 channel pitches: limits for the detector aperture |
| `SimulatedUnitDefinition.Validate` | - | void | Throws `InvalidDataException` for: bad key/version; CT modality without CT parameters; kV default outside [min, max]; non-positive mAs/rotation time; non-physical gantry (distances, views, fan angle); non-positive detector sizes; aperture outside 0.1 mm .. 2.5 x pitch (pitch = SID x fan angle / channels); source not tungsten or non-positive anode angle, focal spot or tube output factor; negative filtration; no or duplicate-named bowtie, non-physical bowtie profile, default bowtie missing; empty, blank or duplicate kernel lists |
| `CtUnitParameters` (sealed record) | `Technique`, `Geometry`, `Detector`, `Source`, `Filtration`, `Bowties`, `DefaultBowtie`, `AntiScatterGrid`, `Kernels` (optional) | - | CT parameters of a unit |
| `CtUnitParameters.Bowtie` | `name` (string?) - null = default | `BowtieFilter` | Looks a bowtie up by name; `KeyNotFoundException` listing the known names |
| `XraySourceParameters` (record) | `Target`, `AnodeAngleDeg`, `FocalSpotFwhmMm`, `TubeOutputFactor` (default 1) | - | Source; `TungstenTarget` = "W" is the only supported target |
| `BowtieFilter` (record) | `Name`, `MaterialKey`, `CentreThicknessMm`, `MaxThicknessMm`, `CompensatedWaterDiameterMm`, `EquivalenceEnergyKeV` | - | Bowtie profile T(gamma) = min(T_centre + k (L(0) - L(gamma)), T_max) |
| `CtTechniqueDefaults` (record) | `KvDefault`, `KvMin`, `KvMax`, `MAs`, `RotationTimeS` | - | Technique defaults and kV range |
| `CtGantryGeometry` (record) | `SourceToIsocentreMm`, `SourceToDetectorMm`, `FanAngleDeg`, `ScanFieldDiameterMm`, `ViewsPerRotation` | - | Gantry geometry |
| `CtDetectorLayout` (record) | `Rows`, `RowWidthAtIsocentreMm`, `Channels`, `QuarterDetectorOffset`, `ApertureMm` (double?, null = channel pitch) | - | Detector layout |
| `CtKernelFamilies` (record) | `Generic`, `SiemensStyle` (name lists) | - | Reconstruction kernels the unit offers |
| `BeamFiltration` (record) | `AluminiumEquivalentMm`, `CopperMm` | - | Total filtration before the bowtie |
| `SimulatedUnitJson` (static class) | - | - | `CurrentSchemaVersion` = 1 |
| `SimulatedUnitJson.Write` | `unit` | string | `SimulationJson.Write` |
| `SimulatedUnitJson.Read` | `json` (string) | `SimulatedUnitDefinition` | Checks the schema version (`SchemaVersionException` for newer), deserialises, validates |

### SimulationJson.cs

`Olympus.Simulation/Phantoms/SimulationJson.cs` · 138 lines

Shared JSON settings and helpers for phantom and unit definitions (camelCase, indented with LF, nulls omitted, strict unmapped members, `Vec3` as `[x, y, z]`, string enums), the schema-version gate, registry key rules and `PhantomJson` read/write.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SchemaVersionException` (class) | `message` | - | Thrown when a file's schema version is newer than this build reads |
| `SimulationJson.Options` | - | `JsonSerializerOptions` | Read-only shared options (made read-only with the missing resolver populated) |
| `SimulationJson.Write<T>` | `value` | string | Serialised JSON plus a trailing newline |
| `SimulationJson.CheckSchemaVersion` | `json`, `current` (int), `what` (string) | void | Parses the root object and reads `schemaVersion`; `InvalidDataException` when missing/not an int or < 1; `SchemaVersionException` when > current; malformed JSON surfaces as `JsonException` |
| `SimulationJson.Read<T>` | `json`, `what` | `T` | Deserialises; `InvalidDataException` for empty content or `JsonException`/`NotSupportedException` |
| `SimulationJson.Create` (private) | - | `JsonSerializerOptions` | Builds the options (converters `Vec3ArrayConverter` and camel-case string enums without integers) |
| `Vec3ArrayConverter.Read` (private nested) | reader, type, options | `Vec3` | Reads exactly three numbers from an array, else `JsonException` |
| `Vec3ArrayConverter.Write` | writer, `value`, options | void | Writes "[x, y, z]" in one line with "R" numbers; non-finite components throw `JsonException` |
| `Vec3ArrayConverter.Num` | `v` | string | Invariant "R" text |
| `RegistryKeys.CheckKey` | `key`, `version` (int), `what` | void | Key must be non-empty lower-case letters, digits and '-'; version >= 1; `InvalidDataException` |
| `RegistryKeys.Parse` | `keyAtVersion` | `(string Key, int Version)` | Splits at the last '@'; `ArgumentException` when not of the form key@version |
| `PhantomJson` (static class) | - | - | `CurrentSchemaVersion` = 1 |
| `PhantomJson.Write` | `phantom` | string | `SimulationJson.Write` |
| `PhantomJson.Read` | `json` | `PhantomDefinition` | Schema check, deserialise, `Validate()` |

### SolidSpec.cs

`Olympus.Simulation/Phantoms/SolidSpec.cs` · 108 lines

Serialisable solid descriptions (polymorphic JSON with a "type" discriminator): box, elliptic cylinder, ellipsoid, sphere and union/intersection/difference, each with an optional axis-angle `TransformSpec`. `Build` turns a spec into an `ISolid` (Geometry namespace) for the projector.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TransformSpec` (sealed record) | `TranslationMm` (`Vec3`), `RotationAxis` (`Vec3`), `RotationDeg` (double) | - | Rotate (right-hand rule) then translate |
| `TransformSpec.DegToRad` | - | double | pi/180 |
| `TransformSpec.At` | `xMm`, `yMm`, `zMm` | `TransformSpec` | Pure translation |
| `TransformSpec.RotZ` | `deg`, `xMm`, `yMm`, `zMm` | `TransformSpec` | Rotation about +z then translation |
| `TransformSpec.ToTransform` | - | `Transform3` | Translation only when the angle is 0; otherwise axis-angle plus translation; `InvalidOperationException` for a zero axis |
| `SolidSpec` (abstract record) | - | - | Base with optional `Transform`; polymorphic discriminator "box", "cylinder", "ellipsoid", "sphere", "union", "intersection", "difference" |
| `SolidSpec.Build()` | - | `ISolid` | Builds in the phantom frame |
| `SolidSpec.Build(parent)` | `parent` (`Transform3`) | `ISolid` | Builds with `parent * own transform` |
| `SolidSpec.BuildIn` (abstract) | `toWorld` | `ISolid` | Per-type construction |
| `BoxSpec` | `SizeMm` (`Vec3` full edges) | - | `Box(size/2, toWorld)` |
| `CylinderSpec` | `RadiusXMm`, `RadiusYMm`, `LengthMm` | - | Elliptic cylinder along local z |
| `CylinderSpec.Circular` | `diameterMm`, `lengthMm`, `transform` (optional) | `CylinderSpec` | Circular cylinder helper |
| `EllipsoidSpec` | `SemiAxesMm` | - | `Ellipsoid` at the local origin |
| `SphereSpec` | `RadiusMm` | - | Ellipsoid with equal semi-axes |
| `UnionSpec`, `IntersectionSpec`, `DifferenceSpec` | `Left`, `Right` (`SolidSpec`) | - | CSG nodes; children are built with the node's world transform |
| `BuildIn` (each type) | `toWorld` | `ISolid` | Returns the corresponding geometry solid |

### VersionedRegistry.cs

`Olympus.Simulation/Phantoms/VersionedRegistry.cs` · 90 lines

Read-only registry of definitions keyed `key@version`, plus the static `BuiltInDefinitions` that load the embedded phantom and unit JSON on first use. Several versions of one key coexist so saved studies keep resolving.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `VersionedRegistry<T>` (sealed class) | ctor: `items`, `key` (Func), `version` (Func), `what` | - | Builds sorted dictionaries; throws `InvalidDataException` when a key@version appears twice |
| `VersionedRegistry<T>.KeysAtVersion` | - | `IReadOnlyList<string>` | Every key@version sorted by key then version (new list each call) |
| `VersionedRegistry<T>.Versions` | `key` | `IReadOnlyList<int>` | Ascending versions; empty when unknown |
| `VersionedRegistry<T>.Get(keyAtVersion)` | string | `T` | Parses and looks up; `ArgumentException`/`KeyNotFoundException` |
| `VersionedRegistry<T>.Get(key, version)` | string, int | `T` | `KeyNotFoundException` listing known keys when unknown |
| `VersionedRegistry<T>.Latest` | `key` | `T` | Highest version; `KeyNotFoundException` when unknown |
| `BuiltInDefinitions` (static class) | - | - | Resource prefixes `Olympus.Simulation.Resources.phantoms.` and `...units.`; lazily built registries |
| `BuiltInDefinitions.Phantoms` / `Units` | - | `VersionedRegistry<...>` | Registries built from every embedded `*.json` in ordinal order (thread-safe `Lazy`) |
| `BuiltInDefinitions.ReadResource` | `logicalName` | string | Text of one embedded resource; `FileNotFoundException` when missing |
| `BuiltInDefinitions.ReadAll` (private) | `prefix` | `IEnumerable<string>` | Texts of all `.json` resources under the prefix, ordered by name |

## Olympus.Simulation/Phantoms/BuiltIns

| File | Lines |
|---|---|
| [AcrCt464.cs](#acrct464cs) | 215 |
| [CtdiPhantoms.cs](#ctdiphantomscs) | 105 |

### AcrCt464.cs

`Olympus.Simulation/Phantoms/BuiltIns/AcrCt464.cs` · 215 lines

Builds the ACR-style CT 464 synthetic phantom (`acr-ct-464@1`): a 200 mm Solid-Water cylinder made of four 40 mm modules along z (module 1 CT-number inserts, BBs and wire ramps; module 2 low-contrast rods; module 3 uniformity with two tungsten-carbide beads; module 4 bar patterns). The committed `Resources/phantoms/acr-ct-464.json` is this code's output (a test regenerates it). Geometry is expressed in the phantom frame (+y anterior, z from module 1 towards module 4); regions get priorities 0 (body), 10 (features), 20 (markers). The file also declares `AcrCt464Options`, the parameters the generator-parameters form may change. Used by `ParametricPhantoms`, `TruthRois`/`BarPatternMeasure`/`AcrCtMetrics` (region ids and module centres) and the built-in registry tests.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AcrCt464` (static class) | - | - | Constants and builders of the ACR-style phantom |
| Constants and lists | - | - | `Key` ("acr-ct-464"), `BodyRadiusMm` 100, `ModuleLengthMm` 40, `ModuleCentresZMm` [0, 40, 80, 120], `InsertOffsetMm` 44.3, `InsertDiameterMm` 25, `WaterInsertDiameterMm` 50, `BbDiameterMm` 1, `RodDiametersMm` [2..6], `LargeRodDiameterMm` 25, `RodsPerCluster` 4, `RodRingRadiusMm` 60 (source comment: a belief to check on real scans), `BeadDiameterMm` 0.28, `BeadSeparationMm` 100, `BarFrequenciesClockwiseFromTwelve` [12,10,9,8,7,6,5,4], `BarSquareMm` 15, `BarSquareTurnDeg` 45, `BarDepthMm` 38, `BarRingRadiusMm` 50 (source comment: assumed); private priorities and `ClockStepHours` 1.5 |
| `AcrCt464.Build()` | - | `PhantomDefinition` | The built-in: `Build(AcrCt464Options.Default)` |
| `AcrCt464.Build(options)` | `options` (`AcrCt464Options`) - generator parameters (non-null) | `PhantomDefinition` (schema `PhantomJson.CurrentSchemaVersion`, key `acr-ct-464`, version 1) | Assembles the four modules from `Module1..Module4`; throws `ArgumentNullException` for null options |
| `AcrCt464.Module1` (private) | `o` (`AcrCt464Options`) | `PhantomModule` | Body slab; four inserts (polyethylene 135 deg, bone 45, acrylic 225, air 315) on a ring of radius 44.3*sqrt(2); 50 mm "water" insert at 180 deg (the body's own material, kept as an ROI position); two 31-wire ramps at y = +-44.3 (the bottom one steps the other way in z); four surface BBs |
| `AcrCt464.Module2` (private) | `o` (`AcrCt464Options`) | `PhantomModule` | Low-contrast background slab; one 25 mm rod at 12 o'clock plus five 4-rod clusters at 1:30, 3:00, 4:30, 7:30, 10:30 with the diameters from `o.RodDiametersMm` (throws `ArgumentException` if the list is not 5 long); applies `o.RodDensityScale` to every rod unless it is exactly 1 |
| `AcrCt464.Module3` (private) | - | `PhantomModule` | Solid-Water body plus two tungsten-carbide beads on the lower-left/upper-right diagonal, 100 mm apart |
| `AcrCt464.Module4` (private) | `o` (`AcrCt464Options`) | `PhantomModule` | Solid-Water body, eight polystyrene squares with aluminium bars at 45 deg steps clockwise from 12 o'clock (bar depth 38 mm starting at the module's near face) and four surface BBs |
| `AcrCt464.Slab` (private) | `module` (string) - id prefix; `name` (string); `zMm` (double); `materialKey` (string) | `PhantomRegion` | A 200 mm diameter, 40 mm long cylinder at priority 0, id `module/name` |
| `AcrCt464.Ramp` (private) | `module`, `name` (string); `centre` (`Vec3`); `zStep` (double) | `IReadOnlyList<PhantomRegion>` | A `WireRampGenerator` with the assumed wire count, diameter, spacing, length and material at marker priority |
| `AcrCt464.SurfaceBbs` (private) | `module` (string); `zMm` (double) | `IReadOnlyList<PhantomRegion>` | Four 1 mm steel BBs at 12/3/6/9 o'clock, outer surface flush with the phantom surface (`bb-12`, `bb-3`, ...) |
| `AcrCt464Options` (sealed record) | - | - | Generator parameters of the built-in; `Default` gives `acr-ct-464@1` |
| `AcrCt464Options` State properties | - | - | `InsertDiameterMm`, `PolyethyleneInsertMaterialKey`, `BoneInsertMaterialKey`, `AcrylicInsertMaterialKey`, `AirInsertMaterialKey`, `RodDiametersMm` (5), `RodRingRadiusMm`, `RodDensityScale`, `BarFrequencies` (8, lp/cm), `BarRingRadiusMm`; all default to the built-in's values |

### CtdiPhantoms.cs

`Olympus.Simulation/Phantoms/BuiltIns/CtdiPhantoms.cs` · 105 lines

Builds the CTDI dosimetry phantoms: PMMA cylinders of 160 mm (head, `ctdi-16@1`) and 320 mm (body, `ctdi-32@1`) diameter, 150 mm long, each with five through-bored air holes (centre plus four peripheral holes 10 mm below the surface at 12/3/6/9 o'clock) standing for the pencil-chamber cavity. A test-only 450 mm long body phantom (`ctdi-32-long`) exists for the CTDI100-to-equilibrium check. The committed `ctdi-16.json`/`ctdi-32.json` are this code's output. Also used by `ParametricPhantoms` (any-size copy) and by the dose code (`Physics/Ct/Dose.cs`) for hole positions.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `CtdiPhantoms` (static class) | - | - | Keys, dimensions and builders of the CTDI phantoms |
| Constants and lists | - | - | `HeadKey`, `BodyKey`, `LongBodyKey`, `HeadDiameterMm` 160, `BodyDiameterMm` 320, `LengthMm` 150, `LongLengthMm` 450, `HoleDiameterMm` 12.7, `PeripheralDepthMm` 10, `ChamberLengthMm` 100, `HoleNames` ["centre","12","3","6","9"]; private `BodyPriority` 0 and `HolePriority` 10 |
| `CtdiPhantoms.BuildHead()` | - | `PhantomDefinition` | `ctdi-16@1` (160 mm, 150 mm long) |
| `CtdiPhantoms.BuildBody()` | - | `PhantomDefinition` | `ctdi-32@1` (320 mm, 150 mm long) |
| `CtdiPhantoms.BuildLongBody()` | - | `PhantomDefinition` | Test-only `ctdi-32-long@1` (320 mm, 450 mm long) |
| `CtdiPhantoms.HoleCentreMm` | `hole` (int) - index into `HoleNames`; `diameterMm` (double) - phantom diameter | `(double X, double Y)` - hole centre, mm | 0 -> (0,0); 1 -> (0,-d); 2 -> (d,0); 3 -> (0,d); 4 -> (-d,0) with d = diameter/2 - 10; throws `ArgumentOutOfRangeException` otherwise |
| `CtdiPhantoms.Build(key, name, diameterMm, lengthMm)` (private) | key/name (string); diameter, length (double) | `PhantomDefinition` | Same with the standard hole diameter |
| `CtdiPhantoms.Build(key, name, diameterMm, lengthMm, holeDiameterMm)` | as above plus `holeDiameterMm` (double) | `PhantomDefinition` | One module "CTDI phantom": region `body/pmma` (PMMA, priority 0) and five `hole/<name>` air cylinders (priority 10) through the full length at `HoleCentreMm`; invariant-culture description; version 1 |

## Olympus.Simulation/Phantoms/Generators

| File | Lines |
|---|---|
| [BarPatternGenerator.cs](#barpatterngeneratorcs) | 61 |
| [BeadGenerator.cs](#beadgeneratorcs) | 24 |
| [GeneratorCommon.cs](#generatorcommoncs) | 64 |
| [GeneratorParameters.cs](#generatorparameterscs) | 91 |
| [InsertRingGenerator.cs](#insertringgeneratorcs) | 28 |
| [LowContrastRodGenerator.cs](#lowcontrastrodgeneratorcs) | 43 |
| [ParametricPhantoms.cs](#parametricphantomscs) | 203 |
| [WireRampGenerator.cs](#wirerampgeneratorcs) | 52 |

### BarPatternGenerator.cs

`Olympus.Simulation/Phantoms/Generators/BarPatternGenerator.cs` · 61 lines

Test-pattern generator for ACR module-4 style bar patterns: one square per pattern on a ring (turned relative to the radial direction) holding aluminium bars of width = gap = 1/(2f) that fill the square. Ids `prefix/bars-<f>lpcm` for the square and `prefix/bars-<f>lpcm-bar-<i>` for each bar (one priority above the square). Used by `AcrCt464.Module4`; its static helpers are reused by `BarPatternMeasure`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BarPattern` (record) | `LinePairsPerCm` (double), `AngleDeg` (double, counter-clockwise from +x) | - | One pattern's frequency and position angle |
| `BarPatternGenerator` (sealed record, `ITestPatternGenerator`) | `ModulePrefix`, `ZStartMm`, `DepthMm`, `RingRadiusMm`, `SquareSizeMm`, `SquareTurnDeg`, `SquareMaterialKey`, `BarMaterialKey`, `Patterns`, `Priority` | - | Generator parameters |
| `BarPatternGenerator.BarWidthMm` | `linePairsPerCm` (double) | double - mm | Bar (and gap) width 10/(2f) |
| `BarPatternGenerator.BarsPerSquare` | `linePairsPerCm` (double); `squareSizeMm` (double) | int | Largest n with (2n-1) widths <= the edge (with 1e-9 slack) |
| `BarPatternGenerator.Generate` | - | `GeneratedRegions` | Validates depth and square size; per pattern: box square rotated by angle + turn at the ring position and n bar boxes centred in the square (offset (i-(n-1)/2)*2w along the turned x axis); throws `ArgumentOutOfRangeException` if a frequency is not positive or one bar does not fit; min feature = the smallest bar width |

### BeadGenerator.cs

`Olympus.Simulation/Phantoms/Generators/BeadGenerator.cs` · 24 lines

Test-pattern generator for spheres (BBs, beads) of one diameter and material at named centres. Ids `prefix/name-point`, e.g. `m1/bb-12`, `m3/bead-1`. Used by `AcrCt464`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BeadGenerator` (sealed record, `ITestPatternGenerator`) | `ModulePrefix`, `Name`, `DiameterMm`, `MaterialKey`, `Centres` (`NamedPoint` list), `Priority` | - | Generator parameters |
| `BeadGenerator.Generate` | - | `GeneratedRegions` | Checks the diameter is positive; one `SphereSpec` (radius = diameter/2, rounded) per centre, min feature = the diameter |

### GeneratorCommon.cs

`Olympus.Simulation/Phantoms/Generators/GeneratorCommon.cs` · 64 lines

Shared contracts and helpers of the test-pattern generators: the `ITestPatternGenerator` interface, its result record, named points and `GeneratorMath` (clock-angle, polar, rounding, id and region helpers).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `GeneratedRegions` (record) | `Regions` (list of `PhantomRegion`), `MinFeatureMm` (double) | - | Regions a generator made and the smallest feature among them |
| `ITestPatternGenerator` (interface) | - | - | One method `Generate()` |
| `NamedPoint` (record) | `Name` (string), `CentreMm` (`Vec3`) | - | A named point in the phantom frame |
| `GeneratorMath.MmDecimals` / constants | - | - | 6 decimals (1 nm) for generated lengths; 30 deg per clock hour; 90 deg for 12 o'clock |
| `GeneratorMath.ClockDeg` | `hours` (double) | double - degrees | 90 - 30*hours (12 -> 90, 3 -> 0, 6 -> -90, 9 -> -180), counter-clockwise from +x with +y up |
| `GeneratorMath.Polar` | `radiusMm`, `angleDeg`, `zMm` (double) | `Vec3` - rounded point | Cartesian point at radius/angle and height |
| `GeneratorMath.Round(double)` | `mm` (double) | double | Rounds to 6 decimals (banker's rounding; `+ 0.0` normalises -0) |
| `GeneratorMath.Round(Vec3)` | `v` (`Vec3`) | `Vec3` | Component-wise `Round` |
| `GeneratorMath.Id` | `modulePrefix`, `name` (string) | string - `prefix/name` | Builds a region id; throws `ArgumentException` if the prefix is blank or contains '/' |
| `GeneratorMath.Num` | `v` (double) | string | Invariant text with at most three decimals ("0.###"), used in ids |
| `GeneratorMath.Region` | `id`, `solid` (`SolidSpec`), `materialKey`, `priority` (int), `minFeatureMm` (double) | `PhantomRegion` | A region flagged `IsGenerated` with its rounded minimum feature size |
| `GeneratorMath.CheckPositive` | `value` (double), `name` (string) | void | Throws `ArgumentOutOfRangeException` unless the value is positive and finite |

### GeneratorParameters.cs

`Olympus.Simulation/Phantoms/Generators/GeneratorParameters.cs` · 91 lines

Describes one editable parameter of a built-in's test-pattern generators for the generator-parameters form (id, group, label, kind, unit, hint, range or count, invariant-text default) and validates and parses values as invariant text so a saved recipe reads the same on every computer. Used by `ParametricPhantoms`/`ParametricPhantom` and the form view model.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `GeneratorParameterKind` (enum) | - | - | `Number`, `NumberList`, `Material` |
| `GeneratorParameter` (sealed record) | `Id`, `Group`, `Label`, `Kind`, `Unit`, `Hint`, `Min`, `Max`, `Count` (+ init `Default`) | - | A typed parameter definition; `Default` is the built-in's value as invariant text |
| `GeneratorParameter.Number` | id, group, label, unit, hint, `min`, `max`, `value` (double) | `GeneratorParameter` | Number parameter with default `Format(value)` |
| `GeneratorParameter.List` | id, group, label, unit, hint, `min`, `max`, `values` (list of double) | `GeneratorParameter` | List parameter with `Count = values.Count` |
| `GeneratorParameter.Material` | id, group, label, hint, `materialKey` | `GeneratorParameter` | Material parameter with default key |
| `GeneratorParameter.Format(double)` | `value` (double) | string | Invariant "R" round-trip text |
| `GeneratorParameter.Format(list)` | `values` | string | "a, b, c" |
| `GeneratorParameter.Problem` | `text` (string?); `materials` (`PhantomMaterialLibrary`) | string? - sentence for the user, null when valid | Material: must exist in the library; Number: parses, finite, within [Min, Max]; list: parses, exactly `Count` entries, each in range and all different |
| `GeneratorParameter.ParseNumber` | `text` (string) | double | Invariant parse; `FormatException` when invalid |
| `GeneratorParameter.ParseList` | `text` (string) | `IReadOnlyList<double>` | Splits on ',' or ';'; `FormatException` when invalid or empty |
| `GeneratorParameter.Range` (private) | - | string | "min to max unit" for messages |
| `GeneratorParameter.TryNumber` (private) | `text`, `out value` | bool | Invariant `NumberStyles.Float`, finite only |
| `GeneratorParameter.TryList` (private) | `text`, `out values` | bool | Splits, trims, drops empties, parses each; false when blank or any part is not a number |

### InsertRingGenerator.cs

`Olympus.Simulation/Phantoms/Generators/InsertRingGenerator.cs` · 28 lines

Test-pattern generator for a ring of cylindrical inserts of one diameter and depth, each with its own material (ACR module-1 CT-number inserts). Ids `prefix/insert-<name>`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RingInsert` (record) | `Name`, `AngleDeg`, `MaterialKey` | - | One insert of the ring |
| `InsertRingGenerator` (sealed record, `ITestPatternGenerator`) | `ModulePrefix`, `CentreZMm`, `RingRadiusMm`, `DiameterMm`, `DepthMm`, `Inserts`, `Priority` | - | Generator parameters |
| `InsertRingGenerator.Generate` | - | `GeneratedRegions` | Validates diameter and depth; one circular cylinder per insert at `Polar(RingRadiusMm, angle, CentreZMm)`; min feature = the diameter |

### LowContrastRodGenerator.cs

`Olympus.Simulation/Phantoms/Generators/LowContrastRodGenerator.cs` · 43 lines

Test-pattern generator for low-contrast rod clusters on a ring: each cluster is an arc of rods whose gap equals the rod diameter. Ids `prefix/rod-2mm-1` ..., single rods `prefix/rod-25mm`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RodCluster` (record) | `DiameterMm`, `AngleDeg`, `RodCount` | - | One cluster |
| `LowContrastRodGenerator` (sealed record, `ITestPatternGenerator`) | `ModulePrefix`, `CentreZMm`, `LengthMm`, `RingRadiusMm`, `MaterialKey`, `Clusters`, `Priority` | - | Generator parameters; `GapPerDiameter` = 1 |
| `LowContrastRodGenerator.Generate` | - | `GeneratedRegions` | Per cluster: chord = 2 x diameter, step angle = 2 asin(chord / 2R); rods centred on the cluster angle, rod 1 first going clockwise; throws `ArgumentOutOfRangeException` for non-positive length, ring radius, diameter or a cluster with no rods; min feature = smallest diameter |

### ParametricPhantoms.cs

`Olympus.Simulation/Phantoms/Generators/ParametricPhantoms.cs` · 203 lines

Registry of the built-in synthetic phantoms that the generator-parameters form can copy (ACR-style, CTDI head, CTDI body, water cylinder), with typed parameters, defaults (rebuilding the built-in) and a build that returns a validated copy (key `<built-in key>-copy`, version 1, with a `PhantomGeneratorRecipe`). Ranges are deliberate: they keep every feature inside the body and ids unique.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ParametricPhantom` (sealed class) | internal ctor: `builtIn`, `parameters`, `build` (Func) | - | One copyable built-in: `BuiltIn`, `BasedOn` (key@version), `Parameters`, `Defaults` |
| `ParametricPhantom.Defaults` | - | `IReadOnlyDictionary<string,string>` | Parameter id -> default text (new dictionary per call) |
| `ParametricPhantom.Problems` | `values` (dictionary id -> text); `materials` | `IReadOnlyList<string>` | One sentence per invalid field in form order; empty when valid; a missing id yields its problem |
| `ParametricPhantom.Build` | `values`; `name` (string); `materials` | `PhantomDefinition` | Fills defaults and trims; throws `ArgumentException` (first problem, or blank name); builds via the delegate; description "Based on ... Changed: ..." naming changed parameters; attaches the recipe (sorted values); runs `Validate()` and `ValidateMaterials` (which can throw `InvalidDataException`/`KeyNotFoundException`) |
| `ParametricPhantom.SameValue` (private) | `p` (`GeneratorParameter`); `value` (string) | bool | Number/list compared numerically with the default, material by ordinal text |
| `ParametricPhantom.Shown` (private) | `p`, `value`, `materials` | string | Text for the description: material display name, or the formatted number/list with unit |
| `ParametricPhantoms` (static class) | - | - | The registry of parametric phantoms and range constants |
| `ParametricPhantoms.All` | - | `IReadOnlyList<ParametricPhantom>` | Lazily created list, registry key order |
| `ParametricPhantoms.For(string?)` | `keyOrKeyAtVersion` | `ParametricPhantom?` | Strips `@version` and finds the built-in key; null when blank/unknown |
| `ParametricPhantoms.For(PhantomDefinition)` | `phantom` | `ParametricPhantom?` | Uses the recipe's `BasedOn`, else the phantom's own key |
| `ParametricPhantoms.Create` (private) | - | `List<ParametricPhantom>` | ACR, CTDI head, CTDI body, water, each from the latest registry version |
| `ParametricPhantoms.Acr` (private) | `builtIn` | `ParametricPhantom` | Ten parameters (insert diameter, four insert materials, rod diameters, rod ring radius, rod density scale, bar frequencies, bar ring radius); build maps them into `AcrCt464Options` |
| `ParametricPhantoms.Ctdi` (private) | `builtIn`; `diameterMm` | `ParametricPhantom` | Diameter, length and hole diameter; build calls `CtdiPhantoms.Build` |
| `ParametricPhantoms.Water` (private) | `builtIn` | `ParametricPhantom` | Diameter, length and material of the water cylinder; build replaces the single region's solid and material |
| `ParametricPhantoms.Num` (private) | `text` | double | Invariant `double.Parse` of an already validated value |
| `CopyKeySuffix`, `WaterKey`, range constants | - | - | `CopyKeySuffix` "-copy"; `WaterKey` "water-200"; private ranges: insert 5-40 mm, rod 1-6 mm, rod ring 55-75 mm, rod scale 0.9-1.1, bar frequency 2-20 lp/cm, bar ring 30-70 mm, cylinder 50-500 mm, length 10-500 mm, hole 5-20 mm, CTDI minimum diameter 100 mm |

### WireRampGenerator.cs

`Olympus.Simulation/Phantoms/Generators/WireRampGenerator.cs` · 52 lines

Test-pattern generator for the ACR module-1 wire ramp: a row of thin wires along x, each lying along y, stepping a fixed z per wire so a slice shows (slice width / step) wires. Ids `prefix/<name>-wire-<n>`. Defaults for the quantities the ACR documents do not give are marked ASSUMED.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `WireRampGenerator` (sealed record, `ITestPatternGenerator`) | `ModulePrefix`, `Name`, `CentreMm` (`Vec3`), `WireCount`, `WireDiameterMm`, `InPlaneSpacingMm`, `WireLengthMm`, `ZStepMm`, `MaterialKey`, `Priority` | - | Generator parameters |
| Constants | - | - | `AcrZStepMm` 0.5, `AssumedWireDiameterMm` 0.25, `AssumedInPlaneSpacingMm` 1, `AssumedWireLengthMm` 4, `AssumedWireCount` 31, `AssumedWireMaterialKey` "aluminium-6061" |
| `WireRampGenerator.Generate` | - | `GeneratedRegions` | Checks diameter, length and count; wire i at centre + ((i-c)*spacing, 0, (i-c)*zStep) with c = (n-1)/2, a cylinder turned 90 deg about x so it lies along y; min feature = the wire diameter |

## Olympus.Simulation/Physics/Ct

| File | Lines |
|---|---|
| [AdmireStart.cs](#admirestartcs) | 69 |
| [AnalyticProjector.Basis.cs](#analyticprojectorbasiscs) | 119 |
| [AnalyticProjector.cs](#analyticprojectorcs) | 230 |
| [AnalyticProjector.Trace.cs](#analyticprojectortracecs) | 66 |
| [Blur.cs](#blurcs) | 36 |
| [BoneBhc.cs](#bonebhccs) | 269 |
| [Bowtie.cs](#bowtiecs) | 110 |
| [CtdiTable.cs](#ctditablecs) | 165 |
| [CtImageVolume.cs](#ctimagevolumecs) | 48 |
| [CtNumberReference.cs](#ctnumberreferencecs) | 61 |
| [Detector.cs](#detectorcs) | 185 |
| [DetectorQuanta.cs](#detectorquantacs) | 148 |
| [Dose.cs](#dosecs) | 284 |
| [EdgePreservingPrior.cs](#edgepreservingpriorcs) | 145 |
| [FanBeamGeometry.cs](#fanbeamgeometrycs) | 127 |
| [Fbp.cs](#fbpcs) | 40 |
| [FbpBackprojection.cs](#fbpbackprojectioncs) | 86 |
| [FbpFilter.cs](#fbpfiltercs) | 79 |
| [FbpKernel.cs](#fbpkernelcs) | 106 |
| [FbpRebinning.cs](#fbprebinningcs) | 276 |
| [Grid.cs](#gridcs) | 121 |
| [HuCalibration.cs](#hucalibrationcs) | 64 |
| [ImageForwardProjector.cs](#imageforwardprojectorcs) | 96 |
| [IrStrengthCalibration.Admire.cs](#irstrengthcalibrationadmirecs) | 169 |
| [IrStrengthCalibration.cs](#irstrengthcalibrationcs) | 167 |
| [IrStrengthCalibration.Solve.cs](#irstrengthcalibrationsolvecs) | 298 |
| [IrStrengthFit.cs](#irstrengthfitcs) | 137 |
| [IrStrengthTable.cs](#irstrengthtablecs) | 340 |
| [JosephResponse.cs](#josephresponsecs) | 127 |
| [KernelScatter.cs](#kernelscattercs) | 248 |
| [KernelScatter.Estimate.cs](#kernelscatterestimatecs) | 111 |
| [KernelScatter.Generate.cs](#kernelscattergeneratecs) | 281 |
| [KernelScatter.Length.cs](#kernelscatterlengthcs) | 56 |
| [Noise.cs](#noisecs) | 117 |
| [NoiseVarianceMap.cs](#noisevariancemapcs) | 438 |
| [OsSart.cs](#ossartcs) | 218 |
| [OsSartProjector.cs](#ossartprojectorcs) | 163 |
| [ProjectorSpectrum.cs](#projectorspectrumcs) | 179 |
| [RebinWeights.cs](#rebinweightscs) | 92 |
| [ScatterCorrection.cs](#scattercorrectioncs) | 103 |
| [SiemensStyleIr.Admire.cs](#siemensstyleiradmirecs) | 250 |
| [SiemensStyleIr.cs](#siemensstyleircs) | 293 |
| [SiemensStyleIr.Kernel.cs](#siemensstyleirkernelcs) | 96 |
| [SiemensStyleIr.Noise.cs](#siemensstyleirnoisecs) | 118 |
| [SiemensStyleIr.Operators.cs](#siemensstyleiroperatorscs) | 104 |
| [SiemensStyleIrNames.cs](#siemensstyleirnamescs) | 61 |
| [SpectralQuadrature.cs](#spectralquadraturecs) | 251 |
| [SubRayPattern.cs](#subraypatterncs) | 102 |
| [SupportGrid.cs](#supportgridcs) | 153 |
| [WaterBeamHardeningCorrection.cs](#waterbeamhardeningcorrectioncs) | 85 |
| [ZInvariantRows.cs](#zinvariantrowscs) | 100 |

### AdmireStart.cs

`Olympus.Simulation/Physics/Ct/AdmireStart.cs` · 69 lines

Internal helper of the ADMIRE-style iterative reconstruction. For a stack of sub-slice sinograms it builds one `IIrOperators` (Joseph projector based) per sub-slice and runs the beta-independent start of the profile: a seed per sub-slice followed by `rawLoops` raw-data loops, each loop forward-projecting the current image, low-pass splitting the residual and re-weighting its high-pass part by the count weights, then adding the filtered back-projection. The result is the "master" volume the image-domain loops keep their fidelity to. Used by `SiemensStyleIr.Admire` and `IrStrengthCalibration.Admire`; not thread-safe, and `Run` can be called repeatedly.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AdmireStart` (class) | - | - | Holds sinogram, weights, per-sub-slice operators and the low-pass gain curve. |
| `AdmireStart..ctor` | `data` (ParallelSinogram) - rows = sub-slices; `weights` (float[]) - per-ray count weights indexed like the sinogram; `grid` (ReconstructionGrid); `kernel` (KernelCalibration); `rawLoops` (int); `maxThreads` (int); `cancellationToken` | - | Builds the I-kernel via `SiemensStyleIr.IKernelFor`, one shared `ParallelJosephProjector`, an `EdgePreservingPrior(InPlane8)` that is only needed to construct the operators, one `JosephIrOperators` per row, and the per-frequency low-pass gain array (length = padded bin count, folded frequency k/(n*binSpacing)) from `SiemensStyleIr.AdmireLowPassGain` at the kernel's rho10. |
| `AdmireStart.LargestLoopTransfer` | - | double | The I-kernel's largest loop transfer on the pixel lattice (copied from the kernel in the constructor). |
| `AdmireStart.Run` | `loopDone` (Action) - called after the seed and after every raw loop; `cancellationToken` | double[][] - sub-slices x pixels | For each sub-slice: allocates the image, seeds it, then for each raw loop computes the residual, low-passes it, replaces it by low + weight*(residual-low), adds the filtered back-projection. Checks cancellation before each seed and loop; reuses two views*bins scratch buffers across sub-slices. |
| `AdmireStart.Master` | `x` (double[][]) - stack from `Run` | double[][] - deep copy | Clones each sub-slice image so image loops can modify one copy and keep the other as the fidelity master. |

### AnalyticProjector.Basis.cs

`Olympus.Simulation/Physics/Ct/AnalyticProjector.Basis.cs` · 119 lines

Partial of `AnalyticProjector` implementing the optional two-material basis lookup (`ProjectorOptions.UseBasisLookup`). Each used material's mu(E) is least-squares fitted as a*mu_water + b*mu_corticalBone weighted by the centre channel's detected spectrum hardened by 150 mm of water; for every channel a table of -ln of the polyenergetic transmission on a grid of water length A (-16..704 mm, step 8) and bone length B (-60..240 mm, step 4) is tabulated (91 x 76 floats per channel). Materials whose weighted relative residual exceeds 1 % (K-edge materials) or rays outside the table fall back to the exact per-energy sum.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AnalyticProjector.FitWaterMm`, `MaxFitResidual` (consts) | - | - | Water hardening (150 mm) of the fit weights and the residual limit (0.01) above which a material uses the exact sum. |
| `AnalyticProjector` table constants | - | - | `AMinMm`, `AMaxMm`, `AStepMm`, `BMinMm`, `BMaxMm`, `BStepMm` define the A/B table grid. |
| `AnalyticProjector.BasisTables` (private class) | - | - | Per-material fit coefficients `A`, `B`, `Exact`; world coefficients `WorldA`, `WorldB`; per-channel `Table` indexed `ia*nB+ib`; `NA`/`NB` computed (Math.Round) on every access. |
| `AnalyticProjector.BasisFit` | - | IReadOnlyList<(MaterialKey, Water, Bone, Exact)> | Reporting view of the fit per material key; empty when the basis was not built. |
| `AnalyticProjector.BuildBasis` | - | void; sets `_basis` | Takes the centre channel's energies/weights, fits every material and the world medium (local `Fit`: 2x2 weighted normal equations, returns a, b and weighted RMS relative residual), then in `Parallel.For` over channels tabulates -ln(sum_E w_E exp(-A mu_w - B mu_b)) as float. |
| `AnalyticProjector.BuildBasis.Fit` (local) | `mu` (double[]) - material mu(E) per mm at the centre channel energies | (A, B, Residual) | Solves the weighted least-squares fit and computes the weighted RMS relative residual (0 when the denominator is 0). |
| `AnalyticProjector.BasisTransmission` | `channel` (int); `coveredMm` (double) - total length covered by regions; `s` (Scratch) - per-material weighted lengths | double - transmission, or NaN | Forms A and B as the sum of coefficient x density-weighted length minus the world's coefficients x covered length; returns NaN if any crossed material is flagged Exact or the point lies outside the table; otherwise bilinear interpolation of the table and exp(-p). |

### AnalyticProjector.cs

`Olympus.Simulation/Physics/Ct/AnalyticProjector.cs` · 230 lines

The noise-free analytic CT projector. Declares `ProjectorOptions`, `MaterialChord` and the main part of `AnalyticProjector`. Each ray (focal sub-ray x detector sub-ray) is traced through the placed `CompiledPhantom` regions; the channel value is p = -ln(sum over sub-rays of w * sum_E w_E exp(-LI)) with the air-calibrated line integral (region mu minus displaced world mu). Views are processed in parallel fixed chunks, each value computed by one thread so the output is thread-count independent. Per-thread `Scratch` buffers are never shared.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ProjectorOptions` (record) | - | - | State: `DetectorSubRays`, `FocalSpotSubRays` (defaults from `SubRayPattern`), `MaxDegreeOfParallelism` (<=0 all cores), `ViewsPerChunk` (4), `UseBasisLookup`. |
| `MaterialChord` (record struct) | `MaterialKey`, `LengthMm`, `DensityWeightedLengthMm` | - | One material's chord share of a ray. |
| `AnalyticProjector` (class) | - | - | The projector. |
| `AnalyticProjector..ctor` | `phantom` (CompiledPhantom); `materials` (PhantomMaterialLibrary); `geometry` (FanBeamGeometry); `spectrum` (ProjectorSpectrum); `options` (ProjectorOptions?) | - | Validates arguments (spectrum channels must equal geometry channels, ViewsPerChunk >= 1); builds the sub-ray pattern and weights (focal weight / detector count); maps region materials to indices (local `IndexOf`) with density scales; resolves materials and the world material (label 0) and computes mu per mm per energy group in parallel; builds the basis tables when requested. |
| `AnalyticProjector..ctor.IndexOf` (local) | `key` (string) | int | Index of a material key in the list, appending it if new. |
| `AnalyticProjector.Geometry`, `Pattern` | - | FanBeamGeometry / SubRayPattern | Gantry geometry and sub-ray pattern in use. |
| `AnalyticProjector.Project(rowZMm, ct)` | `rowZMm` (IReadOnlyList<double>); `cancellationToken` | Sinogram | Overload without progress. |
| `AnalyticProjector.Project(rowZMm, progress, ct)` | `rowZMm`; `progress` (IProgress<double>?) - fraction of view chunks done; `cancellationToken` | Sinogram (rows x views x channels, float) | Throws for null/empty rows; precomputes the region subset per row z (`RegionsAtZ`); `Parallel.For` over view chunks creates a Scratch per chunk and fills every row/channel with `ProjectRay`; reports chunk progress; honours cancellation per view. |
| `AnalyticProjector.ProjectRay(view, channel, zMm)` | `view`, `channel` (int); `zMm` (double) | double - projection value | Public single-ray entry; range-checks view and channel (ArgumentOutOfRange), allocates its own Scratch. |
| `AnalyticProjector.MaterialChords` | `ray` (Ray); `lengthMm` (double) | IReadOnlyList<MaterialChord> | Per-material chord lengths after priority resolution, omitting materials with zero length (the world material is not listed). |
| `AnalyticProjector.RegionsAtZ` | `zMm` (double) | ProjectedRegion[] | Regions with non-empty bounds containing the plane z (winning order kept). |
| `AnalyticProjector.ProjectRay` (private) | `view`, `channel`, `zMm`, `regions`, `s` | double | Averages transmission in the intensity domain over focal x detector sub-rays (source via `Geometry.SourcePosition`, detector point via `DetectorPoint`, `RayBetween`), using the basis lookup when available and falling back to `Transmission` on NaN; returns -ln(intensity). |
| `AnalyticProjector.Transmission` | `w` (spans of channel weights); `group` (int); `coveredMm` (double); `s` (Scratch) | double | Exact sum over energies of w*exp(-(sum_m mu_m L_m,weighted - mu_world*covered)) over materials with positive weighted length. |
| `AnalyticProjector.Threads` | `o` (ProjectorOptions) | int | Max threads or processor count. |
| `AnalyticProjector.MuPerMm` | `m` (PhantomMaterial); `energies` (IReadOnlyList<double>) | double[] | Linear attenuation per mm at each energy via `MaterialMixing.LinearAttenuationPerCm`/10. |
| `AnalyticProjector.ProjectedRegion` (private record) | `Solid`, `Bounds`, `Material`, `DensityScale` | - | A region prepared for tracing. |
| `AnalyticProjector.Scratch` (private class) | `materials` (int) | - | Per-thread buffers: `Length`, `Weighted`, `Active` and five interval lists (`Hits`, `Clipped`, `Covered`, `Fresh`, `Merged`). |

### AnalyticProjector.Trace.cs

`Olympus.Simulation/Physics/Ct/AnalyticProjector.Trace.cs` · 66 lines

Partial of `AnalyticProjector`: ray tracing with priority resolution. For one ray segment each region (in winning order) contributes only the part of its intervals not already covered by higher-priority regions, accumulated per material.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AnalyticProjector.Trace` | `ray` (Ray); `lengthMm` (double); `regions` (ProjectedRegion[]) in priority order; `s` (Scratch) | double - total length covered (mm); fills `s.Length`, `s.Weighted` | Clears the scratch, for each region whose box is hit intersects its solid, clips intervals to [0,length], subtracts the already-covered set (`IntervalOps.Difference`), adds fresh length to the region's material (also density-weighted), then unions into the covered set and swaps buffers. |
| `AnalyticProjector.SegmentHitsBox` | `ray` (Ray); `lengthMm` (double); `box` (Box3) | bool | Slab test of the segment against the box; false for an empty box. |
| `AnalyticProjector.Slab` | `o`, `d` (double) - origin and direction on one axis; `min`, `max`; `lo`, `hi` (ref double) | bool | Narrows [lo,hi] by one axis slab; for d == 0 tests the origin lies within the slab. |

### Blur.cs

`Olympus.Simulation/Physics/Ct/Blur.cs` · 36 lines

Static helper describing the analytic presampling blur at the isocentre: box detector aperture and Gaussian focal spot. Used by tests and the MTF/calibration code.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Blur` (static class) | - | - | Presampling blur formulas. |
| `Blur.ApertureAtIsocentreMm` | `geometry` (FanBeamGeometry) | double - mm | SID x detector aperture angle. |
| `Blur.FocalSpotSigmaAtIsocentreMm` | `geometry` | double - mm | Focal-spot sigma (FWHM / 2.355) scaled by (SDD-SID)/SDD to the isocentre. |
| `Blur.PresamplingMtf` | `geometry`; `cyclesPerMm` (double) | double | \|sinc(a f)\| x exp(-2 pi^2 sigma^2 f^2); sinc(0) = 1. |

### BoneBhc.cs

`Olympus.Simulation/Physics/Ct/BoneBhc.cs` · 269 lines

Second-order (bone) beam-hardening correction in the Joseph and Spital two-pass manner. `BoneBeamHardeningCorrection` fits per channel, by normal equations, a 15-term polynomial in b = L_b/10 and x = p_w/5 for the difference between the ideal and the water-corrected projection over a grid of water and bone lengths. In use, pixels at or above 300 HU in the first-pass image get a bone-equivalent fraction, forward projection gives bone length per ray, and the projections are corrected before the second reconstruction. Also provides the variance fold for the iterative noise map.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BoneBeamHardeningCorrection` (class) | - | - | Per-channel coefficients plus constants `ThresholdHu` (300), `TypicalWaterPathMm` (200), `ProbeBoneMm` (10), fit range/step constants. |
| `BoneBeamHardeningCorrection..ctor` | `spectrum` (ProjectorSpectrum); `water` (WaterBeamHardeningCorrection); `bone` (PhantomMaterial); `boneReferenceMuPerMm` (double > 0); `world` (PhantomMaterial?, default air); `maxThreads` (int) | - | For each channel in parallel builds air-calibrated water and bone mu per mm, samples (p_w, L_b, ideal - p_w) on a water x bone grid, solves the least squares, records the worst relative fit error, and on the centre channel computes `FirstPassBoneMuPerMm` from a 200 mm path with 10 mm of bone. Throws if the reference mu is not positive. |
| `BoneBeamHardeningCorrection` properties | - | - | `BoneReferenceMuPerMm`, `FirstPassBoneMuPerMm` (private set), `MaxRelativeFitError`. |
| `BoneBeamHardeningCorrection.Correction` | `channel` (int); `pw` (double) - water-corrected value; `boneMm` (double) | double - delta | Polynomial correction; 0 when boneMm <= 0. |
| `BoneBeamHardeningCorrection.Apply(Sinogram, float[], ...)` | `waterCorrected` (Sinogram); `firstPassMu` (float[]) - 1/mm image; `grid`; `geometry`; `calibration` (HuCalibration); `cancellationToken` | Sinogram? | Computes bone lengths from the first pass and applies the correction; null when no pixel passes the threshold. |
| `BoneBeamHardeningCorrection.BoneLengths` | `firstPassMu`; `grid`; `geometry`; `rowsZMm`; `calibration`; `cancellationToken` | Sinogram? - bone length (mm) per ray | Builds the bone fraction image and forward-projects it with `ImageForwardProjector`; null if the fraction is all zero. |
| `BoneBeamHardeningCorrection.FoldVariance` | `variance`, `waterCorrectedMean`, `boneMm` (Sinogram) | Sinogram - cloned variance | Multiplies variance by (1 + dDelta/dp_w)^2 where bone length > 0; throws on layout mismatch. |
| `BoneBeamHardeningCorrection.CorrectionSlope` | `channel`; `pw`; `boneMm` | double | dDelta/dp_w, 0 without bone. |
| `BoneBeamHardeningCorrection.Apply(Sinogram, Sinogram, ct)` | `waterCorrected`; `boneMm`; `cancellationToken` | Sinogram - corrected clone | Parallel over (row,view); adds the correction wherever bone length > 0. |
| `BoneBeamHardeningCorrection.BoneFraction` | `firstPassMu` (float[]); `calibration` | float[] | f = (v - v_water)/(v_bone1 - v_water) for pixels at or above the 300 HU threshold, else 0; throws if first-pass bone value does not exceed water. |
| `BoneBeamHardeningCorrection.Polyenergetic` | `w`, `dw`, `db` (arrays); `lw`, `lb` (mm) | double | -ln sum w exp(-dw lw - db lb). |
| `BoneBeamHardeningCorrection.Basis` | `pw`, `lb`; `phi` (Span<double>) | void | Fills the 15 basis terms b^i x^j (i >= 1, (i-1)+j <= 4). |
| `BoneBeamHardeningCorrection.Evaluate` | `coef` (double[]); `pw`; `lb` | double | Dot product of coefficients with the basis. |
| `BoneBeamHardeningCorrection.Slope` | `coef`; `pw`; `lb` | double | Analytic derivative of the polynomial with respect to p_w. |
| `BoneBeamHardeningCorrection.LeastSquares` | `samples` (List<(Pw, Lb, Delta)>) | double[] | Normal equations solved by Gauss-Jordan elimination with partial pivoting. |
| `BoneBeamHardeningCorrection.Threads` | `maxThreads` (int) | int | Max or processor count. |

### Bowtie.cs

`Olympus.Simulation/Physics/Ct/Bowtie.cs` · 110 lines

Declares `BowtieProfile` (bowtie thickness versus fan angle) and `CtBeam` (the beam of a simulated CT unit at one kV). Used by the dose runs, projector spectra, CT-number reference and noise.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BowtieProfile` (class) | - | - | Thickness profile T(gamma) = min(T_c + k (L(0) - L(gamma)), T_max). |
| `BowtieProfile..ctor` | `spec` (BowtieFilter); `sourceToIsocentreMm` (double) | - | Looks up the filter material and sets k = mu_water/mu_filter at the equivalence energy. |
| `BowtieProfile` properties | - | - | `Spec`, `SourceToIsocentreMm`, `Material`, `WaterToFilterFactor`. |
| `BowtieProfile.WaterChordMm` | `gammaRad` (double) | double - mm | Chord of the compensated water cylinder at the fan angle; 0 if missed. |
| `BowtieProfile.ThicknessMm` | `gammaRad` | double - mm | Filter thickness at the fan angle, capped at `MaxThicknessMm`. |
| `CtBeam` (class) | - | - | Beam with a cache of channel spectra (`ConcurrentDictionary`). |
| `CtBeam.ForUnit` | `unit` (SimulatedUnitDefinition); `kv` (double); `bowtie` (string?) | CtBeam | Requires a CT unit and an integer anode angle (ArgumentException otherwise); builds the unfiltered tungsten spectrum scaled by tube output, filtered by aluminium and copper; creates the bowtie profile and fan-beam geometry. |
| `CtBeam` properties | - | - | `Kv`, `BeforeBowtie`, `Bowtie`, `Geometry`, `AtIsocentre` (= `AtFanAngle(0)`). |
| `CtBeam.AtFanAngle` | `gammaRad` | XraySpectrum | Pre-bowtie spectrum filtered by the bowtie thickness at that angle (not cached). |
| `CtBeam.ChannelSpectrum` | `channel` (int) | XraySpectrum (cached) | Range-checks and returns the cached spectrum at the channel's fan angle. |

### CtdiTable.cs

`Olympus.Simulation/Physics/Ct/CtdiTable.cs` · 165 lines

Cache of normalised CTDIw (mGy/mAs) per unit, kV, bowtie and CTDI phantom, produced by the Monte Carlo dose run so the UI can show a CTDIvol estimate immediately. Declares the table record, the cache interface with an in-memory and a JSON-file implementation, and the static `CtdiTables` that gets or computes a table. Cache files are `<sha256(key)>.ctdi.json` written through a `.tmp` file and `File.Move`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `NormalisedCtdiEntry` (record) | `Kv`, `Bowtie`, `Phantom`, `CtdiwMGyPerMas`, `CentreMGyPerMas`, `PeripheryMGyPerMas`, `FreeInAirMGyPerMas` | - | One table row. |
| `NormalisedCtdiTable` (record) | `Key`, `UnitKeyAtVersion`, `TotalCollimationMm`, `Entries` | - | The table. |
| `NormalisedCtdiTable.CtdiwMGyPerMas` | `kv`; `bowtie` (string); `phantom` | double | Rows for the bowtie and phantom sorted by kV; clamps outside the range, linearly interpolates between; KeyNotFoundException if none. |
| `NormalisedCtdiTable.Estimate` | `kv`, `bowtie`, `phantom`, `mAsPerRotation`, `pitch` | CtdiVolume | Normalised CTDIw x mAs / pitch via `Ctdi.Volume` (throws on pitch <= 0). |
| `NormalisedCtdiTable.KeyFor(unit, kvs, options)` | `unit`; `kvs`; `options` | string | Key for every bowtie and both phantoms. |
| `NormalisedCtdiTable.KeyFor(unit, kvs, options, bowties, phantoms)` | as above plus optional bowtie and phantom lists | string | Invariant-culture key from the unit content hash, kVs, bowties, phantoms, NT, batches x histories, air batches, voxel, spectrum bins, seed, scattering-factor payload hash and physics data version; ArgumentException if the unit is not CT. |
| `INormalisedCtdiCache` (interface) | - | - | `TryGet(key)`, `Put(table)`. |
| `MemoryNormalisedCtdiCache.TryGet` / `.Put` | `key` / `table` | table or null / void | Process-wide `ConcurrentDictionary` store. |
| `DirectoryNormalisedCtdiCache` (class) | `directory` (string) | - | JSON file cache. |
| `DirectoryNormalisedCtdiCache.TryGet` | `key` | NormalisedCtdiTable? | Reads the file for the key; returns null if missing, damaged (Json/IO/NotSupported exception) or when stored key differs. |
| `DirectoryNormalisedCtdiCache.Put` | `table` | void | Creates the directory, writes JSON to `<name>.tmp`, moves over the target (overwrite). |
| `DirectoryNormalisedCtdiCache.PathOf` | `key` | string | Directory + lowercase hex SHA-256 of the key + ".ctdi.json". |
| `CtdiTables` (static class) | - | - | `AlgorithmVersion` ("dose-1"), `BothPhantoms` (Head16, Body32). |
| `CtdiTables.GetOrCompute` (2 overloads) | `unit`, `kvs`, `cache`, optional `bowties`, `phantoms`, `options`, `progress`, `cancellationToken` | NormalisedCtdiTable | Computes the key, returns the cached table or runs `Compute` and stores it. |
| `CtdiTables.Compute` | `unit`, `kvs`, `bowties`, `phantoms`, `o`, `key`, `progress`, `ct` | NormalisedCtdiTable | Runs `CtdiDose.Measure` sequentially for each bowtie x phantom x kV, reporting count/total progress, and records CTDIw, centre, periphery mean and free-in-air per mAs. |

### CtImageVolume.cs

`Olympus.Simulation/Physics/Ct/CtImageVolume.cs` · 48 lines

Immutable record for a reconstructed axial CT volume in HU in the scanner frame, row-major per slice; the DICOM writer copies it directly.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `CtImageVolume` (record) | - | - | State properties (all required): `Columns`, `Rows`, `PixelSpacingMm`, `SliceThicknessMm`, `FirstPixelCentreMm`, `SliceCentresZMm`, `Hu`, `Method`, `Kernel`. |
| `CtImageVolume.FieldOfViewMm` | - | double | Columns x pixel spacing. |
| `CtImageVolume.SliceCount` | - | int | Count of slice centres. |
| `CtImageVolume.At` | `slice`, `row`, `column` (int) | float | HU at (slice*Rows+row)*Columns+column; no bounds check beyond the array's. |

### CtNumberReference.cs

`Olympus.Simulation/Physics/Ct/CtNumberReference.cs` · 61 lines

Declares the Phase 3 CT-number approximation used to fit phantom-material densities: the reference spectrum (generic unit `generic-ct-64@1`, body bowtie centre, hardened by 100 mm of water), effective mu under energy-integrating weights, HU relative to water, (the closed-form density fits, `CtNumberFit` and the `BoneMimicFit` record, only tests call: test support, `Tests/Olympus.Simulation.Tests/TestSupport/CtNumberFit.cs`, WP-61). Ignores scatter, beam-hardening correction and reconstruction. The spectrum per kV is cached in a static `ConcurrentDictionary`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `CtNumberReference` (static class) | - | - | Constants `HardeningWaterMm` (100), `UnitKeyAtVersion`, `BowtieName` ("body"), `HuScale` (1000). |
| `CtNumberReference.Spectrum` | `kv` (double) | XraySpectrum (cached) | The unit's central-ray spectrum at kV filtered by 100 mm water. |
| `CtNumberReference.EffectiveMuPerCm(massFractions, density, spectrum)` | `massFractions` (Z to w); `densityGPerCm3`; `spectrum` | double - 1/cm | Sum over bins with positive energy-integrating weight of w x mass attenuation, times density. |
| `CtNumberReference.EffectiveMuPerCm(material, spectrum)` | `material` (PhantomMaterial); `spectrum` | double - 1/cm | Overload using the material's composition and density. |
| `CtNumberReference.Hu(material, spectrum)` | `material`; `spectrum` | double - HU | 1000 (mu - mu_water)/mu_water. |
| `CtNumberReference.Hu(material, kv)` | `material`; `kv` | double - HU | Uses the cached reference spectrum. |

### Detector.cs

`Olympus.Simulation/Physics/Ct/Detector.cs` · 185 lines

The energy-integrating scintillator detector model (GOS-like) with K-fluorescence escape, giving per-photon absorption efficiency and first and second energy-deposition moments, plus the exponential integrals E1 and E2 it needs. Parameters are mostly marked in comments as believed or assumed values.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DetectorPhotonResponse` (record struct) | `EnergyKeV`, `AbsorptionEfficiency`, `FirstMomentKeV`, `SecondMomentKeV2`, `KEscapeProbability` | - | Response of one photon energy. |
| `DetectorPhotonResponse.SwankFactor` | - | double | M1^2/(A_Q M2); 1 if nothing absorbed. |
| `EnergyIntegratingDetector` (record) | - | - | Scintillator definition: `Name`, `MassFractions`, `DensityGPerCm3`, `ThicknessMm` (required) and `FluorescentZ`, `KFluorescenceKeV`, `KFluorescenceYield`, `OpticalSwankFactor`, `ElectronicNoiseSigmaCounts` plus constants. |
| `EnergyIntegratingDetector.GenericGos` | - | EnergyIntegratingDetector | Static Gd2O2S detector, 1.4 mm, 7.34 g/cm3. |
| `EnergyIntegratingDetector.Description` | - | string | Invariant text of all parameters for cache keys. |
| `EnergyIntegratingDetector.Response` | `keV` (double > 0) | DetectorPhotonResponse | A_Q = 1 - exp(-mu t); above the K edge computes the K-shell share via the XCOM edge jump, the mean escape probability (`MeanEscape`) and then M1 = A_Q(E - p E_K), M2 = A_Q((1-p)E^2 + p(E-E_K)^2)/optical Swank. Throws for non-positive energy. |
| `EnergyIntegratingDetector.KEdgeKeV` | `tables` (CrossSectionTables) | double | K edge energy of the fluorescent element, +infinity if absent. |
| `EnergyIntegratingDetector.MeanEscape` | `mu`, `muK`, `t`, `aq` | double | 400-step midpoint integral of the depth-averaged escape probability using E2. |
| `ExponentialIntegral.E1` | `x` (double > 0) | double | Series for x <= 1, modified-Lentz continued fraction above; ArgumentOutOfRange for x <= 0. |
| `ExponentialIntegral.E2` | `x` | double | e^-x - x E1(x); 1 for x <= 0. |

### DetectorQuanta.cs

`Olympus.Simulation/Physics/Ct/DetectorQuanta.cs` · 148 lines

Photon fluence and noise-equivalent quanta per detector channel for `QuantumNoise`. `DetectorQuanta` stores per channel a table (every 4 mm of water to 600 mm) of line integral p and ln of noise-equivalent quanta per incident photon, plus the incident photons per channel per view per mAs per mm of slice; `TubeOutput` converts spectra to air kerma.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DetectorQuanta` (class) | - | - | Constants `MaxWaterMm` (600), `StepMm` (4), `SpectrumDistanceMm` (1000). |
| `DetectorQuanta..ctor` (internal) | `p`, `lnQ` (double[][]); `incident` (double[]) | - | Validates one table of >= 2 steps per channel, stores them (used when read back from a stage file). |
| `DetectorQuanta` internal accessors | - | - | `LineIntegralTable`, `LnQuantaTable`, `IncidentTable` (stage file I/O), `SizeBytes` (approximate memory). |
| `DetectorQuanta.Channels` | - | int | Channel count. |
| `DetectorQuanta.Build` | `beam` (CtBeam); `geometry`; `detector`; `grid` (AntiScatterGrid?); `maxThreads` | DetectorQuanta | Computes M1, M2 (with grid primary transmission) and water-minus-air mu per energy once, then in parallel per channel the incident photons and the p and ln q tables for 0..600 mm of water. |
| `DetectorQuanta.DetectedSpectrum` | `beam`; `detector`; `grid` | ProjectorSpectrum | Projector weights phi x T_g x M1 via `ProjectorSpectrum.Detected`. |
| `DetectorQuanta.IncidentPhotonsPerMasPerMm` | `channel` | double | Incident photons per view per mAs per mm of slice. |
| `DetectorQuanta.QuantaPerIncidentPhoton` | `channel`; `p` | double | exp of the interpolated ln q. |
| `DetectorQuanta.LnQ` | `channel`; `p` | double | Binary search + linear interpolation of ln q in p; linear extrapolation outside. |

Moved to test support (WP-61), unchanged: `TubeOutput` (air kerma per mAs at 1 m; only tests call it) is in `Tests/Olympus.Simulation.Tests/TestSupport/TubeOutput.cs`.

### Dose.cs

`Olympus.Simulation/Physics/Ct/Dose.cs` · 284 lines

CTDI quantities and the Monte Carlo CTDI run. Declares `CtdiPhantomSize`, `CtdiVolume`, the `Ctdi` formulas (AAPM 96/ICRU 87), `CtdiDoseOptions`, result records and `CtdiDose`, which transports the unit's beam through the PMMA CTDI phantom (or free air) and tallies air kerma in the holes.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `CtdiPhantomSize` (enum) | - | - | `Head16`, `Body32`. |
| `CtdiVolume` (record) | `ValueMGy`, `Phantom` | - | A CTDIvol with its phantom. |
| `CtdiVolume.Label` / `.PhantomDiameterMm` | - | string / double | "CTDIvol,16"/"CTDIvol,32"; phantom diameter. |
| `Ctdi` (static class) | - | - | Constants `CentreWeight` (1/3), `PeripheryWeight` (2/3). |
| `Ctdi.Label` | `phantom` | string | Label text. |
| `Ctdi.Weighted(centre, peripheryMean)` | doubles | double | CTDIw. |
| `Ctdi.Weighted(centre, periphery)` | `centre`; `periphery` (IReadOnlyList<double>) | double | Averages the list (ArgumentException if empty) and weights. |
| `Ctdi.Volume` | `ctdiw`; `pitch` | double | CTDIw/pitch; throws for pitch <= 0. |
| `Ctdi.AxialPitch` | `totalCollimationMm`; `tableIncrementMm` | double | NT/increment; throws if either is not positive. |
| `Ctdi.Dlp` | `ctdiVolMGy`; `scanLengthMm` | double - mGy cm | CTDIvol x length / 10. |
| `Ctdi.AxialScanLengthMm` | `rotations` (int); `tableIncrementMm` | double | rotations x increment. |
| `CtdiDoseOptions` (record) | - | - | State: `Batches` (512), `AirBatches` (64), `Seed` (1), `VoxelMm` (1.5), `TotalCollimationMm` (null = unit), `SpectrumBins` (48), `Transport` (DoseSimulationOptions). |
| `DoseValue` (record struct) | `MGyPerMas`, `StandardErrorMGyPerMas` | - | Value and Monte Carlo standard error. |
| `DoseValue.RelativeError` | - | double | SE/value, 0 when the value is 0. |
| `CtdiMeasurement` (record) | `UnitKeyAtVersion`, `Kv`, `Bowtie`, `Phantom`, `TotalCollimationMm`, `Centre`, `Periphery`, `FreeInAir`, `Histories` | - | Simulated measurement per mAs. |
| `CtdiMeasurement.PeripheryMeanMGyPerMas` / `.CtdiwMGyPerMas` / `.PeripheryToCentre` | - | double | Mean periphery; CTDIw; periphery/centre ratio. |
| `CtdiMeasurement.Volume` | `mAsPerRotation`; `pitch` | CtdiVolume | CTDIvol for a technique. |
| `CtdiProfile` (record) | `TotalCollimationMm`, `BinMm`, `BinCentresZMm`, `KermaMGyPerMas`, `StandardErrorMGyPerMas` | - | Axial kerma profile per hole. |
| `CtdiProfile.Integral` | `hole` (int); `halfLengthMm` | double | Sum of kerma x bin over bins whose centre is within the half length, divided by NT. |
| `CtdiDose` (static class) | - | - | Constants `Cm2PerSrAt100Cm`, `MGyPerKeVPerGram`, `ProfileBinMm`, private fan margin and stream groups. |
| `CtdiDose.Source` | `beam`; `totalCollimationMm`; `objectRadiusMm` (double?); `spectrumBins` | (ScatterSource, double photons/sr/mAs) | Half-fan from the detector (optionally clipped to the object radius + 5 mm), spectrum by fan angle, the reference (brightest bin) fluence scale, and the `ScatterSource` for view 0. |
| `CtdiDose.HoleCavities` | `diameterMm`; `halfLengthMm`; `bins` | AirCavity[] | One air cavity per CTDI hole. |
| `CtdiDose.Phantom` | `size` | PhantomDefinition | Built-in head or body CTDI phantom at version 1. |
| `CtdiDose.Measure` | `unit`, `kv`, `bowtie`, `phantom`, `options`, `progress`, `cancellationToken` | CtdiMeasurement | Compiles the phantom to a transport grid, runs the phantom dose simulation (progress scaled by batch share), then the free-in-air run, converts tallies to mGy/mAs per CTDI100. |
| `CtdiDose.Measure.Value` (local) | `h` (int) | DoseValue | Converts hole h's mean kerma and SE to CTDI100 units. |
| `CtdiDose.FreeInAir` | `beam`; `totalCollimationMm`; `o`; `cancellationToken` | DoseValue | Vacuum transport grid with one air cavity, no phantom. |
| `CtdiDose.Profile` | `unit`, `kv`, `bowtie`, `phantom`, `diameterMm`, `lengthMm`, `options`, `cancellationToken` | CtdiProfile | Kerma profile in 10 mm bins along each hole. |
| `CtdiDose.TotalCollimationMm` | `unit` | double - mm | Detector rows x row width at isocentre; ArgumentException for non-CT units. |

### EdgePreservingPrior.cs

`Olympus.Simulation/Physics/Ct/EdgePreservingPrior.cs` · 145 lines

The noise-normalised edge-preserving (Huber) prior of the iterative engine: R(x) = sum_i sum_j w_ij psi((x_i - x_j)/sigma_ij) with sigma_ij from the per-voxel variance map, neighbours weighted 1/distance. Provides the value and the un-preconditioned gradient. Volumes are slice/row/column ordered; each voxel's gradient is summed by one thread in fixed neighbour order so results are thread-count independent. Used by `JosephIrOperators`, `OsSart` and `SiemensStyleIr`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PriorNeighbourhood` (enum) | - | - | `InPlane8` (8 in-plane neighbours, slices independent), `Volume26` (3x3x3 block). |
| `PriorNeighbour` (record struct) | `Dx`, `Dy`, `Dz` (int); `Weight` (double) | - | Neighbour offset and 1/distance weight. |
| `EdgePreservingPrior` (class) | - | - | Constant `DefaultHuberDelta` (1.5); properties `Neighbourhood`, `HuberDelta`, `Neighbours`, `WeightSum` (sum of weights of an interior voxel). |
| `EdgePreservingPrior..ctor` | `neighbourhood`; `huberDelta` (double > 0, finite) | - | Validates delta, enumerates the offsets (dz range 0 or +/-1, excluding the centre) with weights 1/sqrt(dx^2+dy^2+dz^2) and their sum. ArgumentOutOfRange for an unknown neighbourhood. |
| `EdgePreservingPrior.Huber` | `t`, `delta` | double | t^2/2 for \|t\| <= delta, else delta\|t\| - delta^2/2. |
| `EdgePreservingPrior.HuberDerivative` | `t`, `delta` | double | Clamped derivative (t within +/-delta, else +/-delta). |
| `EdgePreservingPrior.Value` | `image`, `variance` (float[]); `columns`, `rows`, `slices`; `maxThreads`; `cancellationToken` | double - R(x) | Validates, then per (slice,row) line in parallel sums weight x Huber over in-volume neighbours with pair sigma; partial sums are added in line order. |
| `EdgePreservingPrior.Gradient` | `image`, `variance`; `columns`, `rows`, `slices`; `gradient` (double[]) - output; `maxThreads`; `cancellationToken` | void | Writes 2 x sum_j w psi'(t)/sigma for each voxel (ArgumentException if the length differs). |
| `EdgePreservingPrior.PairSigma` | `varianceI`, `varianceJ` (float) | double | sqrt((vI + vJ)/2), symmetric bit for bit. |
| `EdgePreservingPrior.Inside` | `x`, `y`, `z`, `columns`, `rows`, `slices` | bool | Unsigned-compare bounds test. |
| `EdgePreservingPrior.Validate` | `image`, `variance`, `columns`, `rows`, `slices` | void | Throws on null, non-positive dimensions, size mismatch, or any variance that is not positive and finite (scans every voxel on every call). |

### FanBeamGeometry.cs

`Olympus.Simulation/Physics/Ct/FanBeamGeometry.cs` · 127 lines

Third-generation fan-beam geometry in the scanner frame (source on a circle about z, detector arc centred on the nominal focal spot, optional quarter-detector offset, per-row planar fans). Immutable; shared by projector, rebinning and dose code.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FanBeamGeometry` (class) | - | - | Geometry with const `QuarterOffsetChannels` (0.25). |
| `FanBeamGeometry..ctor` | `sourceToIsocentreMm`, `sourceToDetectorMm`, `channels`, `channelPitchRad`, `quarterDetectorOffset`, `viewsPerRotation`, `focalSpotFwhmMm`, `detectorApertureMm` (double?) | - | Validates (SDD > SID > 0, channels and views >= 1, pitch > 0, focal spot >= 0, aperture positive and finite when given) and stores values; aperture angle = aperture/SID. |
| `FanBeamGeometry.FromUnit` | `unit` (SimulatedUnitDefinition) | FanBeamGeometry | Builds from the CT unit (pitch = fan angle/channels); ArgumentException for non-CT unit. |
| `FanBeamGeometry.With` | `channels`; `viewsPerRotation` | FanBeamGeometry | Copy with another channel and view count, all else (incl. aperture) kept. |
| `FanBeamGeometry` state properties | - | - | `SourceToIsocentreMm`, `SourceToDetectorMm`, `Channels`, `ChannelPitchRad`, `DetectorApertureMm` (null = pitch), `QuarterDetectorOffset`, `ViewsPerRotation`, `FocalSpotFwhmMm`. |
| `FanBeamGeometry.DetectorApertureRad` | - | double | Aperture angle, or the pitch when none given. |
| `FanBeamGeometry.ChannelAngleRad` | `channel` (int) | double | (c - (N-1)/2 + quarter offset) x pitch. |
| `FanBeamGeometry.ViewAngleRad` | `view` | double | 2 pi view/views. |
| `FanBeamGeometry.SourcePosition` | `view`; `zMm`; `tangentialOffsetMm` (default 0) | Vec3 | Focal spot at SID along u, shifted along v. |
| `FanBeamGeometry.DetectorPoint` | `view`; `gammaRad`; `zMm` | Vec3 | Point at SDD from the source along -cos g u + sin g v, added to the source position at SID. |
| `FanBeamGeometry.NominalRay` | `view`, `channel`, `zMm` | (Ray, double length) | Ray from the nominal focal spot to the channel's detector point. |
| `FanBeamGeometry.RayBetween` | `from`, `to` (Vec3) | (Ray, double length) | Unit-direction ray and its length (no check for zero length). |

### Fbp.cs

`Olympus.Simulation/Physics/Ct/Fbp.cs` · 40 lines

Static entry point of filtered backprojection: fan-to-parallel rebinning, ramp filtering with the kernel's window, then a backprojector (default pixel-driven). Also declares `ScaledProgress`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Fbp` (static class) | - | - | Constants `DefaultFieldOfViewMm` (250), private stage shares (rebin 0.1, filter 0.2). |
| `Fbp.ReconstructMu` | `fan` (Sinogram); `geometry`; `kernel` (IKernelWindow); `grid`; `backprojector` (IBackprojector?); `maxThreads`; `progress`; `cancellationToken` | float[] - mu (1/mm) per slice, row, column | Rebins, filters, reports progress at 0.1 and 0.3, then backprojects (the supplied backprojector or `PixelDrivenBackprojection`) with progress scaled to the last 70 %. |
| `ScaledProgress` (class) | `outer` (IProgress<double>); `offset`; `span` | - | Progress adapter. |
| `ScaledProgress.Report` | `value` (double) | void | Reports offset + span x clamp(value, 0, 1) to the outer progress synchronously. |

### FbpBackprojection.cs

`Olympus.Simulation/Physics/Ct/FbpBackprojection.cs` · 86 lines

Declares `ReconstructionGrid` (the axial pixel grid) and `PixelDrivenBackprojection` (backprojection of filtered half-turn parallel projections with linear interpolation).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReconstructionGrid` (record) | `Matrix` (int), `PixelSpacingMm`, `CentreXMm` (0), `CentreYMm` (0) | - | Square grid centred on a point; columns along +x, rows along +y. |
| `ReconstructionGrid.ForFieldOfView` | `matrix`; `fieldOfViewMm` | ReconstructionGrid | Grid with spacing FOV/matrix at the isocentre. |
| `ReconstructionGrid.X` / `.Y` | `column` / `row` (int) | double - mm | Scanner-frame centre coordinate of the column or row. |
| `ReconstructionGrid.FieldOfViewMm` | - | double | Matrix x spacing. |
| `PixelDrivenBackprojection.Backproject` | `filtered` (ParallelSinogram); `grid`; `maxThreads`; `progress`; `cancellationToken` | float[] - slices x m x m | Precomputes per-view bin-coordinate tables (u0, du per column and per row), then in parallel chunks of 8 rows accumulates the linearly interpolated filtered value over all views (zero outside the measured range) and scales by pi/views. Result is thread-count independent. |

### FbpFilter.cs

`Olympus.Simulation/Physics/Ct/FbpFilter.cs` · 79 lines

`RampFilter`: FFT ramp filtering of parallel projections. The Ram-Lak kernel is sampled in the spatial domain (h[0] = 1/(4 ds^2), h[odd n] = -1/(pi^2 n^2 ds^2)), placed circularly in a power-of-two buffer of at least twice the row length, transformed and multiplied by the kernel window.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RampFilter` (static class) | - | - | Constant `PaddingFactor` (2). |
| `RampFilter.PaddedLength` | `bins` (int) | int | Smallest power of two >= 2 x bins. |
| `RampFilter.Response` | `bins`; `binSpacingMm`; `kernel` (IKernelWindow) | double[] - length PaddedLength | FFT of the spatial ramp times ds times the window gain at each folded frequency (Nyquist = 0.5/ds). |
| `RampFilter.Apply` | `projections` (ParallelSinogram); `kernel`; `maxThreads`; `cancellationToken` | ParallelSinogram - new, 1/mm | For every (row, view) in parallel (thread-local FFT buffers): zero-pad, forward FFT, multiply by the response, inverse FFT, copy the first `bins` samples. |

### FbpKernel.cs

`Olympus.Simulation/Physics/Ct/FbpKernel.cs` · 106 lines

The generic reconstruction kernels: `ApodisationWindow` enum and the `FbpKernel` record (a ramp filter times a window, implementing `IReconKernel` and `IKernelWindow`). The generalised-Gaussian window is defined in physical frequency (lp/cm); `Standard` is calibrated to a Br38f MTF (f1/2 = 3.642 lp/cm, shape 2.322) and `Bone` is the sharp kernel. Generic kernels are the same for all units.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ApodisationWindow` (enum) | - | - | `RamLak`, `Hann`, `SheppLogan`, `GeneralisedGaussian`. |
| `FbpKernel` (record) | `Name`, `Window`, `HalfAmplitudeLpPerCm` (0), `Shape` (0) | - | Kernel definition; constants for the Standard/Bone parameters and `MmPerCm`. |
| `FbpKernel.All` | - | IReadOnlyList<FbpKernel> | Standard, Bone, Hann, SheppLogan, RamLak (a new list on each access). |
| `FbpKernel.KeyText` | - | string | Invariant "Name:Window:f1/2:a" cache-key text. |
| `FbpKernel.RamLak`, `Hann`, `SheppLogan`, `Standard`, `Bone` | - | FbpKernel | Static built-in kernel instances. |
| `FbpKernel.ByName` | `name` | FbpKernel | Case-insensitive lookup; ArgumentException when unknown. |
| `FbpKernel.TryByName` | `name` (string?) | FbpKernel? | Trimmed, case-insensitive lookup in `All`; null if not found. |
| `FbpKernel.WindowGain` | `cyclesPerMm`; `nyquistCyclesPerMm` | double | RamLak 1; Hann 0.5(1+cos(pi u)) and 0 at or beyond Nyquist; Shepp-Logan sinc; generalised Gaussian exp(-ln2 (f/f1/2)^a) (InvalidOperationException if f1/2 or shape not positive, or window unknown). |

### FbpRebinning.cs

`Olympus.Simulation/Physics/Ct/FbpRebinning.cs` · 276 lines

Fan-to-parallel rebinning for filtered back-projection. Declares `ParallelSinogram` (a half-turn parallel-beam sinogram, flat `float[]` indexed `(row · Views + view) · Bins + bin`), the static `FanToParallelRebinning` (builds the rebinning weights and applies them) and `FanToParallelTaps` (the weights for one geometry). A fan ray at view angle β and fan angle γ is the parallel line θ = β − γ + π/2, s = SID·sin γ; the complementary ray half a turn later measures the same line, so with a quarter-detector offset direct and complementary samples interleave on a grid of half the channel pitch and the bin spacing halves. Pure and thread-safe: the taps depend only on the geometry and are computed once per bin; `Rebin` parallelises over (row, view). Used by the FBP reconstructor and by the noise and blur models that must read the same taps.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ParallelSinogram` (sealed class) | ctor: `rowZMm` (IReadOnlyList<double>) - isocentre z of each row, mm; `views` (int) - views over the half turn; `bins` (int) - bins per view; `binSpacingMm` (double) - Δs, mm; `firstAngleRad` (double) - θ of view 0 | - | Allocates an all-zero sinogram. Throws `ArgumentNullException` for null rows, `ArgumentException` for no rows, `views < 1` or `bins < 2`, `ArgumentOutOfRangeException` for a non-positive spacing. Copies `rowZMm`. |
| `ParallelSinogram` state properties | - | `RowZMm`, `Views`, `Bins`, `BinSpacingMm`, `FirstAngleRad`, `Values` (float[]) | The layout and the values. |
| `ParallelSinogram.FirstBinMm` | - | double - s of bin 0, mm | `-(Bins - 1) / 2 · BinSpacingMm` (bins are centred on the isocentre). |
| `ParallelSinogram.AngleRad` | `view` (int) | double - θ of that view, radians | `FirstAngleRad + π · view / Views`. |
| `ParallelSinogram.Index` | `row`, `view`, `bin` (int) | long - flat index into `Values` | `((long)row · Views + view) · Bins + bin`; no bounds check. |
| `ParallelSinogram` indexer `[row, view, bin]` | `row`, `view`, `bin` (int) | float - the value there | Read-only. |
| `ParallelSinogram.EmptyLike` | - | `ParallelSinogram` | A new all-zero sinogram with the same rows, views, bins, spacing and first angle. |
| `ParallelSinogram.Rows` | `first` (int) - first row; `count` (int) - number of rows | `ParallelSinogram` - a copy of those rows with their z kept | Throws `ArgumentOutOfRangeException` when the range is outside the sinogram; block-copies `count · Views · Bins` values. |
| `FanToParallelRebinning` (static class) | - | - | Builds and applies the rebinning weights. `CoincidentFraction` = 1e-6 of the channel pitch decides when a direct and a complementary sample are the same line. |
| `FanToParallelRebinning.Tap` (private record struct) | `Channel` (int), `ViewAddend` (double, in fan views), `Weight` (double) | - | One contribution to a target bin. |
| `FanToParallelRebinning.Sample` (private record) | `GammaRad` (double), `Taps` (List<Tap>) | - | One merged sample in γ and the fan rays it is read from. |
| `FanToParallelRebinning.Taps` | `geometry` (`FanBeamGeometry`) - channels, pitch, offset, views, SID | `FanToParallelTaps` - the weights | Merges the samples (`MergedSamples`); the grid is interleaved when there are more merged samples than channels, giving Δs = SID·Δγ/2, else SID·Δγ. Bins = 2·floor(SID·sin(γ_edge)/Δs) + 1, with γ_edge the smaller outermost merged angle. For each bin, γ_i = asin(s_i/SID) is placed by binary search between two neighbouring merged samples and their taps are added with weights (1 − f) and f. Records the centre bin's fraction as `CentreFraction`. Throws `ArgumentNullException` for a null geometry. |
| `FanToParallelRebinning.Rebin` | `fan` (`Sinogram`) - the fan-beam data; `geometry` (`FanBeamGeometry`) - what it was acquired with; `maxThreads` (int, 0 = all cores); `cancellationToken` | `ParallelSinogram` - half-turn parallel data starting at θ = π/2 | Throws `ArgumentException` when the sinogram's channels or views differ from the geometry. Calls `Taps(geometry)` (rebuilt on every call, not cached), then `Parallel.For` over row × parallel view: each bin is the weighted sum of its taps, each tap read from its own channel with linear interpolation in β between the two nearest fan views (wrapping over the turn). |
| `FanToParallelRebinning.MergedSamples` (private) | `geometry` (`FanBeamGeometry`); `dBeta` (double) - fan view step, radians | `List<Sample>` sorted by γ | For every channel adds the direct sample (γ_c, read at view addend γ_c/Δβ) and the complementary sample (−γ_c, read at (π + γ_c)/Δβ); sorts by γ; samples closer than the tolerance are merged and their weights set to 1/count (the no-offset case averages both). |
| `FanToParallelRebinning.Mod` (private) | `a`, `n` (int) | int in [0, n) | Positive modulo for view wrap-around. |
| `FanToParallelTaps` (sealed class) | internal ctor: `bins`, `binSpacingMm`, `fanViews`, `channels`, `start` (int[]), `channel` (int[]), `viewAddend` (double[]), `weight` (double[]) | - | Holds the weights; computes `ParallelViews` (N/2 for an even fan view count N, else N) and `ViewStep` (fan views per parallel view: 1 or ½). `FirstAngleRad` const = π/2. |
| `FanToParallelTaps` state properties | - | `Bins`, `BinSpacingMm`, `FanViews`, `Channels`, `ParallelViews`, `ViewStep`; read-only views `TapStart`, `TapChannel`, `TapViewAddend`, `TapWeight`; internal arrays `Start`, `Channel`, `ViewAddend`, `Weight` | Bin i's taps are `TapStart[i]` up to `TapStart[i + 1]`; a bin's weights sum to 1. |
| `FanToParallelTaps.FirstBinMm` | - | double - s of bin 0, mm | `-(Bins - 1) / 2 · BinSpacingMm`. |
| `FanToParallelTaps.CentreFraction` | - (internal init) | double - interpolation fraction in γ of the centre bin | ½ with a quarter-detector offset; ½ or 0 without one. Tells a noise or blur model that rebinning near the isocentre is a fixed two-point average. |

### Grid.cs

`Olympus.Simulation/Physics/Ct/Grid.cs` · 121 lines

`AntiScatterGrid`: a focused one-dimensional anti-scatter grid (septa of thickness t, interspace d, height h, period D = d + t) with the Day and Dance transmission model evaluated by the midpoint rule over 512 entry positions per period. Used for the detector's primary transmission (detected spectrum, quanta) and the scatter model. Immutable.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AntiScatterGrid` (class) | - | - | Constants `EntryPoints` (512), `GenericCtSeptumMm` (0.1), `GenericCtHeightMm` (20). |
| `AntiScatterGrid..ctor` | `name`; `septumThicknessMm` (>= 0); `interspaceWidthMm` (> 0); `heightMm` (> 0); `septum` (PhantomMaterial); `interspace` (PhantomMaterial?, null = air) | - | Validates and stores the parameters. |
| `AntiScatterGrid.GenericCt` | `periodMm` | AntiScatterGrid | Tungsten lamellae 0.1 mm x 20 mm in air with the given period (interspace = period - 0.1; the constructor throws if it is not positive). |
| `AntiScatterGrid.Radiographic` | `ratio`; `stripsPerCm`; `septumMm`; `interspace` | AntiScatterGrid | Lead grid with d = 10/strips - septum and height = ratio x d. |
| `AntiScatterGrid` properties | - | - | `Name`, `SeptumThicknessMm`, `InterspaceWidthMm`, `HeightMm`, `Ratio` (h/d), `PeriodMm`, `OpenFraction` (d/D), `Description` (invariant parameter text for cache keys). |
| `AntiScatterGrid.PrimaryTransmission` | `energyKeV` (double?) | double | `ScatterTransmission` at zero incidence angle. |
| `AntiScatterGrid.ScatterTransmission` | `incidenceAngleRad`; `energyKeV` (double?); `alongSeptaRad` | double | 0 for non-finite or >= 90 degree angles; geometric limit max(0, d - shift)/D when no energy is given; otherwise the mean over 512 entry points of exp(-path x (mu_s f + mu_i (1 - f))) with f the septum fraction of the path. |
| `AntiScatterGrid.SeptumLength` | `x` (double) | double - mm | Septum material in [0, x] across the septa (periodic: interspace then septum). |

### HuCalibration.cs

`Olympus.Simulation/Physics/Ct/HuCalibration.cs` · 64 lines

The CT-number calibration of one reconstruction recipe: reconstructed values of water and air (1/mm) measured on a simulated water cylinder, so HU = 1000 (v - v_water)/(v_water - v_air). Used after every reconstruction path.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `HuCalibration` (record) | `WaterPerMm`, `AirPerMm` | - | Calibration values; constants `HuScale` (1000), `WaterRoiRadiusMm` (40), `AirRoiInnerMm` (110), `AirRoiOuterMm` (120). |
| `HuCalibration.ToHu` | `valuePerMm` | double - HU | Linear map; no guard against water == air. |
| `HuCalibration.ApplyInPlace` | `values` (float[]) | void | Converts a whole image to HU in place. |
| `HuCalibration.Measure` | `mu` (float[]) - slice-0 mu image; `grid` | HuCalibration | Requires the grid to reach 120 mm from centre; measures the 40 mm central disc and the 110-120 mm annulus; InvalidOperationException if water does not exceed air. |
| `HuCalibration.RoiMean` | `values`; `grid`; `rMin`, `rMax`; `centreXMm`, `centreYMm` | double | Mean of slice 0 over pixels whose centre radius lies in [rMin, rMax); ArgumentException when no pixel qualifies. |

### ImageForwardProjector.cs

`Olympus.Simulation/Physics/Ct/ImageForwardProjector.cs` · 96 lines

Static Joseph forward projector of reconstructed image slices along the nominal fan rays (one sample per column or row with linear interpolation, weighted by spacing over direction cosine). Only the bounding box of non-zero pixels per slice is traversed. Used by the bone beam-hardening correction and the iterative engine.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ImageForwardProjector.Project` | `image` (float[]) - slice/row/column; `grid`; `geometry`; `rowZMm`; `maxThreads`; `cancellationToken` | Sinogram - value x mm | Checks the image length equals slices x m x m (ArgumentException otherwise); computes per-slice non-zero bounds; in parallel over (slice, view) integrates every channel's ray; slices with no non-zero pixel stay zero. |
| `ImageForwardProjector.Ray` | `img`, `offset`, `grid`, `box`, `sx`, `sy`, `dx`, `dy` | double | Joseph line integral along (dx, dy) from (sx, sy): steps along columns when \|dx\| >= \|dy\| else rows, interpolates along the other axis (zero outside the image), restricted to the box plus a one-pixel margin. |
| `ImageForwardProjector.Bounds` | `img`; `m`; `slice` | (C0, C1, R0, R1)? | Inclusive column/row range of non-zero pixels, null if none. |

### IrStrengthCalibration.Admire.cs

`Olympus.Simulation/Physics/Ct/IrStrengthCalibration.Admire.cs` · 169 lines

Declares the noise-probe interface `IIrNoiseProbe` used by the strength calibration solve, and `AdmireNoiseProbe`, the ADMIRE-style probe. It prepares, on the calibration water cylinder with independent noise per 1.25 mm sub-slice, stacks of sub-slices (seed and raw-data loops run once per stack via `AdmireStart`, the FBP reference is the noise-free reconstruction); each `Ratio(kappa)` reruns the image loops from a copy and compares the combined slice's noise in the central ROI with FBP's. Not thread-safe.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IIrNoiseProbe` (interface) | - | - | Members `Ratio(kappa, ct)`, `Trials`, `MaxKappa`, `ImageLoops`, `LargestLoopTransfer`, `EngineKernel`. |
| `AdmireNoiseProbe` (class) | - | - | The probe. |
| `AdmireNoiseProbe..ctor` | `phantom` (IrWaterPhantom); `kernel` (KernelCalibration); `pixelMm`; `subSlicesPerSlice`; `maxThreads`; `cancellationToken` | - | Checks the noisy sub-slices split into whole stacks; builds the grid, ROI pixel list, engine kernel and the per-voxel variance; reconstructs the reference FBP of the mean sinogram; computes ray weights from mean and variance rebinned to parallel; for each stack accumulates the FBP-noise sum of squares in the ROI, runs `AdmireStart` once and stores start and master volumes; sets `ImageLoops`. |
| `AdmireNoiseProbe.Phantom` | `unit`; `settings` (IrCalibrationSettings); `maxThreads`; `cancellationToken` | IrWaterPhantom | Builds the calibration cylinder with slice thickness = sub-slice and Seeds x sub-slices-per-slice noisy sinograms. |
| `AdmireNoiseProbe.SubSlicesPerSlice` | `sliceMm` | int | Number of sub-slices; ArgumentOutOfRange unless a whole number >= 1. |
| `AdmireNoiseProbe` state properties | - | - | `Grid`, `EngineKernel`, `ImageLoops`, `LargestLoopTransfer`, `HuPerMu`, `Trials` (private set), `MaxKappa` (= `SiemensStyleIr.AdmireMaxKappa`). |
| `AdmireNoiseProbe.Ratio` | `kappa` (0..MaxKappa); `cancellationToken` | double | Plans the loops for kappa; for each stack clones the start volume, runs `FinishAdmire`, combines sub-slices to the final slice and accumulates squared difference to the reference in the ROI; increments `Trials`; returns sqrt(sum / FBP sum of squares). ArgumentOutOfRange outside [0, MaxKappa]. |
| `AdmireNoiseProbe.Stack` | `rows` (IReadOnlyList<ParallelSinogram>) | ParallelSinogram | Concatenates one-row sinograms into one multi-row sinogram with rows 1.25 mm apart. |
| `AdmireNoiseProbe.Fbp` | `data`, `kernel`, `grid`, `maxThreads`, `ct` | float[] | Ramp filter then pixel-driven backprojection. |

### IrStrengthCalibration.cs

`Olympus.Simulation/Physics/Ct/IrStrengthCalibration.cs` · 167 lines

Settings and phantom of the strength calibration: `IrCalibrationSettings` (the 200 mm water cylinder technique, seeds, ROI, solver and grid) and `IrWaterPhantom` (the cylinder on one unit: geometry with the settings' views, unit blur, noise-free closed-form fan sinogram, per-ray variance, rebinned noise-free and noisy parallel sinograms).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IrCalibrationSettings` (record) | `PhantomDiameterMm`, `Kv`, `MAs`, `SliceMm`, `Views`, `DetectorSubRays`, `FocalSpotSubRays`, `FirstSeed`, `Seeds`, `RoiRadiusMm`, `FieldMarginMm`, `RawLoops`, `Bisections`, `GridRho50LpPerCm`, `GridPixelMm` | - | Calibration settings; constants `GridRho50Count` (8), `GridRho50MinLpPerCm` (2.9), `GridRho50MaxLpPerCm` (8.7), `DefaultBisections` (4). |
| `IrCalibrationSettings.Default` | - | IrCalibrationSettings | Shipped table settings: 200 mm water, 120 kV, 200 mAs, 5 mm, 1000 views, 5x5 sub-rays, 2 seeds from 5 930 001, ROI 70 mm, margin 4 mm, pixels 0.4/0.6/0.8/1.0 mm. |
| `IrCalibrationSettings.LogSpaced` | `lo`, `hi`, `n` | double[] | n log-spaced values rounded to 0.01. |
| `IrCalibrationSettings.GridFor` | `pixelMm` | ReconstructionGrid | Even matrix covering the cylinder plus margins at that pixel size. |
| `IrCalibrationSettings.Validate` | - | void | Throws ArgumentOutOfRange for non-positive technique values, an ROI not inside the cylinder, or an empty or non-positive solver grid. |
| `IrWaterPhantom` (class) | - | - | Private constructor; read-only properties `Settings`, `Geometry`, `System`, `Mean`, `FanVariance`, `MeanParallel`, `Noisy`, `HuPerMu`. |
| `IrWaterPhantom.Build` | `unit`; `settings`; `maxThreads`; `cancellationToken` | IrWaterPhantom | Validates the settings, builds the geometry, the water mu from the reference spectrum, the cylinder sinogram, detector quanta (generic GOS, 1 mm grid), the per-ray variance map, then for each seed applies quantum noise and rebins; also rebins the mean. HuPerMu = 1000/mu_water. |
| `IrWaterPhantom.GeometryFor` | `unit`; `settings` | FanBeamGeometry | The unit's geometry (aperture kept) with the settings' view count. |
| `IrWaterPhantom.SystemFor` | `unit`; `settings` | SystemMtf | Unit blur for the settings' sub-ray counts (its key text is the table's unit key). |
| `IrWaterPhantom.CylinderSinogram` | `g`; `radiusMm`; `muPerMm` | Sinogram | Closed-form chord of a centred cylinder along each nominal ray times mu (0 for rays that miss). |

### IrStrengthCalibration.Solve.cs

`Olympus.Simulation/Physics/Ct/IrStrengthCalibration.Solve.cs` · 298 lines

The SAFIRE-style noise probe (`IrNoiseProbe`), the solution records and the static `IrStrengthCalibration` that solves kappa per strength by bracketing, bisection and final interpolation on a probe, plus the one-point water check for units without a strength table. The probe runs the kappa-independent seed and first raw loop once per noise seed in the constructor; each `Ratio` reruns the image loops from a copy. Not thread-safe.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IrNoiseProbe` (class) | - | - | Implements `IIrNoiseProbe` for the SAFIRE-style engine. |
| `IrNoiseProbe..ctor` | `phantom` (IrWaterPhantom); `kernel` (KernelCalibration); `pixelMm`; `maxThreads`; `cancellationToken` | - | Builds grid, central-ROI pixel list, engine kernel, I-kernel, per-voxel variance and the noise-free FBP reference; for every noisy sinogram accumulates FBP's ROI sum of squares, creates `JosephIrOperators` and runs the start slice; sets `ImageLoops` and `FbpSdHu` (HU). |
| `IrNoiseProbe` state properties | - | - | `Grid`, `EngineKernel`, `ImageLoops`, `MaxKappa`, `FbpSdHu`, `LargestLoopTransfer`, `Trials` (private set), `HuPerMu`. |
| `IrNoiseProbe.Ratio` | `kappa` (0..2); `cancellationToken` | double | Plans the loops for kappa, for each seed copies the start image, finishes the slice and sums squared difference to the reference over the ROI; increments `Trials`; returns sqrt(sum/FBP sum of squares). ArgumentOutOfRange outside [0, MaxKappa]. |
| `IrNoiseProbe.SumSquares` | `image` (float[]) | double | Sum of squared difference to the reference over the ROI. |
| `IrNoiseProbe.Fbp` | `data`, `kernel`, `grid`, `maxThreads`, `ct` | float[] | Ramp filter and pixel-driven backprojection. |
| `IrNoiseProbe.RoiPixels` | `grid`; `radiusMm` | int[] | Flat indices of pixels whose centre lies strictly within the radius of the isocentre. |
| `IrStrengthSolution` (record) | `RatioAtZero`, `Kappa`, `Ratio`, `Trials` | - | Kappa per strength (NaN if unreachable) with the ratio reached, the kappa = 0 ratio and the run count. |
| `IrWaterCheckResult` (record) | `Scale`, `TableKappa`, `SolvedKappa`, `RatioAtTable`, `RatioAtSolved`, `Trials` | - | Result of the one-point water check. |
| `IrStrengthCalibration` (static class) | - | - | Constants `WaterCheckStrength` (default strength), private `ToyKappa` table, `FirstBracketFactor` (1.15), `BracketGrowth` (1.3). |
| `IrStrengthCalibration.Solve` | `probe` (IIrNoiseProbe); `targets` (IReadOnlyList<double>) - falling noise ratios; `bisections` (int); `cancellationToken` | IrStrengthSolution | Measures the ratio at kappa 0; for each target (already met: keep current kappa) brackets upward from the toy-step guess, bisects `bisections` times, interpolates linearly in the final bracket and checks the result with one more run; once a target is unreachable within the kappa bound all later ones are NaN. |
| `IrStrengthCalibration.IsCalibratedFor` | `table` (IrStrengthTable); `profile` (IrProfile); `system` (SystemMtf) | bool | Whether the profile's table entry was calibrated for the given unit blur key. |
| `IrStrengthCalibration.WaterCheck(phantom, ...)` | `phantom`; `kernel`; `pixelMm`; `table`; `profile`; `maxThreads`; `cancellationToken`; `subSlicesPerSlice` (int?) | IrWaterCheckResult | Looks up the table's kappa and target for the water-check strength, builds an `AdmireNoiseProbe` (ADMIRE profile) or `IrNoiseProbe` and runs the probe solve. |
| `IrStrengthCalibration.WaterCheck(probe, ...)` (internal) | `probe`; `tableKappa` (> 0); `target`; `bisections`; `cancellationToken` | IrWaterCheckResult | Starts at the table's kappa, grows an upper bracket (or uses kappa 0 as the lower bound when already below target), bisects, interpolates, checks the solved kappa; InvalidOperationException (invariant-culture message) if the target is not reachable within the bound. Scale = solved/table kappa. |
| `IrStrengthCalibration.CheckNote` | `check` (IrStrengthCheck) | string? | Text "Strength set by a water check for this ..." naming kernel and pixel size / pixel size and/or slice thickness; null when no flag applies. |

### IrStrengthFit.cs

`Olympus.Simulation/Physics/Ct/IrStrengthFit.cs` · 137 lines

Static fit forms for the iterative-reconstruction strength table: ln(kappa x Ni) as a polynomial in u = ln(rho50 x pixel / reference) and v = ln(pixel / 0.7 mm), with one offset per extra shape in a group. Two forms: cubic in x with quadratic in pixel (8 terms) and quadratic in both (6 terms).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IrStrengthFit` (static class) | - | - | Constants `ReferenceX`, `ReferencePixelMm` (0.7), form names `CubicInXQuadraticInPixel` and `QuadraticInXAndPixel`, basis base sizes. |
| `IrStrengthFit.Rho50TimesPixel` | `rho50LpPerCm`; `pixelMm` | double | rho50 in cycles/mm times the pixel. |
| `IrStrengthFit.BasisSize` | `form` (string); `shapes` (int) | int | Basis count (6 or 8 plus shapes - 1); InvalidDataException for an unknown form. |
| `IrStrengthFit.Basis` | `form`; `x`; `pixelMm`; `shapeIndex`; `shapes` | double[] | Basis values at (x, pixel) with a shape-offset indicator after the polynomial terms; ArgumentOutOfRange for non-positive inputs or shape outside the group. |
| `IrStrengthFit.Dot` | `coefficients`; `phi` | double | Dot product; ArgumentException on length mismatch. |
| `IrStrengthFit.Fit` | `rows` (IReadOnlyList<(double[] Phi, double Y)>) | double[] | Normal-equations least squares over rows with finite Y; throws when empty, fewer rows than coefficients, or singular. |
| `IrStrengthFit.Solve` | `a` (double[,]); `b` (double[]) | double[] | Gaussian elimination with partial pivoting (pivot <= 1e-12 is singular). |

### IrStrengthTable.cs

`Olympus.Simulation/Physics/Ct/IrStrengthTable.cs` · 340 lines

The iterative strength table (embedded resource `Resources/kernels/ir-strength.json`) and its record types: per profile (SAFIRE-style, ADMIRE-style) and kernel shape group, the fit coefficients of ln(kappa x Ni) for strengths S1-S5, the calibration settings and grid points, the pixel-limited fit and the leave-one-out validation. Provides kappa lookup, the "water check needed" decision and consistency validation on load. All types are immutable records; the built-in table is a `Lazy` read once.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IrStrengthTable` (record) | `SchemaVersion`, `Key`, `Version`, `Description`, `Profiles` | - | The table; constants `CurrentSchemaVersion` (1), `ResourceName`. |
| `IrStrengthTable.BuiltIn` | - | IrStrengthTable | Lazily read and validated built-in table. |
| `IrStrengthTable.KeyAtVersion` | - | string | "key@version" (JSON-ignored). |
| `IrStrengthTable.Read` | `json` (string) | IrStrengthTable | Checks the schema version (refuses newer), deserialises and validates. |
| `IrStrengthTable.Profile` | `profile` (IrProfile) | IrStrengthProfileTable | The profile's entry; ArgumentException when missing. |
| `IrStrengthTable.Kappa` | `profile`; `kernel` (KernelCalibration); `pixelSpacingMm`; `strength` (1-5); `imageLoops` (int?) | double | Looks up the kernel's shape group; uses the engine rho50 and (unless given) the rule's image-loop count; for pixel-limited engine kernels uses the limited fit, otherwise the group fit with the pixel clamped to the calibrated span. |
| `IrStrengthTable.CheckNeeded` | `profile`; `kernel`; `pixelSpacingMm`; `subSlicesPerSlice` (default 1) | IrStrengthCheck | Flags `PixelSize` (outside the calibrated span by more than 1e-6), `KernelAndPixel` (documented known deviation) and `SubSlices` (ADMIRE with another sub-slice count). |
| `IrStrengthTable.IsKnownDeviation` | `profile`; `kernel`; `pixelSpacingMm` | bool | True when the kernel runs unlimited and the group holds an excluded, unlimited point of the same shape at an equal-or-lower rho50 and an equal-or-larger pixel. |
| `IrStrengthTable.Validate` | - | void | Checks the key, one entry per profile, then each profile; InvalidDataException on the first inconsistency. |
| `IrStrengthProfileTable` (record) | `Profile`, `Targets`, `TargetsSource`, `RowsCombined`, `UnitKey`, `Calibration`, `FitForm`, `FitRule`, `Groups`, `Validation`, `SubSlicesCombined` | - | One profile's targets, calibration and groups. |
| `IrStrengthProfileTable.MinPixelMm` / `.MaxPixelMm` | - | double | Smallest / largest calibrated pixel (JSON-ignored). |
| `IrStrengthProfileTable.Group` | `kernel` (KernelCalibration) | (IrStrengthGroup, int shape index) | The group containing the kernel family's target shape; ArgumentException when the kernel has no shape or no group lists it. |
| `IrStrengthProfileTable.Validate` | `what` (string) | void | Five falling targets in (0,1); known fit form; every shape named once; validates each group. |
| `IrStrengthGroup` (record) | `Group`, `Shapes`, `MinRho50TimesPixel`, `MaxRho50TimesPixel`, `Coefficients`, `Points`, `Limited` | - | A shape group with its fit and grid points. |
| `IrStrengthGroup.Kappa` | `rho50TimesPixel`; `pixelMm`; `shapeIndex`; `imageLoops`; `strength`; `fitForm`; `rawLoops` | double | exp(fit)/Ni with rho50 x pixel clamped to the fitted span; outside it scales by the ratio of the rule's loop counts at the actual and clamped x. ArgumentOutOfRange for strength outside 1-5 or fewer than one image loop. |
| `IrStrengthGroup.RuleLoops` | `rho50TimesPixel`; `pixelMm`; `rawLoops` | int | Image-loop rule count at that x (via `SiemensStyleIr.ImageLoopsFor`). |
| `IrStrengthGroup.Validate` | `what`; `fitForm` | void | Five coefficient rows of the right length and finite; sane span; every point has five kappas and ratios and a known shape; validates the limited fit. |
| `IrLimitedFit` (record) | `MinPixelMm`, `MaxPixelMm`, `Coefficients`, `MinRho50TimesPixel`, `MaxRho50TimesPixel`, `MinAimRho50TimesPixel`, `MaxAimRho50TimesPixel` | - | Fit for pixel-limited kernels; `BaseSize` = 6. |
| `IrLimitedFit.Basis` | `pixelMm`; `x`; `aimX`; `shapeIndex`; `shapes` | double[] | Basis (1, v, v^2, e, g, g v) plus shape offsets. |
| `IrLimitedFit.Kappa` | `pixelMm`; `x`; `aimX`; `shapeIndex`; `shapes`; `imageLoops`; `strength` | double | exp(fit)/Ni with each argument clamped to the points' span. |
| `IrLimitedFit.Validate` | `what`; `group`; `shapes` | void | Coefficient shape and span checks. |
| `IrStrengthPoint` (record) | `Kernel`, `Shape`, `GridRho50LpPerCm`, `AimRho50LpPerCm`, `PixelMm`, `ImageLoops`, `Kappa`, `Ratio`, `RatioAtZero`, `Excluded`, `Limited`, `KernelAimRho50LpPerCm` | - | One calibration grid point. |
| `IrStrengthPoint.Rho50TimesPixel` / `.AimRho50TimesPixel` | - | double | rho50 x pixel of the engine window / of the kernel's own aim (JSON-ignored). |
| `IrStrengthGroupCheck` (record) | `Group`, `MaxRatioError`, `RmsRatioError`, `Checked`, `Worst` | - | Leave-one-out check summary. |
| `IrStrengthCheck` (flags enum) | - | - | `None`, `Unit` (1), `PixelSize` (2), `KernelAndPixel` (4), `SubSlices` (8). |

### JosephResponse.cs

`Olympus.Simulation/Physics/Ct/JosephResponse.cs` · 127 lines

M_P, the transfer of the Joseph parallel projector on a pixel grid, measured once per pixel size by projecting one centred pixel over 180 angles onto 64 bins per pixel and Fourier transforming each profile (divided by the pixel area). Tabulated every 1/(128 x pixel) up to 4/pixel; linear between samples and angles. Cached in a static `ConcurrentDictionary` keyed by the pixel size.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `JosephResponse` (class) | - | - | Constants `Views` (180), `BinsPerPixel` (64), `SamplesPerCycle` (128), `MaxFrequencyTimesPixel` (4). |
| `JosephResponse..ctor` (private) | `pixelSpacingMm`; `average`; `byView` | - | Stores the measured tables. |
| `JosephResponse.PixelSpacingMm` | - | double | Pixel size measured. |
| `JosephResponse.For` | `pixelSpacingMm` (> 0, finite) | JosephResponse | Cached measurement per pixel size; ArgumentOutOfRange otherwise. |
| `JosephResponse.At(cyclesPerMm)` | `cyclesPerMm` | double | Angle-averaged M_P, absolute frequency; 0 beyond the table. |
| `JosephResponse.At(fx, fy)` | `fxCyclesPerMm`, `fyCyclesPerMm` | double | Response along the frequency's direction: interpolates between the two nearest view angles (half turn), 1 at zero frequency. |
| `JosephResponse.Interpolate` | `table`; `cyclesPerMm` | double | Linear interpolation of a response table at f x pixel x 128; 0 past the end. |
| `JosephResponse.Measure` | `pixelSpacingMm` | JosephResponse | Projects a unit impulse in a 3x3 grid for each of 180 views with `ParallelJosephProjector.ForwardView`, checks the sampled area is the pixel's within 1e-3 (InvalidOperationException otherwise), and builds per-view and averaged cosine-transform tables normalised by the sampled area. |

### KernelScatter.cs

`Olympus.Simulation/Physics/Ct/KernelScatter.cs` · 248 lines

Declares `ScatterKernelTable` (pencil-beam scatter kernels of one unit, beam and field on a coarse detector, with the blank signal, the water projection tables and the amplitude factors per calibration size) with a checksummed binary format (magic "OSKT", version 6), and the cache interface with memory and directory implementations.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ScatterKernelTable` (class) | - | - | Immutable table (except `CalibrationRmsError`); internal constructor. |
| `ScatterKernelTable..ctor` (internal) | `key`, `bins1`, `bins2`, `channelsPerBin`, `rowsPerBin`, `wetMm`, `kernels`, `waterProjectionStepMm`, `waterProjection`, `blank`, `amplitudeSizesMm`, `amplitudes` | - | Stores the parts; ArgumentException unless one amplitude per size. |
| `ScatterKernelTable` state properties | - | - | `Key`, `Bins1`, `Bins2`, `ChannelsPerBin`, `RowsPerBin`, `WaterEquivalentThicknessMm`, `Kernels`, `WaterStepMm`, `WaterProjection`, `Blank`, `AmplitudeSizesMm`, `Amplitudes`, `CalibrationRmsError`, `Width1` (2 Bins1 - 1). |
| `ScatterKernelTable.AmplitudeFactor` | - | double | Amplitude at the largest calibration size. |
| `ScatterKernelTable.AmplitudeFor` | `sizeMm` | double | Amplitude linearly interpolated between calibration sizes, held beyond them. |
| `ScatterKernelTable.WaterEquivalentMm` | `bin1` (int); `p` (double) | double - mm | Inverts the bin's water-projection table by binary search and linear interpolation; 0 for p <= 0; capped at the table's end. |
| `ScatterKernelTable.Kernel` | `wetMm`; `dc`, `dr` (int) | double | Kernel value at an offset, linearly interpolated between thicknesses; 0 outside the kernel's extent. |
| `ScatterKernelTable.Bracket` (internal) | `wetMm` | (Lo, Hi, F) | Neighbouring kernel indices and weight for a thickness (held at the ends). |
| `ScatterKernelTable.WriteTo` | `stream` | void | Writes magic, version, key, SHA-256 and the length-prefixed little-endian payload. |
| `ScatterKernelTable.Read` | `stream` | ScatterKernelTable | Reads and verifies magic, version and checksum (InvalidDataException otherwise); parses the payload. |
| `IScatterKernelCache` (interface) | - | - | `TryGet(key)`, `Put(table)`. |
| `MemoryScatterKernelCache.TryGet` / `.Put` | `key` / `table` | table or null / void | Concurrent dictionary store. |
| `DirectoryScatterKernelCache` (class) | `directory` | - | `<sha256(key)>.osk` file cache. |
| `DirectoryScatterKernelCache.TryGet` | `key` | ScatterKernelTable? | Reads the file; null if missing, damaged (InvalidData, EndOfStream, IO) or the stored key differs. |
| `DirectoryScatterKernelCache.Put` | `table` | void | Creates the directory, writes to `<path>.tmp`, then `File.Move` with overwrite. |
| `DirectoryScatterKernelCache.PathOf` | `key` | string | Directory + lowercase hex SHA-256 of the key + ".osk". |

### KernelScatter.Estimate.cs

`Olympus.Simulation/Physics/Ct/KernelScatter.Estimate.cs` · 111 lines

Part of `KernelScatter`: the scatter kernel superposition estimate per view on the coarse bins, plus coarse-bin transmission and row interpolation helpers.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `KernelScatter.EstimateView(table, primary)` | `table`; `primaryTransmission` (ReadOnlySpan<double>) - per coarse bin | double[] - scatter-to-blank ratio per bin | Uses the view's largest water-equivalent thickness to pick the amplitude. |
| `KernelScatter.MaxWaterEquivalentMm` | `table`; `primaryTransmission` | double - mm | Maximum over bins of the water-equivalent thickness from -ln of the clamped transmission. |
| `KernelScatter.EstimateView(table, primary, amplitude)` (internal) | `table`; `primaryTransmission`; `amplitude` | double[] | For each source bin finds the kernel bracket at its thickness; for each target bin (parallel) sums blank-weighted interpolated kernels over all sources, divides by the target's blank and scales by the amplitude. ArgumentException if the bin count is wrong. |
| `KernelScatter.CoarseTransmission` | `table`; `sinogram`; `view` | double[] | Mean exp(-p) per coarse bin (channels grouped by the table's channels per bin, rows by rows/Bins2); ArgumentException if the sinogram does not map onto the bins. |
| `KernelScatter.InterpolateRow` | `table`; `coarse` (span); `row`; `rows`; `channels` (Span, output) | void | Bilinear interpolation of a coarse map to one sinogram row and every channel, held at the edges. |
| `KernelScatter.Axis` | `x`; `n` | (Lo, Hi, F) | Clamped neighbouring indices and fraction on one axis. |

### KernelScatter.Generate.cs

`Olympus.Simulation/Physics/Ct/KernelScatter.Generate.cs` · 281 lines

`ScatterKernelSpec` (what a kernel table is generated for, including its cache key) and the generation half of the static partial `KernelScatter`: Monte Carlo pencil-beam runs through water cylinders of each water-equivalent thickness, symmetrisation, per-channel water projection tables, and the least-squares amplitude calibration on 160, 240 and 320 mm water cylinders.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ScatterKernelSpec` (record) | `Geometry`, `Rows`, `RowWidthMm`, `SpectrumAtFanAngle` (Func), `Response`, `Identity` | - | Generation spec; init properties `ChannelsPerBin` (8), `RowsPerBin` (4), `WaterEquivalentThicknessMm` (0..400), `HistoriesPerKernel` (750 000), `Transport`, `GenerationSeed` (1), `Acceptance`, `AcceptanceKey`, `ObjectBelowMm`, `ObjectAboveMm`. |
| `ScatterKernelSpec.Key` | - | string | Cache key from identity, grid, object lengths, geometry, field, binning, thickness list, histories, transport settings, seed, physics data version, scattering-factor hash and model version. |
| `KernelScatter` constants/state | - | - | `ModelVersion`, `CalibrationDiametersMm` ([160, 240, 320]), private calibration fraction (0.8), voxel (2.5 mm), sub-samples (4), water step/max (2/800 mm). |
| `KernelScatter.PencilGeometry` (internal) | `geometry` | FanBeamGeometry | Same geometry with twice the channels (and aperture kept). |
| `KernelScatter.GetOrGenerate` | `spec`; `cache`; `progress`; `cancellationToken` | ScatterKernelTable | Returns the cached table or generates and stores it. |
| `KernelScatter.Generate` | `spec`; `progress`; `cancellationToken` | ScatterKernelTable | Sets the Monte Carlo random domain; computes the blank signal on the field; for each thickness > 0 runs a pencil beam through a water cylinder on a twice-as-large detector, normalises scatter per blank and solid angle and folds offsets by +/-dc, +/-dr symmetry (averaging); builds a provisional table, calibrates the amplitude at each calibration diameter, and returns the final table with the largest RMS error. |
| `KernelScatter.CalibrateAmplitude` | `table`, `spec`, `field`, `spectrum`, `seed`, `diameterMm`, `ct` | (double Amplitude, double Rms) | Monte Carlo scatter of a water cylinder smoothed with a 1-bin Gaussian vs the kernel estimate (`EstimateView` with amplitude 1) over rays within 80 % of the radius: A = sum(e m)/sum(e^2), relative RMS of A e vs m. |
| `KernelScatter.WaterCylinder` | `diameterMm`; `belowMm`; `aboveMm` | TransportGrid | Voxelised water cylinder about z (voxels <= 2.5 mm) with partial volume across the circle and at the z ends. |
| `KernelScatter.InsideFraction` | `i`, `j`, `n` | double | Fraction of a voxel column inside the inscribed circle by 4x4 subsampling. |
| `KernelScatter.WaterProjectionTables` | `spectrum`; `response`; `bins1` | double[][] | Per coarse channel bin the projection value -ln(sum phi R e^-mu w / sum phi R) at 0, 2, ... 800 mm of water. |

### KernelScatter.Length.cs

`Olympus.Simulation/Physics/Ct/KernelScatter.Length.cs` · 56 lines

Part of `KernelScatter`: the water-equivalent length of a scanned object below and above the field centre, binned to select a kernel table.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `KernelScatter` constants | - | - | `ScatterReachMm` (150), `LengthBinMm` (20); private sample step (1 mm), line offset (25 mm). |
| `KernelScatter.ObjectExtent` | `placed` (CompiledPhantom); `materials` (PhantomMaterialLibrary) | (double BelowMm, double AboveMm) | Integrates density relative to water along five z lines (axis and four 25 mm off) out to +/-150 mm, averages, rounds to 20 mm bins (capped at 150), returns the shorter side first; (0, 20) when both sides are empty. |
| `KernelScatter.Bin` | `mm` | double | Rounds to the bin and caps at the reach. |

### Noise.cs

`Olympus.Simulation/Physics/Ct/Noise.cs` · 117 lines

Quantum and electronic noise applied to noise-free line integrals. `QuantumNoise` draws, for each ray, a Poisson (exact below 64 quanta, Gaussian above) quanta count and an electronic term from Philox4x32-10 blocks keyed by (seed, noise domain) and counter (draw, channel, view, row + rotation x 2^20), so every value is a pure function of its ray and independent of thread count. The signal is floored at 1 count before the log.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `NoiseSettings` (record) | `MAs`, `SliceThicknessMm`, `Seed` (ulong), `ElectronicNoiseSigmaCounts`, `Rotation` (0) | - | Settings of one noise realisation. |
| `QuantumNoise` (static class) | - | - | Constants `PoissonExactBelowQuanta` (64), `MinimumSignalCounts` (1), `RowBits` (20). |
| `QuantumNoise.Apply` | `mean` (Sinogram) - noise-free p; `quanta` (DetectorQuanta); `settings`; `maxThreads`; `cancellationToken` | Sinogram - noisy copy | Validates channel match, positive mAs and thickness, non-negative electronic noise, fewer than 2^20 rows; per channel precomputes incident photons (x mAs x thickness) and air-scan quanta; in parallel over (row, view) computes each ray's quanta from its p and calls `NoisyValue`. |
| `QuantumNoise.NoisyValue` | `p`; `quanta`; `airQuanta`; `settings`; `row`, `view`, `channel` (int) | double - noisy line integral | Draws two Gaussians from Philox block 0; mean signal = air quanta x e^-p; zero signal if quanta is not positive and finite, Gaussian approximation at or above 64 quanta, otherwise a Poisson draw from block 1 scaled by mean/quanta; adds electronic noise, floors at one count (also catching NaN) and returns -ln(signal/airQuanta). |
| `QuantumNoise.Poisson` | `lambda` (double); `u` (double) - uniform in (0,1] | int | Inversion of the cumulative distribution (stops after 4096 steps or when the tail underflows). |

### NoiseVarianceMap.cs

`Olympus.Simulation/Physics/Ct/NoiseVarianceMap.cs` · 438 lines

The analytic noise variance map of an FBP image, propagated exactly through rebinning (covariance of parallel samples that share fan rays, up to 2 bins lag and every view pair that shares rays, including the half-turn wrap), the FFT ramp filter (via the filter's spatial impulse response and FFT convolutions) and the pixel-driven backprojection (including linear-interpolation covariance). Declares `NoiseMapTerms`, the public static `NoiseVarianceMap` and the internal `NoiseMapPlan` that holds the per-run precomputation. Rows (slices) run one after another; views in blocks of 32; each pixel sums its views in order, so results are independent of the thread count.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `NoiseMapTerms` (record struct, internal) | `RebinCovariance`, `InterpolationCovariance` | - | Switches for covariance terms (tests turn them off). `All` = both on. |
| `NoiseVarianceMap` (static class) | - | - | Constants `MaxBinLag` (2), `ViewsPerBlock` (32), `RowsPerChunk` (8), `ShiftMargin` (2). |
| `NoiseVarianceMap.FanVariance` | `meanLineIntegrals` (Sinogram); `quanta`; `settings`; `maxThreads`; `cancellationToken` | Sinogram | Per-ray variance of the noisy line integral, 1/Q + sigma_e^2/S^2 (delta method), 0 for rays without quanta. |
| `NoiseVarianceMap.ParallelSampling` | `geometry` | (int Bins, double BinSpacingMm) | Bins and spacing of the rebinned parallel sinogram (from `RebinWeights.For`). |
| `NoiseVarianceMap.Compute(fanVariance, geometry, kernel, grid, ...)` | `fanVariance`; `geometry`; `kernel` (FbpKernel); `grid`; `maxThreads`; `cancellationToken` | float[] - variance per voxel | Builds the filter response from the kernel and runs the full map. |
| `NoiseVarianceMap.Compute(fanVariance, geometry, filterResponse, grid, ...)` | as above with `filterResponse` (double[]) | float[] | Public overload for a given frequency response; uses all terms. |
| `NoiseVarianceMap.Compute(..., terms, ...)` (internal) | adds `terms` (NoiseMapTerms) | float[] | Validates shapes (ArgumentException on mismatch of views/channels or response length), builds a `NoiseMapPlan` and fills each slice sequentially. |
| `NoiseVarianceMap.ImpulseResponse` (internal) | `filterResponse`; `bins` | double[] (2 bins - 1) | Inverse FFT of the real response, samples for |m| < bins. |
| `NoiseVarianceMap.Options` (internal) | `maxThreads`; `cancellationToken` | ParallelOptions | Thread-capped options (0 = all cores). |
| `NoiseMapPlan` (class, internal) | - | - | Per-run plan: backprojector bin positions, kernel spectra of G_s = g[m] g[m+s], covariance slot layout. |
| `NoiseMapPlan..ctor` | `rebin` (RebinWeights); `grid`; `g` (impulse response); `terms` | - | Sets lag counts, per-view bin position tables, the largest paired-view shift and slot layout, and the FFTs of the G_s kernels for every shift; ArgumentException if too few views. |
| `NoiseMapPlan.Slice` | `fanVariance`; `row` (int); `image` (float[]); `po` | void | For each block of views computes the filtered covariances in parallel (thread-local `Workspace`), then accumulates them over image row chunks in parallel and writes the slice (scaled by (pi/J)^2) into the image. |
| `NoiseMapPlan.Workspace` (private class) | `plan` | - | Thread-local buffers: own/partner ray keys, weights and counts, FFT arrays for each lag, non-zero flags, output arrays. |
| `NoiseMapPlan.ViewCovariances` | `variance` (float[]); `rowOffset`; `j` (view); `w`; `dest`; `offset` | void | Own-view slots (variance and neighbouring-bin covariance) then, for each view lag, the covariance with the partner view (flipped for the half-turn wrap) for every bin shift. |
| `NoiseMapPlan.SlotOf` | `dv`, `d` | int | Slot index for view lag dv and bin shift d. |
| `NoiseMapPlan.Rays` | `view`; `keys`; `weights`; `counts` | void | Fills each bin's contributing fan rays and weights via `RebinWeights.Rays`. |
| `NoiseMapPlan.Covariances` | `variance`; `rowOffset`; `w`; `keysB`; `weightsB`; `countsB`; `flipped` | void | For each bin lag computes C_l[k] = sum over shared fan rays of w w' Var(ray) into `w.Re[lag]`, marking non-zero lags. |
| `NoiseMapPlan.Spectra` | `w` | void | FFT of each non-zero covariance array. |
| `NoiseMapPlan.Combine` | `w`; `d`; `dest`; `offset` | void | Sums C_l x G_(d - l) in the frequency domain over lags, inverse FFT, copies the first `bins` values. |
| `NoiseMapPlan.Accumulate` | `chunk`; `j0`; `count`; `filtered`; `acc` | void | For each pixel in the chunk's rows sums, over the block's views, (1-t)^2 Var(q_u) + t^2 Var(q_u+1) + the interpolation covariance and the cross-view covariance terms; throws InvalidOperationException if a bin shift exceeds the planned range. |
| `NoiseMapPlan.Position` | `j`; `row`; `col`; `bin` (out); `fraction` (out) | bool | The backprojector's lower bin and fraction for a pixel in view j (reversed for j >= views); false when the pixel falls outside [0, bins-2]. |
| `NoiseMapPlan.MaxShift` | `grid` | double | Largest bin-position change between paired views over the grid corners. |
| `NoiseMapPlan.BinPosition` | `j`; `x`; `y` | double | Bin coordinate of a point in view j (mirrored for the flipped views). |

### OsSart.cs

`Olympus.Simulation/Physics/Ct/OsSart.cs` · 218 lines

Ordered-subset SART reconstruction on the rebinned half-turn parallel sinogram, using the matched `ParallelJosephProjector` pair, plus the `ReconstructionMethod` enum, `OsSartSettings` and a smoothed total-variation descent. Per subset x <- x + lambda A_s^T((b - A_s x)/R)/C_s with R the row sums and C_s the subset column sums (small sums are left alone). Slices are reconstructed one after another; the result does not depend on the thread count.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReconstructionMethod` (enum) | - | - | `Fbp`, `OsSart`, `SafireStyle`, `AdmireStyle`. |
| `OsSartSettings` (record) | `Subsets` (20), `Iterations` (12), `Relaxation` (1.0), `TvWeight` (0), `TvSteps` (5), `NonNegative` (false), `TvEpsilonPerMm` (2e-4) | - | Settings; static `Default`. |
| `OsSartSettings.Validate` | - | void | Throws ArgumentOutOfRange for subsets/iterations < 1, relaxation outside (0,2), TV weight outside [0,1], TV needing steps, non-positive epsilon. |
| `OsSartSettings.KeyText` | - | string | Invariant text of every setting for cache keys. |
| `OsSart.SubsetOrder` | `subsets` (int) | int[] | Subset k holds views congruent to order[k] mod subsets; stride near the golden ratio made coprime with the subset count. |
| `OsSart.ReconstructMu(Sinogram fan, ...)` | `fan`; `geometry`; `grid`; `settings`; `maxThreads`; `progress`; `cancellationToken`; `residuals` (IList<double>?) | float[] - mu per slice, row, column | Rebins the fan data (5 % of progress) and calls the parallel overload. |
| `OsSart.ReconstructMu(ParallelSinogram data, ...)` | `data`; `grid`; `settings`; `maxThreads`; `progress`; `cancellationToken`; `residuals` | float[] | Validates; computes row sums (A x 1) for every view and per-subset column sums; per slice starts at 0, for each iteration and subset forward-projects, back-projects the normalised residual, applies the relaxed update with optional non-negativity, runs TV smoothing after each sweep when enabled; for slice 0 appends the data residual norm before and after each iteration if `residuals` is given. |
| `OsSart.ReconstructMu.Residual` (local) | - | double | Euclidean norm of A x - b over all views and bins of the current slice. |
| `OsSart.Gcd` | `a`, `b` | int | Euclid's algorithm. |
| `TotalVariation.Smooth` | `x` (double[]) - image, in place; `m` (int) - side; `stepBeta`; `epsilon`; `steps` | void | Explicit steps x += beta div(grad x / sqrt(\|grad x\|^2 + eps^2)) with forward differences and replicated boundaries. |

### OsSartProjector.cs

`Olympus.Simulation/Physics/Ct/OsSartProjector.cs` · 163 lines

`ParallelJosephProjector`: matched forward projector A and exact transpose A^T for a parallel sinogram layout and a reconstruction grid, using Joseph's method (one sample per column, or per row when the line is closer to horizontal, linear interpolation along the other axis, weight = pixel spacing / direction cosine). Double precision, one slice at a time. Used by OS-SART, the iterative engine, the Joseph response measurement and a GPU twin (`ViewLine`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ParallelJosephProjector..ctor` | `layout` (ParallelSinogram); `grid`; `maxThreads`; `cancellationToken` | - | Precomputes per-view cos/sin and the bin range [lo, hi] whose line can touch the image box; stores thread-capped `ParallelOptions` with the token. |
| `ParallelJosephProjector.Views`, `Bins`, `PixelsPerSlice` | - | int | Layout and grid sizes. |
| `ParallelJosephProjector.ViewLine` (internal) | `view` (int) | (Columns, V00, PerBin, Slope, Weight, Lo, Hi) | The sampling-line parameters of a view (used by the GPU twin). |
| `ParallelJosephProjector.ForwardView` | `image` (double[]); `view`; `bins` (double[]) - output | void | Clears `bins`, then in parallel chunks of 16 bins sums the interpolated samples along columns or rows and scales by the weight; bins outside [lo, hi] stay 0. |
| `ParallelJosephProjector.BackView` | `bins` (double[]); `view`; `image` (double[]) - accumulated | void | Adds A^T bins: parallel over image columns (or rows), each written by one work item, scattering each non-zero bin with the same weights. |

### ProjectorSpectrum.cs

`Olympus.Simulation/Physics/Ct/ProjectorSpectrum.cs` · 179 lines

Declares `ProjectorSpectrum` (detected spectrum per channel for the analytic projector: energies and weights summing to 1, shared or per channel) and `Sinogram` (single-precision projection values, index = (row x Views + view) x Channels + channel), the data carrier used across the CT pipeline.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ProjectorSpectrum` (class) | - | - | Immutable; two private constructors (shared or per-channel energies). |
| `ProjectorSpectrum` properties | - | - | `HasSharedEnergies`, `EnergiesKeV` (empty when per channel), `Channels`, `MaxEnergiesPerChannel`. |
| `ProjectorSpectrum.ChannelEnergiesKeV` / `.Weights` | `channel` | ReadOnlySpan<double> | A channel's energies / weights. |
| `ProjectorSpectrum.PerChannel` | `energiesKeV`; `weights` (lists of arrays) | ProjectorSpectrum | Own nodes per channel; validates non-empty, equal lengths, positive finite energies; normalises weights. |
| `ProjectorSpectrum.Monoenergetic` | `keV`; `channels` | ProjectorSpectrum | One energy with weight 1 for every channel. |
| `ProjectorSpectrum.Shared` | `energiesKeV`; `weights`; `channels` | ProjectorSpectrum | Same normalised weighted energies for every channel; validates. |
| `ProjectorSpectrum.EnergyIntegrating` | `beam` (CtBeam) | ProjectorSpectrum | Weights E x fluence from each channel spectrum after the bowtie; energies with no weight in any channel are dropped. |
| `ProjectorSpectrum.Detected` | `beam`; `signalPerPhoton` (Func<double,double>) | ProjectorSpectrum | Weights fluence x signal-per-photon (evaluated once per beam energy); drops unused energies; normalises per channel. |
| `ProjectorSpectrum.Normalised` | `w`; `name` | double[] | Validates finite non-negative weights with positive sum and divides by the sum. |
| `Sinogram` (class) | `rowZMm`; `views`; `channels` | - | All-zero float sinogram; ArgumentException unless at least one row, view and channel. Properties `RowZMm`, `Views`, `Channels`, `Values`. |
| `Sinogram.this[row, view, channel]` | indices | float | Value at the index. |
| `Sinogram.Index` | `row`, `view`, `channel` | long | Flat index. |
| `Sinogram.Clone` | - | Sinogram | Deep copy. |
| `Sinogram.Rows` | `first`; `count` | Sinogram | Copy of a row range with its z positions; ArgumentOutOfRange if outside. |

### RebinWeights.cs

`Olympus.Simulation/Physics/Ct/RebinWeights.cs` · 92 lines

Internal read-only view of the fan-to-parallel rebinner's taps ray by ray, so `NoiseVarianceMap` can carry fan-ray variances to parallel samples: each parallel sample is a weighted sum of at most `MaxRaysPerBin` fan rays (two adjacent fan views per tap).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RebinWeights` (class, internal) | - | - | Constants `FirstAngleRad`; private ray-per-tap, shared-view-span and rounding constants. |
| `RebinWeights..ctor` (private) | `taps` (FanToParallelTaps) | - | Computes `MaxRaysPerBin` (2 x the largest tap count) and `ViewLagsSharingRays` from the view step. |
| `RebinWeights` properties | - | - | `Bins`, `BinSpacingMm`, `FanViews`, `Channels`, `ParallelViews`, `ViewStep`, `MaxRaysPerBin`, `ViewLagsSharingRays`, `FirstBinMm`. |
| `RebinWeights.AngleRad` | `view` | double | theta of a parallel view (pi/2 start, pi per half turn). |
| `RebinWeights.For` | `geometry` | RebinWeights | Wraps `FanToParallelRebinning.Taps(geometry)`. |
| `RebinWeights.Rays` | `view`; `bin`; `keys` (Span<int>); `weights` (Span<double>) | int - count | Fills fan-ray keys (fan view x channels + channel) and linear-interpolation weights for the sample's taps (two fan views per tap, wrapping); a ray may appear more than once. |
| `RebinWeights.Mod` | `a`, `n` | int | Non-negative modulus. |

### ScatterCorrection.cs

`Olympus.Simulation/Physics/Ct/ScatterCorrection.cs` · 103 lines

Kernel-based scatter correction applied to a measured line-integral sinogram before reconstruction, plus the inverse operation that adds a scatter map to primary projections. Declares the options record and the static `ScatterCorrection`. Works in intensity space (I = exp(-p) relative to the blank), estimates scatter per coarse detector bin on every ViewStride-th view with `KernelScatter`, interpolates linearly in view angle (wrapping around the rotation) and per row/channel from the coarse bins, and subtracts it with a floor so the log stays finite. No persistence.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ScatterCorrectionOptions` (sealed record) | - | - | State properties: `Enabled` (default true), `Iterations` (3, fixed-point iterations), `ViewStride` (8, views between estimates), `MinCorrectedFraction` (0.01, floor as fraction of measured intensity), `MaxDegreeOfParallelism` (0 or less = all cores). |
| `ScatterCorrection.Apply` | `measured` (Sinogram) - line integrals; `table` (ScatterKernelTable); `options` (ScatterCorrectionOptions?); `cancellationToken` | Sinogram - corrected copy | Clones the input; returns the plain clone when disabled. Otherwise validates options (ArgumentOutOfRangeException), estimates scatter serially for views 0, stride, 2 stride, ... from `KernelScatter.CoarseTransmission` via `EstimateScatter`, then in `Parallel.For` over views interpolates the two bracketing coarse estimates (view index wraps: the last bracket ends at `views`), expands each to channels with `KernelScatter.InterpolateRow` and writes -ln(max(I - s, MinCorrectedFraction*I)) per sample. |
| `ScatterCorrection.EstimateScatter` | `table` (ScatterKernelTable); `measured` (double[]) - measured coarse transmission per bin; `options` | double[] - scatter-to-blank per coarse bin | Fixed-point iteration: t starts as the measured transmission; each pass s = `KernelScatter.EstimateView(table, t)` then t = max(measured - s, f*measured). Returns the last s (zeros if Iterations is 0). |
| `ScatterCorrection.AddScatter` | `primary` (Sinogram); `scatterToBlank` (ReadOnlySpan<float>) - same layout as the sinogram | Sinogram - new sinogram | ArgumentException when lengths differ. p' = -ln(exp(-p) + max(0, s)) per value. |

### SiemensStyleIr.Admire.cs

`Olympus.Simulation/Physics/Ct/SiemensStyleIr.Admire.cs` · 250 lines

The ADMIRE-style half of the Siemens-style iterative reconstruction engine (partial static class `SiemensStyleIr`). Reconstructs each output slice from its own stack of thin sub-slices: seed and raw-data loops (in `AdmireStart`, another file) with count-weighted high-pass residuals, then image loops with fidelity to the master volume and an N26 edge-preserving prior, finally averaging the stack into the slice. Holds the ADMIRE constants, the low-pass L gain, the ray-weight computation, loop planning and the FFT low-pass helper. In-memory only.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| Constants | - | - | `AdmireFidelity` 0.2, `AdmireMaxKappa` 2(1 - tau0 gamma), `AdmireSubSliceMm` 1.25, `MinRayWeight` 0.1, `ObjectLineIntegral` 0.02, `LowPassOrder` 8, `LowPassOverRho10` (= `KernelCalibrator.TaperEndOverStop`). |
| `SiemensStyleIr.AdmireFidelityPerLoop` | `imageLoops` (int) | double - gamma per image loop | gamma * 8 / max(8, imageLoops): keeps the total fidelity constant when the rule picks more loops. |
| `SiemensStyleIr.AdmireLowPassGain` | `cyclesPerMm` (double); `rho10LpPerCm` (double) | double - gain 0..1 | Butterworth of order 8: 1/(1+u^16) with u = f(lp/cm) / (1.5 rho10). |
| `SiemensStyleIr.AdmireLowPassRho10LpPerCm` | `kernel` (KernelCalibration); `pixelMm` (double) | double - lp/cm | Reached rho10 of the kernel, capped at the pixel Nyquist frequency when the engine's window is a `PixelLimitedKernel`. |
| `SiemensStyleIr.AdmireRayWeights` (2 args) | `data` (ParallelSinogram); `parallelVariance` (ParallelSinogram) | float[] - weight per ray | Treats the whole stack as one slice (subSlicesPerSlice = row count); ArgumentNullException for null data. |
| `SiemensStyleIr.AdmireRayWeights` (3 args) | `data`; `parallelVariance`; `subSlicesPerSlice` (int) | float[] - W = clip(sqrt(Vmed/V), 0.1, 1) per ray (1 where variance is 0) | Per group of subSlicesPerSlice rows takes the median variance over object rays (line integral above 0.02 and positive variance); a group with no object ray (an all-air slice) gets weight 1 throughout, no count weighting (A13-01); throws ArgumentException on layout mismatch, ArgumentOutOfRangeException when rows do not split into whole slices. |
| `SiemensStyleIr.PlanAdmire` (internal) | `kernel`; `grid` (ReconstructionGrid); `rawLoops` (int); `imageLoops` (int?); `kappa` (double) | IrLoopPlan | Ni from the setting or `ImageLoopsFor` at the engine's rho50; beta = kappa/(tau0 * 4 * weight sum of the N26 prior); carries the limited note and noise-ratio basis. |
| `SiemensStyleIr.ReconstructAdmireMu` | `subSlices` (ParallelSinogram) - sub-slices as rows; `variance` (float[]) - sub-slices x pixels, positive; `rayWeights` (float[]); `grid`; `kernel`; `settings` (SiemensStyleIrSettings, profile must be AdmireStyle); `subSlicesPerSlice` (int); `table` (IrStrengthTable?); `maxThreads`; `progress`; `cancellationToken` | float[] - mu image (1/mm), slices x pixels | Validates arguments (ArgumentException / ArgumentOutOfRangeException), picks kappa (settings or table via `AdmireTableKappa`), plans, then per output slice copies that slice's variance and weights, runs `AdmireStart.Run`, `FinishAdmire`, and averages with `Combine`. Reports progress after each loop. |
| `SiemensStyleIr.AdmireTableKappa` (internal) | `kernel`; `pixelMm`; `settings`; `subSlicesPerSlice`; `table` | double - kappa | Requires the table's ADMIRE entry to be calibrated for the same sub-slice count (ArgumentException otherwise) and returns `settings.EffectiveKappa`. |
| `SiemensStyleIr.FinishAdmire` (internal) | `x` (double[][]) - stack x pixels, updated in place; `master` (double[][]); `variance` (float[]); `grid`; `plan`; `maxThreads`; `loopDone` (Action); `cancellationToken` | void | For each image loop copies x to a float image, computes the N26 prior gradient, and updates x -= fidelity (x - master) + step * variance * gradient. |
| `SiemensStyleIr.Combine` (internal) | `x` (double[][]); `pixels` (int); `perSlice` (int) | float[] - slices x pixels | Averages each group of perSlice sub-slices. |
| `SiemensStyleIr.LowPass` (internal) | `residual` (double[]) views x bins; `low` (double[]) output; `views`, `bins` (int); `gain` (double[]) per FFT bin; `maxThreads`; `cancellationToken` | void | Per view (parallel, thread-local FFT buffers): zero-pad, forward real FFT, multiply by gain, inverse FFT, copy the first `bins` samples to `low`. |

### SiemensStyleIr.cs

`Olympus.Simulation/Physics/Ct/SiemensStyleIr.cs` · 293 lines

Core of the SAFIRE-style Siemens-style iterative engine: settings record, loop planning, per-slice loop (seed, raw-data loops with the I-kernel, image loops with the edge-preserving prior), the fan-beam entry point and the plan record. Images are in 1/mm per slice; HU calibration is the caller's. Slices are processed sequentially, progress is reported per loop.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IrProfile` (enum) | - | - | `SafireStyle`, `AdmireStyle`. |
| `SiemensStyleIrSettings` (sealed record) | `Strength` (3), `RawLoops` (2), `ImageLoops` (null = rule), `Kappa` (null = from strength), `Profile`, `KappaScale` (1.0) | - | Settings. Constants `MinStrength` 1, `MaxStrength` 5, `DefaultStrength` 3, `DefaultRawLoops` 2, `MaxKappa` 2. |
| `SiemensStyleIrSettings.MaxKappaFor` | `profile` (IrProfile) | double | 2 for SAFIRE-style, `AdmireMaxKappa` (1.6) for ADMIRE-style. |
| `SiemensStyleIrSettings.Validate` | - | void; throws ArgumentOutOfRangeException | Strength in 1-5; RawLoops even and at least 2; ImageLoops non-negative multiple of RawLoops; Kappa within [0, 2] and within the profile's maximum; KappaScale positive and finite; known profile. |
| `SiemensStyleIrSettings.EffectiveKappa` | `kernel` (KernelCalibration); `pixelSpacingMm` (double); `table` (IrStrengthTable?) | double | Returns the explicit Kappa, else the strength table's kappa for profile, kernel, pixel, strength and the loop count in use (the setting or `ImageLoopsFor`) times KappaScale, capped at the profile's maximum. |
| `SiemensStyleIrSettings.KeyText` | - | string | Cache-key text of profile, strength, loops and either kappa or the built-in table identity with KappaScale (invariant culture). |
| `SiemensStyleIr.ImageLoopsFor` | `rho50LpPerCm`; `pixelSpacingMm`; `rawLoops` (int) | int - Ni | 8 x max(1, (0.32/(rho50 x pixel))^2) rounded up to a multiple of rawLoops (with a 1e-9 slack); ArgumentOutOfRangeException for non-positive inputs. |
| `SiemensStyleIr.Plan` | `kernel`; `grid`; `settings`; `table` | IrLoopPlan | Validates settings and calls `PlanFor` with `EffectiveKappa`. |
| `SiemensStyleIr.PlanFor` (internal) | `kernel`; `grid`; `rawLoops`; `imageLoops` (int?); `kappa` | IrLoopPlan | Ni from setting or rule; beta = kappa/(tau0 x 4 x weight sum of the in-plane 8-neighbour prior); limited note and noise-ratio basis. |
| `SiemensStyleIr.ReconstructMu` (fan overload) | `fan` (Sinogram); `geometry`; `fanVariance` (Sinogram); `grid`; `kernel`; `settings`; `maxThreads`; `progress`; `cancellationToken` | float[] - mu image | Validates, rebins to parallel geometry (5 % of progress), computes the coarse noise map with the engine's window (20 %), then calls the parallel overload with scaled progress. |
| `SiemensStyleIr.ReconstructMu` (parallel overload) | `data` (ParallelSinogram); `variance` (float[]); `grid`; `kernel`; `settings`; `maxThreads`; `progress`; `cancellationToken` | float[] | Public wrapper over the internal overload with no decorator. |
| `SiemensStyleIr.ReconstructMu` (internal) | adds `decorate` (Func<IIrOperators, IIrOperators>?) | float[] | Plans, checks the variance map, builds the I-kernel (may throw `IrKernelRefusedException`) and Joseph projector, then per slice builds the operators (optionally decorated), copies that slice's variance and runs `RunSlice`; stores the slice in the output. |
| `SiemensStyleIr.RunSlice` (internal) | `ops`; `plan`; `variance` (float[]); `x` (double[]); `loopDone`; `cancellationToken` | void | Checks sizes then `StartSlice` followed by `FinishSlice`. |
| `SiemensStyleIr.StartSlice` (internal) | `ops`; `x`; `loopDone`; `cancellationToken` | void | The beta-independent part: seed plus the first raw-data loop. |
| `SiemensStyleIr.FinishSlice` (internal) | `ops`; `plan`; `variance`; `x`; `loopDone`; `cancellationToken` | void | For each raw loop (after the first, run the raw loop) runs Ni/Nr image loops x -= tau0 beta sigma^2 gradient. |
| `SiemensStyleIr.RawLoop` (private) | `ops`; `x`; `residual`; `loopDone`; `cancellationToken` | void | Residual = data - P x, then x += F_C(residual). |
| `SiemensStyleIr.CheckVariance` (private) | `variance`; `expected` (long) | void | ArgumentException unless the length matches and every value is positive and finite. |
| Constants | - | - | `StepSize` 1, `BaseImageLoops` 8, `ReferenceRho50TimesPixel` 0.32, private `RebinShare` 0.05, `NoiseShare` 0.20, `RoundingSlack` 1e-9. |
| `IrLoopPlan` (sealed record) | `RawLoops`, `ImageLoops`, `PriorWeight`, `LimitedNote?`, `NoiseRatioBasis?` | - | Computed `ImageLoopsPerRawLoop` = Ni/Nr and `LoopsPerSlice` = 1 + Nr + Ni. |

### SiemensStyleIr.Kernel.cs

`Olympus.Simulation/Physics/Ct/SiemensStyleIr.Kernel.cs` · 96 lines

Part of the iterative engine: chooses which kernel window the engine runs on a given pixel size, and builds the I-kernel, text notes and prior settings that depend on it. Declares the rest of the partial `SiemensStyleIr` kernel helpers and `IrKernelRefusedException`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SiemensStyleIr.EngineKernel` | `kernel` (KernelCalibration); `pixelMm` (double) | IKernelWindow | `PixelLimitedKernel.For`: the kernel itself or a pixel-Nyquist-limited window; a new limited window object (with its rho50 search) on each call. |
| `SiemensStyleIr.EngineRho50LpPerCm` | `kernel`; `pixelMm` | double - lp/cm | Reached rho50 of the limited window, else the kernel's aim rho50. |
| `SiemensStyleIr.HuberReferencePixelMm` | - | const 0.45 | Pixel size where the Huber knee equals delta noise SDs. |
| `SiemensStyleIr.HuberDeltaFor` | `pixelMm` (double) | double | Default Huber delta x pixelMm / 0.45. |
| `SiemensStyleIr.PriorFor` | `neighbourhood` (PriorNeighbourhood); `pixelMm` | EdgePreservingPrior | Prior with the pixel-scaled Huber knee. |
| `SiemensStyleIr.NoiseRatioBasis` | `kernel`; `pixelMm` | string - e.g. "FBP with Br48 limited to 0.7 mm pixels (MTF50 4.6 lp/cm)" | Text naming what the strength's noise ratio is measured against (invariant culture). |
| `SiemensStyleIr.LimitedNote` | `kernel`; `pixelMm` | string? | The window's note, null when not limited. |
| `SiemensStyleIr.IKernelFor` | `kernel`; `pixelMm`; `binSpacingMm` (double); `rawLoops` (int) | IterativeKernel | `IterativeKernel.For` on the engine window; any InvalidOperationException (including one from `EngineKernel`) becomes `IrKernelRefusedException` naming kernel and pixel size. |
| `IrKernelRefusedException` (sealed class, InvalidOperationException) | ctor: `kernel` (string), `pixelMm` (double), `reason` (string) | - | Message says the kernel cannot be reconstructed iteratively on that pixel size and what to change; properties `Kernel`, `PixelMm`. |

### SiemensStyleIr.Noise.cs

`Olympus.Simulation/Physics/Ct/SiemensStyleIr.Noise.cs` · 118 lines

Noise model of the iterative engine: the variance map sigma_i^2 of FBP with the calibrated kernel, computed exactly on a coarse grid and interpolated, floored per slice, and the folding of the water beam-hardening correction into ray variances. Partial `SiemensStyleIr`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| Constants | - | - | `VarianceFloorFraction` 1e-3, `CoarseNoiseMapFactor` 4, private `SlopeStepFraction` 1e-4 and `MinSlopeStep` 1e-6. |
| `SiemensStyleIr.NoiseVariance` | `fanVariance` (Sinogram); `geometry`; `kernelA` (IKernelWindow); `grid`; `maxThreads`; `cancellationToken` | float[] - slices x rows x columns, (1/mm)^2 | Gets the parallel sampling from `NoiseVarianceMap.ParallelSampling`, computes the map with the ramp response of kernelA, then `FloorVariance`. |
| `SiemensStyleIr.NoiseVarianceCoarse` | same as `NoiseVariance` | float[] on `grid` | Computes the map on a grid 4x coarser (one extra coarse pixel each side, same centre), bilinearly interpolates onto `grid` (clamped at the edges) and floors again. |
| `SiemensStyleIr.FloorVariance` | `variance` (float[]) edited in place; `pixelsPerSlice` (int) | void | Per slice raises values below 1e-3 x median of the positive finite values (and non-finite values) to that floor; throws ArgumentException if a slice has no positive value or the layout is not whole slices. |
| `SiemensStyleIr.FoldWaterCorrection` | `fanVariance` (Sinogram); `meanLineIntegrals` (Sinogram); `correction` (WaterBeamHardeningCorrection) | Sinogram - folded variance | For each ray estimates dL/dp by a central difference of `WaterLengthMm(channel, p)` and multiplies the variance by (mu_ref * slope)^2 (delta method); the channel is `index % Channels`. ArgumentException on layout mismatch. |

### SiemensStyleIr.Operators.cs

`Olympus.Simulation/Physics/Ct/SiemensStyleIr.Operators.cs` · 104 lines

The seam between the iterative loops and the physics operators for one slice. `IIrOperators` lists the four operator calls the loop needs (seed, residual, filtered backprojection add, prior gradient) so tests can count or gate them; `JosephIrOperators` is the real implementation.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IIrOperators` (internal interface) | - | - | Members `Pixels`, `ResidualLength`, `Seed`, `Residual`, `AddFiltered`, `PriorGradient`. |
| `JosephIrOperators` (internal sealed class) | ctor: `data` (ParallelSinogram), `slice` (int), `projector` (ParallelJosephProjector), `iKernel` (IKernelWindow), `grid`, `prior` (EdgePreservingPrior), `maxThreads` | - | Allocates a one-row work sinogram, a per-view buffer and a float image buffer. |
| `JosephIrOperators.Pixels` / `ResidualLength` | - | int | Matrix squared / views x bins. |
| `JosephIrOperators.Seed` | `image` (double[]) out; `cancellationToken` | void | Copies the slice's data into the work sinogram, ramp-filters with the I-kernel, backprojects and stores the result in `image`. |
| `JosephIrOperators.Residual` | `image` (double[]); `residual` (double[]) out; `cancellationToken` | void | Per view forward-projects the image with the Joseph projector and sets residual = data - projection; checks cancellation per view. |
| `JosephIrOperators.AddFiltered` | `residual` (double[]); `image` (double[]) updated; `cancellationToken` | void | Loads the residual into the work sinogram, filter-backprojects, adds to the image. |
| `JosephIrOperators.PriorGradient` | `image`; `variance` (float[]); `gradient` (double[]) out; `cancellationToken` | void | Converts the image to float and calls `EdgePreservingPrior.Gradient` for one slice. |
| `JosephIrOperators.FilterAndBackproject` (private) | `cancellationToken` | float[] - image | `RampFilter.Apply` of the work sinogram with the I-kernel, then `PixelDrivenBackprojection.Backproject`. |

### SiemensStyleIrNames.cs

`Olympus.Simulation/Physics/Ct/SiemensStyleIrNames.cs` · 61 lines

Static helper for the names an iterative image carries: profile display name, the DICOM Convolution Kernel value and the series-description suffix. All ASCII.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SiemensStyleIrNames.MethodFamily` | - | const "Siemens-style iterative" | Text written in the Olympus private DICOM block. |
| `SiemensStyleIrNames.ProfileName` | `profile` (IrProfile) | string | "SAFIRE-style" or "ADMIRE-style"; ArgumentOutOfRangeException otherwise. |
| `SiemensStyleIrNames.ConvolutionKernel` | `kernelName` (string) - with or without "-style" | string - e.g. "Br40f-style" or "I30f-style" | Strips the suffix, parses with the built-in table; invalid names throw ArgumentException; an older-scheme FBP letter becomes its iterative twin (B to I, H to J, D to Q, U to V); the result always ends in "-style". |
| `SiemensStyleIrNames.SeriesSuffix` | `kernelShortName` (string); `strength` (int 1-5); `profile` | string - "Br40 S3 SAFIRE-style" | Builds the series-description suffix (invariant culture); validates strength. |
| `SiemensStyleIrNames.IterativeTwin` (private) | `fbpLetter` (char) | char | Letter mapping, unchanged for other letters. |

### SpectralQuadrature.cs

`Olympus.Simulation/Physics/Ct/SpectralQuadrature.cs` · 251 lines

Reduces a per-channel 1 keV detected spectrum to 16-32 Gauss quadrature nodes for faster projection. Uses the variable t = mu_water(E) so polyenergetic water transmission is a Laplace transform of a discrete measure; the Gauss rule comes from a Lanczos-built Jacobi matrix diagonalised by the implicit QL method (Golub-Welsch). The node count is chosen adaptively (16, 20, 24, 28, 32) by comparing line integrals over water, bone, PMMA and polyethylene paths. Used by the CT pipeline when `UseSpectralQuadrature` is set and by `WaterBeamHardeningCorrection` (for `LineIntegral`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| Constants | - | - | `MinNodes` 16, `MaxNodes` 32, `NodeStep` 4, `CheckStepMm` 10, `LineIntegralTolerance` 2e-5; `CheckPaths` = (water 400 mm, cortical bone 100, PMMA 300, polyethylene 300). |
| `SpectralQuadrature.Reduce` | `full` (ProjectorSpectrum) - must have shared energies; `nodes` (int?) - fixed count or null for adaptive | ProjectorSpectrum - per-channel reduced spectrum | Throws on null or non-shared grid (ArgumentException), nodes below 1, or non-decreasing mu_water (InvalidOperationException). In parallel over channels keeps energies with positive weight and calls `Rule` or `Adaptive`. |
| `SpectralQuadrature.LineIntegral` | `x` (ReadOnlySpan<double>) - attenuation, 1/mm; `w` (ReadOnlySpan<double>) - weights; `lengthMm` (double) | double - -ln(sum w exp(-x L)) | Polyenergetic line integral of a discrete measure. |
| `SpectralQuadrature.Rule` (private) | `x`, `w` (double[]); `n` (int); `energies`, `t` (double[]) | (double[] EnergiesKeV, double[] Weights) | n-point Gauss rule in t, with nodes mapped back to energies by `EnergyAt`. |
| `SpectralQuadrature.Adaptive` (private) | `x`, `w`, `energies`, `t`, `mu`, `gridMu` | (energies, weights) | Tries node counts from 16 to 32 and returns the first whose worst path error is within tolerance (or the first with n at least the number of points); otherwise the 32-node rule. |
| `SpectralQuadrature.PathError` (private) | `w`, `mu`, `nodeE`, `nodeW`, `energies`, `gridMu` | double | Worst absolute difference between the node and full-grid line integrals over every check path, for lengths from 0 in 10 mm steps; node mu by log-log interpolation. |
| `SpectralQuadrature.Interpolate` (private) | `e` (double); `energies`, `values` (double[]) | double | Log-log interpolation of values at energy e (binary search; clamps the bracket). |
| `SpectralQuadrature.EnergyAt` (private) | `tk` (double); `energies`, `t` (double[]) | double - keV | Inverts the decreasing table t(E) by log-log interpolation; clamps to the grid ends. |
| `SpectralQuadrature.Gauss` | `x` (ReadOnlySpan<double>) points; `w` (ReadOnlySpan<double>) weights; `n` (int) | (double[] Nodes, double[] Weights) | n at least the point count returns the sorted measure itself (weights normalised). Otherwise Lanczos with full re-orthogonalisation (2 passes) builds alpha/beta (stops early on breakdown) and `JacobiEigen` gives nodes ascending and weights summing to 1. ArgumentException on empty or mismatched input. |
| `SpectralQuadrature.Dot` (private) | `a`, `b` (double[]) | double | Dot product. |
| `SpectralQuadrature.JacobiEigen` (private) | `diag`, `offDiag` (double[]) | (double[] Nodes, double[] Weights) | Implicit QL (tqli) on the symmetric tridiagonal matrix accumulating eigenvectors; weights are the squared first components, normalised; nodes sorted ascending. InvalidOperationException if QL fails to converge in 60 iterations. |

### SubRayPattern.cs

`Olympus.Simulation/Physics/Ct/SubRayPattern.cs` · 102 lines

Immutable description of the sub-ray sampling of one detector channel: equal-weight midpoints across the detector aperture (box) times Gauss-Hermite points across the Gaussian focal spot. The analytic projector (CPU and GPU) averages the sub-rays' intensities with these weights. Default 5 x 5.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SubRayPattern` (sealed class) | ctor: `detectorCount`, `focalCount` (int 1-32); `channelPitchRad` (double) - angular width spanned by the detector sub-rays; `focalSpotFwhmMm` (double) | - | Throws ArgumentOutOfRangeException outside 1-32. Detector offsets are ((k+0.5)/n - 0.5) x width; focal offsets are Gauss-Hermite nodes x sigma = FWHM/2.355; weights from `GaussHermite`. |
| Constants | - | - | `DefaultDetectorCount` 5, `DefaultFocalCount` 5, `FwhmPerSigma` 2 sqrt(2 ln 2). |
| State properties | - | - | `DetectorCount`, `FocalCount`, `DetectorOffsetsRad`, `FocalOffsetsMm`, `FocalWeights`. |
| `SubRayPattern.GaussHermite` | `n` (int) | (double[] Nodes, double[] Weights) | n-point rule for the standard normal. n=1 gives {0},{1}. Otherwise scans 3989 steps over +-(sqrt(4n+2)+1) for sign changes of He_n, bisects each, takes weights 1/(n h_{n-1}^2) and normalises to sum 1; InvalidOperationException when the root count is not n. |
| `SubRayPattern.He` (private) | `n` (int); `x` (double) | double | Probabilists' Hermite polynomial He_n(x)/sqrt(n!) by the scaled three-term recurrence. |

### SupportGrid.cs

`Olympus.Simulation/Physics/Ct/SupportGrid.cs` · 153 lines

Support-grid wrapper for the iterative engines: the raw-data loops project the image, so the image grid must contain the whole object even when the field of view is smaller. Computes the object's support radius from the sinogram, grows the field's lattice symmetrically to cover it, reconstructs there, and crops back to the field. Provides the per-slice drivers `ReconstructAdmireMu` and `ReconstructSafireMu` used by `CtAcquisitionPipeline` (Iterative stage), and the shared noise-map helper.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SupportGrid.MarginMm` | - | const 4.0 | Margin added to the support radius. |
| `SupportGrid.SupportRadiusMm` | `data` (ParallelSinogram) | double - mm | Largest \|s\| of any ray (all rows, views, bins) whose line integral exceeds `SiemensStyleIr.ObjectLineIntegral`; 0 if none. |
| `SupportGrid.For` | `data` (ParallelSinogram); `field` (ReconstructionGrid) | ReconstructionGrid | Required matrix = ceil(2 (radius + margin + max(\|cx\|, \|cy\|)) / pixel); returns the field if it suffices, else the field with Matrix grown to the same parity so pixel centres coincide. |
| `SupportGrid.Crop` | `image` (float[]); `support`, `field` (ReconstructionGrid); `slices` (int) | float[] - field part | Validates that the support is the field's lattice grown symmetrically (same spacing and centre, even difference) and that the image length matches; copies the central m x m rows of every slice. ArgumentException otherwise. |
| `SupportGrid.ReconstructAdmireMu` | `fanSubSlices` (Sinogram); `geometry`; `fanVariance` (Sinogram); `field`; `kernel`; `settings`; `subSlicesPerSlice` (int); `table` (IrStrengthTable?); `maxThreads`; `cancellationToken`; `progress` | float[] - mu (1/mm), one slice per sub-slice group, on the field | Validates arguments, then via `PerSlice` for each output slice: extracts its sub-slices, rebins data and variance, chooses the support grid, builds the noise map (`SliceNoiseVariance`) and ray weights, calls `SiemensStyleIr.ReconstructAdmireMu`, crops to the field when the support differs. |
| `SupportGrid.ReconstructSafireMu` | `fan` (Sinogram); `geometry`; `fanVariance`; `field`; `kernel`; `settings`; `maxThreads`; `progress`; `cancellationToken` | float[] - mu (1/mm) on the field | Per slice: rebin the row, support grid, coarse noise map, `SiemensStyleIr.ReconstructMu`, crop. |
| `SupportGrid.PerSlice` (private) | `slices` (int); `field`; `progress`; `reconstructSlice` (Func<int, IProgress<double>?, float[]>) | float[] | Runs the delegate for each slice with a `ScaledProgress` share and stacks the results (one field image each). |
| `SupportGrid.SliceNoiseVariance` (internal) | `fanVariance` (Sinogram); `geometry`; `kernelA`; `grid`; `subSlicesPerSlice` (int); `maxThreads`; `cancellationToken` | float[] - rows x pixels | Averages each slice's sub-slice ray variances into one sinogram row, computes `NoiseVarianceCoarse` for it and copies that map to every sub-slice of the slice. ArgumentOutOfRangeException when rows do not split. |

### WaterBeamHardeningCorrection.cs

`Olympus.Simulation/Physics/Ct/WaterBeamHardeningCorrection.cs` · 85 lines

First-order water beam-hardening correction per detector channel. The constructor tabulates, per channel, the polyenergetic line integral of water (air-calibrated) for lengths 0..600 mm in 2 mm steps; `WaterLengthMm` inverts it by binary search and linear interpolation (linear extrapolation beyond both ends) and `Apply` replaces each value by mu_ref x L. Also used by `SiemensStyleIr.FoldWaterCorrection` for the variance. Immutable after construction.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `WaterBeamHardeningCorrection` (sealed class) | ctor: `spectrum` (ProjectorSpectrum); `referenceMuPerMm` (double); `world` (PhantomMaterial?) - the surrounding material (default air); `maxThreads` (int) | - | Throws for null spectrum or non-positive mu_ref. Builds the per-channel tables in parallel from (mu_water - mu_world)(E) at the channel's energies and weights via `SpectralQuadrature.LineIntegral`. |
| Constants | - | - | `MaxWaterMm` 600, `StepMm` 2. |
| `WaterBeamHardeningCorrection.ReferenceMuPerMm` | - | double | mu_ref, 1/mm. |
| `WaterBeamHardeningCorrection.WaterLengthMm` | `channel` (int); `p` (double) - line integral | double - water-equivalent length, mm | p at or below 0 uses the first segment's slope; at or beyond the table end extrapolates with the last slope; otherwise binary-searches the table and interpolates linearly. |
| `WaterBeamHardeningCorrection.Apply` | `sinogram` (Sinogram); `cancellationToken` | Sinogram - corrected copy | ArgumentException if the channel count differs. Parallel over row x view pairs, each value becomes mu_ref x `WaterLengthMm(channel, value)`. |
| `WaterBeamHardeningCorrection.Threads` (private) | `maxThreads` (int) | int | maxThreads when positive else the processor count. |

### ZInvariantRows.cs

`Olympus.Simulation/Physics/Ct/ZInvariantRows.cs` · 100 lines

Finds which detector rows cut the same z-invariant cross-section of a synthetic phantom so one noise-free sinogram can be shared by those rows. Collects the leaves of every region's CSG tree; boxes and cylinders whose axis is exactly the scanner z axis are z-prisms; all other leaves (ellipsoids, spheres, tilted shapes) are "not prisms" with their z bounds. Two rows share when they cut exactly the same set of prisms and nothing else; rows touching a prism's end face (within 1e-6 mm) or cutting a non-prism leaf are cast alone.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ZInvariantRows.FaceMarginMm` | - | const 1e-6 | End-face margin. |
| `ZInvariantRows.Leaf` (private record) | `Prism` (bool), `ZMinMm`, `ZMaxMm` (double) | - | One CSG leaf's z-extent and whether it is a z-prism. |
| `ZInvariantRows.Representatives` | `phantom` (PhantomDefinition); `placement` (PhantomPlacement); `rowsZMm` (IReadOnlyList<double>) | int[] - per row, index of the first row with the same cross-section (itself when first or alone) | Builds the leaf list from all regions, then for each row builds a signature of the cut leaf indices and maps equal signatures to the first row, except rows that are alone. |
| `ZInvariantRows.Collect` (private) | `spec` (SolidSpec); `parent` (Transform3); `into` (List<Leaf>) | void | Recurses through union, intersection and difference nodes composing transforms; adds a prism leaf for box/cylinder specs and a non-prism leaf with the built solid's bounds for anything else. |
| `ZInvariantRows.Prism` (private) | `toWorld` (Transform3); `halfZMm` (double); `spec` | Leaf | A prism when the local z axis maps exactly onto +-z and local x/y have zero z component (exact zeros), with z range centre +- halfZ; otherwise a non-prism leaf from `BoundsOf`. |
| `ZInvariantRows.BoundsOf` (private) | `toWorld`; `spec` | Box3 | Bounds of a box or elliptic cylinder under the transform; ArgumentOutOfRangeException for other specs. |
| `ZInvariantRows.NotPrism` (private, 2 overloads) | `solid` (ISolid) or `bounds` (Box3) | Leaf | Non-prism leaf with the bounds' z range; an empty bounds gives a leaf that is never cut. |

## Olympus.Simulation/Physics/Ct/ReconKernels

| File | Lines |
|---|---|
| [IKernel.cs](#ikernelcs) | 270 |
| [IReconKernel.cs](#ireconkernelcs) | 23 |
| [KernelCalibration.cs](#kernelcalibrationcs) | 157 |
| [KernelCalibrator.cs](#kernelcalibratorcs) | 386 |
| [KernelCatalogue.cs](#kernelcataloguecs) | 82 |
| [KernelName.cs](#kernelnamecs) | 328 |
| [PixelLimitedKernel.cs](#pixellimitedkernelcs) | 99 |
| [ResolutionIndex.cs](#resolutionindexcs) | 49 |
| [SiemensStyleKernel.cs](#siemensstylekernelcs) | 51 |
| [SiemensStyleKernels.cs](#siemensstylekernelscs) | 187 |
| [SiemensStyleTable.cs](#siemensstyletablecs) | 141 |
| [SystemMtf.cs](#systemmtfcs) | 85 |

### IKernel.cs

`Olympus.Simulation/Physics/Ct/ReconKernels/IKernel.cs` · 270 lines

Declares `IterativeKernel`, the I-kernel C of the iterative engine: the apodisation the engine's own FBP uses for its seed and every raw-data loop, chosen so that with no prior the engine's output equals FBP with the kernel A in signal and noise. C is tabulated on 601 radial frequencies from 0 to the bins' Nyquist frequency. It starts from the closed form C = A g(q)/q with q = A M_bp M_P and then, between 0.25 and 0.5 of the pixel Nyquist frequency, blends into a damped fixed-point solution on a model of the pixel lattice (aliases of each lattice frequency inside the Nyquist disc). Instances are cached statically by (window key, pixel, bin spacing, Nr).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IterativeKernel` (class) | - | - | Implements `IKernelWindow`; constants `MaxQ` (2), `RadialBins` (600), `LatticeSamples` (96), `FixedPointIterations` (60), `FormulaBelowFraction` (0.25), `LatticeAboveFraction` (0.5); private damping, tolerance and series thresholds; static `Cache`. |
| `IterativeKernel..ctor` | `kernelA` (IKernelWindow); `pixelSpacingMm`; `binSpacingMm` (> 0); `rawLoops` (even, >= 2) | - | Validates; gets the Joseph response for the pixel size; tabulates A, q and the formula gain on the radial grid; throws InvalidOperationException if the largest q reaches 2; solves on the lattice and throws if the lattice loop transfer reaches 2. |
| `IterativeKernel.For` | `kernelA` (calibrated or pixel-limited window); `pixelSpacingMm`; `binSpacingMm`; `rawLoops` | IterativeKernel | Cached construction keyed by window key, pixel, bin spacing and Nr (ArgumentException for windows without a key). |
| `IterativeKernel` state properties | - | - | `RawLoops`, `PixelSpacingMm`, `BinSpacingMm`, `NyquistCyclesPerMm` (0.5/ds), `LargestQ`, `LargestLoopTransfer`. |
| `IterativeKernel.BackprojectionResponse` | `cyclesPerMm` | double | M_bp = sinc^2(ds f). |
| `IterativeKernel.ProjectorResponse` | `cyclesPerMm` | double | Angle-averaged Joseph response M_P. |
| `IterativeKernel.LoopTransfer` | `q` | double | g(q) = 1 - (1-q)^(1/(Nr+1)), the real odd root also for q > 1. |
| `IterativeKernel.FormulaGain` | `a`; `q` | double | A g(q)/q (series form for \|q\| < 1e-6, 0 for a = 0). |
| `IterativeKernel.FormulaWindowGain` | `cyclesPerMm` | double | Closed-form C without the lattice correction (for comparison). |
| `IterativeKernel.WindowGain` | `cyclesPerMm`; `nyquistCyclesPerMm` | double | Linear interpolation of the tabulated C; ArgumentException if the Nyquist differs from the one built for. |
| `IterativeKernel.SeedAndLoopsGain` | `g` | double | h(g) = (1 - (1-g)^(Nr+1))/g with a series for tiny g. |
| `IterativeKernel.SolveOnLattice` | `a` (double[]); `c` (double[]) - formula gain, updated in place | (double[] Table, double LargestLoopTransfer) | Enumerates lattice frequencies and aliases inside the Nyquist disc with their M_bp M_P response; for 60 damped iterations computes each lattice point's effective loop transfer, the RMS of h per radial bin, and moves C toward the blend of the formula and A/h-bar; returns C and the largest effective transfer. |
| `IterativeKernel.FillRms` | `sum`; `count`; `rms` | void | sqrt(mean h^2) per radial bin, linearly interpolated across empty bins and held beyond the ends; InvalidOperationException if the lattice has no point. |
| `IterativeKernel.TooLarge` | `what`; `value`; `atCyclesPerMm` | InvalidOperationException | Message naming the quantity, its value, frequency and pixel size. |

### IReconKernel.cs

`Olympus.Simulation/Physics/Ct/ReconKernels/IReconKernel.cs` · 23 lines

The two kernel interfaces: `IReconKernel` (a kernel as a recipe asks for it) and `IKernelWindow` (the apodisation window the ramp filter multiplies by).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IReconKernel.Name` | - | string | Name stored with the image / DICOM Convolution Kernel. |
| `IReconKernel.KeyText` | - | string | Stage-key text of every filter-changing parameter. |
| `IKernelWindow.WindowGain` | `cyclesPerMm`; `nyquistCyclesPerMm` | double | Window gain at a frequency for parallel sampling with that Nyquist frequency. |

### KernelCalibration.cs

`Olympus.Simulation/Physics/Ct/ReconKernels/KernelCalibration.cs` · 157 lines

`KernelCalibration` is a Siemens-style kernel calibrated to one simulated unit: the filter window A(f) = T_k(f)/M_sys(f) up to the stop frequency f_s, then a Hann taper to 0 at min(Nyquist, 1.5 f_s). Carries the frequency scale k, stop frequency, peak gain, limited flag, aim rho50, analytic and wire-measured rho50/rho10, and a stage-cache key. `KernelCalibrationState` is the serialisable record the stage cache keeps.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `KernelCalibration` (class) | - | - | Implements `IKernelWindow`. |
| `KernelCalibration..ctor` (internal) | `kernel`; `target`; `system`; `scale`; `stopLpPerCm`; `peakGain`; `limited`; `aimRho50`; `key` | - | Stores the parts and computes the analytic rho50 and rho10 by scanning the reached MTF to the unit's Nyquist frequency. |
| `KernelCalibration` state properties | - | - | `Kernel`, `System`, `FrequencyScale`, `StopLpPerCm`, `PeakGain`, `Limited`, `AimRho50LpPerCm`, `AnalyticRho50LpPerCm`, `AnalyticRho10LpPerCm`, `WireRho50LpPerCm`/`WireRho10LpPerCm` (NaN before the wire check), `WireMeasurements`, `Key`. |
| `KernelCalibration` derived properties | - | - | `CutoffLpPerCm`, `NominalRho50LpPerCm`, `TargetRho50LpPerCm`, `TargetRho10LpPerCm`, `ReachedRho50LpPerCm`/`ReachedRho10LpPerCm` (wire value when measured, else analytic), `TableKeyAtVersion`, `State`, `LimitedNote`, `LimitedSentence` (null unless limited). |
| `KernelCalibration.ReachedMtf` | `lpPerCm` | double | A(f) x M_sys(f). |
| `KernelCalibration.Restore` | `kernel`; `system`; `state` | KernelCalibration | Rebuilds a calibration from stored numbers; analytic readouts recomputed, wire values restored. |
| `KernelCalibration.WindowGain` | `cyclesPerMm`; `nyquistCyclesPerMm` | double | Converts to lp/cm and returns the window gain. |
| `KernelCalibration.ScaledTarget` | `lpPerCm` | double | Target MTF at f/k. |
| `KernelCalibration.WindowGainLpPerCm` | `lpPerCm`; `nyquistLpPerCm` | double | T_k/M_sys up to f_s; beyond, T_k/M_sys(f_s) times a Hann taper ending at min(Nyquist, 1.5 f_s); 0 beyond that. |
| `KernelCalibrationState` (record) | `Key`, `FrequencyScale`, `StopLpPerCm`, `PeakGain`, `Limited`, `AimRho50LpPerCm`, `WireRho50LpPerCm`, `WireRho10LpPerCm`, `WireMeasurements` | - | Stored numbers of a finished calibration. |

### KernelCalibrator.cs

`Olympus.Simulation/Physics/Ct/ReconKernels/KernelCalibrator.cs` · 386 lines

Static calibrator of Siemens-style kernels to a unit: analytic step (stop frequency, gain limit, reachability and the largest frequency scale), then a wire check (a noise-free 0.1 mm wire 3 mm off axis, projected through the unit's continuous aperture and focal spot, rebinned, filtered, backprojected on a 256x256 0.1 mm grid; its MTF gives the reached rho50) with up to two secant corrections of the scale. Results are keyed by `KeyText` and kept by the stage cache.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `KernelCalibrator` (static class) | - | - | Public constants for gain, stop level, taper, rho10 cap, wire geometry and quadrature, `Version` ("kernel-calibrator@2"); private scan step (0.005 lp/cm), bisections (50), scale limits. |
| `KernelCalibrator.KeyText` | `kernel` (SiemensStyleKernel); `system` (SystemMtf) | string | Key from the kernel's short name, table version, calibrator version and the unit blur key. |
| `KernelCalibrator.Analytic` | `kernel`; `system`; `key` (string?) | KernelCalibration | Analytic calibration without the wire: unlimited at k = 1 if reachable, otherwise the largest scale found by bisection (limited). |
| `KernelCalibrator.Calibrate(kernel, system, key, maxThreads, progress, ct)` | as named | KernelCalibration | Full calibration measuring the real wire (rebinned wire sinogram built once, reused per trial via local `Measure`). |
| `KernelCalibrator.Calibrate(..., measureWire, ...)` (internal) | `measureWire` (Func<KernelCalibration, MtfCurve>) | KernelCalibration | Loop of up to three wire measurements; limited kernels are only checked; unlimited ones outside 1 % of the aim get a secant (first a proportional) correction of k, capped at the largest scale meeting all limits (becoming limited there); returns the calibration with the measured wire rho50/rho10. |
| `KernelCalibrator.FirstBelow` | `mtf` (Func<double,double>); `level`; `maxLpPerCm` | double | First frequency where the function falls below the level (0.005 lp/cm scan then 50 bisections); NaN if never. |
| `KernelCalibrator.WireMtf` | `wire` (ParallelSinogram); `window`; `maxThreads`; `cancellationToken`; `wireXMm` | MtfCurve | Filters, backprojects on the wire grid and returns the wire's MTF via `Mtf.Wire`. |
| `KernelCalibrator.WireSinogram` | `system`; `wireXMm`; `maxThreads`; `cancellationToken` | Sinogram | Line integrals of the thin wire averaged over a midpoint rule across the aperture and Gaussian weights across the focal spot (point spacing at most a third of the wire diameter); channels whose rays cannot reach the wire are skipped. |
| `KernelCalibrator.Describe` | `c` (KernelCalibration) | string | One-line invariant-culture summary for logs. |
| `KernelCalibrator.Cross` | `ray`; `wireXMm` | double | Signed distance of a ray from the wire axis. |
| `KernelCalibrator.Build` | `kernel`; `target`; `system`; `scale`; `limited`; `aim`; `key` | KernelCalibration | Constructs a calibration at a scale from `StopOf`. |
| `KernelCalibrator.LargestUnlimitedScale` | `kernel`; `target`; `system` | double | Grows the scale by 1.25 until limited (cap 4), then bisects. |
| `KernelCalibrator.LargestScale` | `kernel`; `target`; `system`; `lo`; `hi` | double | Bisection for the largest unlimited scale; InvalidOperationException if limited at `lo`. |
| `KernelCalibrator.IsLimited` | `target`; `system`; `scale` | bool | Gain/Nyquist bound binds or scaled rho10 exceeds 12.3 lp/cm. |
| `KernelCalibrator.StopOf` | `target`; `system`; `scale` | (Stop, Peak, Bound) | Scans for f_s (target below 0.10, M_sys zero or gain >= 3), refines by bisection, reports the peak gain and whether a limit (not the target level) set it. |
| `KernelCalibrator.StopOf.Stops` (local) | `f` | bool | Stop condition at a frequency. |

### KernelCatalogue.cs

`Olympus.Simulation/Physics/Ct/ReconKernels/KernelCatalogue.cs` · 82 lines

The set of reconstruction kernels a simulated unit offers (generic `FbpKernel`s and Siemens-style families), taken from the unit's kernel lists or, when it lists none, every generic kernel and every modelled family; resolves typed or stored names to an `IReconKernel`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `KernelCatalogue` (class) | - | - | Properties `Unit`, `GenericKernels`, `SiemensStyleFamilies`, `Table`. |
| `KernelCatalogue.For` | `unit`; `table` (SiemensStyleTable?) | KernelCatalogue | Builds the catalogue; ArgumentException for non-CT unit; InvalidDataException for a listed generic kernel Olympus lacks or a family without a modelled shape. |
| `KernelCatalogue.Offers` | `kernel` (IReconKernel) | bool | Generic: listed; Siemens-style: same table and family offered; else false. |
| `KernelCatalogue.TryResolve` | `name` (string?); `reason` (out string?) | IReconKernel? | Generic name (checked against the unit's list), else parses the Siemens-style name; returns null with a reason when it cannot be read, is not modelled, or the family is not offered. |
| `KernelCatalogue.Resolve` | `name` | IReconKernel | As `TryResolve`, throwing ArgumentException with the reason. |

### KernelName.cs

`Olympus.Simulation/Physics/Ct/ReconKernels/KernelName.cs` · 328 lines

Siemens kernel names ("Br40f", older "B30f"/"I30f") as typed values and a never-throwing parser with 1-based error positions, decode lines for the UI, range warnings and "not offered" reasons. Declares `SiemensKernelType`, `KernelName`, `OlderKernelName`, `KernelNameError`, `ParsedKernelName` and the internal `KernelNameParser`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SiemensKernelType` (enum) | - | - | `Body`, `Head`, `Quantitative`, `UltraHighResolution`, `Special`, `Topogram`. |
| `KernelName` (record) | - | - | Type letter, sub-type letter, index and optional scan mode; constants `MaxIndex` (99), `RegularSubType`, `VascularSubType`, three UI note strings. |
| `KernelName..ctor` | `type`; `subType` (char); `index` (0-99); `scanMode` (char?) | - | Validates the sub-type for the type, the index range and a lower-case scan mode (ArgumentOutOfRange otherwise). |
| `KernelName` derived properties | - | - | `TypeLetter`, `Family` ("Br"), `ShortName` ("Br40"), `Text` ("Br40f"), `TypeWord`, `SubTypeWord`; `ToString` = `Text`. |
| `KernelName.WithScanMode` | `scanMode` | KernelName | Copy with another scan mode. |
| `KernelName.Parse` | `text`; `table` | ParsedKernelName | Delegates to `KernelNameParser.Parse` (built-in table by default). |
| `KernelName.Of` | `text`; `table` | KernelName | The kernel a text names or maps to; FormatException with the parser's message otherwise. |
| `KernelName.ScanModeMeaning` | `mode` (char) | string? | Description of f, s, h, u; null otherwise. |
| `KernelName.LetterOf` / `.TypeOf` | `type` / `letter` | char / SiemensKernelType? | Type to letter and back. |
| `KernelName.HasSubType` / `.SubTypeList` | `type`, `subType` / `type` | bool / string | Sub-type membership and "r, f, v, l" list. |
| `KernelName.TypeWordOf` | `type` | string | Type in words. |
| `OlderKernelName` (record) | `Letter`, `Digits`, `ScanMode` | - | Older-scheme name; properties `Text`, `IsIterative` (I, J, Q, V), `FbpTwinLetter`, `MappingKey`, `RegionWord`. |
| `KernelNameError` (record) | `Position`, `Message` | - | 1-based position and user message. |
| `ParsedKernelName` (record) | `Text`, `Kernel`, `Older`, `Error`, `Warning`, `NotOfferedReason`, `DecodeLines` | - | Parse result; `IsValid` (no error) and `IsOffered` (valid, has a kernel, no reason). |
| `KernelNameParser.Parse` | `text`; `table` | ParsedKernelName | Trims, drops "-style", validates the type letter, then routes to the current or older scheme depending on the second character. |
| `KernelNameParser.ParseCurrent` | `s`; `first`; `table` | ParsedKernelName | Reads sub-type, two-digit index, optional scan mode, rejects trailing text; builds decode lines, range warning and not-offered reason. |
| `KernelNameParser.ParseOlder` | `s`; `first`; `table` | ParsedKernelName | Reads older letter, two digits and scan mode; maps through the table's `CurrentNameFor` (reason "No Siemens-style match" when absent) to a current kernel with the typed scan mode. |
| `KernelNameParser.ResolutionLine` | `kernel`; `table` | string | "50 % MTF x lp/cm (table y)". |
| `KernelNameParser.RangeWarning` | `kernel`; `table` | string? | Warning when the index lies outside Siemens' range for the family. |
| `KernelNameParser.NotOfferedReason` | `kernel`; `table` | string? | Reasons for topogram, UHR, special and families with no modelled shape (names the nearest regular kernel). |
| `KernelNameParser.Fail` | `text`; `position`; `message` | ParsedKernelName | Error result. |

### PixelLimitedKernel.cs

`Olympus.Simulation/Physics/Ct/ReconKernels/PixelLimitedKernel.cs` · 99 lines

A calibrated kernel limited to the pixel grid's Nyquist frequency for the iterative engine: where rho50 x pixel exceeds 0.3, the window is rolled off by a Hann taper from 0.75 of the pixel Nyquist frequency to 0 at it, and a note says so. FBP with this window is the engine's beta = 0 reference.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PixelLimitedKernel` (class) | - | - | Implements `IKernelWindow`; constants `MaxRho50TimesPixel` (0.3), `TaperStartFraction` (0.75). |
| `PixelLimitedKernel..ctor` (private) | `kernel`; `pixelMm` | - | Computes the pixel Nyquist frequency and searches 2000 samples for the first frequency where the reached MTF x taper falls below 0.5 (`ReachedRho50LpPerCm`); builds the key. |
| `PixelLimitedKernel` properties | - | - | `Kernel`, `PixelMm`, `PixelNyquistCyclesPerMm`, `ReachedRho50LpPerCm`, `Key`, `LimitedNote` (ASCII note with reached and aimed MTF50 and the roll-off range). |
| `PixelLimitedKernel.Applies` | `kernel`; `pixelMm` (> 0, finite) | bool | True when aim rho50 x pixel is above 0.3. |
| `PixelLimitedKernel.For` | `kernel`; `pixelMm` | IKernelWindow | A new limited window or the kernel itself. |
| `PixelLimitedKernel.KeyOf` | `window` | string | Key of a pixel-limited or calibrated window; ArgumentException otherwise. |
| `PixelLimitedKernel.WindowGain` | `cyclesPerMm`; `nyquistCyclesPerMm` | double | Kernel gain x taper. |
| `PixelLimitedKernel.Taper` | `cyclesPerMm` | double | 1 up to the taper start, Hann to 0 at the pixel Nyquist frequency, 0 beyond. |

### ResolutionIndex.cs

`Olympus.Simulation/Physics/Ct/ReconKernels/ResolutionIndex.cs` · 49 lines

Static helper that turns a Siemens-style kernel's two-digit resolution index (the "40" of Br40) into a 50 % MTF frequency rho50 in lp/cm at the isocentre. All numbers come from `SiemensStyleTable` (the embedded `siemens-style.json`); the built-in table is used when none is passed. It combines Siemens' nominal index-to-rho50 table, a measured-scanner factor eta (lower than 1 at high indices) and a vascular extra factor. Pure functions, no state.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ResolutionIndex` (static class) | - | - | Index to rho50 conversions for Siemens-style kernels. |
| `ResolutionIndex.NominalRho50LpPerCm` | `index` (int) - resolution index; `table` (SiemensStyleTable?) - table or built-in | double - Siemens' nominal rho50, lp/cm | Outside the table's index range (below its first or above its last index) uses 2^((index - FitIndexOffset)/FitIndexPerDoubling). Inside, finds the bracketing pair of entries and interpolates log rho50 linearly in the index; falls back to the last rho50 if no bracket is found. |
| `ResolutionIndex.MeasuredFactor` | `type` (SiemensKernelType) - kernel type; `index` (int); `table` (SiemensStyleTable?) | double - eta, at most 1 | min(1, AtReference - slope*(index - ReferenceIndex)) with the head slope for `Head` kernels and the body slope for all other types. |
| `ResolutionIndex.TargetRho50LpPerCm` | `kernel` (KernelName) - parsed kernel; `table` (SiemensStyleTable?) | double - target rho50, lp/cm | Throws ArgumentNullException for null. Returns eta x nominal rho50; multiplies by the table's VascularTargetFactor when the kernel's sub-type is the vascular one. |

### SiemensStyleKernel.cs

`Olympus.Simulation/Physics/Ct/ReconKernels/SiemensStyleKernel.cs` · 51 lines

Immutable record describing one Siemens-style reconstruction kernel as a recipe asks for it (e.g. Br40f). It implements `IReconKernel`; its stored name always ends in "-style" because it is an Olympus approximation, never Siemens' filter. It binds a `KernelName` to the `SiemensStyleTable` that defines its target; the per-unit filter is made elsewhere by `KernelCalibrator`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SiemensStyleKernel` (sealed record) | ctor: `kernel` (KernelName), `table` (SiemensStyleTable?) | - | A kernel plus its table. Constructor throws ArgumentNullException for a null kernel and ArgumentException when `SiemensStyleKernels.IsOffered` says the family has no target shape. |
| `SiemensStyleKernel.StyleSuffix` | - | const string "-style" | Suffix of every stored name. |
| `SiemensStyleKernel.Name` | - | string - e.g. "Br40f-style" | Kernel text plus the suffix. |
| `SiemensStyleKernel.KeyText` | - | string - "siemens-style:Br40f:siemens-style@1" | Calibration/cache key part: kernel text and table key@version. |
| `SiemensStyleKernel.Parse` | `text` (string) - "Br40f", "Br40f-style" or an older name such as "B30f"; `table` (SiemensStyleTable?) | SiemensStyleKernel | Delegates to `KernelName.Parse`; throws FormatException with the parser's message (with position) or the not-offered reason when the name is invalid or not offered. |
| `SiemensStyleKernel.Equals` | `other` (SiemensStyleKernel?) | bool | Equal when the KernelName is equal and the table is the same object (reference equality). |
| `SiemensStyleKernel.GetHashCode` | - | int | Hash of Kernel and the table's key@version. |
| State properties | - | - | `Kernel` (KernelName), `Table` (SiemensStyleTable). |

### SiemensStyleKernels.cs

`Olympus.Simulation/Physics/Ct/ReconKernels/SiemensStyleKernels.cs` · 187 lines

Declares two types: `SiemensStyleTarget` (the target in-plane image MTF of one Siemens-style kernel at the isocentre) and the static `SiemensStyleKernels` (which families are offered, and the factory for targets). The target is either a Butterworth roll-off with an optional Gaussian "bump" (edge enhancement) whose cut-off is solved so T(rho50)=0.5, or the quantitative Gaussian exp(-ln2 (f/rho50)^2). Frequencies are lp/cm. Nothing is persisted; targets are built on demand from the table.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SiemensStyleTarget` (sealed class) | - | - | Target MTF of one kernel with ESF/level analysis helpers. |
| `SiemensStyleTarget` ctor (internal) | `kernel` (KernelName); `nominalRho50` (double); `rho50` (double) - target rho50; `shape` (TargetShapeParameters); `bump` (double) - bump amplitude at this index; `bumpCentreOverRho50`, `bumpWidthOverRho50` (double) | - | Stores values (Order and Bump are zero for Gaussian); computes bump centre/width in lp/cm and g(0). For Butterworth solves the cut-off c = rho50 / ((1/r^2 - 1)^(1/2n)) with r = 0.5(1+b g(0))/(1+b g(rho50)); throws InvalidOperationException when r is not in (0,1). Gaussian uses cutoff = rho50. |
| `SiemensStyleTarget.Mtf` | `lpPerCm` (double) - frequency, sign ignored | double - target MTF, 1 at 0 | Gaussian: exp(-ln2 (f/rho50)^2). Butterworth: (1+b g(f))/((1+b g(0)) sqrt(1+(f/c)^(2n))). |
| `SiemensStyleTarget.Rho10LpPerCm` | - | double - lp/cm | `FrequencyAtLpPerCm(0.1)`; recomputed by search on every access. |
| `SiemensStyleTarget.FrequencyAtLpPerCm` | `level` (double) - strictly between 0 and 1 | double - first frequency where the MTF drops to the level | Steps up in increments of 0.001 rho50 until MTF <= level (error if beyond 100 rho50: InvalidOperationException), then 60 bisections. Throws ArgumentOutOfRangeException for a bad level. |
| `SiemensStyleTarget.EsfOvershoot` | - | double - max(ESF) - 1, at least 0 | Integrates ESF(x)=1/2+(1/pi) int T(f) sin(2 pi f x)/f df by the midpoint rule (8000 samples up to 30 rho50), scans x over 0..3/rho50 in 120 steps, refines the maximum with 30 golden-section steps; returns the larger of coarse and refined maxima minus 1. Local function `Esf(x)` evaluates the sum. |
| `SiemensStyleTarget.BumpShape` (private) | `f` (double) | double | Gaussian bump g(f)=exp(-((f-centre)/width)^2). |
| State properties | - | - | `Kernel`, `NominalRho50LpPerCm` (table rho50), `Rho50LpPerCm` (target), `Form`, `Order`, `Bump`, `CutoffLpPerCm`. |
| `SiemensStyleKernels` (static class) | - | - | Offering rules and target factory. |
| `SiemensStyleKernels.OfferedFamilies` | `table` (SiemensStyleTable?) | IReadOnlyList<SiemensStyleFamily> | Families in table order whose Shape is not null (new list each call). |
| `SiemensStyleKernels.IsOffered` | `kernel` (KernelName); `table` | bool | True when the kernel's family exists in the table and has a shape (any index). Throws on null kernel. |
| `SiemensStyleKernels.Target` | `kernel` (KernelName); `table` | SiemensStyleTarget | Looks up the family's shape name and shape parameters, builds the target with nominal rho50, target rho50 and the bump amplitude at the kernel's index. ArgumentException when the family is not offered; KeyNotFoundException for an unknown shape. |

### SiemensStyleTable.cs

`Olympus.Simulation/Physics/Ct/ReconKernels/SiemensStyleTable.cs` · 141 lines

The data model and validator for the embedded `Resources/kernels/siemens-style.json` (`siemens-style@1`): resolution-index to rho50 table, measured factor eta, family index ranges and target shapes, and the older-name mapping (B30 to Br38 etc.). Built-in table is read once through a `Lazy` and validated. Declares the table record plus its small sub-records and the `TargetShapeForm` enum.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SiemensStyleTable` (sealed record) | positional: SchemaVersion, Key, Version, Description, ResolutionTable, MeasuredFactor, FamiliesSource, Families, ShapesSource, BumpCentreOverRho50, BumpWidthOverRho50, Shapes, OlderNamesSource, OlderNames | - | Whole table as deserialised from JSON. |
| `SiemensStyleTable.BuiltIn` | - | SiemensStyleTable | Lazy, read once from the embedded resource via `BuiltInDefinitions.ReadResource`. |
| `SiemensStyleTable.KeyAtVersion` | - | string - "key@version" | JSON-ignored computed property used in calibration keys. |
| `SiemensStyleTable.Read` | `json` (string) | SiemensStyleTable | Checks the schema version (SchemaVersionException when newer), deserialises through `SimulationJson.Read`, then `Validate`. |
| `SiemensStyleTable.Family` | `family` (string) - two letters | SiemensStyleFamily? | Linear ordinal lookup; null when missing. |
| `SiemensStyleTable.Shape` | `name` (string) | TargetShapeParameters | Linear ordinal lookup; KeyNotFoundException when missing. |
| `SiemensStyleTable.CurrentNameFor` | `older` (string) - e.g. "B30" | string? | Current-scheme name from the older-name list or null. |
| `SiemensStyleTable.Validate` | - | void; throws InvalidDataException | Checks key/version, the resolution table (at least two entries, equal counts, strictly rising in index and rho50, positive first rho50 and fit slope), measured factor ranges, positive bump centre/width, unique shape names with positive Butterworth order and a sane bump rise, unique two-letter families with a valid index range and known shape names, and that every older-name target parses as an offered current-scheme kernel. |
| `ResolutionIndexTable` (record) | Source, Rho50LpPerCm, Index, FitIndexOffset, FitIndexPerDoubling | - | Siemens' index/rho50 table and the log2 fit used outside it. |
| `MeasuredRho50Factor` (record) | Source, ReferenceIndex, AtReference, BodySlopePerIndex, HeadSlopePerIndex, VascularTargetFactor, VascularSource | - | Parameters of eta = min(1, AtReference - slope*(index-ReferenceIndex)) and the vascular multiplier. |
| `SiemensStyleFamily` (record) | Family, MinIndex, MaxIndex, Shape? | - | A kernel family and its Siemens index range; null Shape means recognised but not modelled. |
| `TargetShapeForm` (enum) | - | - | Butterworth, Gaussian. |
| `TargetShapeParameters` (record) | Name, Form, Order, Bump, BumpRiseFromIndex?, BumpRiseToIndex?, BumpAtRiseEnd? | - | Shape parameters. |
| `TargetShapeParameters.BumpAt` | `index` (int) | double - bump amplitude | Returns Bump if there is no rise or index <= rise start; otherwise linearly rises to BumpAtRiseEnd at the end index and holds it. |
| `OlderKernelNameMapping` (record) | Older, Current | - | An older Siemens kernel name and its current-scheme kernel. |

### SystemMtf.cs

`Olympus.Simulation/Physics/Ct/ReconKernels/SystemMtf.cs` · 85 lines

The modelled blur M_sys of one simulated CT unit up to the image at the isocentre with a Ram-Lak filter: detector aperture and Gaussian focal-spot presampling MTF (via `Blur.PresamplingMtf`), the rebinning's fixed two-point average in the fan-to-parallel step, and the backprojection's linear-interpolation sinc^2. Used by the kernel calibrator to divide a target MTF into a filter. Immutable; built through `For`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SystemMtf` (sealed class) | private ctor: geometry, detectorSubRays, focalSpotSubRays, binSpacingMm, rebinFraction | - | Stores values and computes the isocentre aperture and focal-spot sigma through `Blur`. |
| `SystemMtf.For` | `geometry` (FanBeamGeometry); `detectorSubRays`, `focalSpotSubRays` (int) - each at least 1 | SystemMtf | Throws on null geometry or a sub-ray count below 1 (ArgumentOutOfRangeException). Gets the parallel bin spacing and centre fraction from `FanToParallelRebinning.Taps`. |
| `SystemMtf.At` | `lpPerCm` (double) - frequency, sign ignored | double - M_sys | Converts to cycles/mm, multiplies presampling MTF, rebinning sqrt(1 - 2p(1-p)(1 - cos(2 pi ds f))) and backprojection sinc(ds f)^2. |
| `SystemMtf.NyquistLpPerCm` | - | double | 1/(2 ds) converted to lp/cm. |
| `SystemMtf.KeyText` | - | string | Invariant-culture, round-trip key of geometry (SID, SDD, channels, pitch, aperture, quarter offset, views, focal FWHM), bin spacing and sub-ray counts. |
| `SystemMtf.Sinc` (private static) | `x` (double) | double | sin(pi x)/(pi x), 1 at 0. |
| State properties | - | - | `Geometry`, `DetectorSubRays`, `FocalSpotSubRays`, `ApertureMm`, `FocalSpotSigmaMm`, `ParallelBinSpacingMm`, `RebinFraction`. |

## Olympus.Simulation/Physics/Mr

The MR engine of Sim Rad (plan: project doc `claude/sim-rad-dx-mr-plan.md`, D6–D9, D19–D23): tissue parameters, Bloch-equation signals, the susceptibility field map, a 2D Cartesian acquisition kernel, noise and SWI processing, the head model and the stroke protocol.

| File | Lines |
|---|---|
| [BrainWebModel.cs](#brainwebmodelcs) | 97 |
| [MrAcquisition.cs](#mracquisitioncs) | 202 |
| [MrBodyModel.cs](#mrbodymodelcs) | 225 |
| [MrBreathing.cs](#mrbreathingcs) | 78 |
| [MrFlow.cs](#mrflowcs) | 51 |
| [MrHeadModel.cs](#mrheadmodelcs) | 155 |
| [MrLesions.Bleed.cs](#mrlesionsbleedcs) | 219 |
| [MrLesions.CsfBleed.cs](#mrlesionscsfbleedcs) | 81 |
| [MrLesions.MassEffect.cs](#mrlesionsmasseffectcs) | 205 |
| [MrLesions.Oedema.cs](#mrlesionsoedemacs) | 133 |
| [MrLesions.Parenchymal.cs](#mrlesionsparenchymalcs) | 124 |
| [MrLesions.cs](#mrlesionscs) | 93 |
| [MrNoise.cs](#mrnoisecs) | 34 |
| [MrProtocol.cs](#mrprotocolcs) | 222 |
| [MrSignal.cs](#mrsignalcs) | 113 |
| [MrTissue.cs](#mrtissuecs) | 114 |
| [SusceptibilityField.cs](#susceptibilityfieldcs) | 144 |
| [SusceptibilityWeighting.cs](#susceptibilityweightingcs) | 96 |

### BrainWebModel.cs

`Olympus.Simulation/Physics/Mr/BrainWebModel.cs` · 97 lines

Reads a BrainWeb normal-brain anatomical model (Aubert-Broche et al., IEEE TMI 2006) as an `MrHeadModel`: one gzip'd fuzzy membership file per class (`subjectNN_<class>.rawb.gz`, 362 x 434 x 362 at 0.5 mm, x fastest, RAS, 16-bit little-endian 0-4095), streamed a z-slice at a time; classes sharing a tissue key are summed, RAS becomes LPS, memberships become bytes (rounded, capped at 255); the grid is centred on the origin.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Classes` | - | class, tissue key pairs | csf, grey, white, fat + connective (adipose), muscle + muscle/skin, skull, vessels, dura (tendon proxy), marrow. |
| `FileName(subject, class)` | two-digit subject, class | file name | `subject04_gry.rawb.gz`. |
| `Load(folder, subject, extraKeys, ct)` / `Load(folder, subject, size, extraKeys, ct)` | folder, subject, grid size (tests), empty lesion maps to add | `MrHeadModel` | Throws `FileNotFoundException` for a missing class file. |

### MrAcquisition.cs

`Olympus.Simulation/Physics/Mr/MrAcquisition.cs` · 202 lines

One 2D slice acquired on a Cartesian k-space grid from a finer object and reconstructed by the inverse DFT. Readout along x (columns), phase encoding along y (rows). Each phase-encode line has its own acquisition time, and every object voxel contributes m·e^(−(t − t_decay)R)·e^(−i2πΔf(t − t_phase)), which gives k-space truncation, T2/T2* blur of echo trains and the EPI shift along phase encode. Object voxel n sits at (n − N/2)·d, image pixel j at (j − M/2)·FOV/M.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Acquire(...)` | object magnetisation, decay rate and off-resonance maps (may be empty), object size and spacing, matrix, FOVs, line times (NaN = not acquired), decay and phase reference times, parallelism | `Complex[]` image (M_x × M_y, x fastest) | Phase-encodes each object column per line, reconstructs rows, then truncates and reconstructs along the readout. Folds decay and phase into the object once when every line shares one time. |
| `EpiLineTimes(my, te, esp, acceleration, firstLine)` | lines, TE, echo spacing, in-plane acceleration, partial-Fourier start | `double[]` | Linear single-shot EPI timing centred on TE with spacing ESP/R; lines before `firstLine` are NaN. |
| `SingleEchoLineTimes(my, te)` | lines, TE | `double[]` | Every line at TE. |
| `TurboSpinEchoLineTimes(my, etl, esp, teEff)` | lines, echo train length, echo spacing, effective TE | `double[]` | Linear segments, one per echo, shifted cyclically so the centre segment gets the echo nearest TEeff. |

### MrBodyModel.cs

`Olympus.Simulation/Physics/Mr/MrBodyModel.cs` · 225 lines

A voxel body and its organ labels as an MR head model (D253): labelled voxels take their class's tissue, the rest are mapped by D218's CT-number thresholds.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FromCt(volume, labels, spacing, zMin, zMax, blood)` | `CtVoxelVolume` (non-contrast), `BodyLabels`, voxel edge and phantom z range (mm), optional painted-blood shares (D264) | `MrHeadModel` | Cubic LPS grid over the body's box (CT number above `GasHu`), 2×2×2 points per voxel; only present tissues get a map. |
| `TissueOf(labelName)` | TotalSegmentator class | key or null | The class's tissue (bones: their marrow; brain: grey with white; trachea: air); null = by CT number. |
| `TissueKeys`, `GasHu`, `Version` | — | constants | The 22 tissues a model can hold (with `MrLesions.ClotCore` for painted blood, D264); −500 HU; `mr-body-1`. |

### MrBreathing.cs

`Olympus.Simulation/Physics/Mr/MrBreathing.cs` · 78 lines

A patient breathing freely during a series (D267): front-to-back sine motion, largest at the anterior wall, ghosts along the phase-encode axis.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MrBreathing(period, anterior, posterior)`, `QuietFreeBreathing` | s, mm | record | 3.75 s, 3.2 mm, 0 mm (StatPearls; Jourdan 2021 scaled by Boussuges 2009). |
| `LineSeconds(series, lines)` | `MrSeries`, phase lines | `double[]` or null | One line per TR, or one shot per TR for echo trains; null for single-shot EPI. |
| `Weights(fractions, …)`, `ShiftMm(t, phase)` | slice fractions, directions | weights, mm | Each pixel's share of the anterior amplitude (0 outside the body); the wall's shift at a time. |

### MrFlow.cs

`Olympus.Simulation/Physics/Mr/MrFlow.cs` · 51 lines

Flow voids (D266): spin-echo washout of flowing blood (Bradley 1984).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Remaining(spinEcho, te, thickness, velocity, normalZ)` | ms, mm, mm/s | `double` | 1 − v·\|normalZ\|·(TE/2)/thickness, clamped 0–1; 1 for a gradient echo. |
| `VelocityOf(modelKey)`, `ArterialVelocityMmPerS`, `VenousVelocityMmPerS` | key | mm/s or null | 465 (Ramaekers 2024) and 184 (J Med Ultrasound 2022) for plain arterial and venous blood. |
| `IsSpinEcho(kind)` | `MrSequenceKind` | `bool` | SE, TSE, IR-TSE, DWI. |

### MrHeadModel.cs

`Olympus.Simulation/Physics/Mr/MrHeadModel.cs` · 155 lines

The anatomy an MR study images: per-tissue volume-fraction maps (bytes, 0–255) on a regular LPS grid with B0 along +z. Fits fuzzy BrainWeb maps and crisp labelled grids. A key with a `#` suffix (`brain-grey#infarct`) is a lesion map of the library tissue before the `#`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MrHeadModel(nx, ny, nz, spacing, origin, keys, fractions)` | grid size, voxel edge (mm), centre of voxel 0, tissue keys, one map per key | instance | Validates sizes and distinct keys. |
| `Fractions(t)`, `Index(x, y, z)`, `FractionAt(t, x, y, z)` | tissue index, voxel or LPS point | span, index, fraction | Raw map, linear index, trilinear fraction (0 outside). |
| `AccumulateFractions(x, y, z, weight, sums)` | LPS point, weight, one sum per tissue | void | Adds every tissue's trilinear fraction × weight (weights computed once per point). |
| `Downsampled(factor)` | block size | `MrHeadModel` | Block-averaged copy (for the field map). |
| `SharedFractions(t)` (internal) | tissue index | `byte[]` | The map itself, so a derived model (`MrLesions`) shares the maps it does not change; never written. |

### MrLesions.Bleed.cs

`Olympus.Simulation/Physics/Mr/MrLesions.Bleed.cs` · 219 lines

The brain bleed on an MR head (D196, D199, D214; stand-in values): CT's `IntracranialBleed` painted with CT's shapes (subdural and epidural under the inner table with `CtLesions.Profile`; intraparenchymal and contusion handed to `WithParenchymal`, CT's own painter), the brain replaced, a deoxygenated rim against the brain.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `WithBleed(model, headCentre, bleed)` | model (needs bone-cortical), centre (LPS mm), bleed | new model, volume (mL) | Intraparenchymal and contusion: `WithParenchymal`. Subdural or epidural: finds the inner table by rays on a 1° grid; blood within `CtLesions.Profile` (epidural lens on the table under its centre) below the table on the bleed's side of the falx; rim = within 1.5 mm of its inner surface. Core goes to `blood-arterial#clot`, rim to `blood-venous#clot-rim`. Kinds `Draws` rejects: the model back, 0 mL. Copies only the maps it takes from. |
| `Draws(kind)` | bleed kind | bool | Every kind CT paints (D210). |
| `HyperacuteClot(field)` | field | overrides | Core ADC 695 × 10⁻⁶ mm²/s (Silvera 2005); rim same ADC, T2 = T2* 62.4 ms (stand-in). |

### MrLesions.CsfBleed.cs

`Olympus.Simulation/Physics/Mr/MrLesions.CsfBleed.cs` · 81 lines

Subarachnoid and intraventricular blood on an MR head (D206): CT's placement (`CtLesions.CsfBleedPaint` on the stand-in CT), as bloody CSF.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `WithCsfBleed(model, headCentre, bleed)` | model (needs csf), centre (LPS mm), CSF-kind bleed | new model, blood mL | Moves the CSF CT fills (share / blood fraction) into `csf#blood`; only CSF gives way; other maps shared. Other kinds: the model back, 0 mL. |
| `BloodyCsfOverride(field, bleed)` | field, bleed | overrides | Library CSF `MixWater`-ed with the hyperacute clot core's blood at CT's blood fraction. |

### MrLesions.MassEffect.cs

`Olympus.Simulation/Physics/Mr/MrLesions.MassEffect.cs` · 205 lines

Mass effect of a brain bleed on an MR head (D204): the brain pushed through CT's own push, worked out on a stand-in CT of the MR head.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `WithMassEffect(model, headCentre, bleed)` | model, centre (LPS mm), bleed | new model | Subdural/epidural: every map resampled along rows through `CtLesions.DisplacementMaps`; intraparenchymal and contusion (D210): trilinear through `CtLesions.ParenchymalPush`; CSF moved to grey matter by CT's effacement weight. Other kinds: the model back. Maps with nothing in the moving brain stay shared. |
| `StandInCt(model)` (internal) | model | `CtVoxelVolume` | Fraction-weighted stand-in HU (`StandInHu`), air where no tissue; CT's frame (y flipped). |
| `StandInHu(key)` (internal) | tissue key | HU | Geometry-only values; bone and marrow at 2 × `BoneHu` − 35. |

### MrLesions.Oedema.cs

`Olympus.Simulation/Physics/Mr/MrLesions.Oedema.cs` · 133 lines

Perihaematomal oedema values on an MR head (D205): brain mixed with plasma-derived water. Where it lies is CT's painter's oedema weight, painted with its clot by `WithParenchymal` (D214).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PerihaematomalOedema(field, ageHours)` | field, age | overrides | Grey and white each `MixWater`-ed at `OedemaWaterFraction` with `Plasma` (D216, D225). |
| `PlasmaT1Ms(field)` | field (T) | ms | 1000 / (0.496 − 0.023·B0): Hales, Kirkham & Clark 2016's plasma term (Hct = 0), 2167 ms at 1.5 T, 2342 ms at 3 T. |
| `PlasmaT2Ms(field)`, `SalineR2PerS`, `PlasmaR2PerSPerTesla` | field (T) | ms | 1000 / (0.36 + 0.6234·B0): saline's R2 plus the least-squares slope of Grgac et al. 2017's measured plasma R2 (37 °C, 3-16.4 T, Table 5); 448 ms at 3 T (measured), 772 ms at 1.5 T (extrapolated; 770-950 ms by fit choice). |
| `Plasma(field)`, `PlasmaAdcMm2PerS`, `PlasmaWaterFraction` | field (T) | `MrTissue` | Plasma: T1 `PlasmaT1Ms`, T2 = T2* `PlasmaT2Ms`, ADC 2.75 × 10⁻³ mm²/s (Stanisz 1998, via Funck 2018), PD the CSF's × 0.95 (water's volume share, Li & van Zijl 2020); susceptibility and fat the CSF's. |
| `MixWater(tissue, fluid, water, reason)` | two tissues, fraction | override | Fast exchange: PD and ADC volume-weighted; 1/T1, 1/T2, 1/T2* volume-weighted. |
| `OedemaWaterFraction(tissueAdc, fluidAdc, ageHours)` | ADCs, age | fraction | 0.29 · ADC / (ADC_fluid − ADC) at 21 h (Butcher 2004), scaled by `CtLesions.OedemaAge`. |

### MrLesions.Parenchymal.cs

`Olympus.Simulation/Physics/Mr/MrLesions.Parenchymal.cs` · 124 lines

Bleeds inside the brain on an MR head (D210, D214): CT's painter (`CtLesions.PaintParenchymal` on the stand-in CT) gives the clot (intraparenchymal: one lobulated clot; contusion: clusters) and its oedema, so MR's clot is CT's in volume, place and shape.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `WithParenchymal(model, headCentre, bleed)` | model, centre (LPS mm), intraparenchymal or contusion | new model, blood mL | Blood share of each voxel's soft tissue to `blood-arterial#clot`, or for an intraparenchymal clot's edge (`RimOf`) to `blood-venous#clot-rim`; min(1, CT's oedema weight) of grey and white matter to `brain-grey#oedema` / `brain-white#oedema`. Other kinds: the model back, 0 mL. |
| `RimOf(blood, nx, ny, nz, spacing)` (private) | CT blood shares, grid | `bool[]` | Blood voxels under half blood, or within 1.5 mm of one: the deoxygenated rim (Atlas & Thulborn 1998). |

### MrLesions.cs

`Olympus.Simulation/Physics/Mr/MrLesions.cs` · 93 lines

Lesions painted into an `MrHeadModel` (D23): the lesion's tissue moves into its own map (`brain-grey#infarct`) so a `TissueOverride` changes it alone; the model passed in is not changed and untouched maps are shared. Used by Sim Rad MR for a Sim Med patient with an ischaemic stroke.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `WithLeftMcaInfarct(model, brainCentre)` | model, brain centroid (LPS mm) | new model, infarct centre | Moves grey and white matter inside an ellipsoid (offset (42, -5, 12) mm, semi-axes 18, 28, 22 mm; +x is the patient's left; an approximation of the territory, not an atlas) into `brain-grey#infarct` and `brain-white#infarct`, adding them when missing. |
| `WithMcaInfarct(model, brainCentre, patientLeft)` | model, brain centroid, side | new model, infarct centre | The same ellipsoid on the patient's left, or mirrored across the centroid for the right. |
| `HyperacuteInfarct(field)` | field (T) | overrides by key | ADC at 0.59 of grey and white matter's library values (Srivastava 2008, Table 1, < 12 h); T1, T2 and FLAIR unchanged (Petkova 2010). |

### MrNoise.cs

`Olympus.Simulation/Physics/Mr/MrNoise.cs` · 34 lines

Thermal noise: zero-mean Gaussian of one σ in each channel, so magnitude images are Rician (Rayleigh with no signal). One generator per row, seeded, so results repeat.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AddComplexGaussian(image, columns, sigma, seed)` | complex image, width, σ per channel, seed | void | Box–Muller noise added in place. |
| `RayleighMean(sigma)` | σ | `double` | σ·√(π/2). |

### MrProtocol.cs

`Olympus.Simulation/Physics/Mr/MrProtocol.cs` · 222 lines

Series records and the stroke protocols. Every parameter names its source; the ones without a source are listed in `UnsourcedParameters`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MrSequenceKind`, `PhaseEncodeAxis` | — | enums | Spin echo, turbo spin echo, IR-TSE (FLAIR), gradient echo, SWI, diffusion EPI; AP or LR phase encoding. |
| `MrSeries(...)` | name, kind, field, TR, TE, matrices, FOVs, phase axis, slices, thickness, source; init: TI, flip, ETL, echo spacing, gap, b-values, acceleration, fat suppression, averages, `ThreeDimensional`, `UnsourcedParameters` | record | One axial series. `SliceSpacingMm` = thickness + gap. |
| `MrProtocol(name, field, series)` | — | record | A named set of series. |
| `MrProtocols.Chest1p5T(coverage)` | chest length (mm) | protocol | D268: Biederer 2012's lung protocol, transverse: T1 3D GRE 4 mm, T2 FS FSE 5 mm, DWI; FOV 400 × 320. |
| `MrProtocols.Abdomen1p5T(slices)` | slice count | protocol | D253: Agostini 2016 Table 1's 1.5 T liver protocol before contrast (T2 FS FSE, T1 out-of-phase/in-phase SPGR, DWI b 0/50/500), 7 mm slices + 1 mm gap, FOV 380 × 285 (Front Oncol 2021 Table 2); DWI TE and the T2's echo spacing listed as unsourced. |
| `MrProtocols.Stroke1p5T`, `MrProtocols.Swi3T` | — | protocol, series | 1.5 T stroke protocol (Vitali 2022 Table 1; Parikh 2011; Nandigam 2009; Srivastava 2008, with the T1 SE matrix; MGH EPI printout; turbo factors, echo spacings and phase-encode directions from the UCSF QUEST protocol's Siemens Avanto 1.5 T printouts; readout along the larger FOV, as Siemens states the phase FoV as a percentage of the read FoV) and the 3 T SWI (Nandigam 2009; 67 partitions computed from its acquisition time). Phase encode: T1 SE A>>P (set on the scanner, the usual axial choice; the practice's physicist, D216), SWI R>>L (its 150 mm phase FOV folds the head over least across). Nothing unsourced. |
| `FatSuppressionResidue`, `ReferenceWhiteMatterSnr` | — | constants | 0.18 (Xu 2020, proxy) and b = 0 SNR 20 (Laganà 2010, a floor). |

### MrSignal.cs

`Olympus.Simulation/Physics/Mr/MrSignal.cs` · 113 lines

Steady-state magnitude signal of one tissue's water, in units of proton density, for ideal pulses and spoiling (Bernstein 2004; Haacke 1999).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SpinEcho(t, tr, te)` | tissue, TR, TE | `double` | PD(1 − 2e^(−(TR−TE/2)/T1) + e^(−TR/T1))e^(−TE/T2). |
| `TurboSpinEcho(t, tr, teEff, etl, esp)` | | `double` | Recovery over TR − ETL·ESP, weighted e^(−TEeff/T2). |
| `InversionRecovery(t, tr, ti, teEff, etl, esp)` | | `double` | Magnitude IR with a TSE readout. |
| `InversionNullTimeMs(t1, recovery)` | | `double` | T1·ln(2/(1 + e^(−TR′/T1))). |
| `SpoiledGradientEcho(t, tr, te, flip)`, `ErnstAngleDeg(t1, tr)` | | `double` | Ernst-formula signal with T2* decay; the angle that maximises it. |
| `DiffusionWeighted(s0, b, adc)`, `FitAdc(s0, sb, b)` | | `double` | S0·e^(−b·ADC); two-point ADC (0 for no signal or sb ≥ s0). |

### MrTissue.cs

`Olympus.Simulation/Physics/Mr/MrTissue.cs` · 114 lines

One tissue's MR parameters at one field, all filled in (PD, T1, T2, T2*, ADC, susceptibility, fat fraction). A missing value is an error naming it; a tissue with zero PD needs no relaxation times. `TissueOverride` (D23) holds the values that replace them for a lesion or a test.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FromLibrary(tissue, field, fill)` | tissue class, 1.5 or 3 T, optional override | `MrTissue` | Reads the tissue library, the override taking precedence; validates (T2* ≤ T2, fractions 0–1). |
| `With(change)` | override for the same tissue | `MrTissue` | Copy with the set values replaced. |
| `TissueOverride(key, reason)` | init: PD, T1, T2, T2*, ADC, susceptibility, fat fraction | record | Only the set values change. |

### SusceptibilityField.cs

`Olympus.Simulation/Physics/Mr/SusceptibilityField.cs` · 144 lines

The B0 offset from tissue susceptibility by the Fourier dipole kernel 1/3 − kz²/|k|² (Lorentz-corrected; Salomir 2003, Marques and Bowtell 2005), padded to powers of two, with the k = 0 term zero.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RelativeFieldPpm(chi, nx, ny, nz, dx, dy, dz, background, margin, maxDop, ct)` | susceptibility grid (ppm SI) | `float[]` δB/B0 (ppm) | 3D FFT, kernel, inverse FFT over the padded grid. |
| `RemoveMean(field, mask)` | field, tissue mask | mean removed | The scanner's centre-frequency adjustment. |
| `OffResonanceHz(ppm, field)` | | `double` | ppm × γ/2π × B0. |

### SusceptibilityWeighting.cs

`Olympus.Simulation/Physics/Mr/SusceptibilityWeighting.cs` · 96 lines

SWI processing (Haacke 2004): high-pass phase from dividing the image by a Hann-windowed low-pass copy, a negative-phase mask (π + φ)/π raised to a power, multiplied into the magnitude.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `HighPassPhase(image, columns, rows, lowPassFraction)` | complex image | `double[]` phase | Phase of image / low-pass(image). |
| `Weighted(image, columns, rows, power, paramagneticPhaseNegative, lowPassFraction)` | | `double[]` | The SWI magnitude; the handedness flag picks which phase sign is paramagnetic. |

## Olympus.Simulation/Physics/Radiography

Sim Rad's planar x-ray (DX) physics (plan: project doc `claude/sim-rad-dx-mr-plan.md`, D10–D16, D25, D27): geometry, primary tracers for meshes and voxels, tube spectra, receptor, grid, Monte Carlo scatter and dose, detector, exposure control, processing and organ dose. Every number is in `DxReference` with its source.

| File | Lines |
|---|---|
| [ChestDevices.cs](#chestdevicescs) | 434 |
| [CsiReceptor.cs](#csireceptorcs) | 68 |
| [CtVoxelRadiographTracer.cs](#ctvoxelradiographtracercs) | 152 |
| [DxReference.cs](#dxreferencecs) | 170 |
| [ExposureControl.cs](#exposurecontrolcs) | 95 |
| [FlatPanelDetector.cs](#flatpaneldetectorcs) | 149 |
| [FocusedLinearGrid.cs](#focusedlineargridcs) | 107 |
| [IRadiographTracer.cs](#iradiographtracercs) | 17 |
| [OrganDose.cs](#organdosecs) | 127 |
| [PrimaryImage.cs](#primaryimagecs) | 97 |
| [ProjectionGeometry.cs](#projectiongeometrycs) | 81 |
| [RadiographMonteCarlo.cs](#radiographmontecarlocs) | 182 |
| [RadiographDevice.cs](#radiographdevicecs) | 281 |
| [RadiographProcessing.cs](#radiographprocessingcs) | 131 |
| [RadiographTracer.cs](#radiographtracercs) | 186 |
| [TubeBeam.cs](#tubebeamcs) | 78 |
| [TubeEffects.cs](#tubeeffectscs) | 134 |
| [VoxelRadiographTracer.cs](#voxelradiographtracercs) | 173 |

### ChestDevices.cs

`Olympus.Simulation/Physics/Radiography/ChestDevices.cs` · 434 lines

Tubes and catheters on a chest radiograph (D237): their landmarks from a mesh or a labelled CT anatomy, and their shapes and sizes.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FromMesh(anatomy)`, `FromCt(volume, labels)` | anatomy | `ChestLandmarks` | The trachea's centre line (4 mm slabs, top to carina), each lung's box and the 5th intercostal space's lateral height (5th and 6th ribs), LPS. |
| `Shapes(device, landmarks)` | `ChestDevice`, landmarks | `ChestDeviceShapes` | Every kind's tubes and plates: also the central line (7 Fr, right IJ to the cavoatrial junction), defibrillation pads (anterolateral, gel + PVC + copper connector, leads) and ECG electrodes (Mason-Likar, 4 mm snaps, leads), D247. |
| `Build(device, landmarks)` | `ChestDevice`, landmarks | `RadiographDevice` | Endotracheal tube (tip 50 mm above the carina, Goodman 1976; outer diameter from the inner, Mallinckrodt 2013), cricothyroidotomy tube, 28 Fr chest drain (5th space, swept to the apex; ATLS 10 via Bertoglio 2019), 14 G 8 cm needle catheter (5th space, anterior axillary line; MSD Manual). |

### CsiReceptor.cs

`Olympus.Simulation/Physics/Radiography/CsiReceptor.cs` · 68 lines

The CsI(Tl) scintillator's energy response E·(1 − e^(−μt))·μen/μ behind its front covers.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Reference(front)` | extra front layers (table top) | `CsiReceptor` | The reference panel's CsI (`DxReference`). |
| `AbsorbedKeV(keV)`, `FrontTransmission(keV)`, `Interaction(keV)` | energy | `double` | Absorbed energy per incident photon (0 below 1 keV), cover transmission, interaction probability. |
| `SwankFactor` | — | `double` | The panel's Swank factor (cited). |

### CtVoxelRadiographTracer.cs

`Olympus.Simulation/Physics/Radiography/CtVoxelRadiographTracer.cs` · 152 lines

`IRadiographTracer` for a real patient's CT (D220): Amanatides-Woo voxel walk through the CT numbers; each voxel becomes D218's transport tissues (`VoxelTissueMap.Add`, with the body's organ labels when given), and its chord goes to each tissue it holds, weighted by that tissue's partial density over its nominal density. No iodine (radiographs are plain). Works in LPS; the volume's phantom frame has +y anterior.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `CtVoxelRadiographTracer(volume, labels)` | `CtVoxelVolume`, `BodyLabels` (or null) | instance | Materials: ICRU-44 lung, adipose, soft tissue, blood, cortical bone; world `air-dry`. |
| `PhantomToLps` | - | `Transform3` | y reversed. |
| `TraceAll(...)` | | work count | Parallel over rows. |
| `Trace(from, to, length, weighted, ref steps)` (internal) | LPS segment | covered length | One ray (tests use it directly). |

### DxReference.cs

`Olympus.Simulation/Physics/Radiography/DxReference.cs` · 170 lines

Every cited DX number as a `CitedValue(Value, Source, Where, Basis, Note)`: tube filtration and anode angles, grids, panel pitch and MTF, CsI, SIDs (chest 72 in, pelvis 40 in, user D25), kVp, target EI, NCRP 172 and UKHSA reference levels, RQA5. `All` lists them by reflection.

### ExposureControl.cs

`Olympus.Simulation/Physics/Radiography/ExposureControl.cs` · 95 lines

Manual and AEC exposure (D11) and the IEC 62494-1 indices.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ExposureMode`, `ExposureField`, `LungFields`, `CentreField` | — | enum, record, field sets | Modes and chamber cells (generic sizes). |
| `Mas(mode, kermaPerMas, g, fields, targetEi)` | | `double` | AEC: exactly the mAs that reaches the target EI over the cells; manual: rounded to the R10 series. |
| `MeanOver`, `ExposureIndex`, `DeviationIndex`, `NearestR10` | | `double` | Cell mean, EI = 100·K(µGy), DI = 10·log10(EI/EI_T), R10 rounding. |

### FlatPanelDetector.cs

`Olympus.Simulation/Physics/Radiography/FlatPanelDetector.cs` · 149 lines

Indirect flat panel: Gaussian quantum noise with variance from the second energy moment over the Swank factor, then a separable exponential light spread fitted to the cited MTF at 1 cycle/mm. No electronic noise (user: gain-corrected).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Reference(receptor)` | | `FlatPanelDetector` | The reference panel. |
| `Read(cols, rows, mean, secondMoment, noise, seed, maxDop, ct)` | energy per pixel and its second moment | `float[]` µGy | Noise, blur, calibration (`SignalPerMicroGray`, RQA5). |
| `Mtf(f)` | cycles/mm | `double` | The model's MTF (pixel sinc × LSF). |

### FocusedGridAcceptance.cs

`Olympus.Simulation/Physics/Radiography/FocusedGridAcceptance.cs` · 54 lines

A focused linear grid's acceptance on a radiograph's scatter detector, tabulated at one energy (D181): per bin the centre's offset along U, the panel's U and normal, the focus and the transmission table over tan Δ. The CPU transport calls `At`; the GPU twin evaluates the same function from the data.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FocusedGridAcceptance(grid, detector, g, keV, maxTan, points)` | | instance | Offsets from the detector's bin centres; table from `FocusedLinearGrid.TransmissionTable`. |
| `At(bin, direction)` | | `double` | A `ScatterAcceptance`: `Interpolate(Table, MaxTan, TanDelta(direction, offset, U, Normal))`. |
| `U`, `Normal`, `FocusMm`, `MaxTan`, `OffsetsMm`, `Table` | | properties | What the GPU twin reads. |

### FocusedLinearGrid.cs

`Olympus.Simulation/Physics/Radiography/FocusedLinearGrid.cs` · 107 lines

A focused linear anti-scatter grid: transmission through lead strips and aluminium interspace for a ray's drift angle, averaged over 256 entry positions; the grid reciprocates (no grid lines).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FocusedLinearGrid(ratio, linesPerCm, stripMm, focusMm)` | | instance | Geometry from the cited ratio, frequency, strip and focus. |
| `TransmissionTable(keV, maxTan, points)`, static `Interpolate(table, maxTan, tanDelta)` | | `double[]`, `double` | The table and its lookup (linear, end value beyond the range, 0 when tan Δ is not finite), shared by `Tabulated` and `FocusedGridAcceptance`. |
| `Transmission(tanDelta, keV)`, `Tabulated(keV, maxTan, points)` | | `double`, `Func` | Transmission; a lookup table over tan Δ. |
| `TanDelta(direction, uMm, u, normal)`, `TableGrid` | | `double`, instance | Drift of a ray against the local strip; the table bucky's grid. |

### IRadiographTracer.cs

`Olympus.Simulation/Physics/Radiography/IRadiographTracer.cs` · 17 lines

What the primary image needs from a tracer: `MaterialKeys`, `WorldMaterialKey` and `TraceAll(geometry, sink, maxDop, ct)` calling `RadiographTracer.PixelSink` once per pixel with the path length, the covered length and per-material plain and density-weighted chords. Implemented by `RadiographTracer` (meshes) and `VoxelRadiographTracer` (voxels).

### OrganDose.cs

`Olympus.Simulation/Physics/Radiography/OrganDose.cs` · 127 lines

ICRP 103 organ and effective dose from Monte Carlo energy per tissue class.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Classes(voxels, materials)` | voxel grid | class per voxel, class keys, class masses | Groups voxels by tissue class. |
| `Compute(classKeys, classKeV, classMassG)` | | `OrganDoseReport` | Organ doses (mGy) and effective dose (mSv) with ICRP 103 weights and the male remainder. |

### PrimaryImage.cs

`Olympus.Simulation/Physics/Radiography/PrimaryImage.cs` · 97 lines

The primary signal per pixel: the spectrum grouped into 2 keV bins, attenuated along the traced chords and the air, times the receptor response, inverse square and obliquity.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Compute(tracer, materials, geometry, perMasAt1m, receptor, groupKeV, transmissionAt, maxDop, ct)` | any `IRadiographTracer`; optional per-pixel, per-energy extra transmission (the grid) | `PrimarySignal` | First and second energy moments per pixel per mAs. |

### ProjectionGeometry.cs

`Olympus.Simulation/Physics/Radiography/ProjectionGeometry.cs` · 81 lines

A point source and a flat panel (centre, U and V axes, pitch, columns, rows) in the scanner frame (LPS).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Normal`, `SourceToImageMm`, `PanelSizeMm`, `PixelCount` | — | values | Derived geometry. |
| `PixelCentre(col, row)`, `ProjectToPixels(point)` | | `Vec3`, pixel or null | Pixel centre; perspective projection of a point. |
| `AnteriorPosterior(...)`, `Validate()` | | geometry, void | An AP set-up; checks orthonormal axes. |

### RadiographMonteCarlo.cs

`Olympus.Simulation/Physics/Radiography/RadiographMonteCarlo.cs` · 182 lines

Monte Carlo scatter and dose for a radiograph on the transport grid, using the shared transport (`MonteCarloScatter`, `DoseSimulation`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Scatter(grid, g, beam, receptor, antiScatter, binMm, histories, seed, maxDop, ct, field, transport)` | | `ScatterImage` | Planar forced detection (8 bins), grid acceptance (`FocusedGridAcceptance`) tabulated at the beam's mean energy, the batches on `transport.Planar` when given (the GPU twin, D181) or directly on the CPU, 12 mm Gaussian smoothing, resampled to the panel. |
| `Dose(grid, g, beam, voxelClass, classes, cavity, histories, seed, maxDop, ct, field)` | | `ClassDoseResult` | Energy per tissue class and kerma in an entrance cavity. |
| `SourceFor(g, beam, field)` | | `ScatterSource` | The collimated cone. |

### RadiographDevice.cs

`Olympus.Simulation/Physics/Radiography/RadiographDevice.cs` · 281 lines

A tube or catheter on a radiograph (D237) and the tracer that lays devices over an anatomy's.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RadiographDevice` | name, path (LPS), radii, materials | record | A hollow cylinder along a path with an air lumen and an optional radiopaque line in the wall. |
| `RadiographPlate` | centre, axes, half sizes, thickness, material | record | A flat layer (a pad's gel or backing), traced by the slab method (D247). |
| `DeviceRadiographTracer` | inner tracer, devices, plates (D247) | `IRadiographTracer` | Adds each device's wall and line chords (exact ray-cylinder per straight piece, pieces listed per 16-pixel panel tile) to the anatomy's; the Monte Carlo does not see them. |

### RadiographProcessing.cs

`Olympus.Simulation/Physics/Radiography/RadiographProcessing.cs` · 131 lines

From receptor kerma to the DICOM images: for-processing (linear, 100 units per µGy) and for-presentation (log, equalisation, edge enhancement, percentile window, inverted, 12-bit). Generic processing values in `ProcessingSettings.Default`.

### RadiographTracer.cs

`Olympus.Simulation/Physics/Radiography/RadiographTracer.cs` · 186 lines

`IRadiographTracer` for a compiled mesh phantom: exact chords with the CT projector's overlap rule (D161), regions culled per 32-pixel tile by their projected bounding boxes.

### TubeBeam.cs

`Olympus.Simulation/Physics/Radiography/TubeBeam.cs` · 78 lines

SpekPy tungsten spectra for a radiographic technique.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TubeTechnique(kvp, anodeAngle, filtrationAl, filtrationCu)` | | record | The technique. |
| `PerMasAt1m(technique)` | | `XraySpectrum` | Photons per mm² per bin per mAs at 1 m (anode angle interpolated). |
| `AirKermaMicroGray(spectrum)`, `ThroughAir(spectrum, mm)` | | `double`, spectrum | Air kerma; air attenuation. |

### TubeEffects.cs

`Olympus.Simulation/Physics/Radiography/TubeEffects.cs` · 134 lines

The X-ray tube's anode heel effect and focal-spot blur on the primary image (D250); used only when `RadiographRequest.TubeEffects` is set.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `HeelTable(geometry, kvp, anodeAngle, groupKeV)` | | `double[]` [row · groups + group] | Each panel row's fluence at its take-off angle over the central ray's, per energy group; the anode toward the head (`AnodeTowardHead`). Beyond the 7–16° tables: self-filtration ln N = A − B / sin θ, clamped at `MinTakeOffDeg`. |
| `PenumbraMm(focalSpot, sourceToPlane, sid)` | mm | `double` | f·(SID − SOD)/SOD. |
| `BoxBlur(image, columns, rows, widthPixels)` | | in place | Separable box, fractional edge weights; nothing below 0.05 px. |

### VoxelRadiographTracer.cs

`Olympus.Simulation/Physics/Radiography/VoxelRadiographTracer.cs` · 173 lines

`IRadiographTracer` for a labelled voxel grid (D27): Amanatides–Woo voxel walk; each voxel's chord goes to its label's material, weighted by the per-voxel density scale when the grid has one; mixed voxels split by fraction (a bitset finds them); label 0 is the world.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `VoxelRadiographTracer(grid)` | `VoxelGrid` | instance | Material index per label, mixed-voxel bitset. |
| `TraceAll(...)` | | work count | Parallel over rows. |
| `Trace(from, to, length, weighted, ref steps)` (internal) | segment | covered length | One ray (tests use it directly). |

## Olympus.Simulation/Physics/Transport

| File | Lines |
|---|---|
| [CtScatterSimulation.cs](#ctscattersimulationcs) | 412 |
| [CtScatterSimulation.Kernel.cs](#ctscattersimulationkernelcs) | 50 |
| [DoseSimulation.cs](#dosesimulationcs) | 247 |
| [DoseTally.cs](#dosetallycs) | 269 |
| [GridAcceptance.cs](#gridacceptancecs) | 52 |
| [MonteCarloScatter.cs](#montecarloscattercs) | 169 |
| [MonteCarloScatter.History.cs](#montecarloscatterhistorycs) | 190 |
| [ScatterBatchRunner.cs](#scatterbatchrunnercs) | 46 |
| [ScatterDetector.cs](#scatterdetectorcs) | 234 |
| [ScatterSmoothing.cs](#scattersmoothingcs) | 205 |
| [ScatterSource.cs](#scattersourcecs) | 125 |
| [ScatterTally.cs](#scattertallycs) | 104 |
| [TransportGrid.cs](#transportgridcs) | 266 |
| [TransportGrid.Tracking.cs](#transportgridtrackingcs) | 131 |
| [TransportMaterial.cs](#transportmaterialcs) | 302 |

### CtScatterSimulation.cs

`Olympus.Simulation/Physics/Transport/CtScatterSimulation.cs` · 412 lines

Holds `CtScatterOptions`, the result class `CtScatterResult` and the main part of the static `CtScatterSimulation`: the Monte Carlo CT scatter driver with a stopping rule. For each sparse view (default 36) batches run in rounds into two seed-halves (even/odd batches); after every round both halves are smoothed over the coarse bins and a reconstructed-noise proxy (HU) is computed; sigma is the least smoothing meeting the target, capped by a history-dependent sigma. Views can run concurrently (CPU: all cores; GPU runner: serialised device). Results are interpolated to the full sinogram by cubic (channels, views, periodic) and linear (rows) interpolation.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `CtScatterOptions` (sealed record) | - | - | State properties: `SparseViews` (36), `ChannelsPerBin` (8), `RowsPerBin` (4), `TargetHu` (0.5), `MinHistoriesPerView` (200000), `MaxHistoriesPerView` (1e8), `BatchesPerRound` (32), `CentralRadiusMm` (50), `NoiseAveragingViews` (null = SparseViews), `FixedSigmaBins` (null = adaptive), `RatioSmoothing` (false), `RowSmoothingAspect` (1), `Transport` (MonteCarloScatterOptions). |
| `CtScatterResult` (sealed class) | ctor: `views`, `bins1`, `bins2`, `channelsPerBin`, `rowsPerBin` (int); `scatterToBlank`, `primaryTransmission` (double[][]) per [view][bin]; `sigmaBins` (double[]); `histories` (long[]); `proxyHu` (double[]) | - | Validates that all maps and per-view lists have the right lengths (ArgumentException). Bin index = row bin x Bins1 + channel bin. |
| `CtScatterResult.DetectorRows` | init: value (int) | int | Rows of the field; defaults to Bins2 x RowsPerBin; the init setter checks `CoarseBins.Count(value, RowsPerBin) == Bins2` (ArgumentOutOfRangeException). |
| `CtScatterResult` read-only properties | - | - | `Views`, `Bins1`, `Bins2`, `ChannelsPerBin`, `RowsPerBin`, `ScatterToBlank`, `PrimaryTransmission`, `SigmaBins`, `HistoriesPerView`, `ProxyHu`, and `MaxSigmaBins` (largest sigma over views). |
| `CtScatterResult.WithScatter` | `scatterToBlank` (double[][]) | CtScatterResult | Copy with the scatter maps replaced (other lists copied as arrays). |
| `CtScatterResult.InterpolateAt` | `geometry` (FanBeamGeometry); `rowZMm` (IReadOnlyList<double>) - row z positions relative to the field centre; `rowWidthMm` (double) | float[] - scatter-to-blank per (row, view, channel) of a sinogram | Validates the geometry's coarse channel bin count and positive row width, converts z to coarse row coordinates and calls `InterpolateRows`. |
| `CtScatterResult.Interpolate` | `geometry`; `rows` (int) | float[] | As `InterpolateAt` for `rows` rows spanning the same field (row centres). |
| `CtScatterResult.ScatterToPrimary` | `view` (int) | double[] | Per bin s / max(primary transmission, 1e-30). |
| `CtScatterResult.InterpolateRows` (private) | `geometry`; `rowCoordinates` (double[]) coarse row coordinates | float[] | Precomputes cubic channel taps (clamped), then in parallel per view builds the coarse channel line at each row by linear z interpolation of the four periodic Catmull-Rom view taps, and interpolates to each channel. |
| `CtScatterResult.CubicTaps` (private static) | `x` (double); `n` (int); `periodic` (bool) | (int[] Index, double[] Weight) | Four Catmull-Rom (Keys, a = -1/2) taps at x; indices wrap (periodic) or clamp. |
| `CtScatterResult.Axis` (private static) | `x` (double); `n` (int) | (int Lo, int Hi, double F) | Linear interpolation bracket held at the ends. |
| `CtScatterSimulation.SigmaLadderStepBins` | - | const 0.25 | Step of the sigma search. |
| `CtScatterSimulation.Run` (public overload) | `grid`; `geometry`; `rows`; `rowWidthMm`; `spectrumAtFanAngle`; `response`; `seed` (ulong); `options`; `acceptance`; `progress`; `cancellationToken`; `kernelTable` (ScatterKernelTable?); `sliceThicknessMm` (double) | CtScatterResult | Calls the full overload with the CPU batch runner. |
| `CtScatterSimulation.Run` (full overload) | as above plus `batches` (ScatterBatchRunnerFactory?) | CtScatterResult | Validates options (RatioSmoothing needs a kernel table; at least 1 view and 2 batches per round), builds one detector and `MonteCarloScatter` per sparse view, makes the runner (factory or `CpuScatterBatchRunner`), runs `RunView` per view (serially, or concurrently up to `runner.ConcurrentViews`), reports progress via Interlocked count, disposes the runner in `finally`. |
| `CtScatterSimulation.ForEachView` (private) | `views`, `threads` (int); `view` (Action<int>); `ct` | void | `Parallel.For` over views; rethrows the first non-cancellation inner exception unwrapped. |
| `CtScatterSimulation.WaterMuPerMm` (private) | `spectrumAtFanAngle` | double | Effective mu of water (1/mm) for the central beam hardened by `CtNumberReference.HardeningWaterMm` of water; HU scale of the stopping rule. |
| `CtScatterSimulation.RunView` (private) | `mc` (MonteCarloScatter); `det` (ArcScatterDetector); `g` (FanBeamGeometry); `o` (CtScatterOptions); `view` (int); `waterMuPerMm`; `model` (ScatterKernelTable?); `sliceRowBins` (double); `runner`; `ct` | (double[] Map, double[] Transmission, double Sigma, long Histories, double ProxyHu) | Computes blank and primary and transmission t; optional model shape for ratio smoothing; chooses central bins; loops: add a round of batches (even to tally A, odd to B), form raw ratios, set cap = fixed sigma or `AdaptiveSigmaBins(min(n, floor))`, climb the sigma ladder from 0 by 0.25 until the proxy meets the target or the cap is reached, stop when n >= floor and target met or the next round would exceed the history cap. Result map = mean of the two smoothed halves. Local function `Smooth` applies isotropic or aspect-weighted (sigma/aspect across channels, sigma x aspect across rows) Gaussian smoothing, ratio-form when a model shape exists. |
| `CtScatterSimulation.Ratio` (private) | `s`, `blank` (double[]) | double[] | s/blank per bin, 0 where blank is 0. |
| `CtScatterSimulation.SparseGeometry` (internal) | `geometry`; `sparseViews` (int) | FanBeamGeometry | `geometry.With(channels, sparseViews)`. |
| `CtScatterSimulation.ModelShape` (internal) | `table` (ScatterKernelTable); `t` (double[]) transmission; `n1`, `n2` (int) | double[] | Kernel estimate floored at 5 % of its maximum; ArgumentException when the table bins differ from the detector's. |
| Constants | - | - | private `MmPerCm` 10, `RatioFloorFraction` 0.05. |

### CtScatterSimulation.Kernel.cs

`Olympus.Simulation/Physics/Transport/CtScatterSimulation.Kernel.cs` · 50 lines

The "faster physics option" of the CT scatter run: a partial of `CtScatterSimulation` that builds the same coarse detectors and sparse views as the Monte Carlo `Run`, but takes the analytic primary transmission through the transport grid (no histories) and estimates scatter with the kernel superposition (`KernelScatter.EstimateView`). Sigma, histories and noise proxy of the result are zero.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `CtScatterSimulation.Kernel` | `grid` (TransportGrid); `geometry` (FanBeamGeometry); `rows` (int) - detector rows of the field; `rowWidthMm` (double); `spectrumAtFanAngle` (Func<double, XraySpectrum>); `response` (ScatterResponse); `table` (ScatterKernelTable); `options` (CtScatterOptions?); `acceptance` (Func<ArcScatterDetector, ScatterAcceptance>?); `progress`; `cancellationToken` | CtScatterResult - scatter-to-blank maps and primary transmissions per sparse view | Validates arguments (null checks, SparseViews at least 1 and table bin sizes equal to the options, else ArgumentOutOfRange/ArgumentException). For each sparse view builds an `ArcScatterDetector` and a `MonteCarloScatter` (used only for `BlankSignal` and `AnalyticPrimary`), forms transmission = primary/blank per bin (1 where blank is 0), and the kernel estimate; the fan-angle spectrum table is built once from the first view. Reports progress per view; returns a result with zero sigma/histories/proxy and `DetectorRows = rows`. |

### DoseSimulation.cs

`Olympus.Simulation/Physics/Transport/DoseSimulation.cs` · 247 lines

Monte Carlo dose run of a CT exposure on the same transport engine (Woodcock tracking, bound-electron Compton and Rayleigh, photoelectric absorption by survival biasing, Russian roulette, Philox stream per batch). Photons start at the `ScatterSource` for view 0 and are rotated about z by a gantry angle drawn per history (full rotation) or kept at view 0; everything is scored through an `IDoseTally`. Batches run in parallel in waves and are summed in batch order so a seed reproduces whatever the thread count.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DoseSimulationOptions` (sealed record) | - | - | State properties: `HistoriesPerBatch` (8192), `CutoffKeV` (5), `RouletteWeightFraction` (0.05), `RouletteSurvival` (0.2), `FullRotation` (true), `PrimaryOnly` (stop at first collision), `BatchesPerWave` (0 = 4 x cores), `MaxDegreeOfParallelism` (0 = all cores). |
| `DoseSimulation` (sealed class) | ctor: `grid` (TransportGrid); `source` (ScatterSource); `options` (DoseSimulationOptions?) | - | Throws for null arguments or non-positive `HistoriesPerBatch`. Properties `Grid`, `Source`, `Options`. |
| `DoseSimulation.Run<T>` | `seed` (ulong); `group` (int) - stream group; `batches` (int); `newTally` (Func<T>); `add` (Action<T>); `progress`; `cancellationToken` | void | Runs waves of batches with `Parallel.For`; each batch uses stream (group << 32 \| batch number) and its own tally from `newTally`; after each wave calls `add` for the tallies in batch order and reports progress. Cancellation inside batches is rethrown as `OperationCanceledException`. ArgumentOutOfRangeException for negative batches. |
| `DoseSimulation.Run` (DoseTally overload) | `seed`; `group`; `batches`; `newTally` (Func<DoseTally>); `progress`; `cancellationToken` | DoseTally - the summed tally | Creates the sum tally and folds each batch in with `DoseTally.Add`. |
| `DoseSimulation.RunBatch<T>` (private) | `seed`, `stream` (ulong); `tally` (T); `ct` | void | For each history: samples a point on the source aperture, the aperture-bin spectrum energy and the weight w0 = area x cos^3/d^2 x fluence, draws the gantry angle, rotates position and direction and calls `Transport`; adds the batch's history count to the tally at the end. Checks cancellation every 256 histories. |
| `DoseSimulation.Transport<T>` (private) | `rng` (ref TransportRandom); `tally`; `s` (Scratch); `rot` (Rotation); `start`, `u` (Vec3); `e` (double) keV; `w0` (double) | void | Clips the ray to the grid (a miss is tallied as an infinite flight plus escape); then Woodcock-tracks collision to collision: scores each flight, deposits the photoelectric share w(1 - survive) e, picks Compton or Rayleigh and the material in proportion to rho sigma, deposits the Compton electron energy w e (1 - q) locally, rotates the direction, applies the energy cut-off (local deposit) and Russian roulette. Escapes are scored in the view-0 frame (rotation undone). `PrimaryOnly` returns after the first flight. A voxel with zero total attenuation silently ends the history. |
| `DoseSimulation.SetEnergy` (private) | `s` (Scratch); `e` (double) | void | Fills the per-material total mass attenuation and mu per density at energy e. |
| `DoseSimulation.Scratch` (private class) | ctor: `materials` (int) | - | Per-batch buffers for mu, mass attenuation and the per-voxel pair lists (material, density, coherent, incoherent). |
| `DoseSimulation.Rotation` (private readonly struct) | ctor: `beta` (double) | - | `Apply` rotates a vector by beta about z; `Undo` rotates back; `UndoDirection` is the same as `Undo`. |
| Constants | - | - | `CancelCheckInterval` 256, `EntryNudgeMm` 1e-7, `WaveBatchesPerCore` 4. |

### DoseTally.cs

`Olympus.Simulation/Physics/Transport/DoseTally.cs` · 269 lines

Scoring side of the dose run: the `IDoseTally` interface, the `AirCavity` scoring volume (cylinder along z split into z bins), the air kerma factor table `AirKermaFactors` and the standard `DoseTally`. Air kerma is scored by track length; voxel energy deposition and escaping-photon fluence on a `ScatterDetector` are optional.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IDoseTally` (interface) | - | - | Members `Flight`, `Deposit`, `Escape` and the `Histories` property (get/set). |
| `AirCavity` (sealed record) | `Name`; `CentreXMm`, `CentreYMm`, `RadiusMm`, `ZMinMm`, `ZMaxMm` (double); `Bins` (int, default 1) | - | An ionisation-chamber cavity (scoring only; the grid supplies the material). Computed `LengthMm`, `BinVolumeMm3`, `BinCentreZMm(bin)`. |
| `AirCavity.Validate` | - | void; throws ArgumentOutOfRangeException | Needs positive radius, z max above z min and at least one bin. |
| `AirCavity.AddTrackLength` (internal) | `p` (Vec3); `u` (Vec3); `lengthMm` (double); `scale` (double); `perBin` (Span<double>) | void | Intersects the segment with the cylinder (quadratic in the plane) and the z range, then adds the in-cavity length times scale to the bins, walking z bins for inclined tracks (length per unit z = 1/\|uz\|). |
| `AirKermaFactors.At` | `keV` (double) | double - E (mu_en/rho)_air, keV cm2/g | Lazily builds a table on the transport energy grid from the shipped cross-section tables (NISTIR 5632 mu_en/rho) and interpolates linearly; clamps at both ends. |
| `DoseTally` (sealed class) | ctor: `cavities` (IReadOnlyList<AirCavity>); `voxels` (int); `detector` (ScatterDetector?) | - | Allocates kerma and squared-kerma arrays per cavity bin, a voxel-energy array when voxels > 0 and primary/scatter fluence arrays when a detector is given. |
| `DoseTally` properties | - | - | `CavityKerma`, `CavityKermaSquares`, `VoxelEnergy?`, `PrimaryFluence?`, `ScatterFluence?`, `Histories` (get/set), `Batches` (private set). |
| `DoseTally.Flight` | `from`, `u` (Vec3); `lengthMm` (double); `keV` (double); `weight` (double) | void | For each cavity adds weight x E mu_en/rho x track length per mm^3 x 100 (per cm^2) to its bins; returns at once without cavities. |
| `DoseTally.Deposit` | `voxel` (int); `keVTimesWeight` (double) | void | Adds to `VoxelEnergy[voxel]` when tallied and voxel >= 0. |
| `DoseTally.Escape` | `p`, `u` (Vec3); `keV`; `weight`; `scattered` (bool) | void | If a detector exists and the ray crosses it, adds weight / bin area to the scatter or primary fluence. |
| `DoseTally.Add` | `other` (DoseTally) | void | Sums arrays and histories. A tally with `Batches == 0` counts as one batch and contributes (batch mean)^2 to the squared kerma; otherwise its squares and batch count are added. |
| `DoseTally.MeanKerma` | `cavity` (int) | double[] | Kerma per history per z bin (0 when no histories). |
| `DoseTally.KermaStandardError` | `cavity` (int) | double[] | sqrt(max(0, mean of batch means squared - mean^2)/(n - 1)) per bin; zeros for fewer than two batches. |
| `DoseTally.AddArray` (private static) | `into`, `from` (double[]?) | void | Element-wise add, skipped when either is null. |

### GridAcceptance.cs

`Olympus.Simulation/Physics/Transport/GridAcceptance.cs` · 52 lines

Anti-scatter grid as a `ScatterAcceptance` delegate for a CT arc detector: focused one-dimensional grid whose septa are planes through the focal spot; transmission T = max(0, d - h \|tan theta\|)/D (geometric limit, opaque septa), angle taken at the bin centre. Used by the CPU scatter runs; `FocalDirections` is shared with the GPU twin.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `GridAcceptance.For` | `detector` (ArcScatterDetector); `grid` (AntiScatterGrid) | ScatterAcceptance | Precomputes per-bin focal directions and returns a delegate (bin, direction) giving the transmission; 0 for directions with no forward component along the bin's focal direction; primary (across = 0) gets d/D. |
| `GridAcceptance.FocalDirections` (internal) | `detector` | (double[] Nx, double[] Ny) | Unit in-plane direction from the focal spot to each bin centre. |

### MonteCarloScatter.cs

`Olympus.Simulation/Physics/Transport/MonteCarloScatter.cs` · 169 lines

Main part of the Monte Carlo x-ray scatter engine on a coarse detector: constructor, batch running, analytic blank/primary signals, response interpolation and the direction-rotation helper. Streams are (seed, view << 32 | batch), tallies are summed in batch order, so results are bit-identical for a seed whatever the thread count.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MonteCarloScatter` (sealed partial class) | ctor: `grid` (TransportGrid); `source` (ScatterSource); `detector` (ScatterDetector); `response` (ScatterResponse); `options` (MonteCarloScatterOptions?); `acceptance` (ScatterAcceptance?) | - | Validates arguments (HistoriesPerBatch must be positive), precomputes the response on the transport energy grid and the bin count. Properties `Grid`, `Source`, `Detector`, `Options`, `Response`, `Acceptance`. |
| `MonteCarloScatter.RunBatches` | `seed` (ulong); `view` (int); `firstBatch`, `count` (int); `cancellationToken` | ScatterTally[] - one per batch in order | Parallel batches (max threads from options); cancellation is rethrown as `OperationCanceledException`; negative arguments throw ArgumentOutOfRangeException. |
| `MonteCarloScatter.Run` | `seed`; `view`; `batches` (int); `cancellationToken` | ScatterTally - sum | Runs batches 0..n-1 and adds them in order. |
| `MonteCarloScatter.BlankSignal` | - | double[] per bin | Blank (no object) primary signal at each bin centre (spectrum x response x fluence x cos/r^2 x acceptance; 0 outside the aperture). |
| `MonteCarloScatter.AnalyticPrimary` | `subPoints` (int, default 1) | double[] per bin | Primary signal through the transport grid (attenuation along a voxel march), averaged over subPoints^2 points per bin; parallel over bins. |
| `MonteCarloScatter.PrimaryAt` (private) | `d` (Vec3) point; `bin` (int); `attenuate` (bool) | double | Source-to-point primary: aperture test, incidence cosine, optional areal-density attenuation, spectrum-weighted response, acceptance. |
| `MonteCarloScatter.ResponseAt` (private) | `keV` | double | Linear interpolation of the precomputed response table, clamped at the top. |
| `MonteCarloScatter.Rotate` (internal static) | `u` (Vec3) unit; `c` (double) polar cosine; `phi` (double) azimuth | Vec3 | Rotates u by the scattering angle and azimuth (special case near the z axis). Also used by `DoseSimulation`. |
| Constants | - | - | `CancelCheckInterval` 256, `ResponseStepKeV`. |

### MonteCarloScatter.History.cs

`Olympus.Simulation/Physics/Transport/MonteCarloScatter.History.cs` · 190 lines

Per-history part of the partial class `MonteCarloScatter`: batch loop, photon transport, and forced-detection scoring. Each history gets its own Philox substream (`StartHistory(h)`) so A/B runs with the same seed are correlated history by history. Photoelectric absorption is handled by weight reduction, with Russian roulette; at each real collision the expected next-scatter signal is scored towards a random subset of k bins (weight N/k).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MonteCarloScatter.Scratch` (private class) | ctor: `materials`, `bins` (int) | - | Buffers for mu, mass attenuation, areal density per material, voxel pair lists, and the identity permutation plus swap partners of the partial shuffle. |
| `MonteCarloScatter.RunBatch` (private) | `seed`, `stream` (ulong); `ct` | ScatterTally | Creates the batch RNG and tally (Histories = batch size); per history samples the aperture position, spectrum bin, energy and weight and calls `Transport`. |
| `MonteCarloScatter.Transport` (private) | `rng` (ref); `t` (ScatterTally); `s`; `start`, `u` (Vec3); `e`; `w0` | void | Clips to the grid (a miss tallies an uncollided crossing when enabled); Woodcock-tracks; at each real collision accumulates coherent/incoherent/total, calls `Score` with weight/total, applies survival biasing, chooses process and material, scatters (Compton changes the energy), applies the energy cut-off, re-reads energy-dependent tables after Compton and applies Russian roulette. Uncollided photons that escape are tallied at the detector. |
| `MonteCarloScatter.SetEnergy` (private) | `s`; `e` | void | Fills total mass attenuation and mu per density for every material at energy e. |
| `MonteCarloScatter.Score` (private) | `rng`; `t`; `s`; `p`, `u` (Vec3); `e`; `wOverTot` (double); `pairs` (int); `order` (int) | void | Chooses k = ForcedDetectionBins (all bins when 0 or at least N), scores via `ScoreBins`, then undoes the partial shuffle so every score starts from the identity permutation. |
| `MonteCarloScatter.ScoreBins` (private) | `rng`; `t`; `s`; `p`, `u`; `e`; `wOverTot`; `pairs`; `order`; `nb`, `k` (int) | void | For each selected bin: skips back-facing or zero-acceptance bins, evaluates the Compton and Rayleigh angular densities (sum over the voxel's materials) toward the bin centre, attenuates with exp(-sum mu A) along a voxel march (at the scattered energy e' for Compton), multiplies by cos(incidence)/r^2, N/k, acceptance and the detector response, and adds to `Scatter` (and `SingleScatter` for first scatters). |
| `MonteCarloScatter.TallyUncollided` (private) | `t`; `p`, `u` (Vec3); `e`; `w0` | void | If the ray crosses the detector adds w0 x response x acceptance / bin area to `Uncollided`. |
| Constants | - | - | `EntryNudgeMm` 1e-7. |

### ScatterBatchRunner.cs

`Olympus.Simulation/Physics/Transport/ScatterBatchRunner.cs` · 46 lines

Abstraction that runs Monte Carlo batches of one sparse CT scatter view for the stopping rule: `IScatterBatchRunner`, the factory delegate and the CPU implementation. A batch is identified by (view, number), which fixes its random streams, so a GPU runner may compute ahead without changing results.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IScatterBatchRunner` (interface) | - | - | `AddBatches(view, firstBatch, count, even, odd, ct)` adds batches in order to the even/odd half tallies; `ConcurrentViews` (default 1) says how many views may run at once. |
| `ScatterBatchRunnerFactory` (delegate) | `views` (IReadOnlyList<MonteCarloScatter>); `seed` (ulong); `options` (CtScatterOptions) | IScatterBatchRunner | Creates the runner for one scatter run. |
| `CpuScatterBatchRunner` (sealed class) | ctor: `views`, `seed` | - | CPU runner. |
| `CpuScatterBatchRunner.ConcurrentViews` | - | int | Always `Environment.ProcessorCount` (ignores the transport options' thread limit). |
| `CpuScatterBatchRunner.AddBatches` | `view`, `firstBatch`, `count` (int); `even`, `odd` (ScatterTally); `cancellationToken` | void | `RunBatches` for the view, then adds each batch to `even` if its number is even else `odd`. |

### ScatterDetector.cs

`Olympus.Simulation/Physics/Transport/ScatterDetector.cs` · 234 lines

The coarse detector abstraction of a scatter run and its two implementations, plus the helper for grouping detector elements into coarse bins. Bin index = row bin x Count1 + channel bin. `ArcScatterDetector` is the third-generation arc (cylinder of radius SDD about the vertical axis through the focal spot) used by CT scatter; `PlanarScatterDetector` is a flat detector used by validation tests.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ScatterDetector` (abstract class) | - | - | Abstract `Count1`, `Count2`, `Point(bin, f1, f2)`, `FaceNormal(point)`, `BinAreaMm2(bin)`, `TryCross(p, u, out bin)`; concrete `BinCount` = Count1 x Count2 and `Centre(bin)` = `Point(bin, 0, 0)`. |
| `PlanarScatterDetector` (sealed class, primary ctor) | `centreMm`, `faceNormal`, `axis1`, `axis2` (Vec3); `pitch1Mm`, `pitch2Mm` (double); `count1`, `count2` (int) | - | Flat detector of square-grid bins. |
| `PlanarScatterDetector.Point` | `bin`; `f1`, `f2` (double) offsets in bin fractions | Vec3 | Point at fractional offsets from the bin centre. |
| `PlanarScatterDetector.FaceNormal` / `BinAreaMm2` | `point` / `bin` | Vec3 / double | Constant normal / pitch1 x pitch2. |
| `PlanarScatterDetector.TryCross` | `p`, `u` (Vec3); `bin` (out int) | bool | Ray-plane intersection for rays heading against the normal; false outside the bins or for t < 0. |
| `ArcScatterDetector` (sealed class) | ctor: `geometry` (FanBeamGeometry); `view` (int); `rows` (int); `rowWidthMm` (double) - at isocentre; `channelsPerBin`, `rowsPerBin` (int) | - | Builds the arc for one view: source position, direction to isocentre and tangent, coarse bin counts and last-bin fractions via `CoarseBins`, fan-angle bin width, z origin and bin height magnified by SDD/SID. ArgumentOutOfRangeException for non-positive sizes. |
| `ArcScatterDetector` properties | - | - | `Geometry`, `ChannelsPerBin`, `RowsPerBin`, `Rows`, `RowWidthMm`, `SourceMm`, `TowardsIsocentre`, `Tangent`, `Count1`, `Count2`. |
| `ArcScatterDetector.BinGammaRad` | `i` (int) channel bin | double - fan angle at the bin centre, rad | Accounts for a partial last bin. |
| `ArcScatterDetector.Width1` / `Width2` (private) | `i` / `j` (int) | double | Width of the bin as a fraction of a whole bin (last bin only). |
| `ArcScatterDetector.Point` | `bin`; `f1`, `f2` | Vec3 | Point on the arc at the bin's fan angle and detector z. |
| `ArcScatterDetector.FaceNormal` | `point` | Vec3 | In-plane unit vector from the point to the source. |
| `ArcScatterDetector.BinAreaMm2` | `bin` | double | SDD x dGamma x width1 x dz x width2. |
| `ArcScatterDetector.TryCross` | `p`, `u`; `bin` (out) | bool | Intersects the ray with the detector cylinder (far root), requires the forward half, converts to fan angle and z, and returns the coarse bin; false outside the covered range or for vertical rays. |
| `ArcScatterDetector.Source` | `spectrum` (ScatterSpectrum) | ScatterSource | Aperture on the isocentre plane spanning the fan (half width SID tan of the largest fan angle) and the collimated z field. |
| `CoarseBins` (static class) | - | - | Grouping of channels or rows into bins of fixed size; the last bin may be partial. |
| `CoarseBins.Count` | `elements`, `perBin` (int) | int | ceil(elements/perBin). |
| `CoarseBins.LastFraction` | `elements`, `perBin` | double | Width of the last bin as a fraction of a whole bin, in (0, 1]. |
| `CoarseBins.Range` | `bin`, `elements`, `perBin` | (int First, int Length) | First element and count of a bin. |
| `CoarseBins.Coordinate` | `position` (double) in elements; `elements`, `perBin` | double - bin coordinate (0 = first bin centre) | Linear between bin centres, with the partial edge bin mapped to its own centre. |

### ScatterSmoothing.cs

`Olympus.Simulation/Physics/Transport/ScatterSmoothing.cs` · 205 lines

Smoothing of coarse scatter maps and the reconstruct-free noise proxy of the Monte Carlo stopping rule. Provides the history-adaptive Gaussian width sigma(N), separable (optionally ratio-form) Gaussian smoothing on the coarse bin grid, and the proxy that estimates the pixel noise (HU) the scatter error would add to a Standard-kernel reconstruction by filtering the half-difference error like a ramp-filtered projection.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| Constants | - | - | `ReferenceHistories` 6e5, `ReferenceSigmaBins` 2.0, `UnsmoothedHistories` 1e7; private `TruncationSigmas` 3, `SliceSamplesPerRowBin` 8, `CtHuScale` 1000, `MinTransmission` 1e-12. |
| `ScatterSmoothing.AdaptiveSigmaBins` | `historiesPerView` (double) | double - sigma, coarse bins | a (N^-1/4 - N0^-1/4) with sigma(6e5) = 2; 0 at or above 1e7; 8 for non-positive N. |
| `ScatterSmoothing.Gaussian` (5-argument) | `map` (ReadOnlySpan<double>) n1 x n2 (index j n1 + i); `n1`, `n2`; `sigma1Bins`, `sigma2Bins` (double) | double[] | Separable Gaussian along channels then rows, renormalised at the edges, axes with sigma <= 0 untouched; ArgumentException when the length is wrong. |
| `ScatterSmoothing.Gaussian` (4-argument) | `map`, `n1`, `n2`, `sigmaBins` | double[] | Isotropic version. |
| `ScatterSmoothing.Pass` (private) | `map` (double[]) in place; `n1`, `n2`; `sigma`; `along1` (bool) | void | One-axis truncated (3 sigma) Gaussian with edge renormalisation. |
| `ScatterSmoothing.RatioGaussian` (5- and 6-argument) | `map`, `shape` (ReadOnlySpan<double>) positive; `n1`, `n2`; `sigma(s)` | double[] | Smooths map/shape and multiplies by shape again, so structure present in the shape is not blurred. ArgumentException on length mismatch. |
| `ScatterSmoothing.NoiseProxyHu` | `halfA`, `halfB`, `transmission` (ReadOnlySpan<double>) n1 x n2; `n1`, `n2`; `channelsPerBin` (int); `channelSpacingMm` (double); `centralChannelBins` (IReadOnlyList<int>); `waterMuPerMm` (double); `views` (int); `sliceRowBins` (double) | double - proxy, HU | Error e = (A - B)/(2 t); interpolates each coarse row linearly to channels; for slices centred on every coarse row centre and midway between them (averaging the rows a slice of the given thickness covers) filters the profile by the band-limited ramp with the Standard window (`RampFilter`), takes the RMS over the central channels, then HU = 1000/mu_w x pi x RMS/sqrt(views). Throws ArgumentException on bad arguments. |
| `ScatterSmoothing.SliceRowWeights` (private) | `centre`, `widthRowBins` (double); `n2` | double[] | Row weights of a slice (linear interpolation in z averaged over 8 sub-samples per row bin, held at the ends). |
| `ScatterSmoothing.ProxyKernel` | - | FbpKernel | `FbpKernel.Standard`. |

### ScatterSource.cs

`Olympus.Simulation/Physics/Transport/ScatterSource.cs` · 125 lines

The photon source of the scatter and dose transports: `ScatterSpectrum` (per-aperture-bin discrete energies, sampling CDF and relative fluence, built from the spectra after the bowtie) and the `ScatterSource` record (a point source emitting into a rectangular aperture on the plane at a distance along its axis).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ScatterSpectrum` (sealed class) | private ctor: `bins` (IReadOnlyList<XraySpectrum>) | - | Per bin keeps positive-fluence energies (clamped to the transport maximum 150 keV), probabilities, CDF (last = 1) and the total fluence, finally normalised so the largest bin is 1. ArgumentException for a bin without fluence. |
| `ScatterSpectrum.Bins` | - | int | Number of aperture bins. |
| `ScatterSpectrum.Uniform` | `spectrum` (XraySpectrum) | ScatterSpectrum | One bin for the whole aperture. |
| `ScatterSpectrum.ByFanAngle` | `atFanAngle` (Func<double, XraySpectrum>); `apertureDistanceMm`, `halfWidthMm` (double); `bins` (int) | ScatterSpectrum | Bin b uses the spectrum at the fan angle atan(a_b/D) of its centre; ArgumentOutOfRangeException when bins < 1. |
| `ScatterSpectrum.Energies` / `Probabilities` / `Fluence` | `bin` (int) | ReadOnlySpan<double> / ReadOnlySpan<double> / double | Accessors for a bin. |
| `ScatterSpectrum.Cdf` (internal) | `bin` | ReadOnlySpan<double> | The CDF (read by the GPU twin). |
| `ScatterSpectrum.Sample` (internal) | `bin`; `rng` (ref TransportRandom) | double - keV | Binary search of the CDF with one random number. |
| `ScatterSource` (sealed record) | `PositionMm`, `Axis`, `Axis1`, `Axis2` (Vec3); `ApertureDistanceMm`, `HalfWidth1Mm`, `HalfWidth2Mm` (double); `Spectrum` (ScatterSpectrum) | - | Source description. `ApertureAreaMm2` = 4 half1 half2. |
| `ScatterSource.SpectrumBin` (internal) | `a` (double) mm along Axis1 | int | Aperture bin of the coordinate (0 for a single bin). |
| `ScatterSource.InAperture` (internal) | `omega` (Vec3) unit; `bin` (out int) | bool | True when the direction passes through the aperture rectangle; returns its spectrum bin. |

### ScatterTally.cs

`Olympus.Simulation/Physics/Transport/ScatterTally.cs` · 104 lines

Small shared types of the Monte Carlo scatter: detector response and acceptance delegates, built-in responses, the scatter options record and the per-batch tally.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ScatterResponse` (delegate) | `keV` (double) | double | Detector response per photon. |
| `ScatterAcceptance` (delegate) | `bin` (int); `direction` (Vec3) | double | Angular transmission of the anti-scatter grid. |
| `ScatterResponses` (static class) | - | - | `PhotonCounting` (1) and `EnergyIntegrating` (E). |
| `MonteCarloScatterOptions` (sealed record) | - | - | State properties: `ForcedDetectionBins` (16; 0 or at least N = all bins), `CutoffKeV` (5), `HistoriesPerBatch` (2048), `RouletteWeightFraction` (0.05), `RouletteSurvival` (0.2), `TallyUncollided`, `MaxDegreeOfParallelism`, `RandomDomain` (Philox domain). |
| `ScatterTally` (sealed class) | ctor: `bins` (int) | - | Arrays `Scatter`, `SingleScatter`, `Uncollided` per bin plus `Histories`, `RealCollisions`. |
| `ScatterTally.Add` | `other` (ScatterTally) | void | Bin-wise sum and totals; callers add in fixed order for reproducibility. |
| `ScatterTally.MeanScatter` / `MeanSingleScatter` / `MeanUncollided` | - | double[] | Per-history means (zeros when no histories). |
| `ScatterTally.Mean` (private) | `a` (double[]) | double[] | Scales by 1/Histories. |

### TransportGrid.cs

`Olympus.Simulation/Physics/Transport/TransportGrid.cs` · 266 lines

The coarse transport grid of a Monte Carlo run: cubic voxels (typically 1-2 mm) each holding up to `MixedVoxel.MaxLabels` (material, partial density) pairs, so boundary voxels keep their materials. The world (label 0, air) is vacuum. Voxels reference deduplicated "compositions"; blocks of 8^3 voxels carry per-material maximum densities for the Woodcock majorant. Built from a compiled phantom through the rasteriser or from a voxel function; read-only afterwards, so threads share it. Internal spans expose the tables to the GPU twin.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TransportGrid` (sealed partial class) | private ctor: `minCornerMm`, `voxelMm`, `nx`, `ny`, `nz`, `materials`, `composition` (int[]), `compositions` (list of pair arrays) | - | Validates sizes; flattens compositions into slot arrays; computes block counts, per-block max densities and empty flags. |
| Constants | - | - | `BlockVoxels` 8, `SlotsPerVoxel` (= `MixedVoxel.MaxLabels`), `CmPerMm` 0.1. |
| Properties | - | - | `MinCornerMm`, `VoxelMm`, `Nx`, `Ny`, `Nz`, `MaxCornerMm` (computed), `Materials` (prepared `TransportMaterial` list), internal `BlocksX/Y/Z` and the table spans `CompositionIndices`, `CompositionCounts`, `CompositionMaterials`, `CompositionDensities`, `BlockMaxDensities`, `BlocksEmpty`. |
| `TransportGrid.FromPhantom` | `phantom` (CompiledPhantom) already placed; `materials` (PhantomMaterialLibrary); `voxelMm` (double, 2); `maxDegreeOfParallelism`; `cancellationToken` | TransportGrid | Covers the union of the region bounds with cubic voxels, rasterises (`PhantomRasterizer`), resolves materials per label (density = material density x label density scale), builds pure compositions per label and one new composition per mixed voxel (merging equal materials, weighting by volume fraction). ArgumentException for an empty phantom. |
| `TransportGrid.FromFunction` | `minCornerMm` (Vec3); `voxelMm`; `nx`, `ny`, `nz`; `materials` (IReadOnlyList<PhantomMaterial>); `voxel` (Func<int,int,int,(int Material, double DensityGPerCm3)>) | TransportGrid | Builds a grid from a function, deduplicating compositions by (material, density); material -1 or non-positive density is vacuum; out-of-range material throws. |
| `TransportGrid.Prepare` | `material` (PhantomMaterial) | TransportMaterial | Prepared transport tables, cached per material instance in a `ConditionalWeakTable`. |
| `TransportGrid.VoxelMu` (internal) | `voxel`; `muPerDensity` | double | Linear attenuation (1/mm) of a voxel for the given per-material mu/rho x 0.1. |
| `TransportGrid.VoxelPairs` (internal) | `voxel`; `material` (Span<int>); `density` (Span<double>) | int - pair count | Copies the voxel's (material slot, density) pairs; 0 for vacuum. |
| `TransportGrid.MaterialMassG` | `material` (int) | double - g | Total mass of a material slot in the grid (used by tests). |

### TransportGrid.Tracking.cs

`Olympus.Simulation/Physics/Transport/TransportGrid.Tracking.cs` · 131 lines

Ray operations of `TransportGrid`: slab clipping, Woodcock (delta) tracking with local block majorants, and the Amanatides-Woo voxel march that accumulates areal density per material.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TransportGrid.Clip` | `p`, `u` (Vec3); `tLo`, `tHi` (double); `t0`, `t1` (out double) | bool | Clips p + t u to the grid box; false when it misses. |
| `TransportGrid.Track` (internal) | `p` (ref Vec3) position, updated; `u` (Vec3); `muPerDensity` (ReadOnlySpan<double>) per material (mu/rho x 0.1); `rng` (ref TransportRandom); `voxel` (out int) | bool - true at a real collision | Per block: majorant = sum of max density x mu/rho; empty or zero-majorant blocks are skipped to the block exit; otherwise samples a step, and on a real collision accepts with probability mu_voxel/majorant. Returns false (voxel -1) when the photon leaves the grid. |
| `TransportGrid.ArealDensity` (internal) | `a`, `b` (Vec3) segment; `arealDensity` (Span<double>) per material, accumulated | void | Voxel march between the points adding density x length (g/cm^2) for each material of each crossed voxel. |
| `TransportGrid.AddVoxel` (private) | `voxel` (int); `lengthMm` (double); `arealDensity` | void | Adds one voxel's composition x length. |
| `TransportGrid.FaceDistance` / `NextFace` / `Slab` (private static) | position, direction and bounds | double / double / bool | Distance to a slab face, to the next voxel face, and one slab of the box clip. |
| Constants | - | - | `FaceNudgeMm` 1e-7. |

### TransportMaterial.cs

`Olympus.Simulation/Physics/Transport/TransportMaterial.cs` · 302 lines

One material prepared for photon transport: XCOM partial mass attenuation (coherent, incoherent, photoelectric, total) on a 0.25 keV grid up to 150 keV, form-factor F^2 and incoherent function S tables on a momentum-transfer grid, angular normalisations, and the samplers (Kahn Klein-Nishina with S(x) rejection for Compton, PENELOPE-style for Rayleigh). Also declares `TransportRandom`, the value-type Philox4x32-10 generator used in the transport inner loops. Compton kinematics are free-electron; photoelectric absorption ends the photon; no fluorescence.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| Constants | - | - | `EnergyStepKeV` 0.25, `MaxEnergyKeV` 150, `EnergyCount` 601, `XStep` 0.002, `XCount` 7501, `ElectronRestEnergyKeV` 510.99895; private `NormalisationSteps` 2000 and `TableMinKeV` 1. |
| `TransportMaterial` ctor (material) / (material, xcom, factors) | `material` (PhantomMaterial); optional `xcom` (CrossSectionTables), `factors` (ScatteringFactorTables) | - | Fills the mass-attenuation tables per energy (below 1 keV uses the 1 keV value), accumulates molecular F^2 and S per element weighted by mass fraction / atomic weight, the F^2 cumulative in x^2, S_max = sum(w Z/A), and normalises the angular distributions. Null arguments throw. |
| `TransportMaterial.Key` / `DensityGPerCm3` | - | string / double | Material key and nominal density. |
| `TransportMaterial.Total` / `Coherent` / `Incoherent` | `keV` (double) | double - cm^2/g | Linear interpolation on the energy grid (clamped). The photoelectric table is kept inside `Total`; its unused accessor was removed (A13-08). |
| `TransportMaterial.Tables` (internal) | - | tuple of arrays | The tables for the GPU upload (total, coherent, incoherent, norms, F^2, S, F^2 cumulative, S_max). |
| `TransportMaterial.KleinNishina` (static) | `cosTheta`, `k` (double) E/m_e c^2; `q` (out) | double - dsigma/dOmega in r_e^2 | Free-electron Klein-Nishina; q = E'/E. |
| `TransportMaterial.AngularDensities` | `keV`; `cosTheta`; `compton`, `rayleigh`, `q` (out) | void | Normalised angular densities per steradian: KN x S(x)/norm and (1 + cos^2) F^2(x)/norm, plus q (the same for every material). |
| `TransportMaterial.SampleCompton` | `keV`; `rng` (ref); `q` (out) | double - cos theta | Kahn sampler then acceptance with S(x)/S_max. |
| `TransportMaterial.SampleRayleigh` | `keV`; `rng` (ref) | double - cos theta | Samples x^2 from the F^2 cumulative up to (E/hc)^2, converts to cos theta, accepts with (1 + cos^2)/2. |
| `TransportMaterial.SampleKleinNishina` (static) | `k` (double); `rng` (ref); `q` (out) | double - cos theta | Kahn (1954) rejection sampler. |
| `TransportMaterial.CumulativeAt` (private) | `x` (double) | double | F^2 cumulative at momentum transfer x. |
| `TransportMaterial.Normalise` (private) | - | void | Numerically integrates (midpoint, 2000 polar steps) the Rayleigh and Compton angular shapes for every grid energy into `_cohNorm` and `_incNorm`. |
| `TransportMaterial.Lerp` / `XLerp` (private static) | table (double[]); `keV` or `x` | double | Linear lookup on the energy or momentum grid with clamping. |
| `TransportRandom` (struct) | ctor: `seed` (ulong); `streamId` (ulong); `domain` (Rng.PhiloxDomain) | - | Philox4x32-10 stream: key from seed and domain, counter (block, stream id). |
| `TransportRandom.StartHistory` | `history` (uint) | void | Switches to the history's own counter substream so each history draws the same numbers whatever earlier histories consumed. |
| `TransportRandom.Next` | - | double in (0, 1] | Next 53-bit uniform from the current Philox block. |
| `TransportRandom.Refill` (private) | - | void | Generates the next four-word block. |

## Olympus.Simulation/Physics/Xray

| File | Lines |
|---|---|
| [FilterMaterials.cs](#filtermaterialscs) | 62 |
| [TungstenSpectra.cs](#tungstenspectracs) | 101 |
| [XraySpectrum.cs](#xrayspectrumcs) | 108 |

### FilterMaterials.cs

`Olympus.Simulation/Physics/Xray/FilterMaterials.cs` · 62 lines

Pure-element beam filter, HVL and anti-scatter grid materials (aluminium, copper, tungsten, lead) at NISTIR 5632 densities; kept out of the phantom material library.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| Density constants | - | - | `AluminiumDensity` 2.699, `CopperDensity` 8.960, `TungstenDensity` 19.30, `LeadDensity` 11.35 g/cm^3. |
| `FilterMaterials.Aluminium` / `Copper` / `Tungsten` / `Lead` | - | PhantomMaterial | Pure-element materials with keys filter-aluminium, filter-copper, filter-tungsten, filter-lead. |
| `FilterMaterials.All` | - | IReadOnlyList<PhantomMaterial> | The four materials. |
| `FilterMaterials.Get` | `key` (string) | PhantomMaterial | Lookup by key; KeyNotFoundException naming the known keys. |
| `FilterMaterials.Element` | `z` (int) | PhantomMaterial | 13, 29, 74 or 82 to the material; ArgumentOutOfRangeException otherwise. |
| `FilterMaterials.Pure` (private) | `key`, `name` (string); `z` (int); `density` (double) | PhantomMaterial | Makes a pure-element material sourced to NIST table 1. |

### TungstenSpectra.cs

`Olympus.Simulation/Physics/Xray/TungstenSpectra.cs` · 101 lines

Unfiltered tungsten-anode spectra from SpekPy 2.5.4: embedded CSV tables (one per anode angle 7, 10, 12, 16 degrees; one row per integer kVp 40-150; 150 one-keV bins). Tables are parsed once per angle and cached in a `ConcurrentDictionary`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TungstenSpectra.AnodeAnglesDeg` | - | IReadOnlyList<int> | 7, 10, 12, 16. |
| Constants | - | - | `MinKvp` 40, `MaxKvp` 150, `BinCount` 150, `ResourcePrefix`; private `CommentMark` '#'. |
| `TungstenSpectra.Source` | - | SourceId | `SourceId.SpekPy254`. |
| `TungstenSpectra.ResourceName` | `anodeAngleDeg` (int) | string | Embedded resource name (invariant culture). |
| `TungstenSpectra.Unfiltered` | `kvp` (double) 40-150; `anodeAngleDeg` (int) | XraySpectrum | Linear interpolation, bin by bin, between the two integer-kVp rows; ArgumentOutOfRangeException outside the range or for an angle without a table. |
| `TungstenSpectra.Parse` | `reader` (TextReader) | double[][] - one row per kVp | Parses comment-skipping CSV lines (kVp then 150 fluences, invariant culture), rejecting wrong cell counts, out-of-range or repeated kVp, negative or non-finite values and missing rows with `InvalidDataException`. |
| `TungstenSpectra.Load` (private) | `anodeAngleDeg` | double[][] | Reads and parses the embedded resource (InvalidOperationException when missing). |

### XraySpectrum.cs

`Olympus.Simulation/Physics/Xray/XraySpectrum.cs` · 108 lines

Immutable x-ray spectrum as photon fluence per 1 keV bin with filtering and normalising. Attenuation uses XCOM total mu/rho at bin centres (narrow beam). The air-kerma and half-value-layer helpers only tests call, so they are extension methods in test support (`Tests/Olympus.Simulation.Tests/TestSupport/XraySpectrumHvl.cs`, WP-61). Used throughout the CT model (beam, detector quanta, scatter sources).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `XraySpectrum` (sealed class) | ctor: `energiesKeV`, `fluence` (IReadOnlyList<double>) | - | Validates equal non-empty lengths, strictly increasing positive energies, finite non-negative fluences and a positive total (ArgumentException); copies the arrays. |
| Constants | - | - | `BinWidthKeV` 1, `MmPerCm` 10; private HVL search constants. |
| `XraySpectrum.EnergiesKeV` / `Fluence` / `TotalFluence` | - | list / list / double | Bin centres, fluence per bin, sum. |
| `XraySpectrum.MeanEnergyKeV` | - | double | Fluence-weighted mean energy. |
| `XraySpectrum.Normalise` | - | XraySpectrum | Scaled to total fluence 1. |
| `XraySpectrum.Scale` | `factor` (double) positive finite | XraySpectrum | Multiplies all bins. |
| `XraySpectrum.Filter` (material) | `material` (PhantomMaterial); `thicknessMm` (double) non-negative finite | XraySpectrum | Beer-Lambert through the thickness at the material's density. |
| `XraySpectrum.Filter` (element) | `z` (int); `thicknessMm` | XraySpectrum | `Filter(FilterMaterials.Element(z), thickness)`. |
| `XraySpectrum.LinearAttenuationPerMm` | `material` | double[] - 1/mm per bin | XCOM mass attenuation x density / 10. |
| `XraySpectrum.EnergyIntegratingWeights` | - | double[] | E x fluence normalised to sum 1. |

## Olympus.Simulation/Pipeline

| File | Lines |
|---|---|
| [CtAcquisitionPipeline.cs](#ctacquisitionpipelinecs) | 329 |
| [CtAcquisitionPipeline.Iterative.cs](#ctacquisitionpipelineiterativecs) | 179 |
| [CtAcquisitionPipeline.IterativeLoops.cs](#ctacquisitionpipelineiterativeloopscs) | 60 |
| [CtAcquisitionPipeline.ReconKernel.cs](#ctacquisitionpipelinereconkernelcs) | 123 |
| [CtAcquisitionPipeline.Reconstruction.cs](#ctacquisitionpipelinereconstructioncs) | 37 |
| [CtAcquisitionPipeline.Run.cs](#ctacquisitionpipelineruncs) | 220 |
| [CtAcquisitionPipeline.Scatter.cs](#ctacquisitionpipelinescattercs) | 364 |
| [MrStudyPipeline.cs](#mrstudypipelinecs) | 458 |
| [PhysicsDataVersion.cs](#physicsdataversioncs) | 51 |
| [RadiographPipeline.cs](#radiographpipelinecs) | 631 |
| [RadiographPipeline.CtVoxels.cs](#radiographpipelinectvoxelscs) | 102 |
| [SimulationFingerprint.cs](#simulationfingerprintcs) | 272 |
| [SimulationRecipe.cs](#simulationrecipecs) | 179 |
| [StageCache.cs](#stagecachecs) | 165 |

### CtAcquisitionPipeline.cs

`Olympus.Simulation/Pipeline/CtAcquisitionPipeline.cs` · 329 lines

The CT acquisition pipeline: rasterise (skipped; analytic phantoms only), primary projection, scatter-kernel calibration, scatter, detector response, noise, reconstruct. Each stage result sits in an `IStageCache` under the SHA-256 of exactly its inputs with the upstream key chained in, so an mAs-only or kernel-only change reuses earlier stages. `Run` builds every key, runs or skips the stages through `RunContext.Stage`, fingerprints the run and returns the HU volume with its calibration, noise-free projections and per-stage projections. Reconstruct applies scatter correction, water BHC, optional two-pass bone BHC, FBP/OS-SART/iterative and the cached HU calibration (a noise-free water cylinder run).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PipelineProgress` (sealed record) | `Stage`, `StageIndex`, `StageCount`, `Fraction`, `Loop` (0), `Loops` (0) | - | Progress of a run; loop numbers are nonzero only while an iterative method runs |
| `CtAcquisitionResult` (sealed record) | `Volume` (`CtImageVolume`), `Fingerprint`, `Calibration` (`HuCalibration`) | - | Result of one acquisition |
| `CtAcquisitionResult` State properties | - | - | `NoiseFreeProjections` (`Sinogram?`, shared with the cache), `StageProjections` (name -> sinogram for primary, scatter, noise) |
| Constants and statics | - | - | `StageNames` (7 names), `ScatterCalibrationStage` ("calibrate scatter correction"), `BoneSegmentationMatrix` 256, `CalibrationPhantomKeyAtVersion` "water-200@1", `ScatterVoxelMm` 2.0, private `BoneSegmentationMarginMm` 10 |
| `CtAcquisitionPipeline` (ctor) | `operators` (`OperatorSet`), `cache` (nullable, default in-memory), `maxThreads` (0) | - | Stores operators, cache and thread limit; `ArgumentNullException` for null operators |
| `Run` | `request`, `progress` (optional), `cancellationToken` | `CtAcquisitionResult` | Builds the stage keys and runs the stages in order; `NotSupportedException` for a non-analytic phantom; calibrates the Siemens-style kernel up front, plans iterative runs, runs reconstruct inside the stage wrapper (HU calibration then reconstruction; iterative marked CPU) and collects the fingerprint. The reconstruct key gets an `irNoiseMap` part (`IrNoiseMapText`) only for SAFIRE-style/ADMIRE-style with quantum noise off, so every other key is unchanged (A11-01); a cached volume whose slice thickness differs from the run's output thickness is returned as a `with` copy carrying the run's (A11-02) |
| (lambdas in `Run`) | stage progress | stage result | Delegates for primary (`ProjectPrimary`), calibrate scatter (`CalibrateScatter`), scatter (`ComputeScatter`), detector (`DetectorResponse.Apply`), noise (`Noise.Apply`) and reconstruct (`Calibration` + `Reconstruct`) |
| `IsAllAnalytic` | `phantom` | bool | True when every region's solid is a box, cylinder, ellipsoid, sphere or a CSG of them |
| `Analytic` (static local in `IsAllAnalytic`) | `s` (`SolidSpec`) | bool | Recursive check of the solid tree |
| `Reconstruct` (private) | `run`, `noisy`, `calibration`, `progress` | `CtImageVolume` | Scatter correction (if on), water BHC (if on), the bone BHC's coarse first pass on the segmentation grid and bone correction (if on), then iterative or FBP/OS-SART reconstruction, HU calibration in place and the volume (thickness = output slice thickness, method name and kernel name) |
| `BoneSegmentationGrid` | `run` | `ReconstructionGrid` | 256 x 256 grid over the object's in-plane bounding field (twice the farthest region corner plus 10 mm margin), at most the scanner field; independent of the display field |
| `CorrectionKeys` (internal) | `request` | `(string Calibration, string Bhc)` | Keys for tests |
| `CalibrationKey` | `run` | string | "hu-calibration" key: water phantom hash, materials hash, unit, kV, bowtie, views, sub-rays, quadrature, basis, detector, BHC, kernel, method, matrix, calibration field of view, projector and reconstruction operators |
| `CalibrationFieldOfViewMm` | `r` | double | max(request field, 2 x air ROI outer radius + 10 mm) |
| `Calibration` | `run`, `key`, `progress` | `HuCalibration` | Cached, or a noise-free run of the water cylinder (primary projection of row z = 0, water BHC if on, reconstruct, `HuCalibration.Measure`) cached |
| `UsesBoneBhc` | `r` | bool | Water and bone correction both on |
| `BhcText` | `r` | string | "none", "water" or "water+bone" |
| `IrNoiseMapText` | `s` (`NoiseSettings`) | string | Invariant "mAs=..:sliceMm=..:electronicCounts=.." of the iterative noise map's inputs (no seed) |
| `OperatorText` | `op` | string | "name@version/backend" |
| `PlacementText` | `p` | string | Invariant text of offsets, rotation and orientation |
| `PhantomHash` | `p` | string | Key at version plus SHA-256 of the phantom's JSON |
| `UnitHash` (internal) | `u` | string | Key at version plus SHA-256 of the unit's JSON |
| `CalibrationPhantom` | - | `PhantomDefinition` | Built-in "water-200@1" |
| `PhantomMaterialKeys` | `phantom` | `IEnumerable<string>` | Region material keys plus the world material |
| `MaterialsHash` | `library`, `keys` | string | Key of density and sorted composition of each distinct material as the library resolves it |

### CtAcquisitionPipeline.Iterative.cs

`Olympus.Simulation/Pipeline/CtAcquisitionPipeline.Iterative.cs` · 179 lines

Partial of `CtAcquisitionPipeline` holding the SAFIRE-style and ADMIRE-style iterative methods: choice of engine profile, the iterative plan (kernel calibration, strength table, optional one-point water check, kappa, loop plan, fingerprint), the cached water check and the final iterative reconstruction from the corrected projections plus a noise-variance map. Iterative methods need a Siemens-style kernel; a "2D preview" recipe runs SAFIRE-style's 2D path for both profiles.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `StrengthCheckStage` (const) | - | string | Progress name "check strength" of the water check |
| `IsIterative` | `recipe` | bool | True for SAFIRE-style and ADMIRE-style |
| `ChosenProfile` | `recipe` | `IrProfile` | ADMIRE-style when the method is ADMIRE-style, else SAFIRE-style |
| `EngineProfile` | `recipe` | `IrProfile` | SAFIRE-style for an `IterativeIn2D` recipe, else the chosen profile |
| `UsesSubSlices` | `recipe` | bool | Iterative and the engine profile is ADMIRE-style |
| `IterativeSubSlicesPerSlice` | `sliceMm` (double) | int | `AdmireNoiseProbe.SubSlicesPerSlice`; rethrows its `ArgumentOutOfRangeException` with a message naming the sub-slice thickness |
| `MethodName` | `r` | string | "OS-SART", the iterative profile's name, or "FBP" |
| `MethodText` | `run` | string | Method part of the reconstruct key: OS-SART key text, the `ir:` text (profile, engine profile, strength, kappa, raw and image loops, table, sub-slices) once planned, else "fbp" |
| `CalibrationMethodText` | `r` | string | OS-SART key text or "fbp" (the iterative methods calibrate with FBP) |
| `VolumeKernelName` | `run` | string | FBP kernel name, the iterative "Convolution Kernel" value, or empty for OS-SART |
| `PlanIterative` | `run` | `IterativeFingerprint` | Requires a Siemens-style kernel (`ArgumentException` otherwise); calibrates the kernel, builds the grid and I-kernel, decides whether a water check is needed (unit not calibrated, pixel out of span, documented deviation, other sub-slice count), runs it if so, validates settings, computes kappa and the loop plan, hashes the I-kernel, fills the fingerprint |
| `WaterCheck` | `run`, `kernel` (`SiemensStyleKernel`), `pixelMm`, `profile`, `table`, `subSlicesPerSlice` | `IrWaterCheckResult` | Returns the cached result (stage key from unit, kernel, calibrator, pixel, profile, table, sub-slices) or builds the water phantom (ADMIRE-style: sub-slice-thick), calibrates the kernel on it, runs the one-point check and caches it; reports `StrengthCheckStage` |
| `ReconstructIterative` | `run`, `corrected` (`Sinogram`), `grid`, `progress` | `float[]` - mu image, 1/mm | Builds the ray variance from the noise-free mean, quanta and noise settings; folds the scatter correction, water correction and bone correction gains; wraps progress with `LoopProgress`; calls `SupportGrid.ReconstructAdmireMu` or `ReconstructSafireMu`; throws `InvalidOperationException` when the plan or kernel calibration is missing |
| `RunContext` State properties (partial) | - | - | `NoiseFreeMean` (`Sinogram?`), `Quanta` (`DetectorQuanta?`), `NoiseSettings` (`NoiseSettings?`), `Iterative` (`IterativeFingerprint?`), `BoneLengths` (`Sinogram?`) |

### CtAcquisitionPipeline.IterativeLoops.cs

`Olympus.Simulation/Pipeline/CtAcquisitionPipeline.IterativeLoops.cs` · 60 lines

Turns the reconstruct stage's progress fraction into "loop n of N" for the job strip while an iterative method runs. The engine reports after the seed and each loop; the loop number is recovered from the fraction.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LoopProgress` (private sealed class, `IProgress<double>`) | primary ctor: `run`, `rawLoops`, `imageLoops`, `subSlices`, `slices`, `inner` | - | Wrapper that updates `run.IterativeLoop` then forwards |
| `LoopProgress.Slack` (const) | - | double | 1e-9 rounding slack |
| `LoopProgress.For` | `run`, `plan` (`IterativeFingerprint`), `engine` (`IrProfile`), `rows` (int), `inner` | `IProgress<double>` | Computes sub-slices per slice and output slices, sets loop (1, N) on the run and returns the wrapper |
| `LoopProgress.ReportsPerSlice` | - | int | subSlices x (1 + rawLoops) + imageLoops |
| `LoopProgress.Report` | `value` (double) | void | Sets `run.IterativeLoop = (LoopOf(value), N)` and reports to `inner` |
| `LoopProgress.LoopOf` | `value` (double) | int (1..N) | Converts the fraction to a number of reports in the current slice, then maps it to a raw-data loop or image loop (a just finished slice gives N) |
| `RunContext.IterativeLoop` (partial) | - | `(int Loop, int Loops)?` | Current loop and loops per slice; null otherwise |

### CtAcquisitionPipeline.ReconKernel.cs

`Olympus.Simulation/Pipeline/CtAcquisitionPipeline.ReconKernel.cs` · 123 lines

Partial of the pipeline for the reconstruction kernel: a generic kernel filters as is; a Siemens-style kernel is calibrated against the unit's modelled blur on first use and the calibration state is stage-cached (key from the system, kernel, table and calibrator version, not mAs or seed). A calibration is shown as its own stage only if it takes over 0.5 s.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `KernelCalibrationStage` (const) | - | string | "calibrate kernel" |
| `KernelCalibrationVisibleAfter` (static readonly) | - | `TimeSpan` | 0.5 s |
| `KernelCalibrationThreshold` | - | `TimeSpan` (internal, settable) | Threshold in use (tests set it to zero) |
| `ReconKernelCalibrationKey(request)` (internal) | `request` | string? | Calibration key for a Siemens-style kernel, else null (for tests) |
| `ReconKernelKey` | `run` | string | Kernel text for the reconstruct and HU-calibration keys (Siemens-style: kernel key text plus calibration key) |
| `UsesSiemensStyleKernel` | `run`; out `kernel` | bool | True for FBP and the iterative methods with a `SiemensStyleKernel` (never OS-SART) |
| `ReconKernelCalibrationKey(run, s)` (private) | `run`, `s` | string | "kernel-calibration" stage key from `KernelCalibrator.KeyText` |
| `KernelWindow` | `run` | `IKernelWindow` | The generic kernel itself, or the calibration of a Siemens-style one; `NotSupportedException` otherwise |
| `CalibrateReconKernel` | `run`, `s` | `KernelCalibration` | Returns the run's, or the cached one (restored from state), or calibrates (with `SlowStageProgress`), caches its state and stores it on the run |
| `RunContext.ReconKernelSystem` (partial) | - | `SystemMtf` | Lazily built from geometry, detector and focal-spot sub-rays |
| `RunContext.ReconKernelCalibration` | - | `KernelCalibration?` | Resolved calibration |
| `RunContext.ReportNamed` | `stage`, `index`, `fraction` | void | Reports a stage name not in `StageNames` at the position of stage `index` with the fraction clamped to 0..1 |
| `RunContext.KernelFingerprint` | - | `ReconKernelFingerprint?` | Null for OS-SART; Siemens-style: name/key from the request, calibration values; generic window kernel: reached rho50 and rho10 from the kernel window times the system MTF; null for other kernels |
| `Reached` (local in `KernelFingerprint`) | `lpPerCm` (double) | double | Window gain times system MTF at that frequency |
| `SlowStageProgress` (private sealed class, `IProgress<double>`) | primary ctor: `run`, `clock`, `threshold` | - | Reports the calibration stage once the stopwatch passes the threshold |
| `SlowStageProgress.Report` | `value` | void | Calls `ReportNamed(KernelCalibrationStage, reconstruct index, 0)` when slow |

### CtAcquisitionPipeline.Reconstruction.cs

`Olympus.Simulation/Pipeline/CtAcquisitionPipeline.Reconstruction.cs` · 37 lines

Reconstruction method switch of the pipeline: FBP through the backprojector operator, OS-SART through the OS-SART operator (rebinning first). The iterative methods' final image is in the Iterative partial.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `OsSartRebinShare` (const) | - | double | 0.05 of OS-SART progress for rebinning |
| `ReconstructMu` | `run`, `sinogram`, `grid`, `progress` (nullable) | `float[]` - mu, 1/mm | Non-OS-SART: `Fbp.ReconstructMu` with `KernelWindow(run)` and the backprojector; OS-SART: fan-to-parallel rebin, report 5 %, then the OS-SART operator with scaled progress |
| `ReconstructionOperator` | `r` (`SimulationRecipe`) | `IComputeOperator` | The OS-SART operator for OS-SART, else the backprojector |

### CtAcquisitionPipeline.Run.cs

`Olympus.Simulation/Pipeline/CtAcquisitionPipeline.Run.cs` · 220 lines

Per-run state of the pipeline (`RunContext`): the request's derived inputs (beam, geometry, spectrum, water and bone beam-hardening corrections, detector text, slice layout including ADMIRE-style sub-slices), stage bookkeeping (cache lookup, compute, producer record, stage fingerprint, progress) and the final `SimulationFingerprint`. Also the `StageProgress` forwarder and the mm-per-cm constant.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RunContext` (private sealed partial class) | ctor: `request`, `owner`, `progress` (nullable), `cancellationToken` | - | Validates the unit is CT (`ArgumentException`), resolves the bowtie, checks kV within the unit's range and mAs > 0 (`ArgumentOutOfRangeException`), builds the geometry with the recipe's view count, output slice list and thickness (positive; default the detector row width), sub-slices (ADMIRE-style 3D only), projected slice centres and thickness, the anti-scatter grid, detector text and the lazy compiled phantom |
| `RunContext` State properties | - | - | `Request`, `CancellationToken`, `BowtieName`, `Geometry`, `SlicesZMm` (projected rows), `SliceThicknessMm` (projected row), `OutputSlicesZMm`, `OutputSliceThicknessMm`, `SubSlicesPerSlice`, `Grid`, `DetectorText`; `Phantom` computes the compiled phantom once |
| `RunContext.Beam` | - | `CtBeam` | Cached (stage key: unit hash, kV, bowtie) `CtBeam.ForUnit` |
| `RunContext.Spectrum` | - | `ProjectorSpectrum` | Cached detected spectrum; reduced by spectral quadrature when the recipe uses it |
| `RunContext.Bhc` | - | `WaterBeamHardeningCorrection` | Cached water correction for the spectrum, reference mu from water at the reference spectrum, world material from the request's library |
| `RunContext.BoneBhc` | - | `BoneBeamHardeningCorrection` | Cached bone correction with ICRU-44 cortical bone as the reference bone |
| `RunContext.BoneBhcKey` | - | string | Key from the water BHC key, kV and the reference bone's key, density and composition |
| `RunContext.BhcKey` | - | string | Key from the spectrum key and the world material's hash |
| `RunContext.ProjectionRequest` | `phantom` (`CompiledPhantom`), `rowsZMm` | `ForwardProjectionRequest` | Request for the projector with the recipe's sub-rays and basis-lookup options |
| `RunContext.Stage<T>` | `index`, `op` (`IComputeOperator`), `key`, `compute` (Func of progress), `cpuEngine` (bool) | `T` | Checks cancellation, reports 0, returns the cached value on a hit or computes it inside a `ComputeCallLog`, caches it and (for a non-CPU operator) its producer; fingerprints the stage with its back end (CPU engine forces CPU), operator name/version, key and hit flag; reports 1 |
| `RunContext.Skip(index, key)` | `index`, `key` | void | Records the stage as skipped (back end "none") with progress 0 then 1 |
| `RunContext.Skip<T>` | `index`, `key`, `value` | `T` | Skips and returns `value` |
| `RunContext.Fingerprint` | - | `SimulationFingerprint` | Fills recipe, seed, phantom and unit keys, placement, bowtie, kV, mAs, kernel name, output slices, stages, scatter, kernel and iterative fingerprints |
| `RunContext.Report` | `index`, `fraction` | void | Reports `PipelineProgress` for the stage; the last stage also carries the iterative loop and loops |
| `RunContext.SpectrumKey` (private) | - | string | Key from unit hash, kV, bowtie, quadrature/1 keV and detector text |
| `RunContext.Cached<T>` (private) | `key`, `create` | `T` | Gets from the pipeline's cache or creates and stores |
| `StageProgress` (private sealed class, `IProgress<double>`) | primary ctor: `run`, `index` | - | Forwards a stage's progress through `run.Report` |
| `StageProgress.Report` | `value` | void | `run.Report(index, value)` |
| `MmPerCm` (const) | - | double | 10 |

### CtAcquisitionPipeline.Scatter.cs

`Olympus.Simulation/Pipeline/CtAcquisitionPipeline.Scatter.cs` · 364 lines

Partial of the pipeline for the primary projection and scatter stages: primary projection (including one-row-per-z-group sharing for z-invariant phantoms), the scatter estimate (Monte Carlo with optional kernel interpolation across views and rows, or kernel-based), combining primary and scatter, the calibration of the scatter correction on a water cylinder and the correction itself, and the scatter fingerprint plus the variance fold used by the iterative noise map.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RotationScatter` (sealed record) | `CentreZMm`, `Rows` (int list), `Estimate` (`CtScatterResult`) | - | One rotation's scatter: centre, covered sinogram rows, coarse estimate |
| `ScatterStageResult` (sealed record) | `Signal` (`Sinogram`), `Rotations` | - | Primary-plus-scatter line integrals and each rotation's estimate |
| `RotationKernelTable` (sealed record) | `CentreZMm`, `TableKey`, `AmplitudeFactor` | - | A rotation's kernel table key and amplitude factor |
| `ScatterKernelCalibration` (sealed record) | `Rotations` (list of `RotationKernelTable`) | - | Result of the "calibrate scatter correction" stage |
| `ScatterKernelCalibration.KeySha256` | - | string | SHA-256 of the distinct table keys in ordinal order |
| `ScatterKernelCalibration.MeanAmplitudeFactor` | - | double | Mean amplitude factor over the distinct tables |
| `ScatterKernelCalibration.Distinct` (private) | - | `IEnumerable<RotationKernelTable>` | Rotations de-duplicated by table key |
| `RotationSeedStride`, `MinResponseKeV` (consts) | - | - | 0x9E3779B97F4A7C15 seed stride between rotations; 1 keV response floor |
| `ProjectPrimary` | `run`, `progress` | `Sinogram` | Primary line integrals per slice; one row per slice when the slice-profile sample count is 1, otherwise that many z-sub-rows per slice averaged in intensity (mean of exp(-p), then -ln); `ArgumentOutOfRangeException` for samples < 1 |
| (lambda in `ProjectPrimary`) | `i` (int) | void | Parallel body: per slice and view, averages the sub-row transmissions for each channel |
| `ProjectSharingZInvariantRows` | `run`, `rowsZMm`, `progress` | `Sinogram` | Casts only one representative row per z-invariant cross-section through the forward-projector operator and copies it to the rows that share it |
| `SliceProfileSamples` | `run` | int | Recipe's count, or (null) round(slice thickness / row width), at least 1 |
| `SliceProfileText` | `run` | string | "centre-row" or "NxT" for the key |
| `RotationGroups` (internal static) | `slicesZMm`, `fieldMm`, `sliceMm` | list of (centre z, row indices) | Sorts slices by z; each rotation takes following slices whose span is at most field - slice thickness (1e-9 slack); centre = mid-point of first and last |
| `ScatterKey` | `run`, `primaryKey` | string | Stage key: upstream key and model; unless Off also options, voxel, field, slice thickness, grid, detector, transport operator; MC adds the seed; kernels added when the stage uses them |
| `ScatterOptionsText` (internal static) | `o` (`CtScatterOptions`) | string | Invariant text of every option that changes the estimate (not thread count) |
| `ComputeScatter` | `run`, `primary`, `progress` | `ScatterStageResult` | Per rotation: places the phantom at the rotation centre, optionally loads the kernel table, builds the `ScatterRequest` (seed + g x stride), estimates through the photon-transport operator, interpolates s to the rotation's rows and combines p' = -ln(e^-p + max(0, s)) |
| `RelativeRows` | `run`, `rows`, `centre` | `double[]` | Slice z relative to the rotation centre |
| `Combine` | `target`, `rows`, `f` (Func index, sinogram index, value -> value), `ct` | void | Parallel over rows x views: sets each channel sample to `f` |
| (lambda in `Combine`) | `k` (int) | void | Parallel body for one row-view pair |
| `UsesScatterCorrection` | `run` | bool | Scatter not Off and the correction enabled |
| `UsesKernelInScatterStage` | `run` | bool | Kernel model, or Monte Carlo with ratio smoothing |
| `NeedsKernelTables` | `run` | bool | Either of the above |
| `CalibrateScatter` | `run`, `progress` | `ScatterKernelCalibration` | Loads or generates the kernel table per distinct object extent (with scaled progress) and lists it per rotation |
| `ScatterCorrectionText` | `run` | string | "none" or hashed kernel keys, iterations and minimum fraction |
| `CorrectScatterForTests` (internal) | `request`, `measured`, `scatter` | `Sinogram` | Builds a context and calls `CorrectScatter` |
| `CorrectScatter` | `run`, `measured`, `scatter` | `Sinogram` | Validates options (`ArgumentOutOfRangeException`); per rotation estimates the kernel scatter per sparse view from t + s, interpolates it to the rows and subtracts it in intensity before the log with a minimum fraction; stores the estimates on the run |
| (lambda in `CorrectScatter`) | `x`, `b` / `row`, `_`, `value` | double / float | Per-bin t + s sum for the estimator; per-sample intensity correction |
| `FoldScatterCorrection` | `run`, `variance`, `mean` | `(Sinogram Variance, Sinogram Mean)` | Multiplies variance by (I/(I - S))^2 where not clamped and returns the scatter-corrected noise-free mean; `InvalidOperationException` if the correction has not run |
| (lambdas in `FoldScatterCorrection`) | `row`, `i`, `value` | float | Per-sample variance gain and corrected mean |
| `RunContext` fields (partial) | - | - | Private caches `_extents`, `_kernelTables`, `_groups` |
| `RunContext` State properties | - | - | `Rows`, `RowWidthMm`, `Scatter`, `ScatterEstimates`, `KernelCalibration` |
| `RunContext.ScatterResponse` | - | `ScatterResponse` delegate | Detector first-moment response per photon energy; 0 below 1 keV |
| `RunContext.AcceptanceFor` | - | `Func<ArcScatterDetector, ScatterAcceptance>?` | Anti-scatter grid acceptance on a coarse detector, null without a grid |
| `RunContext.RotationGroups` | - | list | Cached groups over the unit's field (rows x row width) |
| `RunContext.PlacedAt` | `centreZMm` | `CompiledPhantom` | Compiles the phantom with the rotation centre at z = 0 (not cached) |
| `RunContext.ExtentAt` | `centreZMm` | `(double BelowMm, double AboveMm)` | Cached water-equivalent object length below and above the centre |
| `RunContext.KernelSpec` | `extent` | `ScatterKernelSpec` | Kernel table spec from geometry, field, beam, response and unit/kV/bowtie/detector text, bin sizes, acceptance and extent |
| `RunContext.KernelKeysText` | - | string | Kernel table keys of every rotation joined with "\|" |
| `RunContext.KernelTable` | `centreZMm`, `progress` (nullable) | `ScatterKernelTable` | Cached per extent; generated through the photon-transport operator |
| `RunContext.ScatterFingerprint` | - | `ScatterFingerprint` | Model, correction flag, grid, kernel table key and mean amplitude, per-rotation fingerprints |

### MrStudyPipeline.cs

`Olympus.Simulation/Pipeline/MrStudyPipeline.cs` · 458 lines

Simulates an axial MR study on an `MrHeadModel`. Per slice: tissue fractions averaged through a rectangular slice profile; per series, water and fat signals per tissue from `MrSignal` (b-weighted for DWI), weighted by fraction; `MrAcquisition` with the series' line timing, signal-weighted relaxation rate and the field map's off-resonance (EPI and gradient echoes); fat suppressed to the residue and shifted −3.4 ppm in EPI and gradient echoes; noise scaled from the reference white-matter SNR by voxel volume, √(samples × averages, × partitions for 3D) and B0. DWI gives trace images per b and an ADC map; SWI gives the processed and the magnitude series.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MrStudyRequest(model, series)` | init: `Overrides` (by model key), `Seed`, `Noise`, `PitchDeg` (D22), `CentreMm` (default: brain centroid), `Orientation` (D253: a prescribed slice group's row and column directions; null = axial with the pitch), `FieldMapMm` (D253: 1 mm; 3 mm for a trunk), `Breathing` (D267: free-breathing ghosts, `MrBreathing`), `FlowVoids` (D266: spin-echo washout of flowing blood, `MrFlow`), `Pose` (D257: the centre and directions are in the scanner frame, turned into patient LPS by `ScannerPose.ToPatient`), `MaxDop`, `StepDone` | record | The study to simulate; a model with no brain sets the frequency on the body. |
| `Run(request, ct)` | | `MrStudyResult` | Series results with images (rows anterior → posterior, columns right → left), timing, slice centre and normal. |
| `BrainCentroid(model)` | model | LPS mm | Fraction-weighted centroid of grey and white matter (lesion maps included): the default slice centre; the grid centre when there is no brain. |
| `MrImage`, `MrSeriesResult`, `MrStudyResult` | — | records | One slice; one output series (b-value, derived flag, noise σ); the study (with `RowDirection`, `ColumnDirection` for a prescribed slice group). |

### PhysicsDataVersion.cs

`Olympus.Simulation/Pipeline/PhysicsDataVersion.cs` · 51 lines

The library's physics data version, part of every `StageKey`: a hand-bumped version string (currently `p6-5b-1`) plus the SHA-256 of the embedded cross-section table (`xcom.bin`), the scattering factors (`scattering-factors.bin`) and each embedded tube spectrum table. A cached stage is therefore not reused after the physics code or its data change.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PhysicsDataVersion` (static class) | - | - | Holder of the version |
| `PhysicsVersion` (const) | - | string | Hand-bumped version, "p6-5b-1" |
| Resource name constants | - | - | Private names of the xcom, scattering-factor and spectra resources |
| `Value` | - | string | Lazily computed (thread-safe) "version;xcom=sha;sf=sha;spectrum=sha..." text |
| `Compute` (private) | - | string | Joins the version with the hashes of the two tables and every spectra resource in ordinal name order |
| `ResourceSha256` (private) | `name` (string) | string | Lower-case hex SHA-256 of an embedded resource; `InvalidOperationException` when missing |

### RadiographPipeline.cs

`Olympus.Simulation/Pipeline/RadiographPipeline.cs` · 631 lines

Makes a radiograph for one `RadiographView`: landmarks (lungs, hip bones) place and collimate the field, the panel sits behind the exit surface, the primary is traced (mesh or voxel tracer) through the grid table, Monte Carlo scatter and dose run on a 1 mm grid of the beam's footprint plus a margin, exposure control sets the mAs, the detector reads out, doses are worked out (NCRP 172 incident kerma, DAP, MC organ doses, entrance kerma) and the image is processed and shuttered.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RadiographView` | — | enum | Portable AP chest, PA chest, lateral chest, AP pelvis. |
| `RadiographRequest(anatomy, view)` | mesh anatomy, or init `Voxels` or `CtVoxels` (exactly one); init: `Mode`, `ScatterHistories`, `ScatterBinMm`, `Seed`, `Noise`, `MaxDegreeOfParallelism`, `Cache`, `StepDone`, `ChestLesions`, `TubeEffects` | record | What to image. `TubeEffects` (D250, off by default): the heel effect per row and energy group in the primary's transmission, and the focal-spot blur of the middle plane on the primary. `ChestLesions` (D223, mesh only): `Phantoms.Anatomy.ChestLesions.Apply` paints them over the cropped definition's lungs after the lateral's arm removal (supine for the portable chest); the definition key gains their tags, so cached voxels never mix. A pneumothorax also moves the mediastinum 20 mm away from its side, leaving air behind (D224). |
| `VoxelAnatomy(grid, lungLabels, hipBoneLabels)` | init `ArmLabels` | record | A labelled voxel-grid anatomy (D27). |
| `CtVoxelAnatomy(volume, labels)` | `CtVoxelVolume`, `BodyLabels` | record | A real patient's CT (D220): landmarks from the labels; no organ doses, no arm removal. |
| `RadiographPipeline(materials, transport).Run(request, ct)` | | `RadiographResult` | The radiograph, technique, EI/DI, doses and timing. `transport` (the operator set's `IPhotonTransport`; null: the CPU directly) runs the scatter Monte Carlo (D181); the dose run stays on the CPU. |
| `DefaultMode(view)` | | `ExposureMode` | Manual for the portable chest, AEC otherwise (D11). |

### RadiographPipeline.CtVoxels.cs

`Olympus.Simulation/Pipeline/RadiographPipeline.CtVoxels.cs` · 102 lines

The CT anatomy's preparation (D220): body extent from CT numbers above `CtBodyHu` (−500 HU), landmarks from the labels' hip (`hip_*`) or lung (`lung_*`) classes, each to the patient's right or left by its box centre, the primary through `CtVoxelRadiographTracer`, and the scatter and dose Monte Carlo on D218's whole-body grid (`TransportGrid.FromCtVoxels`, `CtTransportVoxelMm` 2 mm) instead of a 1 mm grid of the beam's region. Organ-dose classes are empty (the tally's classes are the mesh phantom's tissue classes), so `OrganDoses` is empty; incident kerma, DAP and entrance kerma are unaffected.

### SimulationFingerprint.cs

`Olympus.Simulation/Pipeline/SimulationFingerprint.cs` · 272 lines

Records describing what ran in an acquisition, serialised as JSON: per-stage fingerprints, scatter (per rotation Monte Carlo statistics), reconstruction-kernel calibration, the iterative plan and the run's inputs plus platform details (SIMD width, OS, architecture, runtime, library version).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `StageFingerprint` (sealed record) | `Stage`, `Backend`, `Api`, `Operator`, `OperatorVersion`, `IsPlaceholder`, `CacheKey`, `CacheHit`, `Skipped` | - | What ran in one stage |
| `RotationScatterFingerprint` (sealed record) | `CentreZMm`, `SlicesZMm`, `SparseViews`, `SigmaBinsPerView`, `HistoriesPerView`, `ProxyHuPerView` | - | One scatter rotation's statistics |
| `ScatterFingerprint` (sealed record) State properties | - | - | `Model`, `Correction`, `Grid`, `Rotations` (required); `KernelTableKeySha256`, `KernelAmplitudeFactor` (optional) |
| `ReconKernelFingerprint` (sealed record) | - | - | Name, family and calibration of the reconstruction kernel |
| `ReconKernelFingerprint.GenericFamily`, `SiemensStyleFamily` (consts) | - | string | "generic" and "siemens-style" |
| `ReconKernelFingerprint` State properties | - | - | `Name`, `Family`, `KeyText` (required); optional `CalibrationKey`, `TableVersion`, `CalibratorVersion`, `NominalRho50LpPerCm`, `TargetRho50LpPerCm`, `CutoffLpPerCm`, `FrequencyScale`, `PeakGain`, `StopLpPerCm`, `Limited`, `ImageComments` |
| `ReconKernelFingerprint` finite-filtered properties | - | double? | `ReachedRho50LpPerCm`, `ReachedRho10LpPerCm`, `WireRho50LpPerCm`, `WireRho10LpPerCm`: init setters store null for non-finite values |
| `ReconKernelFingerprint.Finite` (private) | `v` (double?) | double? | Null when not finite |
| `IterativeFingerprint` (sealed record) State properties | - | - | `Method`, `Profile`, `Strength`, `IKernelKey`, `RawLoops`, `ImageLoops`, `PriorWeight`, `Kappa`, `PixelMm`, `StrengthTable`, `TableCalibratedForUnit`, `NoiseRatioBasis`, `SeriesDescription` (required); `KappaScale` (1), `SubSlicesPerSlice` (1), `LimitedNote`, `Preview2D`, `StrengthNote` |
| `SimulationFingerprint` (sealed record) State properties | - | - | Required `Recipe`, `RecipeSettings`, `Seed`, `Phantom`, `Placement`, `Unit`, `Bowtie`, `Kv`, `MAs`, `Kernel`, `SlicesZMm`, `Stages`; optional `Scatter`, `ReconKernel`, `Iterative`; platform values `VectorFloatCount`, `Os`, `Architecture`, `Runtime`, `LibraryVersion` filled from the runtime |
| `SimulationFingerprint.PhysicsVersion` | - | string | `PhysicsDataVersion.PhysicsVersion` the stages ran under (M08-1); absent from fingerprints written before it was recorded |
| `SimulationFingerprint.LibraryVersionString` | - | string | Informational or assembly version of the library, else "unknown" |
| `SimulationFingerprint.ToJson` | - | string | Indented camel-case JSON with string enums |

### SimulationRecipe.cs

`Olympus.Simulation/Pipeline/SimulationRecipe.cs` · 179 lines

Defines how an acquisition is simulated (`SimulationRecipe`: matrix, views, slices, sub-rays, spectrum handling, corrections, scatter model, noise, reconstruction method and strength) with the two built-in recipes Preview and Realistic, and `CtAcquisitionRequest`, the full input of one simulated acquisition.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulationRecipe` (sealed record) | `Name`, `Matrix`, `Views`, `CentralSliceOnly`, `DetectorSubRays`, `FocalSpotSubRays`, `UseSpectralQuadrature`, `WaterBeamHardeningCorrection`, `Scatter` (`ScatterModel`), `QuantumNoise` | - | Positional recipe |
| `SimulationRecipe` State properties | - | - | `ScatterOptions` (default), `ScatterCorrection` (default, on), `SliceProfileSamples` (int?, null = detector rows the slice covers), `BoneBeamHardeningCorrection` (true), `UseBasisLookup` (false), `Method` (Fbp), `OsSart` (default settings), `IrStrength` (3), `IterativeIn2D` (false) |
| `SimulationRecipe.Preview` | - | `SimulationRecipe` | 256 matrix, 360 views, central slice, 3 x 3 sub-rays, spectral quadrature, water BHC, no scatter, quantum noise, centre-row slice, 2D iterative preview |
| `SimulationRecipe.Realistic` | - | `SimulationRecipe` | 512 matrix, 1000 views, every slice, 5 x 5 sub-rays, quadrature, water and bone BHC, Monte Carlo scatter with ratio smoothing and the realistic history and noise targets, quantum noise |
| `RealisticMinHistoriesPerView`, `RealisticMaxHistoriesPerView`, `RealisticScatterTargetHu`, `RealisticRowSmoothingAspect` (consts) | - | - | 1,000,000; 8,000,000; 0.18 HU; 1.5 |
| `CtAcquisitionRequest` (sealed record) State properties | - | - | Required `Phantom`, `Unit`, `Kv`, `MAs`, `Recipe`; `Placement` (default), `Bowtie` (null = unit default), `SliceZMm` ([0]), `Kernel` (Standard FBP kernel), `FieldOfViewMm` (default), `Seed` (1), `Materials` (built-in library), `SliceThicknessMm` (null = row width), `Detector` (generic GOS) |
| `CtAcquisitionRequest.ReconstructedSlicesZMm` | - | `IReadOnlyList<double>` | The centre requested slice only for `CentralSliceOnly` recipes, else all; `InvalidOperationException` when no slice is requested |

### StageCache.cs

`Olympus.Simulation/Pipeline/StageCache.cs` · 165 lines

The stage cache and key builder: `IStageCache` interface, a thread-safe LRU in-memory implementation with an optional byte cap, `StageProducer` records (where a result was computed), `StageResultSize` estimates and `StageKey`, the SHA-256 key builder that starts with the stage name and the physics data version.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IStageCache.TryGet` | `key`; out `value` | bool | Looks up a cached value |
| `IStageCache.Set` | `key`, `value` | void | Stores a value |
| `InMemoryStageCache` (ctor) | `capBytes` (long?, null = unbounded) | - | `ArgumentOutOfRangeException` when the cap is not positive |
| `InMemoryStageCache` State properties | - | - | `CapBytes`, `Count` (locked), `SizeBytes`, `Keys` (most recently used first, locked copy) |
| `InMemoryStageCache.TryGet` | `key`, out `value` | bool | Under the lock; a hit moves the entry to the front |
| `InMemoryStageCache.Set` | `key`, `value` | void | Replaces any entry, skips values over the cap and evicts least recently used entries until within the cap; `ArgumentNullException` for null |
| `InMemoryStageCache.Remove` (private) | `key` | void | Removes the entry and subtracts its size |
| `StageProducer` (sealed record) | `Backend` (`ComputeBackend`), `Api` | - | Where a cached result was made |
| `StageProducer.KeyFor` | `stageKey` | string | SHA-256 of "producer\n" + the stage key |
| `StageResultSize.OtherBytes` (const) | - | long | 4 MiB nominal size |
| `StageResultSize.Bytes` | `value` | long | Array sizes for sinograms, detected sinograms, scatter results and image volumes; 1 KiB for calibrations, kernel states, water check, producer; 4 MiB otherwise |
| `StageResultSize.Estimate` (private) | `e` (`CtScatterResult`) | long | Two double maps per view plus per-view statistics |
| `StageKey` (ctor) | `stage` | - | Starts with the stage name and `PhysicsDataVersion.Value` |
| `StageKey.Add(string, string?)` | name, value | `StageKey` | Appends "name=value" and a line feed; null becomes "<null>" |
| `StageKey.Add(string, double)` | name, value | `StageKey` | Round-trip invariant text |
| `StageKey.Add(string, long)` | name, value | `StageKey` | Invariant integer text |
| `StageKey.Add(string, IEnumerable<double>)` | name, values | `StageKey` | Comma-joined round-trip numbers |
| `StageKey.Text` | - | string | Canonical text hashed |
| `StageKey.Hash` | - | string | Lower-case hex SHA-256 of the text |
| `StageKey.Sha256` | `text` | string | SHA-256 of UTF-8 text, lower-case hex |

## Olympus.Simulation/Random

| File | Lines |
|---|---|
| [Philox.cs](#philoxcs) | 150 |

### Philox.cs

`Olympus.Simulation/Random/Philox.cs` · 150 lines

Counter-based Philox4x32-10 generator, keyed from a seed and a domain tag, with float and double conversions and a sequential stream wrapper. Namespace is `Olympus.Simulation.Rng`. The conversions map into (0, 1], never zero.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PhiloxBlock(X0..X3)` | four uints | struct | One 128-bit output block. |
| `PhiloxDomain` | n/a | enum | Domain-separation constants (General, Noise, MonteCarloScatter, KernelGeneration, Dose). |
| `Philox4x32.Block(c0..c3, k0, k1)` | counter and key words | `PhiloxBlock` | Ten Philox rounds. |
| `Philox4x32.Key(seed, domain)` | seed, domain | `(uint, uint)` | SplitMix64 mix of seed and domain into a 64-bit key. |
| `Philox4x32.MulHiLo16(a, b)` (internal) | two uints | `(uint, uint)` | 32x32 multiply high and low halves using 16-bit pieces (mirrors the shader). |
| `Philox4x32.ToUnitDouble(u)` | uint | double | 32-bit value in (0, 1]. |
| `Philox4x32.ToUnitDouble(hi, lo)` | two uints | double | 53-bit value in (0, 1]. |

Moved to test support (WP-61), unchanged: `Philox4x32.ToUnitFloat` (24-bit float in (0, 1]; only a test calls it) is a static extension member in `Tests/Olympus.Simulation.Tests/TestSupport/PhiloxUnitFloat.cs`.
| `PhiloxStream(seed, streamId, domain)` | seed, stream id, domain | instance | Sets the key and stream counter words. |
| `PhiloxStream.NextUInt32()` | none | uint | Next word, refilling a block when exhausted. |
| `PhiloxStream.NextDouble()` | none | double | Two words as a 53-bit unit double. |

## Olympus.Simulation/Raster

| File | Lines |
|---|---|
| [CompiledPhantom.cs](#compiledphantomcs) | 65 |
| [PhantomRasterizer.cs](#phantomrasterizercs) | 349 |
| [VoxelGrid.cs](#voxelgridcs) | 140 |
| [VoxelGridGeometry.cs](#voxelgridgeometrycs) | 54 |

### CompiledPhantom.cs

`Olympus.Simulation/Raster/CompiledPhantom.cs` · 65 lines

Compiles a phantom definition into label-numbered, priority-ordered solids positioned in the world, and answers point label queries. Label 0 is the world material.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RasterLabel` record | label, region id, material key, density scale, min feature | record | Label table entry. |
| `CompiledRegion` record (internal) | label, solid, bounds, density scale, min feature | record | One compiled region. |
| `CompiledPhantom.Labels`, `.ByPriority` | n/a | list, array | Label table; regions ordered highest priority first. |
| private constructor | labels, ordered regions | instance | Stores both. |
| `Compile(phantom, Transform3)` | definition, placement transform | `CompiledPhantom` | Validates, assigns labels, builds solids, orders by priority then definition order (later wins). |
| `Compile(phantom, PhantomPlacement)` | definition, placement | `CompiledPhantom` | Converts the placement to a transform. |
| `LabelAt(p)` | point | ushort | Label of the first containing region in priority order, else 0. |
| `LabelAt(p, candidates)` (internal static) | point, candidate span | ushort | Same over a given candidate subset. |

### PhantomRasterizer.cs

`Olympus.Simulation/Raster/PhantomRasterizer.cs` · 349 lines

Rasterises a compiled phantom into a voxel grid in z-slabs, with corner tests to skip uniform voxels, two-level supersampling for boundary voxels, forced supersampling for small features, and up to four labels per mixed voxel. Slabs are built lazily and cached; `Build` builds all in parallel and joins them.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RasterOptions` | `SlabDepth`, `SubcellsPerAxis`, `RefinePerAxis`, `SmallFeatureVoxels`, `IncludeDensityScale` | record | Rasteriser settings with defaults 8, 4, 2, 2.0, false. |
| `VoxelSlab` | k0, depth, labels, density, mixed indices, mixed voxels | class | One built slab; `K0`, `Depth` and `Labels` are public, the arrays internal. |
| `PhantomRasterizer(phantom, grid, options?)` | phantom, grid, options | instance | Validates, allocates the slab cache. |
| `Grid`, `SlabCount` | n/a | geometry, int | Grid and number of slabs. |
| `GetSlab(slabIndex, ct)` | index, token | `VoxelSlab` | Returns the cached slab or builds it (race-safe via compare-exchange). |
| `Build(maxDegreeOfParallelism, ct)` | thread cap, token | `VoxelGrid` | Builds all slabs in parallel, maps aggregate cancellation to `OperationCanceledException`, joins. |
| `Join()` (private) | none | `VoxelGrid` | Copies slab arrays into full-grid arrays and offsets mixed indices. |
| `SlabBuilder` constructor (nested) | rasteriser, first k, token | instance | Sizes buffers, selects candidate regions overlapping the slab, marks small-feature voxels. |
| `SlabBuilder.Run()` | none | `VoxelSlab` | Labels voxel corners and centres, keeps uniform voxels, supersamples the rest, records mixtures and density. |
| `CornersAgree(...)` | corner array, voxel indices, centre label | bool | True when all eight corner labels equal the centre label. |
| `DensityOf(label)` | label | float | Density scale of the label. |
| `Supersample(i, j, k, forced)` | voxel, forced flag | void | Samples a coarse sub-grid, refines subcells that differ from a neighbour (or all if forced), accumulating label weights. |
| `DiffersFromNeighbour(a, b, c, l)` | subcell, label | bool | True if any face neighbour subcell has another label. |
| `Sample(box, u, v, w)` | box, fractions | `Vec3` | Point inside the box at relative coordinates. |
| `Add(label, weight)` | label, weight | void | Accumulates weight per label. |
| `Finish(labels, fractions)` | output spans | int | Sorts accumulated labels by weight then label, keeps the top four, normalises fractions; returns count kept. |
| `Before(x, y)` | indices | bool | Ordering used by `Finish`. |
| `RowCandidates(y, z)` | coordinates | span | Candidates whose bounds contain the row (copied to an array). |
| `MarkSmallRegions()` | none | void | Flags voxels covered by regions smaller than the small-feature limit. |
| `VoxelOf(v, origin, spacing, n)` | coordinate, grid | int | Nearest voxel index, clamped. |
| `VoxelBox(i0, j0, k0, i1, j1, k1)` | voxel range | `Box3` | World box of a voxel range. |
| `Overlaps(a, b)` | boxes | bool | Non-empty box overlap test. |

### VoxelGrid.cs

`Olympus.Simulation/Raster/VoxelGrid.cs` · 140 lines

Result of rasterisation: per-voxel dominant labels, optional density scale, and a sparse list of mixed voxels, with a simple binary dump.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MixedVoxel` constructor (internal) | labels, fractions | struct | Holds 2 to 4 label/fraction pairs; validates counts. |
| `MixedVoxel.MaxLabels`, `.Count` | n/a | int | Capacity and number of pairs. |
| `MixedVoxel.Label(i)`, `.Fraction(i)` | index | ushort, float | Pair accessors; throw for out-of-range index. |
| `MixedVoxel.FractionOf(label)` | label | double | Fraction of the label, or 0. |
| `VoxelGrid` constructor (internal) | geometry, label table, arrays | instance | Stores the data. |
| properties | n/a | n/a | `Geometry`, `LabelTable`, `Labels`, `DensityScale`, `HasDensityScale`, `MixedVoxelIndices`, `MixedVoxels`. |
| `Fraction(voxelIndex, label)` | index, label | double | Fraction from the mixed list (binary search) or 1/0 for pure voxels. |
| `LabelVolumeMm3(label)` | label | double | Total volume of a label, counting mixed fractions. |
| `WriteTo(stream)` | stream | void | Writes magic, version, geometry, label table, labels, density and mixed voxels. |
| `ToBytes()` | none | `byte[]` | `WriteTo` into memory. |

### VoxelGridGeometry.cs

`Olympus.Simulation/Raster/VoxelGridGeometry.cs` · 54 lines

Grid origin, spacing and dimensions, with index and centre helpers and a covering-grid factory.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| record properties | `OriginMm`, `SpacingMm`, `Nx`, `Ny`, `Nz` | n/a | Grid definition. |
| `VoxelCount`, `VoxelVolumeMm3` | n/a | long, double | Total voxels and volume of one voxel. |
| `Covering(box, spacingMm)` | box, spacing | `VoxelGridGeometry` | Smallest isotropic grid covering the box, centred on it (local function `Count` computes the count per axis). Throws for an empty or non-finite box, a spacing that is not positive and finite, or a side of more than `int.MaxValue` voxels. |
| `Index(i, j, k)` | voxel indices | int | Linear index (x fastest). |
| `VoxelCentre(i, j, k)` | voxel indices | `Vec3` | World centre of the voxel. |
| `Validate()` | none | void | Throws unless dimensions and spacing are positive and the count fits an int. |

## Olympus.Simulation/Reference

| File | Lines |
|---|---|
| [CrossSectionFormat.cs](#crosssectionformatcs) | 165 |
| [CrossSectionTables.cs](#crosssectiontablescs) | 155 |
| [EdgeSegmentedCurve.cs](#edgesegmentedcurvecs) | 80 |
| [ScatteringFactorFormat.cs](#scatteringfactorformatcs) | 119 |
| [ScatteringFactorTables.cs](#scatteringfactortablescs) | 110 |
| [Sources.cs](#sourcescs) | 164 |

### CrossSectionFormat.cs

`Olympus.Simulation/Reference/CrossSectionFormat.cs` · 165 lines

Binary container of the NIST XCOM cross-section table `xcom.bin` (magic "OXCS", version 1, little-endian): a header with source tags, generation date, the SHA-256 of the uncompressed payload and both lengths, then a Brotli-compressed payload of per-element energy grids and partial cross-sections (and mu_en/rho). The writer lives here for the generator tool (`tools/XsecGen`); the reader verifies signature, version, decompressed length and checksum.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ElementRecord` (internal sealed record) | `Z`, `AtomicWeight`, `Edges`, `EnergyKeV`, `Coherent`, `Incoherent`, `Photoelectric`, `MuEnEnergyKeV`, `MuEn` | - | One element's stored tables (edge energies appear twice in the grid) |
| `CrossSectionHeader` (internal sealed record) | `FormatVersion`, `ElementCount`, `SourceTag`, `MuEnSourceTag`, `GenerationDate`, `PayloadSha256` | - | Header fields |
| `CrossSectionFormat.Magic` | - | `ReadOnlySpan<byte>` | "OXCS" |
| `CrossSectionFormat.Version` (const) | - | int | 1 |
| Private constants | - | - | `BrotliQuality` 11, `BrotliWindow` 22, `Sha256Length` 32 |
| `CrossSectionFormat.Write` | `output` (`Stream`), `sourceTag`, `muEnSourceTag`, `generationDate`, `elements` | `byte[]` - payload SHA-256 | Builds and compresses the payload and writes header then compressed bytes |
| `CrossSectionFormat.Read` | `input` (`Stream`) | `(CrossSectionHeader, List<ElementRecord>)` | Checks magic and version, reads header, decompresses, verifies SHA-256 and parses the payload; `InvalidDataException` on any mismatch |
| `BuildPayload` (private) | `elements` | `byte[]` | Serialises each element (Z, weight, edges, energies, three partial cross-sections, mu_en energies and values) |
| `ReadPayload` (private) | `payload`, `count` | `List<ElementRecord>` | Parses the payload; `InvalidDataException` on trailing bytes |
| `ReadDoubles` (private) | `r` (`BinaryReader`), `n` | `double[]` | Reads n doubles |
| `ReadFloats` (private) | `r`, `n` | `float[]` | Reads n floats |
| `Compress` (private) | `payload` | `byte[]` | Brotli at quality 11, window 22; `InvalidOperationException` if it does not complete |
| `Decompress` (private) | `compressed`, `payloadLength` | `byte[]` | Brotli decode; `InvalidDataException` unless exactly the recorded length results |

### CrossSectionTables.cs

`Olympus.Simulation/Reference/CrossSectionTables.cs` · 155 lines

Public access to the shipped photon cross-section tables (NIST XCOM, Z 1-100, 1-1000 keV, cm2/g): the process enum, absorption edge record, the table set loaded once from the embedded resource, and per-element curves with coherent, incoherent and photoelectric partials, a total and optional mu_en/rho.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PhotonProcess` (enum) | - | - | `Coherent`, `Incoherent`, `Photoelectric` |
| `AbsorptionEdge` (readonly record struct) | `Shell` (string), `EnergyKeV` (double) | - | An edge's shell label and energy |
| `CrossSectionTables.ResourceName` (const) | - | string | "Olympus.Simulation.Resources.xcom.bin" |
| `CrossSectionTables.Source` | - | `SourceId` | `NistXcom` |
| `CrossSectionTables` State properties | - | - | `SourceTag`, `GenerationDate`, `PayloadSha256` (hex), `AtomicNumbers` (ascending) |
| `CrossSectionTables` (private ctor) | `header`, `records` | - | Indexes records by Z; `InvalidDataException` for a duplicate or invalid Z |
| `CrossSectionTables.Load` | - | `CrossSectionTables` | Shared instance, loaded and verified once (thread-safe lazy) |
| `CrossSectionTables.Read` | `input` (`Stream`) | `CrossSectionTables` | Parses a table file; `ArgumentNullException`, `InvalidDataException` |
| `CrossSectionTables.Element` | `z` | `ElementCrossSections` | Tables for element z; `ArgumentOutOfRangeException` when absent |
| `CrossSectionTables.LoadEmbedded` (private) | - | `CrossSectionTables` | Reads the embedded resource; `InvalidOperationException` when missing |
| `ElementCrossSections` (sealed class, internal ctor) | `r` (`ElementRecord`), `muEnTablesPresent` | - | Builds four edge-segmented curves; checks the edge list matches the repeated energies (`InvalidDataException`) |
| `ElementCrossSections` State properties | - | - | `Z`, `AtomicWeight` (g/mol), `AtomicWeightSource` (`XcomAtomicWeights`), `Source` (`NistXcom`), `Edges`, `MinEnergyKeV`, `MaxEnergyKeV`, `HasMuEn`, `MuEnSource` (null when absent) |
| `ElementCrossSections.MuOverRho` | `keV`, `process` | double (cm2/g) | One partial cross-section; above-edge value at an edge; `ArgumentOutOfRangeException` for an unknown process or out-of-range energy |
| `ElementCrossSections.Total` | `keV` | double | Coherent + incoherent + photoelectric |
| `ElementCrossSections.MuEnOverRho` | `keV` | double | Mass energy-absorption coefficient; `InvalidOperationException` when not tabulated |

### EdgeSegmentedCurve.cs

`Olympus.Simulation/Reference/EdgeSegmentedCurve.cs` · 80 lines

Internal tabulated curve split at absorption edges: a repeated energy in a non-decreasing grid marks an edge (first copy below, second at and above), and each piece between edges is interpolated log-log on its own so nothing is interpolated across an edge. Evaluation outside the tabulated range throws instead of extrapolating.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `EdgeSegmentedCurve` State properties | - | - | `MinKeV`, `MaxKeV`, `EdgeEnergiesKeV` (ascending) |
| `EdgeSegmentedCurve` (ctor) | `energyKeV`, `values` (float), `what` (text for messages) | - | Validates at least two points, matching lengths, no decreasing energies, no edge at the first point, no energy repeated more than twice, finite non-negative values; stores segments and their start energies; `InvalidDataException` otherwise |
| `EdgeSegmentedCurve.Evaluate` | `keV` | double | Binary-searches the segment (above-edge at an edge energy) and interpolates log-log (a one-point segment returns its value); `ArgumentOutOfRangeException` for NaN or outside the range |
| `ToDoubles` (private) | `values`, `what` | `double[]` | Widens floats, rejecting non-finite or negative ones |

### ScatteringFactorFormat.cs

`Olympus.Simulation/Reference/ScatteringFactorFormat.cs` · 119 lines

Binary container of `scattering-factors.bin` (magic "OSFF", version 1): the Hubbell form factor F(x) and incoherent scattering function S(x) per element with x = sin(theta/2)/lambda in 1/Angstrom; same header and Brotli payload scheme as the cross-section file but without a mu_en source tag. Writer used by `tools/FormFactorGen`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ScatteringFactorRecord` (internal sealed record) | `Z`, `FormFactorX`, `FormFactor`, `IncoherentX`, `Incoherent` | - | One element's nodes |
| `ScatteringFactorHeader` (internal sealed record) | `FormatVersion`, `ElementCount`, `SourceTag`, `GenerationDate`, `PayloadSha256` | - | Header fields |
| `ScatteringFactorFormat.Magic`, `Version` | - | - | "OSFF" and 1; private `BrotliQuality` 11, `BrotliWindow` 22, `Sha256Length` 32 |
| `ScatteringFactorFormat.Write` | `output`, `sourceTag`, `generationDate`, `elements` | `byte[]` - payload SHA-256 | Builds, hashes and Brotli-compresses the payload and writes the file |
| `ScatteringFactorFormat.Read` | `input` | `(ScatteringFactorHeader, List<ScatteringFactorRecord>)` | Checks signature, version, decompressed length and SHA-256, then parses; `InvalidDataException` on any problem |
| `BuildPayload` (private) | `elements` | `byte[]` | Serialises Z and both node tables |
| `ReadPayload` (private) | `payload`, `count` | `List<ScatteringFactorRecord>` | Parses; `InvalidDataException` on trailing bytes |
| `Doubles` (private) | `r`, `n` | `double[]` | Reads n doubles |

### ScatteringFactorTables.cs

`Olympus.Simulation/Reference/ScatteringFactorTables.cs` · 110 lines

Public access to the bound-electron scattering factors (Hubbell 1975 via xraylib, Z 1-100): atomic form factor for Rayleigh scattering and incoherent scattering function for Compton scattering, interpolated linearly between nodes and held constant beyond the last node (F tends to 0, S to Z). Loaded once from the embedded resource.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ResourceName`, `HcKeVAngstrom` (consts) | - | - | Embedded resource name; 12.39841984 keV x Angstrom |
| `ScatteringFactorTables` State properties | - | - | `Source` (`Hubbell1975Xraylib`), `SourceTag`, `GenerationDate`, `PayloadSha256`, `AtomicNumbers` |
| `ScatteringFactorTables` (private ctor) | `header`, `records` | - | Indexes by Z and validates each table's nodes; `InvalidDataException` for duplicates or invalid tables |
| `ScatteringFactorTables.Load` | - | `ScatteringFactorTables` | Shared instance, loaded once |
| `ScatteringFactorTables.Read` | `input` | `ScatteringFactorTables` | Parses a table stream |
| `ScatteringFactorTables.FormFactor` | `z`, `x` | double | F(x, Z) by linear interpolation |
| `ScatteringFactorTables.IncoherentFunction` | `z`, `x` | double | S(x, Z) by linear interpolation |
| `Record` (private) | `z` | `ScatteringFactorRecord` | Lookup; `ArgumentOutOfRangeException` when absent |
| `Interpolate` (private) | `xs`, `ys`, `x` | double | Clamps to the end values, binary search, linear interpolation |
| `Check` (private static) | `x`, `y`, `z`, `what` | void | Requires two or more strictly ascending nodes of equal length |
| `LoadEmbedded` (private) | - | `ScatteringFactorTables` | Reads the embedded resource; `InvalidOperationException` when missing |

### Sources.cs

`Olympus.Simulation/Reference/Sources.cs` · 164 lines

Citation registry for reference data: the `SourceId` enum naming each published source (shipped or test-only), the `SourceInfo` record (citation, URL, retrieval date, shipped flag) and `Sources`, which holds the retrieval date, the header tags written into the data files and one record per id.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SourceId` (enum) | - | - | `NistXcom`, `XcomAtomicWeights`, `NistXrayMassCoefElements`, `NistXrayMassCoefTable2`, `NistEstarComposition`, `Codata2018`, `Epdl97`, `RadiologicalHealthHandbook1970`, `Stoichiometry`, `AssumedStartingValue`, `AtsdrTungsten2005`, `Aalco6061`, `NistXrayMassCoefTable1`, `SpekPy254`, `FittedCtNumber`, `UserEntered`, `Hubbell1975Xraylib`, `AstmD4976` |
| `SourceInfo` (sealed record) | `Id`, `ShortName`, `Citation`, `Url`, `Retrieved`, `Shipped` | - | Bibliographic record |
| `Sources.RetrievalDate`, `XcomSourceTag`, `MuEnSourceTag` (consts) | - | string | Retrieval date text and the two source tags written into `xcom.bin` |
| `Sources.All` (private static) | - | `SourceInfo[]` | One record per `SourceId` |
| `Sources.Get` | `id` | `SourceInfo` | Looks up the record; `ArgumentOutOfRangeException` when none |
| `Sources.List` | - | `IReadOnlyList<SourceInfo>` | Every record, shipped and test-only |

## Olympus.Simulation/Truth

| File | Lines |
|---|---|
| [AcrCtMetrics.cs](#acrctmetricscs) | 212 |
| [BarPatternMeasure.cs](#barpatternmeasurecs) | 146 |
| [CtImageMeasure.cs](#ctimagemeasurecs) | 133 |
| [Detectability.cs](#detectabilitycs) | 52 |
| [Fourier2D.cs](#fourier2dcs) | 153 |
| [GroundTruth.cs](#groundtruthcs) | 94 |
| [LowContrastDetectability.cs](#lowcontrastdetectabilitycs) | 122 |
| [Mtf.cs](#mtfcs) | 303 |
| [Nps.cs](#npscs) | 184 |
| [SliceWidthMeasure.cs](#slicewidthmeasurecs) | 64 |
| [TruthRois.cs](#truthroiscs) | 164 |

### AcrCtMetrics.cs

`Olympus.Simulation/Truth/AcrCtMetrics.cs` · 212 lines

Computes the ACR-style metrics of a reconstruction of the ACR CT phantom for the Ground truth tab, each with its true value from the noise-free reference: module-3 centre water CT number, the five module-1 insert CT numbers, uniformity (largest edge-minus-centre of four edges), noise SD, CNR of the 25 mm rod, low-contrast d' rows (delegated), limiting resolution (bar patterns, Rose criterion) and slice width (wire ramps). A metric whose module has no reconstructed slice within tolerance says why in `Missing`. Also defines the per-test display windows.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AcrWindow` (sealed record) | `Name`, `WidthHu`, `LevelHu` | - | A display window; `Text` gives "width / level" in the current culture |
| `AcrWindows` (static class) | - | - | Presets `CtNumber` (400/0), `LowContrast` (100/100), `Uniformity` (100/0), `Resolution` (100/1100), `Alignment` (1000/0) and `All` in the tab's order |
| `AcrMetric` (sealed record) | `Test`, `Group` (`TruthTest`), `Label`, `Unit`, `Measured`, `True`, `Judged`, `Detail`, `Missing`, `RoiId`, `Window` | - | One metric with measured, true and judged values, detail line and why-missing text |
| `AcrMetricInputs` (sealed record) | `Phantom`, `Placement`, `Measured`, `Reference` (nullable), `NominalSliceMm`, `Preset` (`Acr2017`), `SliceProfileModelled` (true) | - | What `Compute` measures |
| Constants | - | - | `WireSliceToleranceMm` 5, `WaterCentreLabel`, `NotMeasurableNoNoise`, `NoNoiseSdHu` 1e-6, `SameGridSpacingToleranceMm` 1e-4; private unit strings |
| `AcrCtMetrics.Compute` | `inputs` | `IReadOnlyList<AcrMetric>` | Builds ROIs; adds water, the five insert rows, uniformity, noise, CNR, the d' rows, resolution and slice width; true values only when a same-grid reference exists |
| `R` (local in `Compute`) | `id` | `TruthRoi` | The ROI with that id |
| `Slice` (local) | `v` (volume), `roi` | int? | Nearest slice to the ROI's z within the module tolerance |
| `Read` (local) | `v`, `roi` | `RoiReading` | ROI mean and SD on the matching slice |
| `TrueMean` (local) | `roi` | double? | Reference ROI mean, null without a usable reference |
| `TrueNoise` (local) | `roi` | double? | SD of the measured-minus-reference difference in the ROI |
| `Needs` (local) | `roi` | string | "Needs a reconstructed slice within N mm of z ..." text |
| `Resolution` (private) | `inputs`, `m`, `reference`, `module3Centre` | `AcrMetric` | Locates bar patterns (missing when none), finds the module-4 slice, takes the noise SD from the module-3 centre ROI (else a centre ROI of the bar slice), measures visibility, the limiting frequency and its reference-based true value; detail lists yes/no/aliased per frequency |
| `SliceWidth` (private) | `inputs`, `m`, `module1` | `AcrMetric` | Missing without ramps or a slice within 5 mm; otherwise measures both ramps; value = mean width, true = nominal slice, judged = worst deviation; adds a note when the slice profile is not modelled |
| `Value` (private) | `test`, `group`, `label`, `unit`, `measured`, `truth`, `detail`, `roi`, `window` | `AcrMetric` | Metric with judged = measured |
| `Missing` (private) | `test`, `group`, `label`, `unit`, `why`, `roi`, `window` | `AcrMetric` | Metric with no values and the reason |
| `RoiText` (private) | `roi` | string | "ROI n mm²" from the ROI radius |
| `SameGrid` (private) | `a`, `b` | bool | Same rows, columns, slice count and pixel spacing within tolerance |

### BarPatternMeasure.cs

`Olympus.Simulation/Truth/BarPatternMeasure.cs` · 146 lines

Limiting high-contrast resolution from the ACR module-4 bar patterns by a Rose-type criterion: a pattern is visible when its bar-minus-gap amplitude (averaged along the bars) is at least 3 x the pixel noise SD of a uniform region and its profile is not aliased (dominant frequency within 0.5 lp/cm of its own). The limiting resolution is the highest frequency below which every pattern is visible.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BarPatternLocation` (sealed record) | `LpPerCm`, `CentreXMm`, `CentreYMm`, `DirX`, `DirY` | - | A pattern's frequency, scanner-frame centre and unit direction across its bars |
| `BarVisibility` (sealed record) | `LpPerCm`, `AmplitudeHu`, `MeasuredLpPerCm`, `NoiseSdHu` | - | One pattern's measurement |
| `BarVisibility.Aliased` | - | bool | Dominant frequency differs from the pattern's own by more than 0.5 lp/cm |
| `BarVisibility.Visible` | - | bool | Amplitude at least 3 x the noise SD and not aliased |
| Constants | - | - | `RoseFactor` 3, `AliasToleranceLpPerCm` 0.5; private scan range 1-20 lp/cm in 0.02 steps, bar-sample half fraction 0.25, profile window +-6 mm across, +-3 mm along, 0.02 mm step, mm per cm, region-id affixes |
| `BarPatternMeasure.Locate` | `phantom`, `placement` | `IReadOnlyList<BarPatternLocation>` | Finds the "m4/bars-&lt;f&gt;lpcm" regions (not the single bars) with a transform, maps centre and bar direction to the scanner frame, orders by frequency |
| (lambda in `Locate`) | `r` (region) | `BarPatternLocation` | Parses the frequency from the id, applies the placement transform to the translation and the turned x axis |
| `BarPatternMeasure.Measure` | `volume`, `slice`, `patterns`, `noiseSdHu`, `squareMm` (default 15) | `IReadOnlyList<BarVisibility>` | Per pattern: bilinear profile across the bars (+-6 mm, averaged over +-3 mm), bar and gap means from the central half of each, amplitude (NaN when no samples), dominant frequency |
| `BarPatternMeasure.Limiting` | `bars` | double (lp/cm) | Highest frequency before the first non-visible pattern in frequency order; 0 when none |
| `DominantLpPerCm` (private) | `profile` | double | Frequency of the largest Hann-windowed Fourier amplitude of the mean-removed profile, scanned 1-20 lp/cm; NaN when the profile has NaN |

### CtImageMeasure.cs

`Olympus.Simulation/Truth/CtImageMeasure.cs` · 133 lines

Image measurements on a reconstructed CT volume in the scanner frame, shared by the Ground truth tab and the physics tests: pixel coordinates, slice lookup, circular ROI statistics (pixel centres strictly inside the radius), the SD of a pixel-wise difference, bilinear sampling and phantom-region positions in the scanner frame.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RoiReading` (sealed record) | `MeanHu`, `SdHu`, `Pixels` | - | ROI statistics |
| `CtImageMeasure.X` | `volume`, `column` | double (mm) | Scanner x of a column centre |
| `CtImageMeasure.Y` | `volume`, `row` | double (mm) | Scanner y of a row centre |
| `CtImageMeasure.SliceAt` | `volume`, `zMm` | int | Slice whose centre is within 1e-6 mm; `ArgumentException` otherwise |
| `ExactSliceToleranceMm` (const) | - | double | 1e-6 |
| `CtImageMeasure.NearestSlice` | `volume`, `zMm`, `toleranceMm` | int? | Nearest slice centre within the tolerance, else null |
| `CtImageMeasure.Roi` | `volume`, `slice`, `xMm`, `yMm`, `radiusMm` | `RoiReading` | Mean and sample SD of pixels inside the circle; NaN with 0 pixels when empty |
| `CtImageMeasure.DifferenceSd` | `a`, `sliceA`, `b`, `sliceB`, `xMm`, `yMm`, `radiusMm` | double | Sample SD of a-minus-b inside the ROI; NaN under two pixels; `ArgumentException` unless rows and columns match |
| `CtImageMeasure.Sample` | `volume`, `slice`, `xMm`, `yMm` | double | Bilinear sample; NaN outside the image |
| `CtImageMeasure.RegionCentre` | `phantom`, `regionId`, `placement` | `(double X, double Y)` | Scanner-frame position of a region's own translation; `ArgumentException` for an unknown region |
| `CtImageMeasure.ToScanner` | `placement`, `xMm`, `yMm`, `zMm` | `(double X, double Y)` | Phantom-frame point in scanner x, y |
| `Pixels` (private) | `v`, `x`, `y`, `radiusMm` | `IEnumerable<(int Row, int Col)>` | Pixel indices whose centres lie strictly inside the circle |

### Detectability.cs

`Olympus.Simulation/Truth/Detectability.cs` · 52 lines

Non-prewhitening (NPW) model-observer detectability d' of a uniform disc (a low-contrast rod in cross-section), AAPM TG-233 style, from the image's 2D NPS and the task transfer function: d'^2 = [sum |W|^2 TTF^2]^2 / sum |W|^2 TTF^2 NPS, where W is the disc's Fourier transform. The NPS zero-frequency sample is replaced by the mean of its four neighbours.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Detectability.NpwDisc` | `nps` (`NoisePowerSpectrum`), `ttfAtLpPerCm` (Func), `diameterMm`, `contrast` | double (dimensionless d') | Sums |W|^2 TTF^2 and |W|^2 TTF^2 NPS over the NPS grid times the cell area and returns signal over the square root of noise; `ArgumentOutOfRangeException` for a non-positive diameter, `ArgumentException` when the noise sum is not positive |
| `DcEstimate` (private) | `nps` | double | Mean of the four neighbours of the zero frequency |

### Fourier2D.cs

`Olympus.Simulation/Truth/Fourier2D.cs` · 153 lines

Shared Fourier helpers for the MTF and NPS tools: the public `RadialSpectrum` result (ring-averaged 2D spectrum), the internal square 2D FFT with signed-frequency and ring-averaging helpers (spatial frequencies are cycles/mm inside and lp/cm in public results), and the Bessel function J1 with the disc transform used by the detectability model.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RadialSpectrum` (sealed class, internal ctor) | `frequenciesLpPerCm`, `values`, `counts` | - | One radial average of a 2D spectrum |
| `RadialSpectrum` State properties | - | - | `FrequenciesLpPerCm` (mean radius of each ring's samples), `Values` (ring means), `Counts` (samples averaged, times ROIs for an ensemble) |
| `Fourier2D.MmPerCm` (const) | - | double | 10 |
| `Fourier2D.Forward` | `re`, `im`, `n` | void | In-place 2D FFT (rows, then columns via a temporary column); `ArgumentException` unless both arrays hold n x n values |
| `Fourier2D.Inverse` | `re`, `im`, `n` | void | In-place inverse by conjugating, running `Forward`, conjugating and scaling by 1/n^2 |
| `Fourier2D.Signed` | `k`, `n` | int | Signed frequency index of DFT bin k (-n/2 to n/2 - 1) |
| `Fourier2D.NextPowerOfTwo` | `n` | int | Smallest power of two at least n |
| `Fourier2D.RingAverage` | `spectrum`, `n`, `stepPerMm`, `maxRing`, `includeDc`, `ensembleSize` (1) | `RadialSpectrum` | Bins samples into rings by rounded radius (optionally excluding DC), reports each non-empty ring's mean radius in lp/cm, mean value and count x ensemble size |
| `BesselJ1.Split`, `SmallArgument` (consts) | - | double | Polynomial/asymptotic boundary 3; below 1e-4 the jinc uses its series |
| `BesselJ1.Of` | `x` | double | J1(x) by Abramowitz and Stegun 9.4.4 (|x| <= 3) and 9.4.6 (asymptotic) polynomial approximations |
| `BesselJ1.Jinc` | `x` | double | 2 J1(x)/x, 1 - x^2/8 for tiny x |
| `BesselJ1.DiscTransform` | `radiusMm`, `cyclesPerMm` | double (mm^2) | Fourier transform of a unit-height disc: pi R^2 x jinc(2 pi R rho) |

### GroundTruth.cs

`Olympus.Simulation/Truth/GroundTruth.cs` · 94 lines

Ground truth of a simulated CT study: the expected value of a region is the same acquisition and reconstruction run with scatter and noise off (the reference); until it exists, the spectrum estimate (material under the reference spectrum at the study's kV) stands in. Provides the row record and functions to make the reference recipe/request and to measure ROIs against measured and reference volumes.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TruthRow` (sealed record) | `Roi` (`TruthRoi`), `ExpectedHu` (double?), `Measured` (`RoiReading?`), `ExpectedFromReference` (bool) | - | One ROI row |
| `TruthRow.DifferenceHu` | - | double? | Measured mean minus expected, when both exist and the ROI has pixels |
| `GroundTruth.ModuleSliceToleranceMm` (const) | - | double | 15 mm |
| `GroundTruth.ReferenceRecipe` | `recipe` | `SimulationRecipe` | Same recipe with scatter off and quantum noise off |
| `GroundTruth.ReferenceRequest` | `request` | `CtAcquisitionRequest` | Same request with the reference recipe |
| `GroundTruth.SpectrumEstimateHu` | `phantom`, `materials`, `regionId`, `kv` | double (HU) | The region's material (density scale applied) against water under the reference spectrum; `ArgumentException` for an unknown region |
| `GroundTruth.Measure` | `rois`, `measured`, `reference` (nullable), `estimate` (optional Func) | `IReadOnlyList<TruthRow>` | Per ROI: reading on the nearest measured slice; expected from the reference ROI mean when the reference has pixels there, else from `estimate` |

### LowContrastDetectability.cs

`Olympus.Simulation/Truth/LowContrastDetectability.cs` · 122 lines

The Ground truth tab's low-contrast d' rows for the 6 mm and 25 mm rods: non-prewhitening observer d' from the NPS of the noise alone (reconstruction minus its noise-free reference, in square ROIs inside the phantom at least 57.6 mm wide), the task transfer function from the 25 mm rod's edge on the noise-free reference and the rod-to-background contrast; measured d' uses the reconstruction's contrast, true d' the reference's. Reported only; no ACR limit.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| Constants and statics | - | - | `MinNpsRoiMm` (128 x 0.45), `NpsEdgeMarginMm` 8, `RodDiametersMm` [6, 25], `TestPrefix` "d-prime-", `NeedsReference` text |
| `LowContrastDetectability.TestKey` | `diameterMm` | string | "d-prime-6mm" style key |
| `LowContrastDetectability.Rows` (internal) | `inputs`, `m`, `reference`, `rod`, `background`, `sliceOf` | `IEnumerable<AcrMetric>` | One metric per rod diameter; missing with a reason when the rod slice, the reference or the noise cannot be had |
| `LowContrastDetectability.Measure` (private) | `inputs`, `m`, `s`, `reference`, `t`, `rod`, `background`, out `why` | `(double, double?, string)[]?` | Forms the noise image, checks it has noise, picks the NPS ROI size (power of two) and all half-overlapping ROIs whose corners lie inside the body less the margin, measures the NPS, takes the TTF from the 25 mm rod's circular edge (an `ArgumentException` becomes a "no contrast" reason), computes the measured and true contrasts and the NPW d' for each rod diameter; null with a reason when unmeasurable |
| `LowContrastDetectability.Corners` (private) | `v`, `row`, `col`, `n` | `IEnumerable<(double X, double Y)>` | Scanner-frame corners of an n x n pixel block |

### Mtf.cs

`Olympus.Simulation/Truth/Mtf.cs` · 303 lines

Resolution measurements on reconstructed images, AAPM TG-233 style, as pure functions over row-major float pixel arrays with square pixels (frequencies in lp/cm): the wire MTF (radially averaged modulus of the zero-padded 2D FFT of a wire's or bead's point spread function, optionally corrected for the wire's size), the circular-edge task transfer function of a rod (oversampled radial ESF, derivative with a curvature factor and Tukey taper, Fourier transform) and the ESF's over- and undershoot.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MtfCurve` (sealed class) | ctor: `frequenciesLpPerCm`, `values` | - | A curve through the points; `ArgumentException` for empty, unequal or non-ascending input |
| `MtfCurve.FrequenciesLpPerCm`, `Values` | - | `IReadOnlyList<double>` | The sample frequencies and values |
| `MtfCurve.At` | `lpPerCm` | double | Linear interpolation, end values held outside the range |
| `MtfCurve.FrequencyAt` | `level` | double (lp/cm) | Lowest frequency where the curve falls to the level (linear between samples); NaN if never |
| `EdgeOvershoot` (sealed record) | `Overshoot`, `Undershoot` | - | Fractions of the step; NaN when the step is zero |
| `CircularEdge` (sealed record) | `DistancesMm`, `Esf`, `Ttf` (`MtfCurve`), `Overshoot` | - | Result of a rod-edge measurement |
| `Mtf` constants | - | - | `DefaultZeroPadFactor` 4, `DefaultEdgeHalfRangeMm` 5, `DefaultBinFractionOfPixel` 0.1, `DefaultTtfStepLpPerCm` 0.05, `WireBackgroundOuterFactor` 1.5, `MinWireTransfer` 0.1, `MaxInsideFractionOfRadius` 0.9, `PlateauFraction` 0.25, `LsfTaperFraction` 0.5 |
| `Mtf.Wire` | `image`, `columns`, `pixelMm`, `centreColumn`, `centreRow`, `roiRadiusMm`, `wireDiameterMm` (0), `zeroPadFactor` (4) | `MtfCurve` | Subtracts the mean of the background ring (1 to 1.5 ROI radii), forms the PSF inside the ROI, zero-pads, FFTs, normalises the modulus to 1 at DC, ring-averages to the 2D band corner and divides by the wire's own transfer 2J1(pi d f)/(pi d f), ending where that falls below 0.1; `ArgumentOutOfRangeException`/`ArgumentException` for a bad ROI radius, padding, size, background outside the image or no signal |
| `Mtf.RodEdge(IReadOnlyList<float[]>, ...)` | `images`, `columns`, `pixelMm`, `centreColumn`, `centreRow`, `radiusMm`, `halfRangeMm`, `binFractionOfPixel`, `stepLpPerCm` | `CircularEdge` | Bins pixels of all images by distance from the rod edge into an oversampled ESF, fills empty bins, differentiates to the LSF with a sqrt(rho/R) curvature factor and a Tukey taper, takes the Fourier modulus at fixed steps to sqrt(2) x Nyquist normalised to DC, computes the overshoot; throws `ArgumentException` for empty or mismatched input or no contrast and `ArgumentOutOfRangeException` for bad radius, bins or range |
| `Mtf.RodEdge(float[], ...)` | single image with the same options | `CircularEdge` | Calls the ensemble overload with one image |
| `Mtf.Overshoot` | `esf` | `EdgeOvershoot` | Plateaus are the means of the outer quarters; overshoot and undershoot as fractions of the plateau step; `ArgumentException` when too short |
| `TukeyWindow` (private) | `u` | double | 1 inside, half-cosine taper to 0 over the outer half |
| `CheckImage` (private) | `length`, `columns`, `pixelMm`, `name` | int (rows) | Validates the array shape and pixel size |
| `FillEmptyBins` (private) | `sum`, `count` | `double[]` | Bin means with empty bins interpolated from the nearest filled neighbours; `ArgumentException` when all are empty |

### Nps.cs

`Olympus.Simulation/Truth/Nps.cs` · 184 lines

Noise power spectra from noise-only images, AAPM TG-233 style: noise-only image as the difference of two seeds divided by sqrt(2), square ROI tiling, per-ROI mean removal and the ensemble 2D NPS = pixel area / N^2 x mean |DFT|^2. The `NoisePowerSpectrum` result holds the 2D grid, its ring average (zero frequency excluded), the peak and mean frequency and integral helpers.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PixelRoi` (sealed record) | `FirstRow`, `FirstColumn` | - | A square ROI by its top-left pixel |
| `NoisePowerSpectrum` (sealed class, internal ctor) | `values`, `size`, `pixelMm`, `roiCount` | - | Stores the grid, ring-averages it and finds the peak and mean frequency |
| `NoisePowerSpectrum` State properties | - | - | `Size`, `PixelMm`, `RoiCount`, `Radial` (`RadialSpectrum`), `PeakLpPerCm`, `MeanLpPerCm` |
| `NoisePowerSpectrum.StepLpPerCm` | - | double | 10/(size x pixel) |
| `NoisePowerSpectrum.NyquistLpPerCm` | - | double | 10/(2 x pixel) |
| `NoisePowerSpectrum.ValueAt` | `row`, `column` | double | NPS at a DFT-order grid index |
| `NoisePowerSpectrum.Integral` | `maxLpPerCm` (infinity) | double | Sum of the 2D samples up to the radial frequency times the cell area (all gives the pixel variance) |
| `NoisePowerSpectrum.FractionAbove` | `lpPerCm` | double | 1 - Integral(f)/Integral(); NaN when the total is not positive |
| `NoisePowerSpectrum.PeakAndMean` (private) | `radial` | `(double Peak, double Mean)` | Ring maximum refined by a parabola through its neighbours; mean frequency by trapezoids from 0 lp/cm |
| `Nps.NoiseOnly` | `a`, `b` | `float[]` | (a - b)/sqrt(2); `ArgumentException` for unequal sizes |
| `Nps.Tiles` | `rows`, `columns`, `roiSize` | `IReadOnlyList<PixelRoi>` | Non-overlapping ROIs from the top-left corner; `ArgumentOutOfRangeException` for a non-positive size |
| `Nps.Measure` | `noiseImages`, `columns`, `pixelMm`, `roiSize`, `rois` | `NoisePowerSpectrum` | Validates inputs (power-of-two ROI, positive pixel, ROIs inside the image), averages the squared DFT of every mean-removed ROI over every image and scales by pixel area/(cells x count) |

### SliceWidthMeasure.cs

`Olympus.Simulation/Truth/SliceWidthMeasure.cs` · 64 lines

Slice width from an ACR module-1 wire ramp: each wire's brightness is its mean over +-1.5 mm along it minus the local background (two lines 7 mm beside the ramp, each +-10 mm long); wires at least half as bright as the brightest (mean of the top three) are counted and the width is count x the ramp's 0.5 mm z step.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SliceWidthReading` (sealed record) | `Ramp`, `WireCount`, `WidthMm` | - | One ramp's reading |
| `SliceWidthMeasure.Ramps` | - | `IReadOnlyList<string>` | "ramp-top", "ramp-bottom" |
| Constants | - | - | `BrightFraction` 0.5; private top-wire count 3, along-wire 15 steps of 0.1 mm, background offset 7 mm, step 0.5 mm, 20 steps |
| `SliceWidthMeasure.HasRamps` | `phantom` | bool | True when both ramps have wire regions ("m1/&lt;ramp&gt;-wire-") |
| `SliceWidthMeasure.Measure` | `volume`, `slice`, `phantom`, `placement`, `ramp` | `SliceWidthReading` | Maps wire positions to the scanner frame; background from the two side lines; per-wire brightness, count of wires at least half the top-three mean, width = count x 0.5 mm; `ArgumentException` for an unknown ramp |
| `Prefix` (private) | `ramp` | string | "m1/&lt;ramp&gt;-wire-" |

### TruthRois.cs

`Olympus.Simulation/Truth/TruthRois.cs` · 164 lines

Ground truth ROI definitions of the ACR-style phantom for a placement and a preset (ACR 2017 or 70 percent of diameter): one per module-1 insert, the 25 mm rod and its background half-way (in angle) to the 2 mm cluster on the rod ring, and the module-3 uniformity centre and 12/3/6/9 o'clock edge ROIs. Also the test and preset enums.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TruthTest` (enum) | - | - | `CtNumber`, `Uniformity`, `Noise`, `LowContrast`, `Resolution`, `SliceWidth` |
| `RoiPreset` (enum) | - | - | `Acr2017`, `SeventyPercentOfDiameter` |
| `TruthRoi` (sealed record) | `Id`, `Label`, `Test`, `ZMm`, `XMm`, `YMm`, `RadiusMm`, `RegionId` (null) | - | A circular ROI in the scanner frame |
| Constants and lists | - | - | `AcrInsertDiameterFraction` 0.8, `SeventyPercentFraction` 0.7, `LowContrastRoiAreaMm2` 100, `UniformityRoiAreaMm2` 400, `Acr2017EdgeInsetRadii` 3, `Acr2004EdgeInsetRadii` 2, `Inserts` (water, air, polyethylene, acrylic, bone), `UniformityCentre`, `EdgeHours` (12, 3, 6, 9 with phantom-frame directions), `Rod`, `RodBackground` ids; private region ids |
| `TruthRois.IsAcrStyle` | `phantom` | bool | Has the five insert regions, the 25 mm rod and the module-3 body |
| `TruthRois.InsertRegion` | `insert` | string | "m1/insert-&lt;name&gt;" |
| `TruthRois.BodyRadiusMm` (internal) | `phantom` | double | Smaller radius of the module-3 body cylinder; 0 if not a cylinder |
| `TruthRois.RodRadiusMm` (internal) | `phantom` | double | Radius of the 25 mm rod |
| `TruthRois.Edge` | `hour` | string | "uniformity-&lt;hour&gt;" |
| `TruthRois.For` | `phantom`, `placement`, `preset` | `IReadOnlyList<TruthRoi>` | Builds all ROIs (inserts at the preset fraction of their diameter, rod ROI 100 mm^2 or the fraction, background ROI, uniformity centre and four edge ROIs of 400 mm^2 inset 3 or 2 radii); `ArgumentException` for a non-ACR phantom |
| `RodBackgroundCentre` (private) | `phantom`, `placement`, `rx`, `ry` | `(double X, double Y)` | Point on the rod ring half-way in angle between the 25 mm rod and the 2 mm cluster centroid; opposite the rod when there is no cluster |
| `Centre` (private) | `phantom`, `regionId`, `placement` | `(double X, double Y, double Z)` | Scanner-frame translation of a region |
| `ToScanner` (private) | `placement`, `p` | `(double X, double Y, double Z)` | Placement transform of a phantom-frame point |
| `DiameterOf` (private) | `phantom`, `regionId` | double | Twice the smaller cylinder radius; `ArgumentException` if the region is not a cylinder |
| `Capitalise` (private) | `s` | string | First letter upper-cased |

