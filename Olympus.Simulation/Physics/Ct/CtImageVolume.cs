namespace Olympus.Simulation.Physics.Ct;

/// <summary>A reconstructed axial CT volume in Hounsfield units, in the scanner frame (DICOM patient LPS).</summary>
/// <remarks>
/// Pixels are stored slice by slice, row by row: index = (slice * Rows + row) * Columns + column.
/// Rows run along +y (posterior) and columns along +x (patient left), so the image orientation is
/// (1, 0, 0, 0, 1, 0) and the DICOM writer can copy these fields without any flip.
/// <see cref="FirstPixelCentreMm"/> is the centre of pixel (row 0, column 0) of every slice in x and y;
/// <see cref="SliceCentresZMm"/> holds each slice's z (superior positive).
/// </remarks>
public sealed record CtImageVolume
{
    /// <summary>Number of columns (x).</summary>
    public required int Columns { get; init; }

    /// <summary>Number of rows (y).</summary>
    public required int Rows { get; init; }

    /// <summary>Centre-to-centre pixel spacing along x and y, mm.</summary>
    public required double PixelSpacingMm { get; init; }

    /// <summary>Nominal reconstructed slice thickness, mm.</summary>
    public required double SliceThicknessMm { get; init; }

    /// <summary>Scanner-frame x and y of the centre of pixel (row 0, column 0), mm.</summary>
    public required (double X, double Y) FirstPixelCentreMm { get; init; }

    /// <summary>Scanner-frame z of each slice centre, mm; its length is the slice count.</summary>
    public required IReadOnlyList<double> SliceCentresZMm { get; init; }

    /// <summary>Pixel values in HU, length Columns × Rows × slice count.</summary>
    public required float[] Hu { get; init; }

    /// <summary>Reconstruction method, e.g. "FBP" or "OS-SART".</summary>
    public required string Method { get; init; }

    /// <summary>Reconstruction kernel name, e.g. "Standard", "Bone" (empty for iterative without a kernel).</summary>
    public required string Kernel { get; init; }

    /// <summary>Display field of view, mm (Columns × PixelSpacingMm).</summary>
    public double FieldOfViewMm => Columns * PixelSpacingMm;

    /// <summary>Number of slices.</summary>
    public int SliceCount => SliceCentresZMm.Count;

    /// <summary>Pixel value at (slice, row, column).</summary>
    public float At(int slice, int row, int column) => Hu[(slice * Rows + row) * Columns + column];
}
