using System;
using System.Linq;

namespace Olympus_2.Data;

/// <summary>
/// Canonical modality names. The Add/Edit Unit combo boxes list exactly these strings, and the
/// Equipment Manager counts units against them. Legacy spellings written by earlier builds are
/// still recognised so existing rows are counted correctly.
/// </summary>
public static class Modalities
{
    public const string XRayRoom = "X-Ray (Room)";
    public const string XRayPortable = "X-Ray (Portable)";
    public const string XRayCabinet = "X-Ray (Cabinet)";
    public const string FluoroRoom = "Fluoroscopy (Room)";
    public const string FluoroCArm = "Fluoroscopy (C-Arm)";
    public const string FluoroMiniCArm = "Fluoroscopy (Mini C-Arm)";
    public const string FluoroCathLab = "Fluoroscopy (Cath Lab)";
    public const string CT = "CT";
    public const string MRI = "MRI";
    public const string Ultrasound = "Ultrasound";
    public const string MammoRoom = "Mammography (Room)";
    public const string MammoStereotactic = "Mammography (Stereotactic)";
    public const string MammoMonitor = "Mammography (Monitor)";
    public const string NMGammaCamera = "Nuclear Medicine (Gamma Camera)";
    public const string NMPET = "Nuclear Medicine (PET)";
    public const string DentalIntraoral = "Dental (Intraoral)";
    public const string DentalPanoramic = "Dental (Panoramic)";
    public const string DentalCBCT = "Dental (CBCT)";
    public const string DEXA = "Bone Densitometry (DEXA)";

    public static readonly string[] All =
    {
        XRayRoom, XRayPortable, FluoroRoom, FluoroCArm, FluoroMiniCArm, FluoroCathLab, CT, MRI,
        Ultrasound, MammoRoom, MammoStereotactic, MammoMonitor, NMGammaCamera, NMPET,
        XRayCabinet, DentalIntraoral, DentalPanoramic, DentalCBCT, DEXA
    };

    /// <summary>True when <paramref name="value"/> is <paramref name="modality"/> or one of its legacy spellings.</summary>
    public static bool Is(string? value, string modality)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;
        if (string.Equals(value, modality, StringComparison.OrdinalIgnoreCase))
            return true;

        string[] legacy = modality switch
        {
            MammoRoom => new[] { "Mammography" },
            MammoMonitor => new[] { "Mammography Monitor" },
            NMGammaCamera => new[] { "Gamma Camera" },
            NMPET => new[] { "PET" },
            _ => Array.Empty<string>()
        };
        return legacy.Any(l => string.Equals(value, l, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Maps a stored value (including legacy spellings) to its canonical name.</summary>
    public static string? Normalize(string? value) =>
        All.FirstOrDefault(m => Is(value, m)) ?? value;
}
