using System.Reflection;

namespace Olympus.Simulation.Reference;

/// <summary>Photon interaction process with a tabulated partial cross-section.</summary>
public enum PhotonProcess
{
    /// <summary>Coherent (Rayleigh) scattering.</summary>
    Coherent,
    /// <summary>Incoherent (Compton) scattering.</summary>
    Incoherent,
    /// <summary>Photoelectric absorption.</summary>
    Photoelectric,
}

/// <summary>An absorption edge: shell label as XCOM writes it (K, L1, L2, ...) and its energy in keV.</summary>
public readonly record struct AbsorptionEdge(string Shell, double EnergyKeV);

/// <summary>
/// Photon cross-section tables per element (Z 1-100) from NIST XCOM, read from the embedded resource xcom.bin that tools/XsecGen generates.
/// Values are mass attenuation coefficients in cm²/g, 1-1000 keV; pair production is zero in this range and is not stored.
/// </summary>
public sealed class CrossSectionTables
{
    /// <summary>Logical name of the embedded resource (fixed in Olympus.Simulation.csproj).</summary>
    public const string ResourceName = "Olympus.Simulation.Resources.xcom.bin";

    private static readonly Lazy<CrossSectionTables> Shared = new(LoadEmbedded, LazyThreadSafetyMode.ExecutionAndPublication);

    private readonly ElementCrossSections?[] _byZ;

    /// <summary>Source of every cross-section value in these tables.</summary>
    public SourceId Source => SourceId.NistXcom;

    /// <summary>Source tag recorded in the file header by the generator.</summary>
    public string SourceTag { get; }

    /// <summary>Generation date recorded in the file header (yyyy-MM-dd; an argument of the generator, not the clock).</summary>
    public string GenerationDate { get; }

    /// <summary>SHA-256 (hex) of the uncompressed payload, verified on load.</summary>
    public string PayloadSha256 { get; }

    /// <summary>Atomic numbers present, ascending.</summary>
    public IReadOnlyList<int> AtomicNumbers { get; }

    private CrossSectionTables(CrossSectionHeader header, IReadOnlyList<ElementRecord> records)
    {
        SourceTag = header.SourceTag;
        GenerationDate = header.GenerationDate;
        PayloadSha256 = Convert.ToHexString(header.PayloadSha256);
        int maxZ = records.Count == 0 ? 0 : records.Max(r => r.Z);
        _byZ = new ElementCrossSections?[maxZ + 1];
        foreach (var r in records)
        {
            if (r.Z < 1 || _byZ[r.Z] is not null)
                throw new InvalidDataException($"Cross-section tables list element Z={r.Z} twice or with an invalid atomic number.");
            _byZ[r.Z] = new ElementCrossSections(r, header.MuEnSourceTag.Length > 0);
        }
        AtomicNumbers = records.Select(r => r.Z).Order().ToArray();
    }

    /// <summary>The shipped tables (embedded resource), loaded and checksum-verified once on first use.</summary>
    public static CrossSectionTables Load() => Shared.Value;

    /// <summary>Reads tables from a stream in the xcom.bin format; throws <see cref="InvalidDataException"/> if the file is damaged.</summary>
    public static CrossSectionTables Read(Stream input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var (header, records) = CrossSectionFormat.Read(input);
        return new CrossSectionTables(header, records);
    }

    /// <summary>Tables for element <paramref name="z"/>; throws if the element is not present.</summary>
    public ElementCrossSections Element(int z) =>
        z >= 1 && z < _byZ.Length && _byZ[z] is { } e
            ? e
            : throw new ArgumentOutOfRangeException(nameof(z), z, "No cross-section table for this atomic number.");

    private static CrossSectionTables LoadEmbedded()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
                           ?? throw new InvalidOperationException($"Embedded resource {ResourceName} is missing from Olympus.Simulation.");
        return Read(stream);
    }
}

/// <summary>One element's XCOM partial cross-sections (cm²/g), atomic weight, absorption edges and, when available, mu_en/rho.</summary>
public sealed class ElementCrossSections
{
    private readonly EdgeSegmentedCurve _coherent;
    private readonly EdgeSegmentedCurve _incoherent;
    private readonly EdgeSegmentedCurve _photoelectric;
    private readonly EdgeSegmentedCurve? _muEn;

    internal ElementCrossSections(ElementRecord r, bool muEnTablesPresent)
    {
        Z = r.Z;
        AtomicWeight = r.AtomicWeight;
        string what = $"Cross-section table Z={r.Z}";
        _coherent = new EdgeSegmentedCurve(r.EnergyKeV, r.Coherent, what + " coherent");
        _incoherent = new EdgeSegmentedCurve(r.EnergyKeV, r.Incoherent, what + " incoherent");
        _photoelectric = new EdgeSegmentedCurve(r.EnergyKeV, r.Photoelectric, what + " photoelectric");
        if (muEnTablesPresent && r.MuEnEnergyKeV.Length > 0)
            _muEn = new EdgeSegmentedCurve(r.MuEnEnergyKeV, r.MuEn, what + " mu_en");
        var gridEdges = _photoelectric.EdgeEnergiesKeV;
        if (gridEdges.Count != r.Edges.Count || r.Edges.Where((e, i) => e.EnergyKeV != gridEdges[i]).Any())
            throw new InvalidDataException($"{what}: the edge list does not match the repeated energies of the grid.");
        Edges = r.Edges;
    }

    /// <summary>Atomic number.</summary>
    public int Z { get; }

    /// <summary>Atomic weight in g/mol (source: <see cref="AtomicWeightSource"/>).</summary>
    public double AtomicWeight { get; }

    /// <summary>Source of <see cref="AtomicWeight"/>.</summary>
    public SourceId AtomicWeightSource => SourceId.XcomAtomicWeights;

    /// <summary>Source of the partial cross-sections and <see cref="Total"/>.</summary>
    public SourceId Source => SourceId.NistXcom;

    /// <summary>Absorption edges inside the tabulated range, ascending energy.</summary>
    public IReadOnlyList<AbsorptionEdge> Edges { get; }

    /// <summary>Lowest tabulated energy, keV.</summary>
    public double MinEnergyKeV => _photoelectric.MinKeV;

    /// <summary>Highest tabulated energy, keV.</summary>
    public double MaxEnergyKeV => _photoelectric.MaxKeV;

    /// <summary>Partial mass attenuation coefficient (cm²/g) for <paramref name="process"/> at <paramref name="keV"/>; at an edge energy the above-edge value.</summary>
    public double MuOverRho(double keV, PhotonProcess process) => process switch
    {
        PhotonProcess.Coherent => _coherent.Evaluate(keV),
        PhotonProcess.Incoherent => _incoherent.Evaluate(keV),
        PhotonProcess.Photoelectric => _photoelectric.Evaluate(keV),
        _ => throw new ArgumentOutOfRangeException(nameof(process), process, "Unknown photon process."),
    };

    /// <summary>Total mass attenuation coefficient with coherent scattering (cm²/g): coherent + incoherent + photoelectric (pair production is zero below 1.022 MeV).</summary>
    public double Total(double keV) =>
        _coherent.Evaluate(keV) + _incoherent.Evaluate(keV) + _photoelectric.Evaluate(keV);

    /// <summary>True when mu_en/rho is tabulated for this element (NISTIR 5632 covers Z 1-92).</summary>
    public bool HasMuEn => _muEn is not null;

    /// <summary>Source of <see cref="MuEnOverRho"/>, or null when it is not tabulated.</summary>
    public SourceId? MuEnSource => _muEn is null ? null : SourceId.NistXrayMassCoefElements;

    /// <summary>Mass energy-absorption coefficient mu_en/rho (cm²/g) at <paramref name="keV"/>; throws when <see cref="HasMuEn"/> is false.</summary>
    public double MuEnOverRho(double keV) =>
        _muEn?.Evaluate(keV) ?? throw new InvalidOperationException($"No mu_en/rho table for Z={Z} (NISTIR 5632 covers Z 1-92).");
}
