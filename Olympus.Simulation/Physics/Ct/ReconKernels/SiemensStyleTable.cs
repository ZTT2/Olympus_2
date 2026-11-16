using System.Text.Json.Serialization;
using Olympus.Simulation.Phantoms;

namespace Olympus.Simulation.Physics.Ct.ReconKernels;

/// <summary>
/// The Siemens-style reconstruction kernel table, <c>Resources/kernels/siemens-style.json</c> (<c>siemens-style@1</c>): Siemens' resolution
/// index → 50 % MTF (ρ50, lp/cm) table, the measured-scanner factor η, the index range of each kernel family, the target image MTF shapes and
/// the older-name mapping. Every number carries its source in the file (plan decisions P14 names, P15 index meaning).
/// </summary>
public sealed record SiemensStyleTable(int SchemaVersion, string Key, int Version, string Description, ResolutionIndexTable ResolutionTable,
    MeasuredRho50Factor MeasuredFactor, string FamiliesSource, IReadOnlyList<SiemensStyleFamily> Families, string ShapesSource,
    double BumpCentreOverRho50, double BumpWidthOverRho50, IReadOnlyList<TargetShapeParameters> Shapes, string OlderNamesSource,
    IReadOnlyList<OlderKernelNameMapping> OlderNames)
{
    /// <summary>The schema version this build reads.</summary>
    public const int CurrentSchemaVersion = 1;

    /// <summary>Embedded-resource name of the built-in table.</summary>
    public const string ResourceName = "Olympus.Simulation.Resources.kernels.siemens-style.json";

    private const string What = "Siemens-style kernel table";

    private static readonly Lazy<SiemensStyleTable> LazyBuiltIn = new(() => Read(BuiltInDefinitions.ReadResource(ResourceName)));

    /// <summary>The built-in table (read and validated once).</summary>
    public static SiemensStyleTable BuiltIn => LazyBuiltIn.Value;

    /// <summary>The table's identity, <c>key@version</c> (part of later calibration keys).</summary>
    [JsonIgnore]
    public string KeyAtVersion => $"{Key}@{Version}";

    /// <summary>Reads and validates a table; refuses a newer schema version (<see cref="SchemaVersionException"/>).</summary>
    public static SiemensStyleTable Read(string json)
    {
        SimulationJson.CheckSchemaVersion(json, CurrentSchemaVersion, What);
        SiemensStyleTable t = SimulationJson.Read<SiemensStyleTable>(json, What);
        t.Validate();
        return t;
    }

    /// <summary>The family called <paramref name="family"/> (two letters, e.g. "Br"), or null when the table does not list it.</summary>
    public SiemensStyleFamily? Family(string family) => Families.FirstOrDefault(f => string.Equals(f.Family, family, StringComparison.Ordinal));

    /// <summary>The shape called <paramref name="name"/>; throws <see cref="KeyNotFoundException"/> naming it.</summary>
    public TargetShapeParameters Shape(string name) =>
        Shapes.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.Ordinal))
        ?? throw new KeyNotFoundException($"The {What} has no shape '{name}'.");

    /// <summary>The current-scheme name an older kernel (letter and two digits, e.g. "B30") maps to, or null when the table has none.</summary>
    public string? CurrentNameFor(string older) =>
        OlderNames.FirstOrDefault(m => string.Equals(m.Older, older, StringComparison.Ordinal))?.Current;

    /// <summary>Checks the table's shape and ranges; throws <see cref="InvalidDataException"/> naming the problem.</summary>
    public void Validate()
    {
        RegistryKeys.CheckKey(Key, Version, What);
        ResolutionIndexTable r = ResolutionTable;
        if (r.Rho50LpPerCm.Count < 2 || r.Rho50LpPerCm.Count != r.Index.Count)
            throw new InvalidDataException($"The {What}'s resolution table needs at least two entries and as many indices as ρ50 values.");
        for (int i = 1; i < r.Index.Count; i++)
            if (!(r.Index[i] > r.Index[i - 1] && r.Rho50LpPerCm[i] > r.Rho50LpPerCm[i - 1]))
                throw new InvalidDataException($"The {What}'s resolution table must rise in both index and ρ50 (entry {i}).");
        if (!(r.Rho50LpPerCm[0] > 0 && r.FitIndexPerDoubling > 0))
            throw new InvalidDataException($"The {What}'s ρ50 values and fit slope must be positive.");
        MeasuredRho50Factor m = MeasuredFactor;
        if (!(m.AtReference > 0 && m.AtReference <= 1 && m.BodySlopePerIndex >= 0 && m.HeadSlopePerIndex >= 0 && m.VascularTargetFactor > 0))
            throw new InvalidDataException($"The {What}'s measured factor must lie in (0, 1] with non-negative slopes.");
        if (!(BumpCentreOverRho50 > 0 && BumpWidthOverRho50 > 0))
            throw new InvalidDataException($"The {What}'s bump centre and width must be positive.");
        var shapeNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (TargetShapeParameters s in Shapes)
        {
            if (!shapeNames.Add(s.Name)) throw new InvalidDataException($"The {What} defines shape '{s.Name}' twice.");
            if (s.Form == TargetShapeForm.Butterworth && !(s.Order > 0))
                throw new InvalidDataException($"The {What}'s shape '{s.Name}' needs a positive order.");
            if (!(s.Bump >= 0) || (s.BumpRiseFromIndex is { } from && (s.BumpRiseToIndex is not { } to || to <= from || s.BumpAtRiseEnd is not >= 0)))
                throw new InvalidDataException($"The {What}'s shape '{s.Name}' has a bad bump (non-negative, rising over a non-empty index span).");
        }
        var families = new HashSet<string>(StringComparer.Ordinal);
        foreach (SiemensStyleFamily f in Families)
        {
            if (f.Family.Length != 2 || !families.Add(f.Family)) throw new InvalidDataException($"The {What}'s families must be unique two-letter names ('{f.Family}').");
            if (!(f.MinIndex >= 0 && f.MaxIndex >= f.MinIndex && f.MaxIndex <= KernelName.MaxIndex))
                throw new InvalidDataException($"The {What}'s family '{f.Family}' has a bad index range.");
            if (f.Shape is { } shape && !shapeNames.Contains(shape)) throw new InvalidDataException($"The {What}'s family '{f.Family}' names unknown shape '{shape}'.");
        }
        foreach (OlderKernelNameMapping o in OlderNames)
        {
            ParsedKernelName p = KernelName.Parse(o.Current, this);
            if (p.Kernel is null || p.Older is not null || p.NotOfferedReason is not null)
                throw new InvalidDataException($"The {What} maps older name '{o.Older}' to '{o.Current}', which is not an offered current-scheme kernel.");
        }
    }
}

/// <summary>
/// Siemens' resolution index ↔ ρ50 table (lp/cm): entries in rising order; between them log ρ50 is linear in the index, outside them
/// index = <see cref="FitIndexOffset"/> + <see cref="FitIndexPerDoubling"/>·log2(ρ50).
/// </summary>
public sealed record ResolutionIndexTable(string Source, IReadOnlyList<double> Rho50LpPerCm, IReadOnlyList<int> Index, double FitIndexOffset,
    double FitIndexPerDoubling);

/// <summary>
/// The measured-scanner factor η = min(1, <see cref="AtReference"/> − slope·(index − <see cref="ReferenceIndex"/>)) that takes Siemens'
/// nominal ρ50 to the target ρ50 (body and quantitative slope, head slope), and the vascular kernels' extra factor on the target.
/// </summary>
public sealed record MeasuredRho50Factor(string Source, int ReferenceIndex, double AtReference, double BodySlopePerIndex, double HeadSlopePerIndex,
    double VascularTargetFactor, string VascularSource);

/// <summary>A kernel family (type and sub-type letters, e.g. "Br"): Siemens' index range and the target shape (none: recognised, not modelled).</summary>
public sealed record SiemensStyleFamily(string Family, int MinIndex, int MaxIndex, string? Shape = null);

/// <summary>Form of a target MTF shape.</summary>
public enum TargetShapeForm
{
    /// <summary>A Butterworth-type roll-off of order n with an optional mid-frequency bump (edge enhancement).</summary>
    Butterworth,
    /// <summary>A Gaussian, exp(−ln 2·(f/ρ50)²): no over- or undershoot.</summary>
    Gaussian,
}

/// <summary>
/// Parameters of one target MTF shape: form, Butterworth order n, bump amplitude b, and optionally a bump that rises linearly from
/// <see cref="Bump"/> at <see cref="BumpRiseFromIndex"/> to <see cref="BumpAtRiseEnd"/> at <see cref="BumpRiseToIndex"/>.
/// </summary>
public sealed record TargetShapeParameters(string Name, TargetShapeForm Form, double Order, double Bump, int? BumpRiseFromIndex = null,
    int? BumpRiseToIndex = null, double? BumpAtRiseEnd = null)
{
    /// <summary>The bump amplitude b at resolution index <paramref name="index"/>.</summary>
    public double BumpAt(int index)
    {
        if (BumpRiseFromIndex is not { } from || BumpRiseToIndex is not { } to || BumpAtRiseEnd is not { } end || index <= from) return Bump;
        return Bump + (end - Bump) * Math.Min(1.0, (index - from) / (double)(to - from));
    }
}

// Most mappings follow the nominal band-centre rule; B60 -> Br56 is mapped by measurement instead (the reached ρ10 closest to the DKFZ
// MTF10 of B60f, 9.6 lp/cm, on generic-ct-64@1): measured data beats the nominal rule. See olderNamesSource in siemens-style.json.
/// <summary>An older Siemens kernel (letter and two digits, e.g. "B30") and the current-scheme kernel it maps to (e.g. "Br38").</summary>
public sealed record OlderKernelNameMapping(string Older, string Current);
