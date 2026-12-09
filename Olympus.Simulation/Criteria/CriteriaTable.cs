using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Olympus.Simulation.Criteria;

/// <summary>The protocol family a criteria limit applies to (the ACR's limits are protocol-specific; the lead's digest A).</summary>
public enum ProtocolFamily
{
    AdultHead,
    AdultAbdomen,
    PediatricHead,
    PediatricAbdomen,
    HighResolutionChest,
    /// <summary>MRI at a field strength below 3 T (the ACR MRI limits differ at 3 T).</summary>
    MrBelowThreeTesla,
    /// <summary>MRI at 3 T.</summary>
    MrThreeTesla,
    /// <summary>A radiography detector in the table bucky (the flat-field analysis fills its row).</summary>
    RadiographyTable,
    /// <summary>A radiography detector in the wall bucky.</summary>
    RadiographyWall,
    /// <summary>Mammography.</summary>
    Mammography,
}

/// <summary>
/// One pass/fail limit of a criteria table: the test it judges, the protocol families it applies to (none listed: every family), the
/// "must" range (<see cref="Min"/>, <see cref="Max"/>), an optional stricter "should" range, and where the numbers come from.
/// </summary>
public sealed record CriteriaLimit
{
    /// <summary>The test key ("water", "ct-number:bone", "uniformity", "cnr", "resolution", "slice-width").</summary>
    public required string Test { get; init; }

    /// <summary>The families the limit applies to; empty for every family.</summary>
    public IReadOnlyList<ProtocolFamily> Families { get; init; } = [];

    /// <summary>The value must be at least this (none when null).</summary>
    public double? Min { get; init; }

    /// <summary>The value must be at most this (none when null).</summary>
    public double? Max { get; init; }

    /// <summary>The value should be at least this (a stricter, preferred limit).</summary>
    public double? ShouldMin { get; init; }

    /// <summary>The value should be at most this (a stricter, preferred limit).</summary>
    public double? ShouldMax { get; init; }

    /// <summary>The source of the numbers (document and page); only the numbers are embedded.</summary>
    public required string Source { get; init; }

    /// <summary>True when the limit applies to <paramref name="family"/>.</summary>
    public bool AppliesTo(ProtocolFamily family) => Families.Count == 0 || Families.Contains(family);
}

/// <summary>How a value fared against a limit.</summary>
public enum CriteriaOutcome
{
    /// <summary>Within the "should" range (or the "must" range when there is no "should").</summary>
    Pass,
    /// <summary>Within the "must" range but outside the "should" range.</summary>
    PassOutsideShould,
    /// <summary>Outside the "must" range.</summary>
    Fail,
    /// <summary>The table has no limit for this test and family.</summary>
    NoLimit,
}

/// <summary>A value judged against a criteria table: the outcome, the limit text ("−7 to 7", "≥ 6") and its source.</summary>
public sealed record CriteriaVerdict(CriteriaOutcome Outcome, string LimitText, string? Source);

/// <summary>
/// A named, versioned table of QA pass/fail limits (plan §2.10; glossary: Criteria table), embedded in the library as JSON
/// (<c>Resources/criteria/*.json</c>): per test and protocol family, each limit with its "must" and "should" values and its source.
/// Only numbers and freshly written labels are embedded, never text from the copyrighted documents.
/// </summary>
public sealed record CriteriaTable
{
    /// <summary>Registry key ("acr-ct-2017").</summary>
    public required string Key { get; init; }

    /// <summary>Version of the table's numbers.</summary>
    public required int Version { get; init; }

    /// <summary>The name the Ground truth tab shows ("ACR CT 2017").</summary>
    public required string Name { get; init; }

    /// <summary>The documents the numbers come from.</summary>
    public required string Source { get; init; }

    /// <summary>The DICOM modality the table judges ("CT" unless the JSON says otherwise).</summary>
    public string Modality { get; init; } = "CT";

    /// <summary>The limits.</summary>
    public required IReadOnlyList<CriteriaLimit> Limits { get; init; }

    /// <summary>"key@version".</summary>
    [JsonIgnore]
    public string KeyAtVersion => FormattableString.Invariant($"{Key}@{Version}");

    /// <summary>The limit for <paramref name="test"/> and <paramref name="family"/>, or null.</summary>
    public CriteriaLimit? LimitFor(string test, ProtocolFamily family) => Limits.FirstOrDefault(l => l.Test == test && l.AppliesTo(family));

    /// <summary>Judges <paramref name="value"/> (in the test's unit) for <paramref name="test"/> and <paramref name="family"/>.</summary>
    public CriteriaVerdict Evaluate(string test, ProtocolFamily family, double value)
    {
        if (LimitFor(test, family) is not { } limit) return new CriteriaVerdict(CriteriaOutcome.NoLimit, string.Empty, null);
        string text = RangeText(limit.Min, limit.Max);
        if (limit.ShouldMin is not null || limit.ShouldMax is not null) text = $"{text} (should {RangeText(limit.ShouldMin, limit.ShouldMax)})";
        if (double.IsNaN(value) || limit.Min is { } min && value < min || limit.Max is { } max && value > max)
            return new CriteriaVerdict(CriteriaOutcome.Fail, text, limit.Source);
        bool outsideShould = limit.ShouldMin is { } smin && value < smin || limit.ShouldMax is { } smax && value > smax;
        return new CriteriaVerdict(outsideShould ? CriteriaOutcome.PassOutsideShould : CriteriaOutcome.Pass, text, limit.Source);
    }

    /// <summary>"−7 to 7", "≥ 6", "≤ 5".</summary>
    public static string RangeText(double? min, double? max) => (min, max) switch
    {
        ({ } lo, { } hi) => $"{Number(lo)} to {Number(hi)}",
        ({ } lo, null) => $"≥ {Number(lo)}",
        (null, { } hi) => $"≤ {Number(hi)}",
        _ => string.Empty,
    };

    private static string Number(double v) => v.ToString("0.##", CultureInfo.CurrentCulture).Replace("-", "−", StringComparison.Ordinal);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>Reads a criteria table from its JSON.</summary>
    /// <exception cref="InvalidDataException">The JSON is not a criteria table.</exception>
    public static CriteriaTable Read(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<CriteriaTable>(json, JsonOptions) ?? throw new InvalidDataException("The criteria table is empty.");
        }
        catch (JsonException e)
        {
            throw new InvalidDataException("The criteria table can't be read: " + e.Message, e);
        }
    }
}

/// <summary>The criteria tables embedded in the library (plan §2.10): <c>criteria/acr-ct-2017@1</c> and <c>criteria/acr-ct-2004@1</c>.</summary>
public static class CriteriaTables
{
    private const string ResourcePrefix = "Olympus.Simulation.Resources.criteria.";

    /// <summary>The ACR CT tables' keys at their versions, newest first.</summary>
    public const string AcrCt2017 = "acr-ct-2017@1", AcrCt2004 = "acr-ct-2004@1";

    private static readonly Lazy<IReadOnlyList<CriteriaTable>> Loaded = new(Load, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Every embedded table, newest edition first.</summary>
    public static IReadOnlyList<CriteriaTable> All => Loaded.Value;

    /// <summary>The ACR MRI table (large phantom, 2005 guidance) at its version.</summary>
    public const string AcrMri2005 = "acr-mri-2005@1";

    /// <summary>The ACR MRI medium phantom table (2022 large and medium phantom guidance) at its version.</summary>
    public const string AcrMriMedium2022 = "acr-mri-medium-2022@1";

    /// <summary>The ACR MRI table for a phantom of this true inside diameter (mm): the medium phantom's (165 mm) or the large one's (190 mm).</summary>
    public static string ForPhantomDiameter(double diameterMm) => diameterMm < 177.5 ? AcrMriMedium2022 : AcrMri2005;

    /// <summary>The tables of <paramref name="modality"/> ("CT", "MR"), newest edition first.</summary>
    public static IReadOnlyList<CriteriaTable> ForModality(string modality) =>
        All.Where(t => string.Equals(t.Modality, modality, StringComparison.OrdinalIgnoreCase)).ToList();

    /// <summary>The table with <paramref name="keyAtVersion"/>.</summary>
    /// <exception cref="KeyNotFoundException">No such table.</exception>
    public static CriteriaTable Get(string keyAtVersion) =>
        All.FirstOrDefault(t => t.KeyAtVersion == keyAtVersion) ?? throw new KeyNotFoundException($"No criteria table '{keyAtVersion}'.");

    private static IReadOnlyList<CriteriaTable> Load()
    {
        var asm = typeof(CriteriaTables).Assembly;
        var tables = new List<CriteriaTable>();
        foreach (string name in asm.GetManifestResourceNames().Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            using Stream stream = asm.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"Embedded resource {name} is missing.");
            using var reader = new StreamReader(stream);
            tables.Add(CriteriaTable.Read(reader.ReadToEnd()));
        }
        return tables.OrderByDescending(t => t.Key, StringComparer.Ordinal).ThenByDescending(t => t.Version).ToList();
    }
}
