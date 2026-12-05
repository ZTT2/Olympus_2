using Olympus.Simulation.Phantoms;

namespace Olympus.Simulation.Geometry.Scanner;

/// <summary>
/// How the patient lies on the table, as set at the gantry and on the console (DICOM Patient Position, 0018,5100). The engines image
/// supine patients only today (<see cref="ScannerPatientPositions.ImagingOrientation"/>).
/// </summary>
public enum ScannerPatientPosition
{
    /// <summary>Head first, supine.</summary>
    Hfs,
    /// <summary>Feet first, supine.</summary>
    Ffs,
    /// <summary>Head first, prone.</summary>
    Hfp,
    /// <summary>Feet first, prone.</summary>
    Ffp,
    /// <summary>Head first, decubitus left.</summary>
    Hfdl,
    /// <summary>Head first, decubitus right.</summary>
    Hfdr,
}

/// <summary>Codes, labels and checks for <see cref="ScannerPatientPosition"/>.</summary>
public static class ScannerPatientPositions
{
    /// <summary>All positions in the order the gantry panel shows them.</summary>
    public static IReadOnlyList<ScannerPatientPosition> All { get; } = Enum.GetValues<ScannerPatientPosition>();

    /// <summary>The DICOM code string (HFS, FFS, HFP, FFP, HFDL, HFDR).</summary>
    public static string DicomCode(ScannerPatientPosition p) => p.ToString().ToUpperInvariant();

    /// <summary>True when the head enters the gantry first.</summary>
    public static bool IsHeadFirst(ScannerPatientPosition p) => p != ScannerPatientPosition.Ffs && p != ScannerPatientPosition.Ffp;

    /// <summary>The supine orientation the engines image, or null for prone and decubitus (not imaged yet).</summary>
    public static PatientOrientation? ImagingOrientation(ScannerPatientPosition p) => p switch
    {
        ScannerPatientPosition.Hfs => PatientOrientation.HeadFirst,
        ScannerPatientPosition.Ffs => PatientOrientation.FeetFirst,
        _ => null,
    };

    /// <summary>
    /// The check before a scan: the console's position must match the gantry's, or the images would be labelled the wrong way round.
    /// Returns null when they match, else the sentence to show.
    /// </summary>
    public static string? MismatchWarning(ScannerPatientPosition console, ScannerPatientPosition gantry) =>
        console == gantry ? null
            : $"The console has {DicomCode(console)}; the patient lies {DicomCode(gantry)}. The images would be labelled the wrong way round.";
}
