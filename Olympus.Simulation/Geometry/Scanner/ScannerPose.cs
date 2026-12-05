namespace Olympus.Simulation.Geometry.Scanner;

/// <summary>
/// How a patient's body lies in the scanner for each <see cref="ScannerPatientPosition"/> (D254): the rotation from the patient's own
/// frame (DICOM LPS: +x patient left, +y posterior, +z head) to the scanner frame (the LPS frame of a head-first supine patient: +x to the
/// left seen from the foot of the table, +y down towards the floor, +z into the gantry; for HFS the two are the same). Engines keep their models
/// in patient LPS and sample them through <see cref="ToScanner"/> (or its inverse), so no new volume is made for a pose.
/// <para>Prone turns the body 180° about its long axis; feet first turns it 180° about the vertical; decubitus left lies on the left
/// side (patient left points down), decubitus right on the right side. Gravity's effects (fluid levels, organ sag) are not modelled.</para>
/// </summary>
public static class ScannerPose
{
    /// <summary>The rotation taking patient LPS to the scanner frame for <paramref name="position"/>.</summary>
    public static Transform3 ToScanner(ScannerPatientPosition position) => position switch
    {
        // Rows: where the scanner's x, y, z come from in patient (x, y, z).
        ScannerPatientPosition.Hfs => Transform3.Identity,
        ScannerPatientPosition.Hfp => new Transform3(-1, 0, 0, 0, -1, 0, 0, 0, 1, Vec3.Zero),
        ScannerPatientPosition.Ffs => new Transform3(-1, 0, 0, 0, 1, 0, 0, 0, -1, Vec3.Zero),
        ScannerPatientPosition.Ffp => new Transform3(1, 0, 0, 0, -1, 0, 0, 0, -1, Vec3.Zero),
        // Decubitus left: patient left (+x) points down (scanner +y); patient posterior (+y) points to the scanner's −x.
        ScannerPatientPosition.Hfdl => new Transform3(0, -1, 0, 1, 0, 0, 0, 0, 1, Vec3.Zero),
        // Decubitus right: patient right (−x) points down; patient posterior points to the scanner's +x.
        ScannerPatientPosition.Hfdr => new Transform3(0, 1, 0, -1, 0, 0, 0, 0, 1, Vec3.Zero),
        _ => throw new ArgumentOutOfRangeException(nameof(position)),
    };

    /// <summary>The rotation taking the scanner frame back to patient LPS (where engines sample their models).</summary>
    public static Transform3 ToPatient(ScannerPatientPosition position) => ToScanner(position).Inverse();
}
