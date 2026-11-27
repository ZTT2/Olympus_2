using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Olympus.Simulation.Phantoms;

namespace Olympus.Simulation.Pipeline;

/// <summary>What ran in one pipeline stage: the operator, its back end and API, the cache key and whether it was a cache hit or skipped.</summary>
/// <param name="Stage">Stage name.</param>
/// <param name="Backend">Back end ("Cpu", "Gpu"; "none" for a skipped stage).</param>
/// <param name="Api">API the operator used.</param>
/// <param name="Operator">Operator name.</param>
/// <param name="OperatorVersion">Operator version.</param>
/// <param name="IsPlaceholder">True when the operator is a placeholder (replaced in a later phase).</param>
/// <param name="CacheKey">SHA-256 of the stage's inputs.</param>
/// <param name="CacheHit">True when the result came from the stage cache.</param>
/// <param name="Skipped">True when the stage did not apply (e.g. rasterising an all-analytic phantom).</param>
public sealed record StageFingerprint(string Stage, string Backend, string Api, string Operator, string OperatorVersion, bool IsPlaceholder,
    string CacheKey, bool CacheHit, bool Skipped);

/// <summary>One rotation of the scatter stage: centre (mm), its slices (mm), sparse views, and per view the smoothing σ actually used (coarse bins), the histories run and the noise proxy at stop (HU).</summary>
public sealed record RotationScatterFingerprint(double CentreZMm, IReadOnlyList<double> SlicesZMm, int SparseViews, IReadOnlyList<double> SigmaBinsPerView,
    IReadOnlyList<long> HistoriesPerView, IReadOnlyList<double> ProxyHuPerView);

/// <summary>What the scatter stage and the scatter correction did: model, correction, grid, kernel table and each rotation's Monte Carlo statistics.</summary>
public sealed record ScatterFingerprint
{
    /// <summary>Scatter model.</summary>
    public required Compute.ScatterModel Model { get; init; }

    /// <summary>True when the kernel scatter correction was applied.</summary>
    public required bool Correction { get; init; }

    /// <summary>The anti-scatter grid ("none" without one).</summary>
    public required string Grid { get; init; }

    /// <summary>SHA-256 of the kernel tables' keys (sorted, joined), when tables were used (one per object length of the rotations).</summary>
    public string? KernelTableKeySha256 { get; init; }

    /// <summary>The mean fitted amplitude factor of the kernel tables used, when tables were used.</summary>
    public double? KernelAmplitudeFactor { get; init; }

    /// <summary>Rotations of the scatter stage (empty when it was off).</summary>
    public required IReadOnlyList<RotationScatterFingerprint> Rotations { get; init; }
}

/// <summary>
/// The reconstruction kernel of a run (plan §1 "fingerprint", steps 5.7c2 and 5.7e): name and family, and for a Siemens-style kernel its
/// calibration to the unit (key, table and calibrator versions, cut-off c, peak gain, reached ρ50 and ρ10, limited state). Frequencies in
/// lp/cm at the isocentre; a value that does not apply (or never reaches its level) is null.
/// </summary>
public sealed record ReconKernelFingerprint
{
    /// <summary><see cref="Family"/> of the generic kernels (Standard, Bone, Hann, SheppLogan, RamLak).</summary>
    public const string GenericFamily = "generic";

    /// <summary><see cref="Family"/> of the Siemens-style kernels.</summary>
    public const string SiemensStyleFamily = "siemens-style";

    /// <summary>The stored kernel name, e.g. "Standard" or "Br40f-style".</summary>
    public required string Name { get; init; }

    /// <summary><see cref="GenericFamily"/> or <see cref="SiemensStyleFamily"/>.</summary>
    public required string Family { get; init; }

    /// <summary>The kernel's stage-key text.</summary>
    public required string KeyText { get; init; }

    /// <summary>Siemens-style: the calibration's stage-cache key.</summary>
    public string? CalibrationKey { get; init; }

    /// <summary>Siemens-style: the kernel table, e.g. "siemens-style@1".</summary>
    public string? TableVersion { get; init; }

    /// <summary>Siemens-style: the calibrator's version.</summary>
    public string? CalibratorVersion { get; init; }

    /// <summary>Siemens-style: Siemens' table ρ50 for the index.</summary>
    public double? NominalRho50LpPerCm { get; init; }

    /// <summary>Siemens-style: the kernel's target ρ50 (η × table).</summary>
    public double? TargetRho50LpPerCm { get; init; }

    /// <summary>Siemens-style: the target's Butterworth cut-off c after calibration (ρ50-scale for the quantitative shape).</summary>
    public double? CutoffLpPerCm { get; init; }

    /// <summary>Siemens-style: the frequency scale k of the target after calibration.</summary>
    public double? FrequencyScale { get; init; }

    /// <summary>Siemens-style: the filter's peak gain over the ramp.</summary>
    public double? PeakGain { get; init; }

    /// <summary>Siemens-style: the stop frequency f_s of the division by the unit's blur.</summary>
    public double? StopLpPerCm { get; init; }

    /// <summary>The analytic reached ρ50 (kernel window × the unit's modelled blur).</summary>
    public double? ReachedRho50LpPerCm { get => _reached50; init => _reached50 = Finite(value); }

    /// <summary>The analytic reached ρ10.</summary>
    public double? ReachedRho10LpPerCm { get => _reached10; init => _reached10 = Finite(value); }

    /// <summary>Siemens-style: ρ50 measured on the calibration's noise-free wire image.</summary>
    public double? WireRho50LpPerCm { get => _wire50; init => _wire50 = Finite(value); }

    /// <summary>Siemens-style: ρ10 measured on the calibration's noise-free wire image.</summary>
    public double? WireRho10LpPerCm { get => _wire10; init => _wire10 = Finite(value); }

    /// <summary>True when the unit cannot make the kernel's target and it runs at a lower one.</summary>
    public bool Limited { get; init; }

    /// <summary>For a limited kernel, the ASCII note written to DICOM Image Comments, e.g. "Br69 limited to MTF50 7.5 of 8.7 lp/cm".</summary>
    public string? ImageComments { get; init; }

    private readonly double? _reached50, _reached10, _wire50, _wire10;

    private static double? Finite(double? v) => v is { } x && double.IsFinite(x) ? x : null;
}

/// <summary>
/// The Siemens-style iterative reconstruction of a run (plan step 5.9g): method and profile, strength, the I-kernel's cache key, the loop
/// counts, β_s and κ, the pixel size, the strength table and how it applied to the unit, and what the strength's noise ratio is against.
/// </summary>
public sealed record IterativeFingerprint
{
    /// <summary>The method family, <see cref="Physics.Ct.SiemensStyleIrNames.MethodFamily"/>.</summary>
    public required string Method { get; init; }

    /// <summary>The profile's display name, "SAFIRE-style" or "ADMIRE-style".</summary>
    public required string Profile { get; init; }

    /// <summary>Strength 1–5.</summary>
    public required int Strength { get; init; }

    /// <summary>The I-kernel's cache key (the engine window's key, pixel size, bin spacing and Nr).</summary>
    public required string IKernelKey { get; init; }

    /// <summary>Raw-data loops Nr.</summary>
    public required int RawLoops { get; init; }

    /// <summary>Image loops Ni in total.</summary>
    public required int ImageLoops { get; init; }

    /// <summary>Prior weight β_s.</summary>
    public required double PriorWeight { get; init; }

    /// <summary>κ in use.</summary>
    public required double Kappa { get; init; }

    /// <summary>Pixel size of the reconstruction, mm.</summary>
    public required double PixelMm { get; init; }

    /// <summary>The strength table, key@version (e.g. "ir-strength@1").</summary>
    public required string StrengthTable { get; init; }

    /// <summary>True when the table was calibrated on this unit's blur; false when the one-point water check scaled κ (<see cref="KappaScale"/>).</summary>
    public required bool TableCalibratedForUnit { get; init; }

    /// <summary>The water check's κ scale (1 on a calibrated unit).</summary>
    public double KappaScale { get; init; } = 1.0;

    /// <summary>ADMIRE-style: sub-slices averaged into each slice (1 for SAFIRE-style).</summary>
    public int SubSlicesPerSlice { get; init; } = 1;

    /// <summary>What the strength's noise ratio is against, e.g. "FBP with Br48 limited to 0.7 mm pixels (MTF50 4.6 lp/cm)".</summary>
    public required string NoiseRatioBasis { get; init; }

    /// <summary>The note when the engine ran the kernel limited to the pixel Nyquist frequency; null otherwise.</summary>
    public string? LimitedNote { get; init; }

    /// <summary>The series description, e.g. "Br40 S3 SAFIRE-style" (<see cref="Physics.Ct.SiemensStyleIrNames.SeriesSuffix"/>).</summary>
    public required string SeriesDescription { get; init; }

    /// <summary>True when the recipe ran SAFIRE-style's 2D path for either profile (Preview: "IR preview (2D)").</summary>
    public bool Preview2D { get; init; }

    /// <summary>
    /// When the water check set the strength on the unit the table was made on (a pixel outside the table, a documented kernel-and-pixel
    /// deviation or an ADMIRE-style slice thickness other than 5 mm), the note saying so, e.g. "Strength set by a water check for this kernel
    /// and pixel size" (for Details; <see cref="Physics.Ct.IrStrengthCalibration.CheckNote"/>); null otherwise.
    /// </summary>
    public string? StrengthNote { get; init; }
}

/// <summary>
/// The fingerprint of one simulated acquisition, built as the stages run: every input that determines the result plus the platform
/// it ran on, serialised as JSON (<see cref="ToJson"/>).
/// </summary>
public sealed record SimulationFingerprint
{
    /// <summary>Recipe name.</summary>
    public required string Recipe { get; init; }

    /// <summary>The full recipe settings.</summary>
    public required SimulationRecipe RecipeSettings { get; init; }

    /// <summary>Seed of the random streams.</summary>
    public required ulong Seed { get; init; }

    /// <summary>Phantom key@version.</summary>
    public required string Phantom { get; init; }

    /// <summary>Phantom placement.</summary>
    public required PhantomPlacement Placement { get; init; }

    /// <summary>Simulated unit key@version.</summary>
    public required string Unit { get; init; }

    /// <summary>Bowtie name.</summary>
    public required string Bowtie { get; init; }

    /// <summary>Tube voltage, kV.</summary>
    public required double Kv { get; init; }

    /// <summary>mAs per rotation.</summary>
    public required double MAs { get; init; }

    /// <summary>Reconstruction kernel name.</summary>
    public required string Kernel { get; init; }

    /// <summary>Reconstructed slice z, mm.</summary>
    public required IReadOnlyList<double> SlicesZMm { get; init; }

    /// <summary>Stages in run order.</summary>
    public required IReadOnlyList<StageFingerprint> Stages { get; init; }

    /// <summary>The scatter stage and correction (null for fingerprints made outside the pipeline).</summary>
    public ScatterFingerprint? Scatter { get; init; }

    /// <summary>The reconstruction kernel and, for a Siemens-style kernel, its calibration (null for OS-SART and outside the pipeline).</summary>
    public ReconKernelFingerprint? ReconKernel { get; init; }

    /// <summary>The Siemens-style iterative reconstruction (null for FBP, OS-SART and outside the pipeline).</summary>
    public IterativeFingerprint? Iterative { get; init; }

    /// <summary>System.Numerics.Vector&lt;float&gt;.Count on this machine (SIMD width).</summary>
    public int VectorFloatCount { get; init; } = Vector<float>.Count;

    /// <summary>Operating system description.</summary>
    public string Os { get; init; } = RuntimeInformation.OSDescription;

    /// <summary>Process architecture.</summary>
    public string Architecture { get; init; } = RuntimeInformation.ProcessArchitecture.ToString();

    /// <summary>.NET runtime version.</summary>
    public string Runtime { get; init; } = RuntimeInformation.FrameworkDescription;

    /// <summary>
    /// The hand-bumped physics version the stages ran under (<see cref="PhysicsDataVersion.PhysicsVersion"/>), so a later copy can tell that
    /// its stage cache no longer holds this acquisition's results. Fingerprints written before it was recorded have none.
    /// </summary>
    public string PhysicsVersion { get; init; } = PhysicsDataVersion.PhysicsVersion;

    /// <summary>Olympus.Simulation library version.</summary>
    public string LibraryVersion { get; init; } = LibraryVersionString;

    /// <summary>The version of the Olympus.Simulation assembly (informational version when present).</summary>
    public static string LibraryVersionString { get; } =
        typeof(SimulationFingerprint).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? typeof(SimulationFingerprint).Assembly.GetName().Version?.ToString() ?? "unknown";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Indented camel-case JSON.</summary>
    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);
}
