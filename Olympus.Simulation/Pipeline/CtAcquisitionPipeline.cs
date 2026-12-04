using Olympus.Simulation.Compute;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Pipeline;

/// <summary>
/// Progress of a pipeline run: the current stage, its index among <see cref="CtAcquisitionPipeline.StageNames"/> and 0–1 within it (a slow
/// Siemens-style kernel calibration reports <see cref="CtAcquisitionPipeline.KernelCalibrationStage"/> at the reconstruct stage's index).
/// While SAFIRE-style or ADMIRE-style runs, the reconstruct stage also says which loop of the slice runs: <paramref name="Loop"/> of
/// <paramref name="Loops"/> (raw-data loops + image loops, plan step 8.7 "loop 3 of 10"); both 0 otherwise.
/// </summary>
public sealed record PipelineProgress(string Stage, int StageIndex, int StageCount, double Fraction, int Loop = 0, int Loops = 0);

/// <summary>The result of one simulated acquisition: the HU volume, the fingerprint of the run and the HU calibration used.</summary>
public sealed record CtAcquisitionResult(CtImageVolume Volume, SimulationFingerprint Fingerprint, HuCalibration Calibration)
{
    /// <summary>
    /// The noise-free projections after the detector stage (line integrals, the raw data of a simulated study that a reconstruction
    /// can start from); null when the result was not made by <see cref="CtAcquisitionPipeline.Run"/>. Shared with the stage cache: do not change it.
    /// </summary>
    public Sinogram? NoiseFreeProjections { get; init; }

    /// <summary>
    /// The projections of the stages that leave nothing on disk, for their previews (the Pipeline canvas's nodes), by stage name: primary
    /// always, scatter when the run models it (primary plus scatter) and noise when the run adds it; empty when the result was not made by
    /// <see cref="CtAcquisitionPipeline.Run"/>. Shared with the stage cache: do not change them.
    /// </summary>
    public IReadOnlyDictionary<string, Sinogram> StageProjections { get; init; } = new Dictionary<string, Sinogram>();
}

/// <summary>
/// The CT acquisition pipeline: rasterise → primary → calibrate scatter correction → scatter → detector → noise → reconstruct. The
/// calibration stage loads or generates the unit's scatter kernel tables of every rotation (for the Kernel model and the scatter
/// correction; skipped when neither is on) and stores their keys and amplitudes, so a cached run's fingerprint matches a cold one's.
/// Each stage's result is stored in an
/// <see cref="IStageCache"/> under the SHA-256 of exactly its inputs (<see cref="StageKey"/>; each key includes the upstream key):
/// primary, scatter and detector exclude mAs, noise, kernel and reconstruction settings, so a re-run with only mAs changed reuses the
/// primary projections, and one with only the kernel changed reuses everything up to the reconstruction. Rasterising is skipped for
/// all-analytic phantoms (every v1 built-in), which the analytic projector traces directly. The scatter stage (Monte Carlo, kernel or
/// off, see <see cref="CtAcquisitionPipeline"/>.Scatter) adds the coarse scatter estimate to the primary in intensity, behind the unit's
/// anti-scatter grid; the reconstruct stage subtracts the kernel scatter correction before the log when the recipe asks. The
/// detector's energy weighting (and the grid's primary transmission) is in the projector's
/// spectrum, so the primary key carries the detector; the detector stage adds the photon and quanta tables (no mAs), and the noise
/// stage draws quantum and electronic noise from them for the request's mAs, slice thickness and seed, so the noise-free primary stays
/// cached and noise is regenerated on demand. Cancellation is checked between stages and inside the long ones (per view chunk or image
/// row chunk). The reconstruct stage applies the water beam-hardening correction (when the recipe asks), FBP, the two-pass bone
/// correction (when the recipe asks: its first pass is a coarse image of the whole object, <see cref="BoneSegmentationGrid"/>, whatever
/// the display field, and the display image is reconstructed from the bone-corrected projections) and the per-recipe HU calibration, which is itself
/// cached by its inputs (unit, kV, bowtie, views, sub-rays, spectrum handling, detector, BHC, kernel, grid, and the resolved materials
/// of the water cylinder and the phantom's world; the calibration water has no bone, so the bone correction never applies to it).
/// Every key also carries the <see cref="PhysicsDataVersion"/>.
/// </summary>
public sealed partial class CtAcquisitionPipeline
{
    /// <summary>Stage names in run order.</summary>
    public static readonly IReadOnlyList<string> StageNames =
        ["rasterise", "primary", ScatterCalibrationStage, "scatter", "detector", "noise", "reconstruct"];

    /// <summary>
    /// The stage that loads or generates the unit's scatter kernel tables of every rotation (on-screen "Calibrate scatter correction"):
    /// before the scatter stage, so the Kernel model's tables are made here too and not inside the scatter stage.
    /// </summary>
    public const string ScatterCalibrationStage = "calibrate scatter correction";

    /// <summary>Matrix of the bone correction's first pass, which covers the whole object whatever the display field (see <see cref="BoneSegmentationGrid"/>).</summary>
    public const int BoneSegmentationMatrix = 256;

    /// <summary>The water cylinder used for the HU calibration (centred, slice z = 0).</summary>
    public const string CalibrationPhantomKeyAtVersion = "water-200@1";

    /// <summary>Edge of the coarse transport grid of the scatter stage, mm (plan §2.4: ≥ 2 mm; scatter is low-frequency).</summary>
    public const double ScatterVoxelMm = 2.0;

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
        var rasterKeyParts = new StageKey("rasterise").Add("phantom", PhantomHash(request.Phantom)).Add("placement", PlacementText(request.Placement));
        if (request.VoxelBase is { } voxelBase) rasterKeyParts.Add("voxel", $"{voxelBase.KeyAtVersion}:{voxelBase.ContentHash}"); // D218: scatter too
        string rasterKey = rasterKeyParts.Hash();
        bool analytic = IsAllAnalytic(request.Phantom);
        if (!analytic) throw new NotSupportedException("Non-analytic phantoms need the rasterise stage, which arrives with voxel phantoms.");
        run.Skip(0, rasterKey);

        // primary (no mAs, noise or reconstruction settings)
        IEnumerable<string> primaryMaterials = request.VoxelBase is null ? PhantomMaterialKeys(request.Phantom)
            : PhantomMaterialKeys(request.Phantom).Concat(VoxelProjector.AnchorMaterials);
        var primaryKeyParts = new StageKey("primary").Add("upstream", rasterKey).Add("materials", MaterialsHash(request.Materials, primaryMaterials))
            .Add("unit", UnitHash(request.Unit)).Add("kv", request.Kv).Add("bowtie", run.BowtieName).Add("views", request.Recipe.Views)
            .Add("detectorSubRays", request.Recipe.DetectorSubRays).Add("focalSubRays", request.Recipe.FocalSpotSubRays)
            .Add("quadrature", request.Recipe.UseSpectralQuadrature ? "gauss-t" : "1keV").Add("basis", request.Recipe.UseBasisLookup ? "water-bone" : "none")
            .Add("detector", run.DetectorText).Add("rowsZMm", run.SlicesZMm)
            .Add("sliceProfile", SliceProfileText(run)).Add("operator", OperatorText(_operators.ForwardProjector));
        if (request.VoxelBase is not null) primaryKeyParts.Add("voxelProjector", VoxelProjector.KeyText); // analytic keys unchanged
        if (request.VoxelBase is not null && request.VoxelAnchorHardeningWaterMm is { } anchorWater)
            primaryKeyParts.Add("voxelAnchorWaterMm", anchorWater); // D208: only when set, so earlier voxel keys are unchanged
        if (request.VoxelBase is not null && request.VoxelIodine is { } iodine)
        {
            if (!iodine.Fits(request.VoxelBase)) throw new ArgumentException("The iodine map does not fit the voxel phantom's grid.", nameof(request));
            primaryKeyParts.Add("voxelIodine", iodine.ContentHash); // D217: only when set, so earlier voxel keys are unchanged
        }
        string primaryKey = primaryKeyParts.Hash();
        // calibrate scatter correction: the kernel tables of every rotation (Kernel model or the correction), loaded or generated here
        string calibrationStageKey = new StageKey(ScatterCalibrationStage).Add("kernels", NeedsKernelTables(run) ? run.KernelKeysText() : "none")
            .Add("operator", OperatorText(_operators.PhotonTransport)).Hash();
        void CalibrateScatterStage()
        {
            if (NeedsKernelTables(run)) run.KernelCalibration = run.Stage(2, _operators.PhotonTransport, calibrationStageKey, p => CalibrateScatter(run, p));
            else run.Skip(2, calibrationStageKey);
        }
        string scatterKey = ScatterKey(run, primaryKey);

        // D222: a scatter transported on the GPU does not need the primary, so it runs beside the primary projection (the calibration
        // stage first, as the transport may read its tables); the scatter stage then only adds it to the primary. Every value is unchanged.
        ScatterAhead? ahead = null;
        if (ScatterRunsAhead(run, scatterKey))
        {
            CalibrateScatterStage();
            ahead = ScatterAhead.Start(this, run);
        }
        Sinogram primary;
        ScatterStageResult? scatter = null;
        try
        {
            primary = run.Stage(1, _operators.ForwardProjector, primaryKey, p => ProjectPrimary(run, p));
            if (ahead is null) CalibrateScatterStage();

            // scatter (no mAs, noise, kernel or reconstruction settings): added to the primary in intensity
            if (request.Recipe.Scatter == ScatterModel.Off) run.Skip(3, scatterKey);
            else scatter = run.Stage(3, _operators.PhotonTransport, scatterKey, p => ahead is null ? ComputeScatter(run, primary, p) : ahead.Finish(primary, p));
        }
        finally
        {
            ahead?.Dispose();
        }
        run.Scatter = scatter;
        Sinogram scattered = scatter?.Signal ?? primary;

        // detector response: photon and quanta tables (the beam, gantry, views, detector and grid; no mAs)
        string detectorKey = new StageKey("detector").Add("upstream", scatterKey).Add("detector", run.DetectorText)
            .Add("operator", OperatorText(_operators.DetectorResponse)).Hash();
        DetectedSinogram detected = run.Stage(4, _operators.DetectorResponse, detectorKey, _ =>
            _operators.DetectorResponse.Apply(scattered, new DetectorRequest(run.Beam, run.Geometry, request.Detector, run.Grid), cancellationToken));

        // noise (mAs, slice thickness, seed and electronic noise only matter when noise is on: with it off an mAs-only change reuses
        // an FBP or OS-SART reconstruction; the iterative methods' noise map keys them in the reconstruct key)
        var noiseKeyParts = new StageKey("noise").Add("upstream", detectorKey).Add("enabled", request.Recipe.QuantumNoise ? "yes" : "no");
        var noiseSettings = new NoiseSettings(request.MAs, run.SliceThicknessMm, request.Seed, request.Detector.ElectronicNoiseSigmaCounts);
        if (request.Recipe.QuantumNoise)
            noiseKeyParts.Add("mAs", request.MAs).Add("seed", (long)request.Seed).Add("sliceMm", run.SliceThicknessMm)
                .Add("electronicCounts", noiseSettings.ElectronicNoiseSigmaCounts).Add("rotation", noiseSettings.Rotation)
                .Add("operator", OperatorText(_operators.Noise));
        string noiseKey = noiseKeyParts.Hash();
        Sinogram noisy = request.Recipe.QuantumNoise
            ? run.Stage(5, _operators.Noise, noiseKey, _ => _operators.Noise.Apply(detected, noiseSettings, cancellationToken))
            : run.Skip(5, noiseKey, detected.Mean);

        // reconstruct (a Siemens-style kernel is calibrated to the unit first: cached, or a "calibrate kernel" stage when slow; an iterative
        // method then plans its loops and strength, with the one-point water check for a unit its strength table was not calibrated on)
        if (UsesSiemensStyleKernel(run, out _)) KernelWindow(run);
        run.NoiseFreeMean = detected.Mean;
        run.Quanta = detected.Quanta;
        run.NoiseSettings = noiseSettings;
        if (IsIterative(request.Recipe)) run.Iterative = PlanIterative(run);
        string calibrationKey = CalibrationKey(run);
        var reconKeyParts = new StageKey("reconstruct").Add("upstream", noiseKey).Add("calibration", calibrationKey).Add("kernel", ReconKernelKey(run)).Add("method", MethodText(run))
            .Add("matrix", request.Recipe.Matrix).Add("fovMm", request.FieldOfViewMm).Add("bhc", BhcText(request.Recipe)).Add("scatterCorrection", ScatterCorrectionText(run))
            .Add("unit", UnitHash(request.Unit)).Add("operator", OperatorText(ReconstructionOperator(request.Recipe)));
        // A11-01: the iterative methods' noise map uses mAs, the (sub-)slice thickness and the electronic noise (not the seed) even with
        // noise off, when the noise key holds none of them; only then are they keyed here, so every other reconstruct key is unchanged
        if (IsIterative(request.Recipe) && !request.Recipe.QuantumNoise) reconKeyParts.Add("irNoiseMap", IrNoiseMapText(noiseSettings));
        if (Fbp183Text(request.Recipe).Length > 0) reconKeyParts.Add("fbp", Fbp183Text(request.Recipe)); // D185: other keys unchanged
        string reconKey = reconKeyParts.Hash();
        HuCalibration? calibration = null;
        CtImageVolume volume = run.Stage(6, ReconstructionOperator(request.Recipe), reconKey, p =>
        {
            calibration = Calibration(run, calibrationKey, new ScaledProgress(p, 0.0, 0.5));
            return Reconstruct(run, noisy, calibration, new ScaledProgress(p, 0.5, 0.5));
        }, cpuEngine: IsIterative(request.Recipe)); // SAFIRE-style/ADMIRE-style images are made on the CPU (JosephIrOperators)
        // A11-02: a centre-row profile with scatter and noise off keys nothing on the thickness, so a cached volume can carry another run's;
        // a copy only when it differs, so a plain cache hit still returns the cached volume itself
        if (volume.SliceThicknessMm != run.OutputSliceThicknessMm) volume = volume with { SliceThicknessMm = run.OutputSliceThicknessMm };
        calibration ??= Calibration(run, calibrationKey, null);
        var stageProjections = new Dictionary<string, Sinogram>(StringComparer.Ordinal) { ["primary"] = primary };
        if (scatter is not null) stageProjections["scatter"] = scattered;
        if (request.Recipe.QuantumNoise) stageProjections["noise"] = noisy;
        return new CtAcquisitionResult(volume, run.Fingerprint(), calibration) { NoiseFreeProjections = detected.Mean, StageProjections = stageProjections };
    }

    /// <summary>True when every region of <paramref name="phantom"/> is an analytic solid the projector can trace (all v1 solid types plus anatomy meshes).</summary>
    public static bool IsAllAnalytic(PhantomDefinition phantom)
    {
        ArgumentNullException.ThrowIfNull(phantom);
        static bool Analytic(SolidSpec s) => s switch
        {
            BoxSpec or CylinderSpec or EllipsoidSpec or SphereSpec => true,
            MeshSpec => true, // D161: mesh solids give exact ray intervals, so the projector traces them like primitives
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
        Sinogram scatterCorrected = UsesScatterCorrection(run) ? CorrectScatter(run, noisy, run.Scatter!) : noisy;
        Sinogram corrected = request.Recipe.WaterBeamHardeningCorrection ? run.Bhc().Apply(scatterCorrected, run.CancellationToken) : scatterCorrected;
        ReconstructionGrid grid = ReconstructionGrid.ForFieldOfView(request.Recipe.Matrix, request.FieldOfViewMm);
        Sinogram final = corrected;
        IProgress<double> last = progress;
        if (UsesBoneBhc(request.Recipe))
        {
            // the first pass covers the whole object on a coarse grid, so bone outside the display field is corrected too and the
            // correction does not depend on the field of view
            ReconstructionGrid segmentation = BoneSegmentationGrid(run);
            float[] firstPass = ReconstructMu(run, corrected, segmentation, new ScaledProgress(progress, 0.0, 0.3));
            run.BoneLengths = run.BoneBhc().BoneLengths(firstPass, segmentation, run.Geometry, corrected.RowZMm, calibration, run.CancellationToken);
            if (run.BoneLengths is { } boneMm) final = run.BoneBhc().Apply(corrected, boneMm, run.CancellationToken);
            last = new ScaledProgress(progress, 0.3, 0.7);
        }
        float[] values = IsIterative(request.Recipe) ? ReconstructIterative(run, final, grid, last) : ReconstructMu(run, final, grid, last);
        progress.Report(1.0);
        calibration.ApplyInPlace(values);
        return new CtImageVolume
        {
            Columns = grid.Matrix,
            Rows = grid.Matrix,
            PixelSpacingMm = grid.PixelSpacingMm,
            SliceThicknessMm = run.OutputSliceThicknessMm,
            FirstPixelCentreMm = (grid.X(0), grid.Y(0)),
            SliceCentresZMm = run.OutputSlicesZMm.ToArray(),
            Hu = values,
            Method = MethodName(request.Recipe),
            Kernel = VolumeKernelName(run),
        };
    }

    /// <summary>Margin around the object's bounding field of the bone correction's first pass, mm (keeps its edge pixels off the object).</summary>
    private const double BoneSegmentationMarginMm = 10.0;

    /// <summary>
    /// The bone correction's first-pass grid: <see cref="BoneSegmentationMatrix"/>² centred on the isocentre over the object's in-plane
    /// bounding field (twice the farthest corner of its regions' bounding boxes from the axis, plus <see cref="BoneSegmentationMarginMm"/>
    /// each side), at most the scanner's full field. It depends on the phantom and placement only, not on the display field.
    /// </summary>
    private static ReconstructionGrid BoneSegmentationGrid(RunContext run)
    {
        double radius = 0.0;
        foreach (CompiledRegion region in run.Phantom.ByPriority)
        {
            Geometry.Box3 b = region.Bounds;
            if (b.IsEmpty) continue;
            double x = Math.Max(Math.Abs(b.Min.X), Math.Abs(b.Max.X)), y = Math.Max(Math.Abs(b.Min.Y), Math.Abs(b.Max.Y));
            radius = Math.Max(radius, Math.Sqrt(x * x + y * y));
        }
        FanBeamGeometry g = run.Geometry;
        double halfFan = Math.Max(Math.Abs(g.ChannelAngleRad(0)), Math.Abs(g.ChannelAngleRad(g.Channels - 1))) + g.ChannelPitchRad / 2.0;
        double scanField = 2.0 * g.SourceToIsocentreMm * Math.Sin(halfFan);
        double field = radius > 0 ? Math.Min(scanField, 2.0 * (radius + BoneSegmentationMarginMm)) : scanField;
        return ReconstructionGrid.ForFieldOfView(BoneSegmentationMatrix, field);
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
            .Add("basis", r.Recipe.UseBasisLookup ? "water-bone" : "none").Add("detector", run.DetectorText)
            .Add("bhc", r.Recipe.WaterBeamHardeningCorrection ? "water" : "none").Add("kernel", ReconKernelKey(run)).Add("method", CalibrationMethodText(r.Recipe)).Add("matrix", r.Recipe.Matrix)
            .Add("fovMm", CalibrationFieldOfViewMm(r)).Add("projector", OperatorText(_operators.ForwardProjector))
            .Add("backprojector", OperatorText(ReconstructionOperator(r.Recipe))).Hash() // FBP keys unchanged; OS-SART names its own operator
            + Fbp183Text(r.Recipe); // D185: the water cylinder reconstructed as the image is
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
        float[] mu = ReconstructMu(run, sino, grid, second);
        HuCalibration calibration = HuCalibration.Measure(mu, grid);
        _cache.Set(key, calibration);
        return calibration;
    }

    /// <summary>True when the recipe asks for the bone correction (it needs the water one).</summary>
    private static bool UsesBoneBhc(SimulationRecipe r) => r.WaterBeamHardeningCorrection && r.BoneBeamHardeningCorrection;

    private static string BhcText(SimulationRecipe r) => !r.WaterBeamHardeningCorrection ? "none" : UsesBoneBhc(r) ? "water+bone" : "water";

    /// <summary>The reconstruct key's part for an iterative run with noise off: the noise map's mAs, sub-slice thickness and electronic noise.</summary>
    private static string IrNoiseMapText(NoiseSettings s) =>
        FormattableString.Invariant($"mAs={s.MAs:R}:sliceMm={s.SliceThicknessMm:R}:electronicCounts={s.ElectronicNoiseSigmaCounts:R}");

    private static string OperatorText(IComputeOperator op) => $"{op.Name}@{op.Version}/{op.Backend}";

    private static string PlacementText(PhantomPlacement p) =>
        FormattableString.Invariant($"{p.OffsetXMm:R},{p.OffsetYMm:R},{p.OffsetZMm:R},{p.RotationZDeg:R},{p.Orientation}");

    private static string PhantomHash(PhantomDefinition p) => $"{p.KeyAtVersion}:{StageKey.Sha256(PhantomJson.Write(p))}";

    /// <summary>The unit's key at version and the SHA-256 of its JSON: a changed definition under the same key gets a new hash.</summary>
    internal static string UnitHash(SimulatedUnitDefinition u) => $"{u.KeyAtVersion}:{StageKey.Sha256(SimulatedUnitJson.Write(u))}";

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
