using Olympus.Simulation.Compute;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Pipeline;

/// <summary>Per-run state of the pipeline: derived inputs (beam, geometry, spectrum, corrections), stage bookkeeping and the fingerprint.</summary>
public sealed partial class CtAcquisitionPipeline
{
    private sealed class RunContext
    {
        private readonly CtAcquisitionPipeline _owner;
        private readonly IProgress<PipelineProgress>? _progress;
        private readonly List<StageFingerprint> _stages = [];
        private readonly Lazy<CompiledPhantom> _phantom;
        private CtBeam? _beam;
        private ProjectorSpectrum? _spectrum;
        private WaterBeamHardeningCorrection? _bhc;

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
                request.Recipe.Views, u.FocalSpotFwhmMm);
            SlicesZMm = request.ReconstructedSlicesZMm.ToArray();
            _phantom = new Lazy<CompiledPhantom>(() => CompiledPhantom.Compile(request.Phantom, request.Placement));
        }

        public CtAcquisitionRequest Request { get; }

        public CancellationToken CancellationToken { get; }

        public string BowtieName { get; }

        public FanBeamGeometry Geometry { get; }

        public double[] SlicesZMm { get; }

        public CompiledPhantom Phantom => _phantom.Value;

        /// <summary>The unit's beam at the request's kV and bowtie (cached across runs).</summary>
        public CtBeam Beam => _beam ??= Cached(new StageKey("beam").Add("unit", UnitHash(Request.Unit)).Add("kv", Request.Kv).Add("bowtie", BowtieName).Hash(),
            () => CtBeam.ForUnit(Request.Unit, Request.Kv, BowtieName));

        /// <summary>The detected spectrum (1 keV grid or quadrature nodes; cached across runs).</summary>
        public ProjectorSpectrum Spectrum => _spectrum ??= Cached(SpectrumKey(), () =>
        {
            ProjectorSpectrum full = ProjectorSpectrum.EnergyIntegrating(Beam);
            return Request.Recipe.UseSpectralQuadrature ? SpectralQuadrature.Reduce(full) : full;
        });

        /// <summary>The water BHC for <see cref="Spectrum"/>, with μ_ref the water μ̄ under the reference spectrum at the request's kV.</summary>
        public WaterBeamHardeningCorrection Bhc() => _bhc ??= Cached(BhcKey(), () =>
            new WaterBeamHardeningCorrection(Spectrum, CtNumberReference.EffectiveMuPerCm(BuiltInMaterials.Water, CtNumberReference.Spectrum(Request.Kv)) / MmPerCm,
                Request.Materials.Resolve(Request.Phantom.WorldMaterialKey), _owner._maxThreads));

        /// <summary>The water BHC's cache key: the spectrum and the phantom's world material as the request's library resolves it.</summary>
        public string BhcKey() => new StageKey("water-bhc").Add("spectrum", SpectrumKey())
            .Add("world", MaterialsHash(Request.Materials, [Request.Phantom.WorldMaterialKey])).Hash();

        public ForwardProjectionRequest ProjectionRequest(CompiledPhantom phantom, IReadOnlyList<double> rowsZMm) =>
            new(phantom, Request.Materials, Geometry, Spectrum,
                new ProjectorOptions { DetectorSubRays = Request.Recipe.DetectorSubRays, FocalSpotSubRays = Request.Recipe.FocalSpotSubRays }, rowsZMm);

        /// <summary>Placeholder unattenuated photons per channel per view: the central-ray value scaled by the bowtie's fluence transmission.</summary>
        public double[] UnattenuatedPhotons()
        {
            double perView = PlaceholderPhotonsPerMasPerChannel * Request.MAs / Geometry.ViewsPerRotation;
            double centre = Beam.AtIsocentre.TotalFluence;
            return Enumerable.Range(0, Geometry.Channels).Select(c => perView * Beam.ChannelSpectrum(c).TotalFluence / centre).ToArray();
        }

        /// <summary>Runs (or fetches from the cache) stage <paramref name="index"/> and records it in the fingerprint.</summary>
        public T Stage<T>(int index, IComputeOperator op, string key, Func<IProgress<double>, T> compute) where T : class
        {
            CancellationToken.ThrowIfCancellationRequested();
            Report(index, 0.0);
            bool hit = _owner._cache.TryGet(key, out object? value) && value is T;
            T result = hit ? (T)value! : compute(new StageProgress(this, index));
            if (!hit) _owner._cache.Set(key, result);
            _stages.Add(new StageFingerprint(StageNames[index], op.Backend.ToString(), op.Api, op.Name, op.Version, op.IsPlaceholder, key, hit, false));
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
            SlicesZMm = SlicesZMm,
            Stages = _stages.ToArray(),
        };

        public void Report(int index, double fraction) =>
            _progress?.Report(new PipelineProgress(StageNames[index], index, StageNames.Count, Math.Clamp(fraction, 0.0, 1.0)));

        private string SpectrumKey() => new StageKey("spectrum").Add("unit", UnitHash(Request.Unit)).Add("kv", Request.Kv).Add("bowtie", BowtieName)
            .Add("quadrature", Request.Recipe.UseSpectralQuadrature ? "gauss-t" : "1keV").Hash();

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
