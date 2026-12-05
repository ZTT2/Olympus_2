using System;
using System.Threading;
using System.Threading.Tasks;

namespace Olympus_2.Models.Imaging.Mpr;

/// <summary>
/// Samples a volume on a plane (D251): one value per pixel, or a slab of samples across the plane combined by
/// <see cref="MprSlabMode"/>. The result is an ordinary <see cref="ImageFrame"/> with pixel spacing, position and orientation, so the
/// viewer's window/level, measurements and ROI statistics work on it unchanged. Pure; runs on worker threads.
/// </summary>
public static class MprRenderer
{
    /// <summary>The value given to pixels outside the volume (below air on CT).</summary>
    public const float Outside = -1024;

    /// <summary>
    /// Renders <paramref name="plane"/> through <paramref name="volume"/>. A slab thinner than the volume's smallest voxel is one sample;
    /// a thicker one takes samples about one voxel apart across it.
    /// </summary>
    public static ImageFrame Render(MprVolume volume, MprPlane plane, double slabMm = 0, MprSlabMode mode = MprSlabMode.Average,
        CancellationToken ct = default) => Render(volume, plane, slabMm, mode, null, ct);

    /// <summary>As <see cref="Render(MprVolume, MprPlane, double, MprSlabMode, CancellationToken)"/>, giving the frame the series'
    /// stored window (centre, width) so the viewer opens it in the same window as the slices.</summary>
    public static ImageFrame Render(MprVolume volume, MprPlane plane, double slabMm, MprSlabMode mode, (double Centre, double Width)? headerWindow,
        CancellationToken ct = default)
    {
        var step = volume.MinSpacingMm;
        var samples = slabMm > step ? (int)Math.Ceiling(slabMm / step) + 1 : 1;
        var offsets = new double[samples];
        for (var s = 0; s < samples; s++) offsets[s] = samples == 1 ? 0 : -slabMm / 2 + slabMm * s / (samples - 1);
        var normal = plane.Normal;
        var tl = plane.TopLeft;
        int w = plane.Width, h = plane.Height;
        var values = new float[w * h];
        var po = new ParallelOptions { CancellationToken = ct };
        Parallel.For(0, h, po, y =>
        {
            var rowStart = tl + plane.V * (y * plane.PixelMm);
            for (var x = 0; x < w; x++)
            {
                var p = rowStart + plane.U * (x * plane.PixelMm);
                values[y * w + x] = samples == 1 ? volume.Sample(p, Outside) : Slab(volume, p, normal, offsets, mode);
            }
        });
        return new ImageFrame(w, h, values)
        {
            RowSpacingMm = plane.PixelMm,
            ColumnSpacingMm = plane.PixelMm,
            Position = tl.ToArray(),
            Orientation = new[] { plane.U.X, plane.U.Y, plane.U.Z, plane.V.X, plane.V.Y, plane.V.Z },
            Units = volume.Units,
            HeaderWindowCentre = headerWindow?.Centre,
            HeaderWindowWidth = headerWindow?.Width,
        };
    }

    private static float Slab(MprVolume volume, MprVector p, MprVector normal, double[] offsets, MprSlabMode mode)
    {
        double acc = mode switch { MprSlabMode.Maximum => double.MinValue, MprSlabMode.Minimum => double.MaxValue, _ => 0 };
        var n = 0;
        foreach (var o in offsets)
        {
            var v = volume.Sample(p + normal * o, float.NaN);
            if (float.IsNaN(v)) continue;
            n++;
            acc = mode switch { MprSlabMode.Maximum => Math.Max(acc, v), MprSlabMode.Minimum => Math.Min(acc, v), _ => acc + v };
        }
        if (n == 0) return Outside;
        return (float)(mode == MprSlabMode.Average ? acc / n : acc);
    }
}
