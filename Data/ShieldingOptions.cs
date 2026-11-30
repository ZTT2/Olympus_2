using System.Linq;

namespace Olympus_2.Data;

/// <summary>Drop-down choices for the shielding design editor.</summary>
public static class ShieldingOptions
{
    public static readonly string[] DesignTypes =
        { "New Installation", "Renovation", "Equipment Replacement", "Verification Survey" };

    public static readonly string[] Statuses = { "Draft", "In Review", "Approved", "Archived" };

    // Calculation methods: how a shielding design works out its required thicknesses.
    public const string MethodRadiographic = "NCRP 147 Radiographic";
    public const string MethodCt = "NCRP 147 CT";
    public const string MethodNuclearMedicine = "Nuclear Medicine (TG-108 method)";
    public const string MethodOutside = "Outside design (no calculation)";

    /// <summary>The calculation methods the design editor offers. A method is added here as its calculation is built.</summary>
    public static readonly string[] CalculationMethods =
        { MethodRadiographic, MethodCt, MethodNuclearMedicine, MethodOutside };

    /// <summary>The calculation method a design stored with none (older databases) uses.</summary>
    public static string EffectiveCalculationMethod(string? stored) =>
        string.IsNullOrWhiteSpace(stored) ? MethodRadiographic : stored;

    /// <summary>The default calculation method for a new design of a unit with this modality.</summary>
    public static string DefaultCalculationMethodFor(string? modality)
    {
        return
            Modalities.Is(modality, Modalities.CT) ? MethodCt :
            Modalities.Is(modality, Modalities.NMGammaCamera) || Modalities.Is(modality, Modalities.NMPET) ? MethodNuclearMedicine :
            MethodRadiographic;
    }

    public static readonly string[] BarrierTypes = { "Primary", "Secondary" };

    /// <summary>The barrier materials of the drop-down list (<see cref="ShieldingMaterials.All"/>), matched by exact spelling.</summary>
    public static readonly string[] Materials = ShieldingMaterials.All;

    /// <summary>Materials with Archer transmission parameters (everything except "Other").</summary>
    public static readonly string[] CalculationMaterials = Materials.Where(m => !ShieldingMaterials.Is(m, ShieldingMaterials.Other)).ToArray();

    /// <summary>Workload distributions as named in NCRP Report No. 147.</summary>
    public static readonly string[] WorkloadDistributions =
    {
        "Rad Room (all barriers)",
        "Rad Room (chest bucky)",
        "Rad Room (floor or other barriers)",
        "Fluoroscopy Tube (R&F room)",
        "Rad Tube (R&F room)",
        "Chest Room",
        "Mammography Room",
        "Cardiac Angiography",
        "Peripheral Angiography",
        "Neuroangiography",
        "Other"
    };

    /// <summary>
    /// Modalities that produce x-rays and therefore need a radiographic shielding design.
    /// (MRI and ultrasound are excluded; nuclear medicine uses a different methodology. Cabinet x-ray systems are
    /// self-shielded and have no room design.)
    /// </summary>
    public static readonly string[] RadiographicModalities =
    {
        Modalities.XRayRoom, Modalities.XRayPortable, Modalities.FluoroRoom, Modalities.FluoroCArm,
        Modalities.FluoroMiniCArm, Modalities.FluoroCathLab, Modalities.CT, Modalities.MammoRoom,
        Modalities.MammoStereotactic, Modalities.DentalIntraoral, Modalities.DentalPanoramic, Modalities.DentalCBCT,
        Modalities.DEXA
    };

    public static bool IsRadiographic(string? modality) =>
        RadiographicModalities.Any(m => Modalities.Is(modality, m));

    /// <summary>Modalities whose rooms need a shielding design: the radiographic ones plus gamma cameras and PET.</summary>
    public static readonly string[] ShieldedModalities =
        RadiographicModalities.Concat(new[] { Modalities.NMGammaCamera, Modalities.NMPET }).ToArray();

    public static bool IsShielded(string? modality) =>
        ShieldedModalities.Any(m => Modalities.Is(modality, m));
}

/// <summary>
/// The Shielding page's design-goals panel for a calculation method: NCRP 147 air kerma (mGy/wk) for radiographic and
/// CT designs (and when no design is selected), TG-108 effective dose (mSv/wk) for nuclear medicine, and no
/// values for outside designs, whose goals are the outside designer's.
/// </summary>
public sealed record DesignGoalSummary(string Title, string? Controlled, string? Uncontrolled, string Hint)
{
    public bool ShowValues => Controlled is not null;

    public static DesignGoalSummary For(string? calculationMethod) => ShieldingOptions.EffectiveCalculationMethod(calculationMethod) switch
    {
        ShieldingOptions.MethodNuclearMedicine => new("DESIGN GOALS (AAPM TG-108)", "P = 0.1 mSv/wk", "P = 0.02 mSv/wk",
            "Effective dose at the occupied point beyond each barrier; uncontrolled areas may also be held to 0.02 mSv in any one hour. Confirm against your state's regulations."),
        ShieldingOptions.MethodOutside => new("DESIGN GOALS", null, null,
            "Set by the outside designer; see their report. Olympus records this design without calculating it."),
        _ => new("DESIGN GOALS (NCRP 147)", "P = 0.1 mGy/wk", "P = 0.02 mGy/wk",
            "Air kerma at the occupied point beyond each barrier. Confirm against your state's regulations.")
    };
}
