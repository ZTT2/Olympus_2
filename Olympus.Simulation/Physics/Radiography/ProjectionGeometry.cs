using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Physics.Radiography;

/// <summary>
/// The geometry of one planar radiograph in the scanner frame (patient LPS, mm): a point focal spot at <see cref="Source"/> and a flat
/// detector of <see cref="Columns"/> × <see cref="Rows"/> pixels of pitch <see cref="PitchMm"/>, centred at <see cref="PanelCentre"/>,
/// columns running along <see cref="U"/> and rows along <see cref="V"/> (orthogonal unit vectors). Pixel (0, 0) is the first column of
/// the first row; its centre sits half a pitch in from the panel corner.
/// </summary>
public sealed record ProjectionGeometry(Vec3 Source, Vec3 PanelCentre, Vec3 U, Vec3 V, double PitchMm, int Columns, int Rows)
{
    private const double UnitTolerance = 1e-9;

    /// <summary>The panel normal U × V; points away from the source for a valid geometry.</summary>
    public Vec3 Normal => U.Cross(V);

    /// <summary>Source-to-image distance (mm): from the focal spot to the panel plane along its normal.</summary>
    public double SourceToImageMm => (PanelCentre - Source).Dot(Normal);

    /// <summary>Panel width along U and height along V (mm).</summary>
    public (double WidthMm, double HeightMm) PanelSizeMm => (Columns * PitchMm, Rows * PitchMm);

    /// <summary>Number of pixels.</summary>
    public int PixelCount => Columns * Rows;

    /// <summary>Centre of pixel (<paramref name="column"/>, <paramref name="row"/>) in the scanner frame.</summary>
    public Vec3 PixelCentre(int column, int row) =>
        PanelCentre + U * ((column - (Columns - 1) / 2.0) * PitchMm) + V * ((row - (Rows - 1) / 2.0) * PitchMm);

    /// <summary>
    /// Where the line from the source through <paramref name="point"/> meets the panel plane, in fractional pixel coordinates (column,
    /// row; pixel centres at whole numbers). Null when the point is not strictly between the source plane and beyond it (behind the source).
    /// </summary>
    public (double Column, double Row)? ProjectToPixels(Vec3 point)
    {
        Vec3 n = Normal;
        Vec3 d = point - Source;
        double along = d.Dot(n);
        if (along <= 0.0) return null;
        Vec3 hit = Source + d * (SourceToImageMm / along);
        Vec3 r = hit - PanelCentre;
        return (r.Dot(U) / PitchMm + (Columns - 1) / 2.0, r.Dot(V) / PitchMm + (Rows - 1) / 2.0);
    }

    /// <summary>Throws when the axes are not orthogonal unit vectors, the sizes are not positive or the panel faces the source.</summary>
    public void Validate()
    {
        if (Columns < 1 || Rows < 1) throw new ArgumentException("The panel needs at least one pixel each way.");
        if (!(PitchMm > 0.0)) throw new ArgumentException("The pixel pitch must be positive.");
        if (Math.Abs(U.Length - 1.0) > UnitTolerance || Math.Abs(V.Length - 1.0) > UnitTolerance || Math.Abs(U.Dot(V)) > UnitTolerance)
            throw new ArgumentException("U and V must be orthogonal unit vectors.");
        if (!(SourceToImageMm > 0.0)) throw new ArgumentException("The panel must face away from the source (U × V pointing from the source to the panel).");
    }

    /// <summary>
    /// An anterior-posterior view of a supine patient in LPS: the source anterior (−y) on the line through <paramref name="centre"/>, the
    /// panel posterior at <paramref name="panelY"/> (mm), <paramref name="sourceToImageMm"/> apart; columns run along +x (patient left)
    /// and rows along −z (head at the top row), see <see cref="RadiographOrientation"/>.
    /// </summary>
    public static ProjectionGeometry AnteriorPosterior(Vec3 centre, double panelY, double sourceToImageMm, double pitchMm, int columns, int rows)
    {
        // U × V must point +y (source anterior, panel posterior): x × (−z) = −(x × z) = −(−y) = +y.
        var panelCentre = new Vec3(centre.X, panelY, centre.Z);
        var source = new Vec3(centre.X, panelY - sourceToImageMm, centre.Z);
        var g = new ProjectionGeometry(source, panelCentre, new Vec3(1, 0, 0), new Vec3(0, 0, -1), pitchMm, columns, rows);
        g.Validate();
        return g;
    }
}

/// <summary>How a radiograph's pixel grid maps to the patient, for display and DICOM (Patient Orientation, image orientation).</summary>
public static class RadiographOrientation
{
    /// <summary>
    /// DICOM Patient Orientation (0020,0020) of an <see cref="ProjectionGeometry.AnteriorPosterior"/> image as stored: columns increase
    /// towards the patient's left ("L") and rows towards the feet ("F"). An AP chest is conventionally displayed with the patient's
    /// right on the viewer's left, which this storage order gives directly.
    /// </summary>
    public const string AnteriorPosteriorPatientOrientation = "L\\F";
}
