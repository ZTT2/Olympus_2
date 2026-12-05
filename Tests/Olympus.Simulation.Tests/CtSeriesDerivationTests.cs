using Olympus.Simulation.Geometry;
using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Tests;

/// <summary>Series from one thin acquisition (D255): thicker axial slices and multiplanar reformats.</summary>
public sealed class CtSeriesDerivationTests
{
    /// <summary>A 40 × 40 × 40 volume of 1 mm slices, 1 mm pixels, centred on the origin: HU = <paramref name="hu"/>(x, y, z).</summary>
    private static CtImageVolume Volume(Func<double, double, double, double> hu, int n = 40, double dz = 1.0)
    {
        var values = new float[n * n * n];
        double x0 = -(n - 1) / 2.0;
        double[] z = [.. Enumerable.Range(0, n).Select(k => x0 * dz + k * dz)];
        for (int k = 0; k < n; k++)
            for (int r = 0; r < n; r++)
                for (int c = 0; c < n; c++) values[(k * n + r) * n + c] = (float)hu(x0 + c, x0 + r, z[k]);
        return new CtImageVolume
        {
            Columns = n, Rows = n, PixelSpacingMm = 1, SliceThicknessMm = dz, FirstPixelCentreMm = (x0, x0), SliceCentresZMm = z, Hu = values,
            Method = "FBP", Kernel = "Standard",
        };
    }

    [Fact]
    public void Thick_slices_average_the_thin_ones_and_keep_a_linear_ramp()
    {
        CtImageVolume thin = Volume((x, y, z) => 10 * z);
        CtImageVolume thick = CtSeriesDerivation.Thicker(thin, 5, 5);
        Assert.Equal(5, thick.SliceThicknessMm);
        Assert.True(thick.SliceCount >= 4, thick.SliceCount.ToString());
        for (int s = 0; s < thick.SliceCount; s++) Assert.Equal(10 * thick.SliceCentresZMm[s], thick.At(s, 20, 20), 1e-2);
        Assert.Equal(5.0, thick.SliceCentresZMm[1] - thick.SliceCentresZMm[0], 9);
        Assert.Same(thin, CtSeriesDerivation.Thicker(thin, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => CtSeriesDerivation.Thicker(thin, 0.5, 1));
    }

    [Fact]
    public void Thick_slices_lower_white_noise_as_the_square_root_of_the_slices_averaged()
    {
        var rng = new Random(3);
        CtImageVolume thin = Volume((x, y, z) => rng.NextDouble() < 0.5 ? -10 : 10, 40);
        CtImageVolume thick = CtSeriesDerivation.Thicker(thin, 5, 5);
        double Sd(CtImageVolume v, int s)
        {
            var values = Enumerable.Range(0, v.Rows * v.Columns).Select(i => (double)v.Hu[s * v.Rows * v.Columns + i]).ToArray();
            double m = values.Average();
            return Math.Sqrt(values.Average(x => (x - m) * (x - m)));
        }
        double ratio = Sd(thin, 20) / Sd(thick, thick.SliceCount / 2);
        Assert.InRange(ratio, 1.8, 2.8);   // about sqrt(5 mm / 1 mm) = 2.2 for a Gaussian profile
    }

    [Fact]
    public void A_coronal_reformat_shows_the_volume_with_the_head_up_and_the_patient_left_on_the_right()
    {
        // HU = 100 where x > 0 (patient left) and z > 5 (superior), else 0
        CtImageVolume axial = Volume((x, y, z) => x > 0 && z > 5 ? 100 : 0);
        CtReformat coronal = CtSeriesDerivation.Reformat(axial, ReformatPlane.Coronal, 1, 1);
        Assert.Equal(new Vec3(0, 1, 0), coronal.Plane.Normal);
        CtImageVolume img = coronal.Images;
        int mid = img.SliceCount / 2;
        // top-right of the image is superior and patient-left: 100; bottom-left is 0
        Assert.Equal(100f, img.At(mid, 2, img.Columns - 3), 1);
        Assert.Equal(0f, img.At(mid, img.Rows - 3, 2), 1);
        // the first pixel's position: the image's top-left = patient right, superior
        Vec3 p = coronal.FirstPixelCentresMm[mid];
        Assert.True(p.X < 0 && p.Z > 0, p.ToString());
        Assert.Equal(img.SliceCount, coronal.FirstPixelCentresMm.Count);
    }

    [Fact]
    public void An_oblique_plane_stays_orthonormal()
    {
        ReformatPlane p = ReformatPlane.Oblique(ReformatPlane.Sagittal, 20, 10);
        Vec3 u = p.RowDirection, v = p.ColumnDirection, n = p.Normal;
        Assert.Equal(1.0, u.X * u.X + u.Y * u.Y + u.Z * u.Z, 9);
        Assert.Equal(1.0, v.X * v.X + v.Y * v.Y + v.Z * v.Z, 9);
        Assert.Equal(0.0, u.X * v.X + u.Y * v.Y + u.Z * v.Z, 9);
        Assert.Equal(1.0, n.X * n.X + n.Y * n.Y + n.Z * n.Z, 9);
        CtReformat r = CtSeriesDerivation.Reformat(Volume((x, y, z) => 0), p, 2, 2);
        Assert.True(r.Images.SliceCount > 5);
    }
}
