using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Imaging.Mpr;

/// <summary>
/// One series as a volume for multiplanar reformat (D251): its frames on their own grid (no resampling), stored as 16-bit numbers
/// with a slope and intercept, and the grid's place in patient space. Built once per series; sampled with trilinear interpolation.
/// </summary>
public sealed class MprVolume
{
    private readonly short[] _data;

    private MprVolume(short[] data, int width, int height, int depth, double slope, double intercept, MprVector origin,
        MprVector row, MprVector column, MprVector slice, double dx, double dy, double dz, string units)
    {
        _data = data;
        Width = width; Height = height; Depth = depth;
        Slope = slope; Intercept = intercept;
        Origin = origin; RowDirection = row; ColumnDirection = column; SliceDirection = slice;
        ColumnSpacingMm = dx; RowSpacingMm = dy; SliceSpacingMm = dz;
        Units = units;
    }

    /// <summary>Voxels across a row (columns), down a column (rows) and slices.</summary>
    public int Width { get; }
    public int Height { get; }
    public int Depth { get; }

    /// <summary>Stored value × slope + intercept = modality value (HU on CT).</summary>
    public double Slope { get; }
    public double Intercept { get; }

    /// <summary>Patient position of the first voxel's centre.</summary>
    public MprVector Origin { get; }

    /// <summary>Unit direction along a row (increasing column), along a column (increasing row) and from slice to slice.</summary>
    public MprVector RowDirection { get; }
    public MprVector ColumnDirection { get; }
    public MprVector SliceDirection { get; }

    /// <summary>Voxel size, mm: between columns, between rows, between slices.</summary>
    public double ColumnSpacingMm { get; }
    public double RowSpacingMm { get; }
    public double SliceSpacingMm { get; }

    /// <summary>"HU" on CT, otherwise empty.</summary>
    public string Units { get; }

    /// <summary>Bytes held by the voxels.</summary>
    public long SizeBytes => (long)_data.Length * sizeof(short);

    /// <summary>The smallest voxel size, mm (the natural sampling step).</summary>
    public double MinSpacingMm => Math.Min(SliceSpacingMm, Math.Min(ColumnSpacingMm, RowSpacingMm));

    /// <summary>The patient position of the volume's centre.</summary>
    public MprVector Centre => PatientAt((Width - 1) / 2.0, (Height - 1) / 2.0, (Depth - 1) / 2.0);

    /// <summary>The patient position of voxel coordinates (i column, j row, k slice; voxel centres at whole numbers).</summary>
    public MprVector PatientAt(double i, double j, double k) =>
        Origin + RowDirection * (i * ColumnSpacingMm) + ColumnDirection * (j * RowSpacingMm) + SliceDirection * (k * SliceSpacingMm);

    /// <summary>The modality value at a voxel.</summary>
    public double ValueAt(int i, int j, int k) => _data[((long)k * Height + j) * Width + i] * Slope + Intercept;

    /// <summary>The modality value at a patient position (trilinear), or <paramref name="outside"/> beyond the grid.</summary>
    public float Sample(MprVector p, float outside)
    {
        var d = p - Origin;
        var x = d.Dot(RowDirection) / ColumnSpacingMm;
        var y = d.Dot(ColumnDirection) / RowSpacingMm;
        var z = d.Dot(SliceDirection) / SliceSpacingMm;
        return SampleIndex(x, y, z, outside);
    }

    /// <summary>The modality value at voxel coordinates (trilinear), or <paramref name="outside"/> beyond the grid.</summary>
    public float SampleIndex(double x, double y, double z, float outside)
    {
        if (x < -0.5 || y < -0.5 || z < -0.5 || x > Width - 0.5 || y > Height - 0.5 || z > Depth - 0.5) return outside;
        x = Math.Clamp(x, 0, Width - 1); y = Math.Clamp(y, 0, Height - 1); z = Math.Clamp(z, 0, Depth - 1);
        int i0 = (int)x, j0 = (int)y, k0 = (int)z;
        int i1 = Math.Min(i0 + 1, Width - 1), j1 = Math.Min(j0 + 1, Height - 1), k1 = Math.Min(k0 + 1, Depth - 1);
        double fx = x - i0, fy = y - j0, fz = z - k0;
        long plane = (long)Width * Height;
        long b0 = k0 * plane, b1 = k1 * plane;
        double c00 = Lerp(_data[b0 + j0 * Width + i0], _data[b0 + j0 * Width + i1], fx);
        double c10 = Lerp(_data[b0 + j1 * Width + i0], _data[b0 + j1 * Width + i1], fx);
        double c01 = Lerp(_data[b1 + j0 * Width + i0], _data[b1 + j0 * Width + i1], fx);
        double c11 = Lerp(_data[b1 + j1 * Width + i0], _data[b1 + j1 * Width + i1], fx);
        double v = Lerp(Lerp(c00, c10, fy), Lerp(c01, c11, fy), fz);
        return (float)(v * Slope + Intercept);
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    /// <summary>
    /// Builds a volume from a series' frames in viewer order, or says why it can't: fewer than 3 frames, colour, frames of different
    /// sizes or orientations, no position or spacing, uneven slice spacing (more than 2 % or 0.05 mm off) or a tilted gantry (slices
    /// not stacked along their normal).
    /// </summary>
    public static MprVolumeBuild Build(IReadOnlyList<ImageFrame> frames)
    {
        if (frames.Count < 3) return Refuse("MPR needs a series of at least 3 slices.");
        var f0 = frames[0];
        if (frames.Any(f => f.IsColour)) return Refuse("MPR works on greyscale series only.");
        if (frames.Any(f => f.Width != f0.Width || f.Height != f0.Height)) return Refuse("The slices are not all the same size.");
        if (frames.Any(f => !f.HasSpacing || f.Position is not { Length: 3 } || f.Orientation is not { Length: 6 }))
            return Refuse("The series has no slice positions, so it can't be reformatted.");
        var o = f0.Orientation!;
        if (frames.Any(f => f.Orientation!.Zip(o, (a, b) => Math.Abs(a - b)).Max() > 1e-3))
            return Refuse("The slices do not all face the same way.");
        if (frames.Any(f => Math.Abs(f.ColumnSpacingMm!.Value - f0.ColumnSpacingMm!.Value) > 1e-3 || Math.Abs(f.RowSpacingMm!.Value - f0.RowSpacingMm!.Value) > 1e-3))
            return Refuse("The slices have different pixel sizes.");

        var row = new MprVector(o[0], o[1], o[2]).Normalised();
        var col = new MprVector(o[3], o[4], o[5]).Normalised();
        var normal = row.Cross(col).Normalised();
        var p0 = MprVector.From(f0.Position!);
        var steps = new double[frames.Count - 1];
        for (var k = 1; k < frames.Count; k++)
        {
            var step = MprVector.From(frames[k].Position!) - MprVector.From(frames[k - 1].Position!);
            var along = step.Dot(normal);
            if (Math.Abs(along) < 1e-6) return Refuse("Two slices share a position.");
            if ((step - normal * along).Length > Math.Max(0.05, 0.02 * Math.Abs(along)))
                return Refuse("The slices are tilted (gantry tilt), so they can't be reformatted yet.");
            steps[k - 1] = along;
        }
        var mean = steps.Average();
        if (steps.Any(s => Math.Abs(s - mean) > Math.Max(0.05, 0.02 * Math.Abs(mean))))
            return Refuse("The slice spacing is uneven, so the series can't be reformatted.");
        var sliceDir = mean < 0 ? -normal : normal;

        float min = float.MaxValue, max = float.MinValue;
        var integer = true;
        foreach (var f in frames)
        {
            foreach (var v in f.Values) { if (v < min) min = v; if (v > max) max = v; }
            integer &= f.IsIntegerValued;
        }
        double slope = 1, intercept = 0;
        if (!integer)
        {
            var range = max - min;
            slope = range > 0 ? range / 65535.0 : 1;
            intercept = min + 32768 * slope;
        }
        int w = f0.Width, h = f0.Height, d = frames.Count;
        var data = new short[(long)w * h * d];
        for (var k = 0; k < d; k++)
        {
            var src = frames[k].Values;
            var off = (long)k * w * h;
            if (integer)
                for (var n = 0; n < src.Length; n++) data[off + n] = (short)src[n];
            else
                for (var n = 0; n < src.Length; n++) data[off + n] = (short)Math.Clamp(Math.Round((src[n] - intercept) / slope), short.MinValue, short.MaxValue);
        }
        return new MprVolumeBuild(new MprVolume(data, w, h, d, slope, intercept, p0, row, col, sliceDir,
            f0.ColumnSpacingMm!.Value, f0.RowSpacingMm!.Value, Math.Abs(mean), f0.Units), null);
    }

    private static MprVolumeBuild Refuse(string why) => new(null, why);
}

/// <summary>The result of <see cref="MprVolume.Build"/>: the volume, or the sentence that says why there is none.</summary>
public sealed record MprVolumeBuild(MprVolume? Volume, string? Refusal);
