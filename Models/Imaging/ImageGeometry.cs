using System;

namespace Olympus_2.Models.Imaging;

/// <summary>A position in image pixel coordinates (x = column, y = row; pixel centres at +0.5).</summary>
public readonly record struct PixelPoint(double X, double Y);

/// <summary>Conversions between pixels and patient millimetres, distances and angles.</summary>
public static class ImageGeometry
{
    /// <summary>Distance in mm, or null when the image has no pixel spacing.</summary>
    public static double? DistanceMm(ImageFrame f, PixelPoint a, PixelPoint b)
    {
        if (!f.HasSpacing) return null;
        var dx = (b.X - a.X) * f.ColumnSpacingMm!.Value;
        var dy = (b.Y - a.Y) * f.RowSpacingMm!.Value;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    public static double DistancePixels(PixelPoint a, PixelPoint b) =>
        Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));

    /// <summary>The angle at <paramref name="vertex"/> in degrees, measured in mm when spacing is known.</summary>
    public static double AngleDegrees(PixelPoint a, PixelPoint vertex, PixelPoint b, ImageFrame f)
    {
        var sx = f.HasSpacing ? f.ColumnSpacingMm!.Value : 1;
        var sy = f.HasSpacing ? f.RowSpacingMm!.Value : 1;
        var ux = (a.X - vertex.X) * sx; var uy = (a.Y - vertex.Y) * sy;
        var vx = (b.X - vertex.X) * sx; var vy = (b.Y - vertex.Y) * sy;
        var lu = Math.Sqrt(ux * ux + uy * uy); var lv = Math.Sqrt(vx * vx + vy * vy);
        if (lu == 0 || lv == 0) return 0;
        var cos = Math.Clamp((ux * vx + uy * vy) / (lu * lv), -1, 1);
        return Math.Acos(cos) * 180 / Math.PI;
    }

    /// <summary>
    /// Patient coordinates (mm) of a pixel position; null without spacing, position or orientation. Image Position
    /// (Patient) is the centre of the first pixel, which is pixel coordinate (0.5, 0.5).
    /// </summary>
    public static double[]? ToPatient(ImageFrame f, PixelPoint p)
    {
        if (!f.HasSpacing || f.Position is not { Length: 3 } pos || f.Orientation is not { Length: 6 } o) return null;
        var dx = (p.X - 0.5) * f.ColumnSpacingMm!.Value;
        var dy = (p.Y - 0.5) * f.RowSpacingMm!.Value;
        return new[]
        {
            pos[0] + dx * o[0] + dy * o[3],
            pos[1] + dx * o[1] + dy * o[4],
            pos[2] + dx * o[2] + dy * o[5],
        };
    }

    /// <summary>The pixel position of a patient point projected onto this image's plane.</summary>
    public static PixelPoint? FromPatient(ImageFrame f, double[] patient)
    {
        if (!f.HasSpacing || f.Position is not { Length: 3 } pos || f.Orientation is not { Length: 6 } o || patient.Length != 3) return null;
        var d0 = patient[0] - pos[0]; var d1 = patient[1] - pos[1]; var d2 = patient[2] - pos[2];
        var x = (d0 * o[0] + d1 * o[1] + d2 * o[2]) / f.ColumnSpacingMm!.Value + 0.5;
        var y = (d0 * o[3] + d1 * o[4] + d2 * o[5]) / f.RowSpacingMm!.Value + 0.5;
        return new PixelPoint(x, y);
    }

    /// <summary>Position of the image plane along its normal (row × column direction), mm.</summary>
    public static double? SlicePosition(ImageFrame f) => SlicePosition(f.Position, f.Orientation);

    public static double? SlicePosition(double[]? position, double[]? orientation)
    {
        if (position is not { Length: 3 } p || orientation is not { Length: 6 } o) return null;
        var n = Normal(o);
        return p[0] * n[0] + p[1] * n[1] + p[2] * n[2];
    }

    public static double[] Normal(double[] o) => new[]
    {
        o[1] * o[5] - o[2] * o[4],
        o[2] * o[3] - o[0] * o[5],
        o[0] * o[4] - o[1] * o[3],
    };

    /// <summary>The slice position for captions, e.g. "z = 12.5 mm" (axis named when the normal is close to one); empty without geometry.</summary>
    public static string PositionLabel(ImageFrame frame)
    {
        if (SlicePosition(frame) is not { } position) return string.Empty;
        var n = Normal(frame.Orientation!);
        var axis = Math.Abs(n[0]) > 0.8 ? "x" : Math.Abs(n[1]) > 0.8 ? "y" : Math.Abs(n[2]) > 0.8 ? "z" : "pos";
        return $"{axis} = {position.ToString("0.0", System.Globalization.CultureInfo.CurrentCulture)} mm";
    }
}
