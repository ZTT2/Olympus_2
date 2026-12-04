using Olympus.Simulation.Compute;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Pipeline;

/// <summary>Per-run state of the pipeline: derived inputs (beam, geometry, spectrum, corrections), stage bookkeeping and the fingerprint.</summary>
public sealed partial class CtAcquisitionPipeline
{
    private sealed partial class RunContext
    {
        private readonly CtAcquisitionPipeline _owner;
        private readonly IProgress<PipelineProgress>? _progress;
        private readonly List<StageFingerprint> _stages = [];
        private readonly Lazy<CompiledPhantom> _phantom;
        private CtBeam? _beam;
        private ProjectorSpectrum? _spectrum;
        private WaterBeamHardeningCorrection? _bhc;
        private BoneBeamHardeningCorrection? _boneBhc;

        public RunContext(CtAcquisitionRequest request, CtAcquisitionPipeline owner, IProgress<PipelineProgress>? progress, CancellationToken cancellationToken)
        {
            Request = request;
            _owner = owner;
            _progress = progress;
            CancellationToken = cancellationToken;
            CtUnitParameters ct = request.Unit.Ct ?? throw new ArgumentException($"Simulated unit '{request.Unit.KeyAtVersion}' is not a CT unit.", nameof(request));
            BowtieName = ct.Bowtie(request.Bowtie).Name;
            if (!(request.Kv >= ct.Technique.KvMin && request.Kv <= ct.Technique.KvMax))
                throw new ArgumentOutOfRangeException(nameof(request), request.Kv, $"Tube voltage must lie within {ct.Technique.KvMin}-{ct.Technique.KvMax} kV.");
            if (!(request.MAs > 0.0)) throw new ArgumentOutOfRangeException(nameof(request), request.MAs, "mAs must be positive.");
            FanBeamGeometry u = FanBeamGeometry.FromUnit(request.Unit);
            Geometry = new FanBeamGeometry(u.SourceToIsocentreMm, u.SourceToDetectorMm, u.Channels, u.ChannelPitchRad, u.QuarterDetectorOffset,
                request.Recipe.Views, u.FocalSpotFwhmMm, u.DetectorApertureMm);
            OutputSlicesZMm = request.ReconstructedSlicesZMm.ToArray();
            if (request.SliceThicknessMm is { } t && !(t > 0.0)) throw new ArgumentOutOfRangeException(nameof(request), t, "Slice thickness must be positive (mm).");
            OutputSliceThicknessMm = request.SliceThicknessMm ?? ct.Detector.RowWidthAtIsocentreMm;
            // ADMIRE-style (3D) projects and adds noise to 1.25 mm sub-slices and combines them into the slices after reconstruction (5.9b3).
            SubSlicesPerSlice = UsesSubSlices(request.Recipe) ? IterativeSubSlicesPerSlice(OutputSliceThicknessMm) : 1;
            SliceThicknessMm = OutputSliceThicknessMm / SubSlicesPerSlice;
            SlicesZMm = SubSlicesPerSlice == 1 ? OutputSlicesZMm
                : OutputSlicesZMm.SelectMany(z => Enumerable.Range(0, SubSlicesPerSlice).Select(k => z + (k - (SubSlicesPerSlice - 1) / 2.0) * SliceThicknessMm)).ToArray();
            Grid = ct.AntiScatterGrid ? AntiScatterGrid.GenericCt(u.SourceToDetectorMm * u.ChannelPitchRad) : null;
            Rows = ct.Detector.Rows;
            RowWidthMm = ct.Detector.RowWidthAtIsocentreMm;
            DetectorText = request.Detector.Description + "|" + (Grid?.Description ?? "no-grid");
            _phantom = new Lazy<CompiledPhantom>(() => CompiledPhantom.Compile(request.Phantom, request.Placement));
        }

        public CtAcquisitionRequest Request { get; }

        public CancellationToken CancellationToken { get; }

        public string BowtieName { get; }

        public FanBeamGeometry Geometry { get; }

        /// <summary>The projected rows' centres, mm: the reconstructed slices', or ADMIRE-style's sub-slices' (<see cref="SubSlicesPerSlice"/>).</summary>
        public double[] SlicesZMm { get; }

        /// <summary>The projected rows' thickness (the noise's counts), mm: the slice thickness, or ADMIRE-style's sub-slice thickness.</summary>
        public double SliceThicknessMm { get; }

        /// <summary>The reconstructed slices' centres, mm.</summary>
        public double[] OutputSlicesZMm { get; }

        /// <summary>Reconstructed slice thickness, mm.</summary>
        public double OutputSliceThicknessMm { get; }

        /// <summary>Projected rows per reconstructed slice: 1, or ADMIRE-style's sub-slices.</summary>
        public int SubSlicesPerSlice { get; }

        /// <summary>The unit's anti-scatter grid (none when the unit has none).</summary>
        public AntiScatterGrid? Grid { get; }

        /// <summary>Every parameter of the detector and grid (part of the spectrum, primary, detector and calibration keys).</summary>
        public string DetectorText { get; }

        public CompiledPhantom Phantom => _phantom.Value;

        /// <summary>The unit's beam at the request's kV and bowtie (cached across runs).</summary>
        public CtBeam Beam => _beam ??= Cached(new StageKey("beam").Add("unit", UnitHash(Request.Unit)).Add("kv", Request.Kv).Add("bowtie", BowtieName).Hash(),
            () => CtBeam.ForUnit(Request.Unit, Request.Kv, BowtieName));

        /// <summary>The detected spectrum (1 keV grid or quadrature nodes; cached across runs).</summary>
        public ProjectorSpectrum Spectrum => _spectrum ??= Cached(SpectrumKey(), () =>
        {
            ProjectorSpectrum full = DetectorQuanta.DetectedSpectrum(Beam, Request.Detector, Grid);
            return Request.Recipe.UseSpectralQuadrature ? SpectralQuadrature.Reduce(full) : full;
        });

        /// <summary>The water BHC for <see cref="Spectrum"/>, with μ_ref the water μ̄ under the reference spectrum at the request's kV.</summary>
        public WaterBeamHardeningCorrection Bhc() => _bhc ??= Cached(BhcKey(), () =>
            new WaterBeamHardeningCorrection(Spectrum, CtNumberReference.EffectiveMuPerCm(BuiltInMaterials.Water, CtNumberReference.Spectrum(Request.Kv)) / MmPerCm,
                Request.Materials.Resolve(Request.Phantom.WorldMaterialKey), _owner._maxThreads));

        /// <summary>The bone BHC (ICRU-44 cortical bone as the reference bone, μ_b,ref under the reference spectrum at the request's kV).</summary>
        public BoneBeamHardeningCorrection BoneBhc() => _boneBhc ??= Cached(BoneBhcKey(), () =>
            new BoneBeamHardeningCorrection(Spectrum, Bhc(), BuiltInMaterials.CorticalBone,
                CtNumberReference.EffectiveMuPerCm(BuiltInMaterials.CorticalBone, CtNumberReference.Spectrum(Request.Kv)) / MmPerCm,
                Request.Materials.Resolve(Request.Phantom.WorldMaterialKey), _owner._maxThreads));

        /// <summary>The bone BHC's cache key: the water BHC's, the reference bone and the kV of the reference spectrum.</summary>
        public string BoneBhcKey() => new StageKey("bone-bhc").Add("water", BhcKey()).Add("kv", Request.Kv)
            .Add("bone", BuiltInMaterials.CorticalBone.Key).Add("boneDensity", BuiltInMaterials.CorticalBone.DensityGPerCm3.Value)
            .Add("boneComposition", string.Join(",", BuiltInMaterials.CorticalBone.MassFractions.Select(p => FormattableString.Invariant($"{p.Key}:{p.Value:R}")))).Hash();

        /// <summary>The water BHC's cache key: the spectrum and the phantom's world material as the request's library resolves it.</summary>
        public string BhcKey() => new StageKey("water-bhc").Add("spectrum", SpectrumKey())
            .Add("world", MaterialsHash(Request.Materials, [Request.Phantom.WorldMaterialKey])).Hash();

        /// <summary>The primary projection of the request's own phantom: its voxel base, when it has one, rides along.</summary>
        public ForwardProjectionRequest PrimaryRequest(IReadOnlyList<double> rowsZMm) => ProjectionRequest(Phantom, rowsZMm) with
        {
            Voxel = Request.VoxelBase is { } v
                ? new VoxelBase(v, Request.Placement.ToTransform())
                {
                    AnchorHardeningWaterMm = Request.VoxelAnchorHardeningWaterMm ?? CtNumberReference.HardeningWaterMm, Iodine = Request.VoxelIodine,
                }
                : null,
        };

        public ForwardProjectionRequest ProjectionRequest(CompiledPhantom phantom, IReadOnlyList<double> rowsZMm) =>
            new(phantom, Request.Materials, Geometry, Spectrum,
                new ProjectorOptions
                {
                    DetectorSubRays = Request.Recipe.DetectorSubRays, FocalSpotSubRays = Request.Recipe.FocalSpotSubRays, UseBasisLookup = Request.Recipe.UseBasisLookup,
                }, rowsZMm);

        /// <summary>
        /// Runs (or fetches from the cache) stage <paramref name="index"/> and records it in the fingerprint. <paramref name="cpuEngine"/>:
        /// the stage's result is made by a CPU engine outside <paramref name="op"/> (the SAFIRE-style/ADMIRE-style image loops), so it is
        /// fingerprinted as CPU whatever <paramref name="op"/>'s calls ran on; the key still names <paramref name="op"/>.
        /// </summary>
        public T Stage<T>(int index, IComputeOperator op, string key, Func<IProgress<double>, T> compute, bool cpuEngine = false) where T : class
        {
            CancellationToken.ThrowIfCancellationRequested();
            Report(index, 0.0);
            bool hit = _owner._cache.TryGet(key, out object? value) && value is T;
            (ComputeBackend Backend, string Api)? ran = null;
            T result;
            if (hit)
            {
                result = (T)value!;
                if (_owner._cache.TryGet(StageProducer.KeyFor(key), out object? producer) && producer is StageProducer p) ran = (p.Backend, p.Api);
            }
            else
            {
                // only the calls made inside this stage count, never the operator's latest call of another stage, job or run
                using (ComputeCallLog log = ComputeCallLog.Begin())
                {
                    result = compute(new StageProgress(this, index));
                    ran = log.Ran(op);
                }
                _owner._cache.Set(key, result);
            }
            // a CPU engine is CPU; a computed stage records where its operator's calls ran (a GPU twin that fell back mid-job ran on the
            // CPU; no recorded call: the operator's own back end for a CPU operator, else the pipeline's managed CPU code) and keeps it
            // beside the result; a cache hit records that producer, or the operator the key names for a result cached without one
            (ComputeBackend backend, string api) = cpuEngine ? (ComputeBackend.Cpu, CpuOperator.ManagedApi)
                : hit ? ran ?? (op.Backend, op.Api)
                : ran ?? (op.Backend == ComputeBackend.Cpu ? (op.Backend, op.Api) : (ComputeBackend.Cpu, CpuOperator.ManagedApi));
            // (a CPU operator's result is always its own: no producer is kept)
            if (!hit && !cpuEngine && op.Backend != ComputeBackend.Cpu) _owner._cache.Set(StageProducer.KeyFor(key), new StageProducer(backend, api));
            _stages.Add(new StageFingerprint(StageNames[index], backend.ToString(), api, op.Name, op.Version, op.IsPlaceholder, key, hit, false));
            Report(index, 1.0);
            return result;
        }

        /// <summary>Records stage <paramref name="index"/> as skipped.</summary>
        public void Skip(int index, string key)
        {
            CancellationToken.ThrowIfCancellationRequested();
            Report(index, 0.0);
            _stages.Add(new StageFingerprint(StageNames[index], "none", "none", "none", "none", false, key, false, true));
            Report(index, 1.0);
        }

        /// <summary>Records stage <paramref name="index"/> as skipped and passes <paramref name="value"/> through.</summary>
        public T Skip<T>(int index, string key, T value)
        {
            Skip(index, key);
            return value;
        }

        public SimulationFingerprint Fingerprint() => new()
        {
            Recipe = Request.Recipe.Name,
            RecipeSettings = Request.Recipe,
            Seed = Request.Seed,
            Phantom = Request.Phantom.KeyAtVersion,
            Placement = Request.Placement,
            Unit = Request.Unit.KeyAtVersion,
            Bowtie = BowtieName,
            Kv = Request.Kv,
            MAs = Request.MAs,
            Kernel = Request.Kernel.Name,
            SlicesZMm = OutputSlicesZMm,
            Stages = _stages.OrderBy(s => StageOrder(s.Stage)).ToArray(), // run order (D222: the calibration may run before the primary)
            Scatter = ScatterFingerprint(),
            ReconKernel = KernelFingerprint(),
            Iterative = Iterative,
        };

        private static int StageOrder(string stage)
        {
            for (int i = 0; i < StageNames.Count; i++)
                if (StageNames[i] == stage) return i;
            return StageNames.Count;
        }

        public void Report(int index, double fraction) =>
            _progress?.Report(index == StageNames.Count - 1 && IterativeLoop is (int loop, int loops)
                ? new PipelineProgress(StageNames[index], index, StageNames.Count, Math.Clamp(fraction, 0.0, 1.0), loop, loops)
                : new PipelineProgress(StageNames[index], index, StageNames.Count, Math.Clamp(fraction, 0.0, 1.0)));

        private string SpectrumKey() => new StageKey("spectrum").Add("unit", UnitHash(Request.Unit)).Add("kv", Request.Kv).Add("bowtie", BowtieName)
            .Add("quadrature", Request.Recipe.UseSpectralQuadrature ? "gauss-t" : "1keV").Add("detector", DetectorText).Hash();

        private T Cached<T>(string key, Func<T> create) where T : class
        {
            if (_owner._cache.TryGet(key, out object? v) && v is T t) return t;
            T created = create();
            _owner._cache.Set(key, created);
            return created;
        }
    }

    /// <summary>Forwards a stage's 0–1 progress to the run's progress.</summary>
    private sealed class StageProgress(RunContext run, int index) : IProgress<double>
    {
        public void Report(double value) => run.Report(index, value);
    }

    private const double MmPerCm = 10.0;
}
