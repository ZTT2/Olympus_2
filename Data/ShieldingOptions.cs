using System.Linq;

namespace Olympus_2.Data;

/// <summary>Drop-down choices for the shielding design editor.</summary>
public static class ShieldingOptions
{
    public static readonly string[] DesignTypes =
        { "New Installation", "Renovation", "Equipment Replacement", "Verification Survey" };

    public static readonly string[] Statuses = { "Draft", "In Review", "Approved", "Archived" };

    public static readonly string[] BarrierTypes = { "Primary", "Secondary" };

    public static readonly string[] Materials =
        { "Lead", "Concrete", "Gypsum Wallboard", "Steel", "Plate Glass", "Wood", "Other" };

    /// <summary>Materials with Archer transmission parameters (everything except "Other").</summary>
    public static readonly string[] CalculationMaterials = Materials.Where(m => m != "Other").ToArray();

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
    /// (MRI and ultrasound are excluded; nuclear medicine uses a different methodology.)
    /// </summary>
    public static readonly string[] RadiographicModalities =
    {
        Modalities.XRayRoom, Modalities.XRayPortable, Modalities.FluoroRoom, Modalities.FluoroCArm,
        Modalities.FluoroMiniCArm, Modalities.FluoroCathLab, Modalities.CT, Modalities.MammoRoom,
        Modalities.MammoStereotactic
    };

    public static bool IsRadiographic(string? modality) =>
        RadiographicModalities.Any(m => Modalities.Is(modality, m));
}
