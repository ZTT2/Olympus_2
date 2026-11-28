using Olympus.Simulation.Materials;
using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Physics.Xray;

/// <summary>
/// Beam-filter, HVL and grid materials: pure aluminium, copper, tungsten and lead at their NISTIR 5632 Table 1 densities. They are not phantom
/// materials (no phantom region uses them), so they are kept out of <see cref="PhantomMaterialLibrary"/>.
/// </summary>
public static class FilterMaterials
{
    /// <summary>Density of aluminium, g/cm³ (NISTIR 5632 Table 1).</summary>
    public const double AluminiumDensity = 2.699;

    /// <summary>Density of copper, g/cm³ (NISTIR 5632 Table 1).</summary>
    public const double CopperDensity = 8.960;

    /// <summary>Density of tungsten, g/cm³ (NISTIR 5632 Table 1): CT anti-scatter grid lamellae.</summary>
    public const double TungstenDensity = 19.30;

    /// <summary>Density of lead, g/cm³ (NISTIR 5632 Table 1): radiographic grid strips.</summary>
    public const double LeadDensity = 11.35;

    private const int AluminiumZ = 13;
    private const int CopperZ = 29;
    private const int TungstenZ = 74;
    private const int LeadZ = 82;

    /// <summary>Pure aluminium (Z = 13), 2.699 g/cm³: HVLs are quoted in mm of this.</summary>
    public static PhantomMaterial Aluminium { get; } = Pure("filter-aluminium", "Aluminium (filter)", AluminiumZ, AluminiumDensity);

    /// <summary>Pure copper (Z = 29), 8.960 g/cm³.</summary>
    public static PhantomMaterial Copper { get; } = Pure("filter-copper", "Copper (filter)", CopperZ, CopperDensity);

    /// <summary>Pure tungsten (Z = 74), 19.30 g/cm³ (anti-scatter grid septa).</summary>
    public static PhantomMaterial Tungsten { get; } = Pure("filter-tungsten", "Tungsten (grid)", TungstenZ, TungstenDensity);

    /// <summary>Pure lead (Z = 82), 11.35 g/cm³ (anti-scatter grid septa).</summary>
    public static PhantomMaterial Lead { get; } = Pure("filter-lead", "Lead (grid)", LeadZ, LeadDensity);

    /// <summary>Every filter material.</summary>
    public static IReadOnlyList<PhantomMaterial> All { get; } = [Aluminium, Copper, Tungsten, Lead];

    /// <summary>The filter material with <paramref name="key"/>; throws <see cref="KeyNotFoundException"/> naming the known keys.</summary>
    public static PhantomMaterial Get(string key) =>
        All.FirstOrDefault(m => m.Key == key)
        ?? throw new KeyNotFoundException($"Unknown filter material '{key}'. Known: {string.Join(", ", All.Select(m => m.Key))}.");

    /// <summary>The pure-element filter of atomic number <paramref name="z"/> (aluminium, copper, tungsten or lead); throws for any other element.</summary>
    public static PhantomMaterial Element(int z) => z switch
    {
        AluminiumZ => Aluminium,
        CopperZ => Copper,
        TungstenZ => Tungsten,
        LeadZ => Lead,
        _ => throw new ArgumentOutOfRangeException(nameof(z), z, "Only aluminium (13), copper (29), tungsten (74) and lead (82) have a sourced density here."),
    };

    private static PhantomMaterial Pure(string key, string name, int z, double density) =>
        new(key, name, "pure element", new Dictionary<int, double> { [z] = 1.0 }, SourceId.NistXrayMassCoefTable1,
            new Sourced<double>(density, SourceId.NistXrayMassCoefTable1));
}
