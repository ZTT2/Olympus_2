using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Olympus.Simulation.Materials.Tissues;

/// <summary>
/// The tissue library: the cited properties of every tissue class an anatomical phantom is made of, read from the embedded
/// <c>Resources/tissues/tissue-library.json</c> (<c>tissue-library@version</c>). Built by tools/TissueLibraryGen from the research
/// files beside it; never edit a released version, add the next one.
/// </summary>
public sealed class TissueLibrary
{
    /// <summary>Logical name of the embedded library.</summary>
    public const string ResourceName = "Olympus.Simulation.Resources.tissues.tissue-library.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private static readonly Lazy<TissueLibrary> Shared = new(
        () => Read(BuiltInResource()), LazyThreadSafetyMode.ExecutionAndPublication);

    private readonly Dictionary<string, TissueClass> _byKey;
    private readonly Dictionary<string, TissueSource> _sources;

    private TissueLibrary(TissueLibraryFile file)
    {
        Key = file.Key;
        Version = file.Version;
        Tissues = file.Tissues;
        Sources = file.Sources;
        Bold = file.Bold;
        FatSpectrum = file.FatSpectrum;
        ContrastAgents = file.ContrastAgents;
        _byKey = new Dictionary<string, TissueClass>(StringComparer.Ordinal);
        foreach (TissueClass t in file.Tissues)
            if (!_byKey.TryAdd(t.Key, t)) throw new InvalidDataException($"The tissue class '{t.Key}' is defined twice.");
        _sources = new Dictionary<string, TissueSource>(StringComparer.Ordinal);
        foreach (TissueSource s in file.Sources)
            if (!_sources.TryAdd(s.Key, s)) throw new InvalidDataException($"The tissue source '{s.Key}' is listed twice.");
    }

    /// <summary>The built-in library.</summary>
    public static TissueLibrary BuiltIn => Shared.Value;

    /// <summary>"tissue-library".</summary>
    public string Key { get; }

    /// <summary>Library version; released versions never change.</summary>
    public int Version { get; }

    /// <summary><c>key@version</c>.</summary>
    public string KeyAtVersion => $"{Key}@{Version}";

    /// <summary>Every tissue class in file order.</summary>
    public IReadOnlyList<TissueClass> Tissues { get; }

    /// <summary>The bibliography every value refers to.</summary>
    public IReadOnlyList<TissueSource> Sources { get; }

    /// <summary>Blood-oxygenation (BOLD, fMRI) constants, or null.</summary>
    public BoldConstants? Bold { get; }

    /// <summary>The multi-peak fat spectrum (chemical shift, Dixon), or null.</summary>
    public FatSpectrum? FatSpectrum { get; }

    /// <summary>Iodinated and gadolinium contrast agents, or null.</summary>
    public IReadOnlyList<ContrastAgent>? ContrastAgents { get; }

    /// <summary>The tissue class with <paramref name="key"/>; throws <see cref="KeyNotFoundException"/> naming it when unknown.</summary>
    public TissueClass Get(string key) =>
        _byKey.TryGetValue(key, out TissueClass? t) ? t
            : throw new KeyNotFoundException($"Unknown tissue class '{key}'. Known: {string.Join(", ", _byKey.Keys.Order(StringComparer.Ordinal))}.");

    /// <summary>True when <paramref name="key"/> is a tissue class.</summary>
    public bool Contains(string key) => _byKey.ContainsKey(key);

    /// <summary>The source with <paramref name="key"/>; throws <see cref="KeyNotFoundException"/> when unknown.</summary>
    public TissueSource Source(string key) =>
        _sources.TryGetValue(key, out TissueSource? s) ? s : throw new KeyNotFoundException($"Unknown tissue source '{key}'.");

    /// <summary>Every tissue class as a phantom material (<c>tissue-&lt;key&gt;</c>), for a <see cref="PhantomMaterialLibrary"/>.</summary>
    public IReadOnlyList<PhantomMaterial> AsPhantomMaterials() => Tissues.Select(t => t.ToPhantomMaterial(Version)).ToList();

    /// <summary>The dictionary key of a field strength: 1.5 → "1.5", 3 → "3.0".</summary>
    public static string FieldKey(double fieldTesla) => fieldTesla.ToString("0.0", CultureInfo.InvariantCulture);

    /// <summary>Reads a library from its JSON.</summary>
    /// <exception cref="InvalidDataException">The JSON is not a tissue library.</exception>
    public static TissueLibrary Read(string json)
    {
        try
        {
            TissueLibraryFile file = JsonSerializer.Deserialize<TissueLibraryFile>(json, JsonOptions)
                ?? throw new InvalidDataException("The tissue library is empty.");
            return new TissueLibrary(file);
        }
        catch (JsonException e)
        {
            throw new InvalidDataException("The tissue library can't be read: " + e.Message, e);
        }
    }

    /// <summary>
    /// Every problem found in the library: a value without a resolvable source, a proxy naming an unknown tissue, a composition that
    /// does not sum to 100 %, a non-positive density, an inverted range. Empty when the library is sound.
    /// </summary>
    public IReadOnlyList<string> Problems()
    {
        var problems = new List<string>();
        foreach (TissueClass t in Tissues)
        {
            double sum = t.Composition.MassFractionsPercent.Values.Sum();
            if (Math.Abs(sum - 100.0) > 0.5) problems.Add($"{t.Key}: composition sums to {sum:0.###} %.");
            foreach (string symbol in t.Composition.MassFractionsPercent.Keys)
            {
                try { Elements.AtomicNumber(symbol); }
                catch (KeyNotFoundException) { problems.Add($"{t.Key}: unknown element '{symbol}'."); }
            }
            CheckSource(problems, t.Key, "composition", t.Composition.Source, t.Composition.Basis, t.Composition.ProxyOf);
            if (!(t.DensityGPerCm3.Value > 0)) problems.Add($"{t.Key}: density must be positive.");
            foreach (var (name, v) in Values(t))
            {
                CheckSource(problems, t.Key, name, v.Source, v.Basis, v.ProxyOf);
                if (!double.IsFinite(v.Value)) problems.Add($"{t.Key}.{name}: value is not a number.");
                if (v.Range is { } r && (r.Length != 2 || r[0] > r[1])) problems.Add($"{t.Key}.{name}: range must be [low, high].");
            }
        }
        return problems;
    }

    /// <summary>Every cited value of <paramref name="t"/> with its dotted name (density, mr.1.5.t1Ms, acoustic.speedOfSoundMPerS …).</summary>
    public static IEnumerable<(string Name, TissueValue Value)> Values(TissueClass t)
    {
        ArgumentNullException.ThrowIfNull(t);
        yield return ("densityGPerCm3", t.DensityGPerCm3);
        if (t.Mr is { } mr)
        {
            foreach (var (field, f) in mr.ByFieldTesla)
            {
                if (f.ProtonDensity is { } pd) yield return ($"mr.{field}.protonDensity", pd);
                if (f.T1Ms is { } t1) yield return ($"mr.{field}.t1Ms", t1);
                if (f.T2Ms is { } t2) yield return ($"mr.{field}.t2Ms", t2);
                if (f.T2StarMs is { } t2s) yield return ($"mr.{field}.t2StarMs", t2s);
            }
            if (mr.AdcMm2PerS is { } adc) yield return ("mr.adcMm2PerS", adc);
            if (mr.FatFraction is { } ff) yield return ("mr.fatFraction", ff);
            if (mr.MagneticSusceptibilityPpm is { } chi) yield return ("mr.magneticSusceptibilityPpm", chi);
        }
        if (t.Acoustic is { } a)
        {
            if (a.SpeedOfSoundMPerS is { } c) yield return ("acoustic.speedOfSoundMPerS", c);
            if (a.DensityGPerCm3 is { } d) yield return ("acoustic.densityGPerCm3", d);
            if (a.AttenuationDbPerCmPerMHz is { } al) yield return ("acoustic.attenuationDbPerCmPerMHz", al);
            if (a.FrequencyExponent is { } n) yield return ("acoustic.frequencyExponent", n);
            if (a.NonlinearityBOverA is { } ba) yield return ("acoustic.nonlinearityBOverA", ba);
            if (a.BackscatterRelativeDb is { } bs) yield return ("acoustic.backscatterRelativeDb", bs);
        }
        if (t.Perfusion is { } p)
        {
            if (p.BloodVolumeFraction is { } bv) yield return ("perfusion.bloodVolumeFraction", bv);
            if (p.PerfusionMlPer100gPerMin is { } fl) yield return ("perfusion.perfusionMlPer100gPerMin", fl);
            if (p.ExtravascularExtracellularVolumeFraction is { } ve) yield return ("perfusion.extravascularExtracellularVolumeFraction", ve);
            if (p.KTransPerMin is { } kt) yield return ("perfusion.kTransPerMin", kt);
            if (p.RegionalBloodVolumeMl is { } rb) yield return ("perfusion.regionalBloodVolumeMl", rb);
        }
    }

    private void CheckSource(List<string> problems, string tissue, string name, string source, TissueValueBasis basis, string? proxyOf)
    {
        if (!_sources.ContainsKey(source)) problems.Add($"{tissue}.{name}: source '{source}' is not in the bibliography.");
        if (basis == TissueValueBasis.Proxy && (proxyOf is null || !_byKey.ContainsKey(proxyOf)))
            problems.Add($"{tissue}.{name}: proxy of unknown tissue '{proxyOf}'.");
        if (basis == TissueValueBasis.Generic && string.IsNullOrWhiteSpace(proxyOf))
            problems.Add($"{tissue}.{name}: a generic value must name its class.");
    }

    private static string BuiltInResource()
    {
        using Stream s = typeof(TissueLibrary).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new FileNotFoundException($"Embedded resource '{ResourceName}' is missing.");
        using var reader = new StreamReader(s);
        return reader.ReadToEnd();
    }

    private sealed record TissueLibraryFile(
        string Key,
        int Version,
        IReadOnlyList<TissueSource> Sources,
        IReadOnlyList<TissueClass> Tissues,
        BoldConstants? Bold = null,
        FatSpectrum? FatSpectrum = null,
        IReadOnlyList<ContrastAgent>? ContrastAgents = null);
}
