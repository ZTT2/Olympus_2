using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Geometry.Scanner;

/// <summary>Which way a topogram looks through the patient.</summary>
public enum TopogramView
{
    /// <summary>Tube above (12 o'clock for a supine patient), the image is a frontal view: x across, z along.</summary>
    AnteriorPosterior,
    /// <summary>Tube at the patient's side (3 or 9 o'clock): y across, z along.</summary>
    Lateral,
}

/// <summary>
/// A topogram (scout) as line integrals of attenuation through the patient (D260): one value per (across, along) pixel, the sum of
/// μ·length along the beam, μ from the CT number at an effective energy. Rows run from the head (row 0) to the feet. A parallel-beam
/// stand-in for the scanner's fan beam with the table moving: no magnification across, no scatter, no noise (the console adds those
/// it needs); good for planning, which is what a topogram is for.
/// </summary>
public sealed class TopogramImage
{
    public TopogramImage(int width, int height, double pixelMm, double topZMm, double leftMm, float[] lineIntegral)
    {
        Width = width; Height = height; PixelMm = pixelMm; TopZMm = topZMm; LeftMm = leftMm; LineIntegral = lineIntegral;
    }

    public int Width { get; }
    public int Height { get; }

    /// <summary>Pixel size across and along, mm.</summary>
    public double PixelMm { get; }

    /// <summary>The phantom-frame z of row 0's centre (the head end), mm; row r is at TopZMm − r · PixelMm.</summary>
    public double TopZMm { get; }

    /// <summary>The phantom-frame coordinate across (x for AP, y for lateral) of column 0's centre, mm.</summary>
    public double LeftMm { get; }

    /// <summary>Σ μ·Δl per pixel (dimensionless), row-major.</summary>
    public float[] LineIntegral { get; }

    public float At(int column, int row) => LineIntegral[row * Width + column];

    /// <summary>The phantom-frame z of a row, mm.</summary>
    public double ZOfRow(double row) => TopZMm - row * PixelMm;

    /// <summary>The row of a phantom-frame z.</summary>
    public double RowOfZ(double zMm) => (TopZMm - zMm) / PixelMm;

    /// <summary>
    /// The rows <paramref name="firstRow"/> to <paramref name="firstRow"/> + <paramref name="rowCount"/> − 1 (clamped to the image) as a
    /// topogram of their own (D277: a topogram covers only the length the protocol asks for); null when none of them is in the image.
    /// </summary>
    public TopogramImage? Rows(int firstRow, int rowCount)
    {
        int first = Math.Max(0, firstRow), last = Math.Min(Height - 1, firstRow + rowCount - 1);
        if (last < first) return null;
        var values = new float[(last - first + 1) * Width];
        Array.Copy(LineIntegral, first * Width, values, 0, values.Length);
        return new TopogramImage(Width, last - first + 1, PixelMm, ZOfRow(first), LeftMm, values);
    }
}

/// <summary>Projects a voxel phantom into a <see cref="TopogramImage"/> (D260).</summary>
public static class Topogram
{
    /// <summary>
    /// Water's linear attenuation at the effective energy of a 120 kV topogram, per mm (≈ 0.0195 mm⁻¹ near 65 keV; NIST XCOM water
    /// 0.0198 cm²/g at 65 keV × 1 g/cm³ ≈ 0.020 per mm, rounded down for the beam's hardening through the body).
    /// </summary>
    public const double WaterMuPerMm = 0.0195;

    /// <summary>
    /// The topogram of <paramref name="volume"/> seen from <paramref name="view"/>, sampled every <paramref name="pixelMm"/> (at least the
    /// voxel size). CT numbers below −1000 count as air; each voxel adds μ = μ_water · (1 + HU/1000) times its length along the beam.
    /// </summary>
    public static TopogramImage Project(CtVoxelVolume volume, TopogramView view, double pixelMm = 2.0, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(volume);
        var acrossVoxels = view == TopogramView.AnteriorPosterior ? volume.Nx : volume.Ny;
        var acrossMm = view == TopogramView.AnteriorPosterior ? volume.DxMm : volume.DyMm;
        var beamMm = view == TopogramView.AnteriorPosterior ? volume.DyMm : volume.DxMm;
        pixelMm = Math.Max(pixelMm, Math.Max(acrossMm, volume.DzMm));
        var width = Math.Max(1, (int)Math.Floor(acrossVoxels * acrossMm / pixelMm));
        var height = Math.Max(1, (int)Math.Floor(volume.Nz * volume.DzMm / pixelMm));
        var values = new float[width * height];
        int nx = volume.Nx, ny = volume.Ny;
        var hu = volume.Hu;
        var scale = WaterMuPerMm * beamMm;
        var po = new ParallelOptions { CancellationToken = ct };
        Parallel.For(0, height, po, row =>
        {
            // Row 0 is the head end: the highest z.
            var kLo = (int)Math.Floor((height - 1 - row) * pixelMm / volume.DzMm);
            var kHi = Math.Min(volume.Nz - 1, (int)Math.Floor((height - row) * pixelMm / volume.DzMm) - 1);
            if (kHi < kLo) kHi = kLo;
            for (var col = 0; col < width; col++)
            {
                var aLo = (int)Math.Floor(col * pixelMm / acrossMm);
                var aHi = Math.Min(acrossVoxels - 1, Math.Max(aLo, (int)Math.Floor((col + 1) * pixelMm / acrossMm) - 1));
                double sum = 0;
                var n = 0;
                for (var k = kLo; k <= kHi; k++)
                for (var a = aLo; a <= aHi; a++)
                {
                    double line = 0;
                    if (view == TopogramView.AnteriorPosterior)
                    {
                        long b = ((long)k * ny) * nx + a;
                        for (var j = 0; j < ny; j++) line += Math.Max(0, 1000 + hu[b + (long)j * nx]);
                    }
                    else
                    {
                        long b = ((long)k * ny + a) * nx;
                        for (var i = 0; i < nx; i++) line += Math.Max(0, 1000 + hu[b + i]);
                    }
                    sum += line;
                    n++;
                }
                values[row * width + col] = (float)(sum / Math.Max(1, n) / 1000 * scale);
            }
        });
        var o = volume.OriginMm;
        var top = o.Z + (volume.Nz - 1) * volume.DzMm - pixelMm / 2 + volume.DzMm / 2;
        var left = (view == TopogramView.AnteriorPosterior ? o.X : o.Y) + pixelMm / 2 - acrossMm / 2;
        return new TopogramImage(width, height, pixelMm, top, left, values);
    }
}
