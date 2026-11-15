using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Materials;

/// <summary>
/// Phantom materials of commercial CT test phantoms (ACR CT 464 and similar). Materials that are what they say (polystyrene, 6061
/// aluminium, tungsten carbide, low-density polyethylene) carry cited or stoichiometric values. The vendor materials whose make-up is not
/// published (Solid Water, the bone mimic, the module-2 low-contrast materials) and the steel of the BBs are labelled assumed: the CT
/// ones carry a <see cref="MaterialFit"/>: their densities (and the bone mimic's hydroxyapatite fraction) were fitted at 120 kV with the
/// Phase 3 reference spectrum (<c>Physics/Ct/CtNumberReference</c>; fit code <c>CtNumberFit</c>), compositions fixed. Air and cast
/// acrylic are the <see cref="BuiltInMaterials"/> entries.
/// </summary>
public static class CtPhantomMaterials
{
    /// <summary>CT number of liquid water, HU (definition of the Hounsfield scale).</summary>
    private const double WaterHu = 0.0;

    /// <summary>HU per relative density change of a water-composition material: HU = 1000 (ρ/ρw − 1) (definition of HU).</summary>
    private const double HuPerUnitDensity = 1000.0;

    /// <summary>Module-2 background of the ACR 464, ≈ +90 HU (ACR 2004 testing instructions via lead's digest; user's scans read +81 to +89).</summary>
    public const double AcrModule2BackgroundHu = 90.0;

    /// <summary>Rod contrast above the module-2 background, +6 ± 0.5 HU, energy-independent (ACR 2004 testing instructions, data sheet).</summary>
    public const double AcrModule2RodContrastHu = 6.0;

    /// <summary>CT-number target of the bone mimic at 120 kV, HU (ACR nominal +955; the user's scanner reads +947).</summary>
    public const double BoneMimicTargetHu = 955.0;

    /// <summary>Target HU(80 kV)/HU(140 kV) of the bone mimic: the user's go.Top sweep, 1268.5/867.3 = 1.463 (digest F §2, "CT numbers vs kV").</summary>
    public const double BoneMimicTargetRatio80To140 = 1268.5 / 867.3;

    /// <summary>
    /// Hydroxyapatite mass fraction of the bone mimic, fitted within the brief's 30–50 % together with the density (step 0.001): the
    /// fraction whose HU(80)/HU(140) is closest to <see cref="BoneMimicTargetRatio80To140"/> when the density gives +955 HU at 120 kV.
    /// </summary>
    public const double BoneMimicHydroxyapatiteFraction = 0.399;

    /// <summary>Density of the bone mimic, g/cm³: fitted to +955 HU at 120 kV (refitted after the Phase 5 bowtie retune; was 1.5323 at HA 0.413; the brief allows 1.5–1.6).</summary>
    public const double BoneMimicDensity = 1.5249;

    /// <summary>Density of the Solid Water body, g/cm³: fitted to 0 HU at 120 kV (started at an assumed 1.04; 1.0209 before the Phase 5 bowtie retune, now 1.02037).</summary>
    public const double SolidWaterDensity = 1.0204;

    /// <summary>
    /// Density of the low-density polyethylene insert, g/cm³: 0.925, the top of the low-density class of ASTM D4976 (Class 1,
    /// 0.910–0.925; 0.926–0.940 is medium density). Not fitted. Phase 5: 0.94 (NIST ESTAR's polyethylene, a medium-density value) read
    /// −81 HU on the retuned unit's reference reconstruction, above the ACR 2017 range (−107 to −84); 0.925 is within the plan's ±3 %
    /// of 0.94 (−1.6 %).
    /// </summary>
    public const double LdpeDensity = 0.925;

    /// <summary>Density of chrome steel AISI 52100 balls, g/cm³: assumed (the ACR sheets say only "steel").</summary>
    public const double SteelBbDensity = 7.81;

    /// <summary>Density of polystyrene, g/cm³ (NISTIR 5632 Table 2).</summary>
    private const double PolystyreneDensity = 1.06;

    /// <summary>Density of aluminium alloy 6061, g/cm³ (Aalco data sheet).</summary>
    private const double Aluminium6061Density = 2.70;

    /// <summary>Density of tungsten carbide, g/cm³ (ATSDR 2005, Table 4-2).</summary>
    private const double TungstenCarbideDensity = 15.6;

    private const string FitAt120 = "at 120 kV, Phase 3 reference spectrum (generic-ct-64@1 body-bowtie centre + 100 mm water, E·φ weights)";

    /// <summary>
    /// Solid Water body (modules 1, 3, 4): an epoxy water-equivalent of the published Solid Water kind. The Gammex 457 composition
    /// could not be sourced, so the composition is assumed; the density is fitted to 0 HU (water-equivalent by design; the user's scans
    /// read +3 to +5 HU, a scanner offset that Phase 5 handles).
    /// </summary>
    public static PhantomMaterial SolidWater { get; } = new("solid-water-ct", "Solid Water (water-equivalent epoxy)",
        "assumed epoxy water-equivalent composition, not a Gammex 457 sheet; density fitted",
        new Dictionary<int, double> { [1] = 0.081, [6] = 0.672, [7] = 0.024, [8] = 0.199, [17] = 0.001, [20] = 0.023 },
        SourceId.AssumedStartingValue, new Sourced<double>(SolidWaterDensity, SourceId.FittedCtNumber),
        fit: new MaterialFit($"0 ± 1 HU {FitAt120}", true));

    /// <summary>
    /// "Bone tissue equivalent material" of ACR module 1: ≈ 40 % hydroxyapatite Ca10(PO4)6(OH)2 by mass in a bisphenol-A epoxy
    /// (C21H24O4). Not PTFE: PTFE gives HU(80)/HU(140) ≈ 1.07 against the 1.46 measured. Fraction (39.9 %) and density (1.5249) fitted.
    /// </summary>
    public static PhantomMaterial BoneMimic { get; } = new("acr-bone-mimic", "Bone mimic (hydroxyapatite in epoxy)",
        "39.9 % hydroxyapatite in bisphenol-A epoxy (fraction and density fitted)",
        BoneMimicComposition(BoneMimicHydroxyapatiteFraction),
        SourceId.AssumedStartingValue, new Sourced<double>(BoneMimicDensity, SourceId.FittedCtNumber),
        fit: new MaterialFit($"+955 ± 10 HU {FitAt120}; HU(80 kV)/HU(140 kV) = 1.463 (user's scans 1268.5/867.3)", true));

    /// <summary>Low-density polyethylene, (C2H4)n, 0.925 g/cm³ (the top of the ASTM D4976 low-density class).</summary>
    public static PhantomMaterial Ldpe { get; } = new("ldpe", "Polyethylene, low density", "(C2H4)n, density at the top of the ASTM D4976 low-density class",
        Stoichiometry.MassFractions((6, 2), (1, 4)), SourceId.Stoichiometry, new Sourced<double>(LdpeDensity, SourceId.AstmD4976));

    /// <summary>
    /// ACR module-2 background: water composition with a density scale, fitted to +90 HU. For a water composition HU = 1000 (ρ/ρw − 1)
    /// under any spectrum, so the fit is exact: 1.0900 g/cm³.
    /// </summary>
    public static PhantomMaterial AcrModule2Background { get; } = WaterLike("acr-m2-background", "ACR module 2 background",
        AcrModule2BackgroundHu, $"+{AcrModule2BackgroundHu:0} HU {FitAt120} (user's scans +81 to +89)");

    /// <summary>ACR module-2 rods: water composition with a density scale, fitted to +6.0 HU above the background (1.0960 g/cm³).</summary>
    public static PhantomMaterial AcrModule2Rod { get; } = WaterLike("acr-m2-rod", "ACR module 2 low-contrast rods",
        AcrModule2BackgroundHu + AcrModule2RodContrastHu, $"+{AcrModule2RodContrastHu:0.0} ± 0.1 HU above acr-m2-background {FitAt120}, energy-independent");

    /// <summary>Polystyrene, (C8H8)n, 1.06 g/cm³ (NISTIR 5632 Table 2).</summary>
    public static PhantomMaterial Polystyrene { get; } = new("polystyrene", "Polystyrene", "(C8H8)n",
        new Dictionary<int, double> { [1] = 0.077418, [6] = 0.922582 }, SourceId.NistXrayMassCoefTable2,
        new Sourced<double>(PolystyreneDensity, SourceId.NistXrayMassCoefTable2));

    /// <summary>
    /// Aluminium alloy 6061, 2.70 g/cm³: Mg, Si, Cu and Cr at the midpoints of their BS EN 573-3 limits, Al the balance; elements
    /// with only a maximum (Fe, Mn, Zn, Ti, others) are left out.
    /// </summary>
    public static PhantomMaterial Aluminium6061 { get; } = new("aluminium-6061", "Aluminium 6061", "midpoints of the composition limits",
        new Dictionary<int, double> { [12] = 0.010, [14] = 0.006, [29] = 0.00275, [24] = 0.00195, [13] = 1.0 - 0.010 - 0.006 - 0.00275 - 0.00195 },
        SourceId.Aalco6061, new Sourced<double>(Aluminium6061Density, SourceId.Aalco6061));

    /// <summary>Steel of the 1 mm BBs: assumed chrome steel AISI 52100 (C 1.0, Cr 1.45, Mn 0.35, Si 0.25 %, Fe balance), 7.81 g/cm³.</summary>
    public static PhantomMaterial SteelBb { get; } = new("steel-bb", "Steel (BB)", "assumed chrome steel AISI 52100",
        new Dictionary<int, double> { [6] = 0.010, [24] = 0.0145, [25] = 0.0035, [14] = 0.0025, [26] = 1.0 - 0.010 - 0.0145 - 0.0035 - 0.0025 },
        SourceId.AssumedStartingValue, new Sourced<double>(SteelBbDensity, SourceId.AssumedStartingValue));

    /// <summary>Tungsten carbide, WC, 15.6 g/cm³ (ATSDR 2005).</summary>
    public static PhantomMaterial TungstenCarbide { get; } = new("tungsten-carbide", "Tungsten carbide", "WC",
        Stoichiometry.MassFractions((74, 1), (6, 1)), SourceId.Stoichiometry,
        new Sourced<double>(TungstenCarbideDensity, SourceId.AtsdrTungsten2005));

    /// <summary>All CT phantom materials.</summary>
    public static IReadOnlyList<PhantomMaterial> All { get; } =
        [SolidWater, BoneMimic, Ldpe, AcrModule2Background, AcrModule2Rod, Polystyrene, Aluminium6061, SteelBb, TungstenCarbide];

    /// <summary>
    /// Mass fractions of hydroxyapatite Ca10(PO4)6(OH)2 at mass fraction <paramref name="hydroxyapatiteFraction"/> in bisphenol-A epoxy
    /// (C21H24O4), the assumed make-up of the bone mimic.
    /// </summary>
    public static IReadOnlyDictionary<int, double> BoneMimicComposition(double hydroxyapatiteFraction) =>
        Stoichiometry.Mix(
            (Stoichiometry.MassFractions((20, 10), (15, 6), (8, 26), (1, 2)), hydroxyapatiteFraction),
            (Stoichiometry.MassFractions((6, 21), (1, 24), (8, 4)), 1.0 - hydroxyapatiteFraction));

    private static PhantomMaterial WaterLike(string key, string name, double targetHu, string target) =>
        new(key, name, "water composition with a fitted density",
            BuiltInMaterials.Water.MassFractions, SourceId.NistXrayMassCoefTable2,
            new Sourced<double>(BuiltInMaterials.Water.DensityGPerCm3.Value * (1.0 + (targetHu - WaterHu) / HuPerUnitDensity),
                SourceId.FittedCtNumber),
            fit: new MaterialFit(target, true));
}
