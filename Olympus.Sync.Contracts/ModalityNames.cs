namespace Olympus.Sync.Contracts;

/// <summary>
/// The unit modality names and their groups, for the sync service and the app's client pages (the same names as the app's
/// <c>Modalities</c> and <c>ModalityGroup</c>; a test keeps them equal).
/// </summary>
public static class ModalityNames
{
    /// <summary>The groups in the order of the Resources page, each with its unit modalities.</summary>
    public static IReadOnlyList<(string Group, IReadOnlyList<string> Modalities)> Groups { get; } =
    [
        ("X-Ray", ["X-Ray (Room)", "X-Ray (Portable)", "X-Ray (Cabinet)"]),
        ("Fluoroscopy", ["Fluoroscopy (Room)", "Fluoroscopy (C-Arm)", "Fluoroscopy (Mini C-Arm)", "Fluoroscopy (Cath Lab)"]),
        ("CT", ["CT"]),
        ("MRI", ["MRI"]),
        ("Ultrasound", ["Ultrasound"]),
        ("Mammography", ["Mammography (Room)", "Mammography (Stereotactic)", "Mammography (Monitor)"]),
        ("Nuclear Medicine", ["Nuclear Medicine (Gamma Camera)", "Nuclear Medicine (PET)"]),
        ("Dental", ["Dental (Intraoral)", "Dental (Panoramic)", "Dental (CBCT)"]),
        ("Bone Densitometry", ["Bone Densitometry (DEXA)"])
    ];

    public static IReadOnlyList<string> All { get; } = [.. Groups.SelectMany(g => g.Modalities)];

    /// <summary>The Resources tab for documents that are about no modality.</summary>
    public const string General = "General";

    /// <summary>The spellings earlier builds wrote, and the short name of the clinical protocols (<c>MR</c>).</summary>
    private static readonly Dictionary<string, string> Legacy = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Mammography Monitor"] = "Mammography (Monitor)", ["Gamma Camera"] = "Nuclear Medicine (Gamma Camera)",
        ["PET"] = "Nuclear Medicine (PET)", ["MR"] = "MRI"
    };

    /// <summary>The canonical name of a unit modality (any spelling), or null when it is none.</summary>
    public static string? Canonical(string? value)
    {
        if (value?.Trim() is not { Length: > 0 } text) return null;
        return All.FirstOrDefault(m => string.Equals(m, text, StringComparison.OrdinalIgnoreCase)) ?? Legacy.GetValueOrDefault(text);
    }

    /// <summary>The unit modalities a stored value stands for: one modality, every modality of a group's name, or none when it is not known.</summary>
    public static IReadOnlyList<string> Covered(string? value)
    {
        if (value?.Trim() is not { Length: > 0 } text) return [];
        if (Groups.FirstOrDefault(g => string.Equals(g.Group, text, StringComparison.OrdinalIgnoreCase)) is { Modalities: { } all }) return all;
        return Canonical(text) is { } one ? [one] : [];
    }
}
