using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Materials;

/// <summary>
/// Built-in phantom materials with cited compositions and densities. Compositions (Z: fraction by weight) and densities are copied
/// from NISTIR 5632 Table 2 (human tissues there are from ICRU Report 44, 1989), except polyethylene, whose 0.94 g/cm³ density and
/// composition come from the NIST ESTAR composition table (Table 2 lists a nominal 0.93). No MR or acoustic values are built in yet:
/// <see cref="PhantomMaterial.MissingProperties"/> reports them.
/// </summary>
public static class BuiltInMaterials
{
    private const SourceId Table2 = SourceId.NistXrayMassCoefTable2;

    /// <summary>Liquid water, H2O, 1.000 g/cm³.</summary>
    public static PhantomMaterial Water { get; } = Make("water", "Water", "liquid", 1.000, Table2,
        (1, 0.111898), (8, 0.888102));

    /// <summary>Dry air near sea level, 0.001205 g/cm³.</summary>
    public static PhantomMaterial Air { get; } = Make("air-dry", "Air", "dry, near sea level", 1.205e-3, Table2,
        (6, 0.000124), (7, 0.755268), (8, 0.231781), (18, 0.012827));

    /// <summary>Polymethyl methacrylate (PMMA, acrylic), C5H8O2, 1.19 g/cm³.</summary>
    public static PhantomMaterial Pmma { get; } = Make("pmma", "PMMA (acrylic)", "C5H8O2", 1.19, Table2,
        (1, 0.080541), (6, 0.599846), (8, 0.319613));

    /// <summary>Polyethylene, (C2H4)n, 0.94 g/cm³ (NIST ESTAR).</summary>
    public static PhantomMaterial Polyethylene { get; } = Make("polyethylene", "Polyethylene", "(C2H4)n, ESTAR density", 0.94,
        SourceId.NistEstarComposition, (1, 0.143711), (6, 0.856289));

    /// <summary>Soft tissue (ICRU-44), 1.06 g/cm³.</summary>
    public static PhantomMaterial SoftTissue { get; } = Make("icru44-soft-tissue", "Soft tissue", "ICRU-44", 1.06, Table2,
        (1, 0.102), (6, 0.143), (7, 0.034), (8, 0.708), (11, 0.002), (15, 0.003), (16, 0.003), (17, 0.002), (19, 0.003));

    /// <summary>Skeletal muscle (ICRU-44), 1.05 g/cm³.</summary>
    public static PhantomMaterial Muscle { get; } = Make("icru44-muscle", "Muscle, skeletal", "ICRU-44", 1.05, Table2,
        (1, 0.102), (6, 0.143), (7, 0.034), (8, 0.710), (11, 0.001), (15, 0.002), (16, 0.003), (17, 0.001), (19, 0.004));

    /// <summary>Adipose tissue (ICRU-44), 0.95 g/cm³.</summary>
    public static PhantomMaterial Adipose { get; } = Make("icru44-adipose", "Adipose tissue", "ICRU-44", 0.95, Table2,
        (1, 0.114), (6, 0.598), (7, 0.007), (8, 0.278), (11, 0.001), (16, 0.001), (17, 0.001));

    /// <summary>Cortical bone (ICRU-44), 1.92 g/cm³.</summary>
    public static PhantomMaterial CorticalBone { get; } = Make("icru44-cortical-bone", "Bone, cortical", "ICRU-44", 1.92, Table2,
        (1, 0.034), (6, 0.155), (7, 0.042), (8, 0.435), (11, 0.001), (12, 0.002), (15, 0.103), (16, 0.003), (20, 0.225));

    /// <summary>
    /// Lung tissue (ICRU-44) at the 1.05 g/cm³ NIST Table 2 lists. That is the tissue density, not inflated lung: no sourced
    /// inflated-lung density is built in yet.
    /// </summary>
    public static PhantomMaterial Lung { get; } = Make("icru44-lung", "Lung tissue", "ICRU-44, tissue density (not inflated)", 1.05, Table2,
        (1, 0.103), (6, 0.105), (7, 0.031), (8, 0.749), (11, 0.002), (15, 0.002), (16, 0.003), (17, 0.003), (19, 0.002));

    /// <summary>Brain, grey/white matter (ICRU-44), 1.04 g/cm³.</summary>
    public static PhantomMaterial Brain { get; } = Make("icru44-brain", "Brain, grey/white matter", "ICRU-44", 1.04, Table2,
        (1, 0.107), (6, 0.145), (7, 0.022), (8, 0.712), (11, 0.002), (15, 0.004), (16, 0.002), (17, 0.003), (19, 0.003));

    /// <summary>Whole blood (ICRU-44), 1.06 g/cm³.</summary>
    public static PhantomMaterial Blood { get; } = Make("icru44-blood", "Blood, whole", "ICRU-44", 1.06, Table2,
        (1, 0.102), (6, 0.110), (7, 0.033), (8, 0.745), (11, 0.001), (15, 0.001), (16, 0.002), (17, 0.003), (19, 0.002), (26, 0.001));

    /// <summary>Polyvinyl chloride (PVC), (C2H3Cl)n, 1.406 g/cm³: the wall of tracheal tubes and chest drains (NISTIR 5632 Table 2).</summary>
    public static PhantomMaterial Pvc { get; } = Make("pvc", "Polyvinyl chloride", "PVC", 1.406, Table2,
        (1, 0.048382), (6, 0.384361), (17, 0.567257));

    /// <summary>The barium sulfate share by weight of <see cref="RadiopaquePvc"/> (catheter patents' ranges, <see cref="SourceId.RadiopaqueStripe"/>).</summary>
    public const double StripeBariumSulfateWeightFraction = 0.35;

    /// <summary>Density of barium sulfate, g/cm³ (PubChem, <see cref="SourceId.RadiopaqueStripe"/>).</summary>
    public const double BariumSulfateDensity = 4.5;

    /// <summary>
    /// The radiopaque line of a tube or catheter: PVC with <see cref="StripeBariumSulfateWeightFraction"/> of barium sulfate by weight,
    /// density by volume additivity, 1 / (0.65 / 1.406 + 0.35 / 4.5) = 1.85 g/cm³.
    /// </summary>
    public static PhantomMaterial RadiopaquePvc { get; } = new("pvc-baso4", "Radiopaque PVC (BaSO4)", "PVC with 35 wt % BaSO4",
        Stoichiometry.Mix((Pvc.MassFractions, 1 - StripeBariumSulfateWeightFraction),
            (Stoichiometry.MassFractions((56, 1), (16, 1), (8, 4)), StripeBariumSulfateWeightFraction)).ToDictionary(),
        SourceId.RadiopaqueStripe,
        new Sourced<double>(1.0 / ((1 - StripeBariumSulfateWeightFraction) / 1.406 + StripeBariumSulfateWeightFraction / BariumSulfateDensity), SourceId.RadiopaqueStripe));

    /// <summary>Copper, 8.96 g/cm³ (NISTIR 5632 Table 1): a lead wire's core; stands in for the brass of an ECG electrode's snap (D247).</summary>
    public static PhantomMaterial Copper { get; } = Make("copper", "Copper", "element", 8.96, SourceId.NistXrayMassCoefTable1, (29, 1.0));

    /// <summary>All built-in materials.</summary>
    public static IReadOnlyList<PhantomMaterial> All { get; } =
        [Water, Air, Pmma, Polyethylene, SoftTissue, Muscle, Adipose, CorticalBone, Lung, Brain, Blood, Pvc, RadiopaquePvc, Copper];

    /// <summary>The built-in material with <paramref name="key"/>, or null.</summary>
    public static PhantomMaterial? Find(string key) => All.FirstOrDefault(m => m.Key == key);

    private static PhantomMaterial Make(string key, string name, string variant, double density, SourceId source, params (int Z, double W)[] fractions) =>
        new(key, name, variant, fractions.ToDictionary(f => f.Z, f => f.W), source, new Sourced<double>(density, source));
}
