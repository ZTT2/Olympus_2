using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Phantoms;

/// <summary>Which end of the phantom enters the gantry first (the phantom lies supine either way).</summary>
public enum PatientOrientation
{
    /// <summary>Head first supine (HFS): phantom (x, y, z) maps to scanner (x, −y, z).</summary>
    HeadFirst,
    /// <summary>
    /// Feet first supine (FFS): phantom (x, y, z) maps to scanner (x, −y, z), the same as HFS. LPS is attached to the patient (here the
    /// phantom), so the patient-frame image does not change; FFS only changes the PatientPosition tag (and, for an axial full rotation,
    /// nothing physical).
    /// </summary>
    FeetFirst,
}

/// <summary>
/// The phantom's placement for one simulated study (not part of the phantom): offset (mm), rotation about z (degrees,
/// counter-clockwise seen from +z, in the scanner frame) and head-first/feet-first.
/// <para>Frames (mm). <b>Phantom frame</b>: x right and y up as displayed for a head-first-supine set-up (+y anterior), z along the
/// phantom axis (ACR: module 1 at 0, module 4, the "head" end, at +120). <b>Scanner frame</b>: DICOM patient LPS for the study's patient
/// position: +x patient left (display right), +y posterior (display down), +z superior (towards the phantom's head end, ACR module 4).
/// LPS is attached to the patient, so HFS and FFS give the same patient-frame image. The projector, the reconstruction grid and the
/// DICOM writer all work in the scanner frame; <see cref="ToTransform"/> is the only place where the phantom-to-scanner y flip happens.</para>
/// </summary>
public sealed record PhantomPlacement(double OffsetXMm, double OffsetYMm, double OffsetZMm, double RotationZDeg, PatientOrientation Orientation)
{
    /// <summary>Centred, unrotated, head first.</summary>
    public static PhantomPlacement Default { get; } = new(0, 0, 0, 0, PatientOrientation.HeadFirst);

    /// <summary>
    /// Phantom frame to scanner frame: the y flip (x, −y, z) for both HFS and FFS (LPS is the patient's own frame, so the patient position
    /// does not change it), then rotate about the scanner z axis, then offset: p' = T · R_z · F · p. The flip is a reflection, so the
    /// transform is orthogonal but not a pure rotation.
    /// </summary>
    public Transform3 ToTransform()
    {
        Transform3 flip = new(1, 0, 0, 0, -1, 0, 0, 0, 1, Vec3.Zero);
        Transform3 rz = Transform3.FromAxisAngle(new Vec3(0, 0, 1), RotationZDeg * TransformSpec.DegToRad);
        return Transform3.FromTranslation(new Vec3(OffsetXMm, OffsetYMm, OffsetZMm)) * rz * flip;
    }
}
