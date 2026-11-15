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

    /// <summary>System.Numerics.Vector&lt;float&gt;.Count on this machine (SIMD width).</summary>
    public int VectorFloatCount { get; init; } = Vector<float>.Count;

    /// <summary>Operating system description.</summary>
    public string Os { get; init; } = RuntimeInformation.OSDescription;

    /// <summary>Process architecture.</summary>
    public string Architecture { get; init; } = RuntimeInformation.ProcessArchitecture.ToString();

    /// <summary>.NET runtime version.</summary>
    public string Runtime { get; init; } = RuntimeInformation.FrameworkDescription;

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
