using System;

namespace Olympus_2.Models.Imaging.Mpr;

/// <summary>Which of the three linked MPR planes.</summary>
public enum MprOrientation
{
    Axial,
    Coronal,
    Sagittal,
}

/// <summary>
/// The linked crosshair of the three MPR planes (D251): the point all three pass through, the rotation of the coronal and sagittal
/// planes about the patient's long axis (dragged in the axial pane) and the tilt of the axial plane about the left–right axis
/// (dragged in the sagittal pane). Patient axes are DICOM LPS: +X patient left (screen right), +Y posterior (screen down on an axial),
/// +Z superior (screen up on a coronal or sagittal). Rotation 0 and tilt 0 give the standard axial, coronal and sagittal planes.
/// </summary>
public sealed record MprCrosshair(MprVector Centre, double RotationDeg = 0, double TiltDeg = 0)
{
    private static readonly MprVector X = new(1, 0, 0), Y = new(0, 1, 0), Z = new(0, 0, 1);

    /// <summary>The largest rotation or tilt either way, degrees.</summary>
    public const double MaxAngleDeg = 85;

    /// <summary>This crosshair with the rotation and tilt kept within ±<see cref="MaxAngleDeg"/>.</summary>
    public MprCrosshair Clamped() => this with
    {
        RotationDeg = Math.Clamp(RotationDeg, -MaxAngleDeg, MaxAngleDeg),
        TiltDeg = Math.Clamp(TiltDeg, -MaxAngleDeg, MaxAngleDeg),
    };

    /// <summary>Screen right and screen down of <paramref name="o"/>'s plane.</summary>
    public (MprVector U, MprVector V) Axes(MprOrientation o)
    {
        var t = RotationDeg * Math.PI / 180;
        var p = TiltDeg * Math.PI / 180;
        var lateral = new MprVector(Math.Cos(t), Math.Sin(t), 0);
        var ap = new MprVector(-Math.Sin(t), Math.Cos(t), 0);
        return o switch
        {
            MprOrientation.Axial => (X, Y * Math.Cos(p) + Z * Math.Sin(p)),
            MprOrientation.Coronal => (lateral, -Z),
            _ => (ap, -Z),
        };
    }

    /// <summary>
    /// The plane of <paramref name="o"/> through the crosshair, <paramref name="sizePx"/> pixels square of <paramref name="pixelMm"/>,
    /// its centre moved within the plane by <paramref name="panMm"/> (screen right, screen down).
    /// </summary>
    public MprPlane Plane(MprOrientation o, double pixelMm, int sizePx, (double Right, double Down) panMm = default)
    {
        var (u, v) = Axes(o);
        return new MprPlane(Centre + u * panMm.Right + v * panMm.Down, u, v, pixelMm, sizePx, sizePx);
    }

    /// <summary>This crosshair moved by <paramref name="mm"/> along <paramref name="o"/>'s normal (paging through that pane).</summary>
    public MprCrosshair Paged(MprOrientation o, double mm)
    {
        var (u, v) = Axes(o);
        return this with { Centre = Centre + u.Cross(v).Normalised() * mm };
    }
}
