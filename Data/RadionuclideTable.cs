using System.Collections.Generic;

namespace Olympus_2.Data;

/// <summary>
/// Built-in radionuclide data for check sources and nuclear medicine shielding: half-life,
/// exposure-rate constant, lead attenuation layers and broad-beam Archer fits by barrier material.
/// Values can be overridden or extended in the data folder's radionuclide-data.json
/// (see <see cref="Olympus_2.Services.RadionuclideDataService"/>).
///
/// Sources, in order of preference:
///   1. AAPM Task Group 108 (Madsen et al., Med. Phys. 33(1):4–15, 2006), Table V: 511 keV
///      broad-beam Archer fits for lead, concrete and iron. Values as listed for comparison in
///      Oumano et al. 2025, Table 2 (thickness in mm). The concrete fit reproduces TG-108's
///      tabulated transmission at 10 and 20 cm.
///   2. Oumano et al., "Shielding resources for four common radiopharmaceuticals utilized for
///      imaging and therapy: Tc-99m, F-18, I-131, and Lu-177", J. Appl. Clin. Med. Phys. 26(5),
///      2025, Table 2 (GATE Monte Carlo, thickness in mm; NW concrete 2.3 g/cm³).
///   3. Smith &amp; Stabin, "Exposure rate constants and lead shielding values for over 1,100
///      radionuclides", Health Phys. 102(3):271–291, 2012, Table 1 (reference version,
///      github.com/davidssmith/erc results/table1.csv): Γ in R·cm²/(mCi·h) and lead layers in mm.
///   4. Half-lives: ICRP Publication 107 (2008).
///
/// Material keys are the shielding design materials (<see cref="ShieldingOptions.Materials"/>):
/// Oumano "NW concrete" → Concrete, "514 Steel" and TG-108 "Iron" → Steel, "Glass" → Plate Glass.
/// Materials with no published fit are left out; the service reports them as missing and they
/// can be entered in radionuclide-data.json.
/// </summary>
public static class RadionuclideTable
{
    public const string Tg108 = "AAPM TG-108 (Madsen et al. 2006), Table V";
    public const string Oumano2025 = "Oumano et al., JACMP 26(5) 2025, Table 2";
    public const string SmithStabin2012 = "Smith & Stabin, Health Phys. 102(3) 2012, Table 1";
    public const string Icrp107 = "ICRP Publication 107";

    /// <summary>Archer fit (α, β per mm; γ) with its citation.</summary>
    public readonly record struct Fit(double Alpha, double Beta, double Gamma, string Source);

    /// <summary>Lead thicknesses (mm) giving transmission 1/2, 1/4, 1/10, 1/100 and 1/1000.</summary>
    public readonly record struct LeadLayers(double Hvl, double Qvl, double Tvl, double Cvl, double Mvl);

    /// <param name="Name">Nuclide, e.g. "Tc-99m".</param>
    /// <param name="HalfLifeHours">Physical half-life in hours.</param>
    /// <param name="ExposureRateConstant">Γ in R·cm²/(mCi·h).</param>
    /// <param name="Lead">Smith &amp; Stabin lead layers.</param>
    /// <param name="Fits">Archer fits by material.</param>
    /// <param name="Note">How a value was derived, when it isn't read directly from a table.</param>
    /// <param name="DoseRateConstant">Effective dose rate constant in µSv·m²/(MBq·h) where a shielding report
    /// tabulates one (TG-108 for F-18); null = use the air-kerma rate constant.</param>
    public sealed record Entry(
        string Name,
        double HalfLifeHours,
        double ExposureRateConstant,
        LeadLayers Lead,
        IReadOnlyDictionary<string, Fit> Fits,
        string? Note = null,
        double? DoseRateConstant = null);

    /// <summary>TG-108 F-18 dose rate constant, µSv·m²/(MBq·h), and its source.</summary>
    public const double F18DoseRateConstant = 0.143;
    public const string Tg108DoseRate = "AAPM TG-108 (Madsen et al. 2006), F-18 dose rate constant";

    /// <summary>True for positron emitters (511 keV annihilation photons, TG-108 fits).</summary>
    public static bool IsAnnihilation(Entry e) => ReferenceEquals(e.Fits, Annihilation);

    private const double Year = 365.25 * 24;
    private const double Day = 24;
    private const double Minute = 1.0 / 60;

    // 511 keV fits from TG-108.
    private static readonly IReadOnlyDictionary<string, Fit> Annihilation = new Dictionary<string, Fit>
    {
        ["Lead"] = new(0.1543, -0.04406, 2.133, Tg108),
        ["Concrete"] = new(0.01539, -0.01161, 2.076, Tg108),
        ["Steel"] = new(0.05705, -0.03063, 0.6319, Tg108 + " (iron)")
    };

    private static readonly IReadOnlyDictionary<string, Fit> None = new Dictionary<string, Fit>();

    private const string AnnihilationNote =
        "TG-108 fits are for 511 keV annihilation photons.";

    public static readonly IReadOnlyList<Entry> Entries = new[]
    {
        // Positron emitters (TG-108 fits)
        new Entry("F-18", 109.77 * Minute, 5.68, new(4.95, 9.46, 15.1, 28.9, 42.5), Annihilation, DoseRateConstant: F18DoseRateConstant),
        new Entry("Ga-68", 67.71 * Minute, 5.43, new(5.12, 9.84, 16.0, 33.8, 61.7), Annihilation,
            AnnihilationNote + " Ga-68 also emits a 1077 keV gamma (about 3 %) that they do not include."),
        new Entry("Ge-68", 270.95 * Day, 5.43, new(5.12, 9.84, 16.0, 33.8, 61.7), Annihilation,
            "Ge-68 in equilibrium with Ga-68: Γ and lead layers are those of Ga-68 (Smith & Stabin list Ge-68 alone as 0). " +
            AnnihilationNote),
        new Entry("C-11", 20.39 * Minute, 5.86, new(4.95, 9.46, 15.1, 28.9, 42.5), Annihilation),
        new Entry("N-13", 9.965 * Minute, 5.86, new(4.95, 9.46, 15.1, 28.9, 42.5), Annihilation),
        new Entry("Rb-82", 1.273 * Minute, 6.33, new(5.3, 10.2, 16.8, 35.5, 61.5), None,
            "Rb-82 also emits a 777 keV gamma (about 15 %), so the 511 keV TG-108 fits are not applied."),
        new Entry("Na-22", 2.6019 * Year, 11.8, new(9.2, 19.9, 35.7, 75.8, 114), None,
            "Na-22 emits a 1275 keV gamma per decay, so the 511 keV TG-108 fits are not applied."),

        // Single-photon emitters
        new Entry("Tc-99m", 6.015, 0.795, new(0.234, 0.535, 0.905, 1.8, 2.7), new Dictionary<string, Fit>
        {
            ["Lead"] = new(2.558, 1.010, 4.344, Oumano2025),
            ["Gypsum Wallboard"] = new(0.009549, -0.005312, 1.430, Oumano2025),
            ["Concrete"] = new(0.03102, -0.01729, 0.3622, Oumano2025 + " (NW concrete)"),
            ["Steel"] = new(0.1581, -0.04346, 0.2602, Oumano2025 + " (514 steel)"),
            ["Plate Glass"] = new(0.03419, -0.02009, 0.3076, Oumano2025 + " (glass)")
        }),
        new Entry("I-131", 8.0207 * Day, 2.2, new(2.74, 5.59, 9.93, 25.9, 45.3), new Dictionary<string, Fit>
        {
            ["Lead"] = new(0.1082, 0.2072, 0.5385, Oumano2025),
            ["Concrete"] = new(0.02062, -0.01220, 0.4179, Oumano2025 + " (NW concrete)"),
            ["Steel"] = new(0.05786, -0.02574, 0.8742, Oumano2025 + " (514 steel)"),
            ["Plate Glass"] = new(0.02191, -0.01319, 0.4497, Oumano2025 + " (glass)")
        }),
        new Entry("Lu-177", 6.647 * Day, 0.181, new(0.542, 1.19, 2.11, 4.7, 8.46), new Dictionary<string, Fit>
        {
            ["Lead"] = new(0.3855, 1.071, 0.2822, Oumano2025),
            ["Gypsum Wallboard"] = new(0.009594, -0.003783, 0.3739, Oumano2025),
            ["Concrete"] = new(0.02477, -0.01173, 0.4404, Oumano2025 + " (NW concrete)"),
            ["Steel"] = new(0.0797, 2.243, 28.74, Oumano2025 + " (514 steel)"),
            ["Plate Glass"] = new(0.02456, -0.01197, 0.6480, Oumano2025 + " (glass)")
        }),
        new Entry("I-123", 13.27, 1.78, new(0.0667, 0.442, 1.12, 11.1, 27.1), None),
        new Entry("I-125", 59.40 * Day, 1.75, new(0.0211, 0.039, 0.0623, 0.124, 0.193), None),
        new Entry("In-111", 2.8047 * Day, 3.46, new(0.257, 0.95, 1.96, 4.82, 7.77), None),
        new Entry("Tl-201", 3.0421 * Day, 0.45, new(0.258, 0.52, 0.887, 1.94, 3.1), None),
        new Entry("Ga-67", 3.2617 * Day, 0.803, new(0.861, 2.23, 4.8, 13.9, 34), None),

        // Long-lived reference sources
        new Entry("Co-57", 271.74 * Day, 0.563, new(0.298, 0.533, 0.85, 2.39, 24), None),
        new Entry("Ba-133", 10.52 * Year, 3.04, new(0.819, 2.84, 5.65, 12.7, 19.9), None),
        new Entry("Cs-137", 30.1671 * Year, 3.43 * 0.9436, new(7.19, 13.7, 21.8, 41.5, 60.7), None,
            "Cs-137 photons come from Ba-137m: Γ is Ba-137m's × 0.9436 (branching to Ba-137m); lead layers are Ba-137m's."),
        new Entry("Co-60", 5.2713 * Year, 12.9, new(15.6, 28.8, 45.3, 84.7, 123), None),
        new Entry("Ir-192", 73.827 * Day, 4.6, new(2.67, 5.68, 10.5, 25.3, 42.1), None),
        new Entry("Am-241", 432.6 * Year, 0.749, new(0.00974, 0.0235, 0.106, 0.528, 0.948), None)
    };
}
