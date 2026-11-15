using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Phantoms;

/// <summary>Which end of the phantom enters the gantry first.</summary>
public enum PatientOrientation
{
    /// <summary>Head first: the phantom's +z keeps its direction.</summary>
    HeadFirst,
    /// <summary>Feet first: the phantom is turned 180° about the vertical (y) axis, so x and z change sign.</summary>
    FeetFirst,
}

/// <summary>
/// The phantom's placement for one simulated study (not part of the phantom): offset (mm), rotation about z (degrees,
/// counter-clockwise seen from +z) and head-first/feet-first.
/// </summary>
public sealed record PhantomPlacement(double OffsetXMm, double OffsetYMm, double OffsetZMm, double RotationZDeg, PatientOrientation Orientation)
{
    private const double HalfTurnDeg = 180.0;

    /// <summary>Centred, unrotated, head first.</summary>
    public static PhantomPlacement Default { get; } = new(0, 0, 0, 0, PatientOrientation.HeadFirst);

    /// <summary>Phantom frame to scanner frame: rotate about z, then turn for feet-first, then offset (p' = T · R_orient · R_z · p).</summary>
    public Transform3 ToTransform()
    {
        Transform3 rz = Transform3.FromAxisAngle(new Vec3(0, 0, 1), RotationZDeg * TransformSpec.DegToRad);
        Transform3 orient = Orientation == PatientOrientation.FeetFirst
            ? Transform3.FromAxisAngle(new Vec3(0, 1, 0), HalfTurnDeg * TransformSpec.DegToRad)
            : Transform3.Identity;
        return Transform3.FromTranslation(new Vec3(OffsetXMm, OffsetYMm, OffsetZMm)) * orient * rz;
    }
}
