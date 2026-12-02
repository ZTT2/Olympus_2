using System.Text.Json;
using System.Text.Json.Serialization;

namespace Olympus.Simulation.Materials.Tissues;

/// <summary>One photon (or annihilation) emission of a radionuclide used for imaging.</summary>
public sealed record TracerEmission(double KeV, double YieldPerDecay, string Type, string? Source = null, string? Where = null);

/// <summary>What a tracer region stands for in its biokinetic model.</summary>
public enum TracerRegionRole
{
    /// <summary>A named organ or tissue.</summary>
    Organ,

    /// <summary>The rest of the body after the named organs.</summary>
    Remainder,

    /// <summary>The whole body (ICRP models that give organs as parts of a total-body compartment); the remainder is the difference.</summary>
    WholeBody,

    /// <summary>
    /// A compartment activity passes through on its way out (kidneys for urinary excretion, stomach and gut contents in the ICRP 53
    /// GI model): its fraction is the share that passes, not a share held at one time.
    /// </summary>
    Transit,

    /// <summary>Excreted activity (urinary bladder contents, gut contents); it leaves the tissues, so it does not count in the uptake sum.</summary>
    Excretion,
}

/// <summary>One exponential term of a region's retention: fraction <c>A</c> clearing with biological half-time <c>THalfH</c> (none when infinite).</summary>
public sealed record RetentionTerm(double A, double? THalfH, bool Infinite = false);

/// <summary>
/// A source region of a tracer's biokinetic model (ICRP 53/106/128 style): the tissue classes it covers, the fraction of the
/// administered activity it takes up, the uptake half-time and the retention terms.
/// </summary>
public sealed record TracerRegion(
    string Region,
    IReadOnlyList<string> TissueKeys,
    TissueValue Fraction,
    double? UptakeHalfTimeH,
    IReadOnlyList<RetentionTerm> Retention,
    TissueValue? CumulatedActivityH = null,
    string? Note = null,
    TracerRegionRole Role = TracerRegionRole.Organ)
{
    /// <summary>
    /// The region's activity as a fraction of the administered activity at <paramref name="hours"/> after injection, including
    /// physical decay (half-life <paramref name="physicalHalfLifeH"/>): F · (1 − e^(−λu·t)) · Σ aᵢ e^(−λᵢ·t) · e^(−λp·t).
    /// Instant uptake when no uptake half-time is given.
    /// </summary>
    public double ActivityFraction(double hours, double physicalHalfLifeH)
    {
        if (hours < 0) throw new ArgumentOutOfRangeException(nameof(hours), hours, "Time after injection must not be negative.");
        double uptake = UptakeHalfTimeH is { } tu and > 0 ? 1.0 - Math.Exp(-Math.Log(2) * hours / tu) : 1.0;
        double retained = Retention.Count == 0 ? 1.0
            : Retention.Sum(r => r.Infinite || r.THalfH is null ? r.A : r.A * Math.Exp(-Math.Log(2) * hours / r.THalfH.Value));
        double decay = Math.Exp(-Math.Log(2) * hours / physicalHalfLifeH);
        return Fraction.Value * uptake * retained * decay;
    }
}

/// <summary>
/// A radiopharmaceutical for simulated nuclear-medicine and PET imaging: its nuclide and emissions, typical activity and uptake
/// time, the biokinetic source regions mapped to tissue classes, and normal-organ SUVs for static PET.
/// </summary>
public sealed record Tracer(
    string Key,
    string DisplayName,
    string Nuclide,
    TissueValue HalfLifeMin,
    IReadOnlyList<TracerEmission> Emissions,
    TissueValue? PositronYield,
    TissueValue? TypicalActivityMBq,
    TissueValue? UptakeTimeMin,
    string Model,
    IReadOnlyList<TracerRegion> Regions,
    IReadOnlyDictionary<string, TissueValue>? NormalSuv = null,
    string? Excretion = null,
    string? Note = null)
{
    /// <summary>Physical half-life in hours.</summary>
    public double HalfLifeH => HalfLifeMin.Value / 60.0;
}

/// <summary>
/// The tracer library: the embedded <c>Resources/tissues/tracer-library.json</c> (<c>tracer-library@version</c>), every value cited
/// against its own bibliography.
/// </summary>
public sealed class TracerLibrary
{
    /// <summary>Logical name of the embedded library.</summary>
    public const string ResourceName = "Olympus.Simulation.Resources.tissues.tracer-library.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private static readonly Lazy<TracerLibrary> Shared = new(() => Read(BuiltInResource()), LazyThreadSafetyMode.ExecutionAndPublication);

    private readonly Dictionary<string, Tracer> _byKey;
    private readonly Dictionary<string, TissueSource> _sources;

    private TracerLibrary(TracerLibraryFile file)
    {
        Key = file.Key;
        Version = file.Version;
        Tracers = file.Tracers;
        Sources = file.Sources;
        _byKey = new Dictionary<string, Tracer>(StringComparer.Ordinal);
        foreach (Tracer t in file.Tracers)
            if (!_byKey.TryAdd(t.Key, t)) throw new InvalidDataException($"The tracer '{t.Key}' is defined twice.");
        _sources = new Dictionary<string, TissueSource>(StringComparer.Ordinal);
        foreach (TissueSource s in file.Sources)
            if (!_sources.TryAdd(s.Key, s)) throw new InvalidDataException($"The tracer source '{s.Key}' is listed twice.");
    }

    /// <summary>The built-in library.</summary>
    public static TracerLibrary BuiltIn => Shared.Value;

    /// <summary>"tracer-library".</summary>
    public string Key { get; }

    /// <summary>Library version.</summary>
    public int Version { get; }

    /// <summary>Every tracer in file order.</summary>
    public IReadOnlyList<Tracer> Tracers { get; }

    /// <summary>The bibliography.</summary>
    public IReadOnlyList<TissueSource> Sources { get; }

    /// <summary>The tracer with <paramref name="key"/>; throws <see cref="KeyNotFoundException"/> naming it when unknown.</summary>
    public Tracer Get(string key) =>
        _byKey.TryGetValue(key, out Tracer? t) ? t
            : throw new KeyNotFoundException($"Unknown tracer '{key}'. Known: {string.Join(", ", _byKey.Keys.Order(StringComparer.Ordinal))}.");

    /// <summary>Reads a library from its JSON.</summary>
    /// <exception cref="InvalidDataException">The JSON is not a tracer library.</exception>
    public static TracerLibrary Read(string json)
    {
        try
        {
            return new TracerLibrary(JsonSerializer.Deserialize<TracerLibraryFile>(json, JsonOptions)
                                     ?? throw new InvalidDataException("The tracer library is empty."));
        }
        catch (JsonException e)
        {
            throw new InvalidDataException("The tracer library can't be read: " + e.Message, e);
        }
    }

    /// <summary>
    /// Every problem found: an unresolvable source, a region naming a tissue class <paramref name="tissues"/> does not know (other
    /// than "remainder"), uptake fractions summing above 1. Empty when sound.
    /// </summary>
    public IReadOnlyList<string> Problems(TissueLibrary tissues)
    {
        ArgumentNullException.ThrowIfNull(tissues);
        var problems = new List<string>();
        foreach (Tracer t in Tracers)
        {
            foreach (var (name, v) in Values(t))
                if (!_sources.ContainsKey(v.Source)) problems.Add($"{t.Key}.{name}: source '{v.Source}' is not in the bibliography.");
            foreach (TracerRegion r in t.Regions)
                foreach (string k in r.TissueKeys)
                    if (k != "remainder" && !tissues.Contains(k)) problems.Add($"{t.Key}.{r.Region}: unknown tissue class '{k}'.");
            // A snapshot model (organs plus a remainder, no transit compartments) shares out the administered activity once, so its organ
            // and remainder fractions add up to at most 1. Sequential ICRP 53 models pass activity on and are checked region by region.
            bool snapshot = t.Regions.Any(r => r.Role == TracerRegionRole.Remainder) && t.Regions.All(r => r.Role != TracerRegionRole.Transit);
            double sum = t.Regions.Where(r => r.Role is TracerRegionRole.Organ or TracerRegionRole.Remainder).Sum(r => r.Fraction.Value);
            if (snapshot && sum > 1.0 + 0.02) problems.Add($"{t.Key}: organ and remainder uptake fractions sum to {sum:0.###} (> 1).");
            foreach (TracerRegion r in t.Regions)
                if (!(r.Fraction.Value is >= 0.0 and <= 1.0 + 1e-9)) problems.Add($"{t.Key}.{r.Region}: fraction {r.Fraction.Value} is outside 0-1.");
        }
        return problems;
    }

    private static IEnumerable<(string Name, TissueValue Value)> Values(Tracer t)
    {
        yield return ("halfLifeMin", t.HalfLifeMin);
        if (t.PositronYield is { } py) yield return ("positronYield", py);
        if (t.TypicalActivityMBq is { } a) yield return ("typicalActivityMBq", a);
        if (t.UptakeTimeMin is { } u) yield return ("uptakeTimeMin", u);
        foreach (TracerRegion r in t.Regions)
        {
            yield return ($"{r.Region}.fraction", r.Fraction);
            if (r.CumulatedActivityH is { } c) yield return ($"{r.Region}.cumulatedActivityH", c);
        }
        foreach (var (k, v) in t.NormalSuv ?? new Dictionary<string, TissueValue>()) yield return ($"suv.{k}", v);
    }

    private static string BuiltInResource()
    {
        using Stream s = typeof(TracerLibrary).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new FileNotFoundException($"Embedded resource '{ResourceName}' is missing.");
        using var reader = new StreamReader(s);
        return reader.ReadToEnd();
    }

    private sealed record TracerLibraryFile(string Key, int Version, IReadOnlyList<TissueSource> Sources, IReadOnlyList<Tracer> Tracers);
}
