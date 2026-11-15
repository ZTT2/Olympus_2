using Olympus.Simulation.Compute;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Pipeline;

/// <summary>Progress of a pipeline run: the current stage, its index among <see cref="CtAcquisitionPipeline.StageNames"/> and 0–1 within it.</summary>
public sealed record PipelineProgress(string Stage, int StageIndex, int StageCount, double Fraction);

/// <summary>The result of one simulated acquisition: the HU volume, the fingerprint of the run and the HU calibration used.</summary>
public sealed record CtAcquisitionResult(CtImageVolume Volume, SimulationFingerprint Fingerprint, HuCalibration Calibration)
{
    /// <summary>
    /// The noise-free projections after the detector stage (line integrals, the raw data of a simulated study that a reconstruction
    /// can start from); null when the result was not made by <see cref="CtAcquisitionPipeline.Run"/>. Shared with the stage cache: do not change it.
    /// </summary>
    public Sinogram? NoiseFreeProjections { get; init; }
}

/// <summary>
/// The CT acquisition pipeline: rasterise → primary → scatter → detector → noise → reconstruct. Each stage's result is stored in an
/// <see cref="IStageCache"/> under the SHA-256 of exactly its inputs (<see cref="StageKey"/>; each key includes the upstream key):
/// primary, scatter and detector exclude mAs, noise, kernel and reconstruction settings, so a re-run with only mAs changed reuses the
/// primary projections, and one with only the kernel changed reuses everything up to the reconstruction. Rasterising is skipped for
/// all-analytic phantoms (every v1 built-in), which the analytic projector traces directly; scatter and the detector response are
/// pass-through placeholders until Phase 5. Cancellation is checked between stages and inside the long ones (per view chunk or image
/// row chunk). The reconstruct stage applies the water beam-hardening correction (when the recipe asks), FBP and the per-recipe HU
/// calibration, which is itself cached by its inputs (unit, kV, bowtie, views, sub-rays, spectrum handling, BHC, kernel, grid, and the
/// resolved materials of the water cylinder and the phantom's world). Every key also carries the <see cref="PhysicsDataVersion"/>.
/// </summary>
public sealed partial class CtAcquisitionPipeline
{
    /// <summary>Stage names in run order.</summary>
    public static readonly IReadOnlyList<string> StageNames = ["rasterise", "primary", "scatter", "detector", "noise", "reconstruct"];

    /// <summary>
    /// Placeholder fluence: unattenuated photons per detector channel per rotation per mAs on the central ray (before the bowtie's
    /// fan-angle variation). An order-of-magnitude value (2·10⁵ photons per channel per view at 200 mAs and 1000 views); Phase 5
    /// replaces it with a fluence model from the spectrum and the detector geometry.
    /// </summary>
    public const double PlaceholderPhotonsPerMasPerChannel = 1.0e6;

    /// <summary>The water cylinder used for the HU calibration (centred, slice z = 0).</summary>
    public const string CalibrationPhantomKeyAtVersion = "water-200@1";

    private readonly OperatorSet _operators;
    private readonly IStageCache _cache;
    private readonly int _maxThreads;

    /// <summary>Creates a pipeline over <paramref name="operators"/> with <paramref name="cache"/> (a fresh in-memory cache when null).</summary>
    public CtAcquisitionPipeline(OperatorSet operators, IStageCache? cache = null, int maxThreads = 0)
    {
        ArgumentNullException.ThrowIfNull(operators);
        _operators = operators;
        _cache = cache ?? new InMemoryStageCache();
        _maxThreads = maxThreads;
    }

    /// <summary>Runs the pipeline for <paramref name="request"/>.</summary>
    public CtAcquisitionResult Run(CtAcquisitionRequest request, IProgress<PipelineProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var run = new RunContext(request, this, progress, cancellationToken);

        // rasterise
        string rasterKey = new StageKey("rasterise").Add("phantom", PhantomHash(request.Phantom)).Add("placement", PlacementText(request.Placement)).Hash();
        bool analytic = IsAllAnalytic(request.Phantom);
        if (!analytic) throw new NotSupportedException("Non-analytic phantoms need the rasterise stage, which arrives with voxel phantoms.");
        run.Skip(0, rasterKey);

        // primary (no mAs, noise or reconstruction settings)
        string primaryKey = new StageKey("primary").Add("upstream", rasterKey).Add("materials", MaterialsHash(request.Materials, PhantomMaterialKeys(request.Phantom)))
            .Add("unit", UnitHash(request.Unit)).Add("kv", request.Kv).Add("bowtie", run.BowtieName).Add("views", request.Recipe.Views)
            .Add("detectorSubRays", request.Recipe.DetectorSubRays).Add("focalSubRays", request.Recipe.FocalSpotSubRays)
            .Add("quadrature", request.Recipe.UseSpectralQuadrature ? "gauss-t" : "1keV").Add("rowsZMm", run.SlicesZMm)
            .Add("operator", OperatorText(_operators.ForwardProjector)).Hash();
        Sinogram primary = run.Stage(1, _operators.ForwardProjector, primaryKey, p =>
            _operators.ForwardProjector.Project(run.ProjectionRequest(run.Phantom, run.SlicesZMm), p, cancellationToken));

        // scatter (placeholder)
        string scatterKey = new StageKey("scatter").Add("upstream", primaryKey).Add("enabled", request.Recipe.Scatter ? "yes" : "no")
            .Add("operator", OperatorText(_operators.PhotonTransport)).Hash();
        Sinogram scattered = request.Recipe.Scatter
            ? run.Stage(2, _operators.PhotonTransport, scatterKey, p =>
                _operators.PhotonTransport.AddScatter(primary, run.ProjectionRequest(run.Phantom, run.SlicesZMm), p, cancellationToken))
            : run.Skip(2, scatterKey, primary);

        // detector response (placeholder)
        string detectorKey = new StageKey("detector").Add("upstream", scatterKey).Add("operator", OperatorText(_operators.DetectorResponse)).Hash();
        Sinogram detected = run.Stage(3, _operators.DetectorResponse, detectorKey, _ => _operators.DetectorResponse.Apply(scattered, cancellationToken));

        // noise (mAs, seed and fluence only matter when noise is on: with it off an mAs-only change reuses the reconstruction)
        var noiseKeyParts = new StageKey("noise").Add("upstream", detectorKey).Add("enabled", request.Recipe.QuantumNoise ? "yes" : "no");
        if (request.Recipe.QuantumNoise)
            noiseKeyParts.Add("mAs", request.MAs).Add("seed", (long)request.Seed).Add("photonsPerMas", PlaceholderPhotonsPerMasPerChannel)
                .Add("operator", OperatorText(_operators.Noise));
        string noiseKey = noiseKeyParts.Hash();
        Sinogram noisy = request.Recipe.QuantumNoise
            ? run.Stage(4, _operators.Noise, noiseKey, _ => _operators.Noise.Apply(detected, new NoiseRequest(run.UnattenuatedPhotons(), request.Seed), cancellationToken))
            : run.Skip(4, noiseKey, detected);

        // reconstruct
        string calibrationKey = CalibrationKey(run);
        string reconKey = new StageKey("reconstruct").Add("upstream", noiseKey).Add("calibration", calibrationKey).Add("kernel", KernelText(request.Kernel))
            .Add("matrix", request.Recipe.Matrix).Add("fovMm", request.FieldOfViewMm).Add("bhc", request.Recipe.WaterBeamHardeningCorrection ? "water" : "none")
            .Add("unit", UnitHash(request.Unit)).Add("operator", OperatorText(_operators.Backprojector)).Hash();
        HuCalibration? calibration = null;
        CtImageVolume volume = run.Stage(5, _operators.Backprojector, reconKey, p =>
        {
            calibration = Calibration(run, calibrationKey, new ScaledProgress(p, 0.0, 0.5));
            return Reconstruct(run, noisy, calibration, new ScaledProgress(p, 0.5, 0.5));
        });
        calibration ??= Calibration(run, calibrationKey, null);
        return new CtAcquisitionResult(volume, run.Fingerprint(), calibration) { NoiseFreeProjections = detected };
    }

    /// <summary>True when every region of <paramref name="phantom"/> is an analytic solid the projector can trace (all v1 solid types).</summary>
    public static bool IsAllAnalytic(PhantomDefinition phantom)
    {
        ArgumentNullException.ThrowIfNull(phantom);
        static bool Analytic(SolidSpec s) => s switch
        {
            BoxSpec or CylinderSpec or EllipsoidSpec or SphereSpec => true,
            UnionSpec u => Analytic(u.Left) && Analytic(u.Right),
            IntersectionSpec i => Analytic(i.Left) && Analytic(i.Right),
            DifferenceSpec d => Analytic(d.Left) && Analytic(d.Right),
            _ => false,
        };
        return phantom.AllRegions.All(r => Analytic(r.Solid));
    }

    private CtImageVolume Reconstruct(RunContext run, Sinogram noisy, HuCalibration calibration, IProgress<double> progress)
    {
        CtAcquisitionRequest request = run.Request;
        Sinogram corrected = request.Recipe.WaterBeamHardeningCorrection ? run.Bhc().Apply(noisy, run.CancellationToken) : noisy;
        ReconstructionGrid grid = ReconstructionGrid.ForFieldOfView(request.Recipe.Matrix, request.FieldOfViewMm);
        float[] values = Fbp.ReconstructMu(corrected, run.Geometry, request.Kernel, grid, _operators.Backprojector, _maxThreads, progress, run.CancellationToken);
        calibration.ApplyInPlace(values);
        return new CtImageVolume
        {
            Columns = grid.Matrix,
            Rows = grid.Matrix,
            PixelSpacingMm = grid.PixelSpacingMm,
            SliceThicknessMm = request.Unit.Ct!.Detector.RowWidthAtIsocentreMm,
            FirstPixelCentreMm = (grid.X(0), grid.Y(0)),
            SliceCentresZMm = run.SlicesZMm.ToArray(),
            Hu = values,
            Method = "FBP",
            Kernel = request.Kernel.Name,
        };
    }

    /// <summary>The HU-calibration and water-BHC cache keys for <paramref name="request"/> (for tests).</summary>
    internal (string Calibration, string Bhc) CorrectionKeys(CtAcquisitionRequest request)
    {
        var run = new RunContext(request, this, null, CancellationToken.None);
        return (CalibrationKey(run), run.BhcKey());
    }

    private string CalibrationKey(RunContext run)
    {
        CtAcquisitionRequest r = run.Request;
        // The water cylinder's materials and the phantom's world material (the BHC's surrounding medium) as resolved by the request's library.
        IEnumerable<string> materialKeys = PhantomMaterialKeys(CalibrationPhantom).Append(r.Phantom.WorldMaterialKey);
        return new StageKey("hu-calibration").Add("phantom", PhantomHash(CalibrationPhantom)).Add("materials", MaterialsHash(r.Materials, materialKeys))
            .Add("unit", UnitHash(r.Unit)).Add("kv", r.Kv)
            .Add("bowtie", run.BowtieName).Add("views", r.Recipe.Views).Add("detectorSubRays", r.Recipe.DetectorSubRays)
            .Add("focalSubRays", r.Recipe.FocalSpotSubRays).Add("quadrature", r.Recipe.UseSpectralQuadrature ? "gauss-t" : "1keV")
            .Add("bhc", r.Recipe.WaterBeamHardeningCorrection ? "water" : "none").Add("kernel", KernelText(r.Kernel)).Add("matrix", r.Recipe.Matrix)
            .Add("fovMm", CalibrationFieldOfViewMm(r)).Add("projector", OperatorText(_operators.ForwardProjector))
            .Add("backprojector", OperatorText(_operators.Backprojector)).Hash();
    }

    private static double CalibrationFieldOfViewMm(CtAcquisitionRequest r) => Math.Max(r.FieldOfViewMm, 2.0 * HuCalibration.AirRoiOuterMm + 10.0);

    /// <summary>The cached calibration, or a noise-free run of the water cylinder through primary → BHC → FBP (same recipe and kernel).</summary>
    private HuCalibration Calibration(RunContext run, string key, IProgress<double>? progress)
    {
        if (_cache.TryGet(key, out object? hit) && hit is HuCalibration cached) return cached;
        CtAcquisitionRequest r = run.Request;
        CompiledPhantom water = CompiledPhantom.Compile(CalibrationPhantom, PhantomPlacement.Default);
        IProgress<double>? first = progress is null ? null : new ScaledProgress(progress, 0.0, 0.8);
        Sinogram sino = _operators.ForwardProjector.Project(run.ProjectionRequest(water, [0.0]), first, run.CancellationToken);
        if (r.Recipe.WaterBeamHardeningCorrection) sino = run.Bhc().Apply(sino, run.CancellationToken);
        ReconstructionGrid grid = ReconstructionGrid.ForFieldOfView(r.Recipe.Matrix, CalibrationFieldOfViewMm(r));
        IProgress<double>? second = progress is null ? null : new ScaledProgress(progress, 0.8, 0.2);
        float[] mu = Fbp.ReconstructMu(sino, run.Geometry, r.Kernel, grid, _operators.Backprojector, _maxThreads, second, run.CancellationToken);
        HuCalibration calibration = HuCalibration.Measure(mu, grid);
        _cache.Set(key, calibration);
        return calibration;
    }

    private static string OperatorText(IComputeOperator op) => $"{op.Name}@{op.Version}/{op.Backend}";

    private static string KernelText(FbpKernel k) => FormattableString.Invariant($"{k.Name}:{k.Window}:{k.HalfAmplitudeLpPerCm:R}:{k.Shape:R}");

    private static string PlacementText(PhantomPlacement p) =>
        FormattableString.Invariant($"{p.OffsetXMm:R},{p.OffsetYMm:R},{p.OffsetZMm:R},{p.RotationZDeg:R},{p.Orientation}");

    private static string PhantomHash(PhantomDefinition p) => $"{p.KeyAtVersion}:{StageKey.Sha256(PhantomJson.Write(p))}";

    private static string UnitHash(SimulatedUnitDefinition u) => $"{u.KeyAtVersion}:{StageKey.Sha256(SimulatedUnitJson.Write(u))}";

    private static PhantomDefinition CalibrationPhantom => BuiltInDefinitions.Phantoms.Get(CalibrationPhantomKeyAtVersion);

    /// <summary>Every material key <paramref name="phantom"/> uses, its world included.</summary>
    private static IEnumerable<string> PhantomMaterialKeys(PhantomDefinition phantom) =>
        phantom.AllRegions.Select(x => x.MaterialKey).Append(phantom.WorldMaterialKey);

    /// <summary>Hash of the materials <paramref name="keys"/> as <paramref name="library"/> resolves them: key, density and composition.</summary>
    private static string MaterialsHash(PhantomMaterialLibrary library, IEnumerable<string> keys)
    {
        var key = new StageKey("materials");
        foreach (string k in keys.Distinct().Order(StringComparer.Ordinal))
        {
            PhantomMaterial m = library.Resolve(k);
            key.Add(k, m.DensityGPerCm3.Value).Add(k + ".composition",
                string.Join(",", m.MassFractions.OrderBy(p => p.Key).Select(p => FormattableString.Invariant($"{p.Key}:{p.Value:R}"))));
        }
        return key.Hash();
    }
}
