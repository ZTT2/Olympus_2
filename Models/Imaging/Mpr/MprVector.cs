using System;

namespace Olympus_2.Models.Imaging.Mpr;

/// <summary>A point or direction in patient coordinates (DICOM LPS, mm), for multiplanar reformat.</summary>
public readonly record struct MprVector(double X, double Y, double Z)
{
    public static MprVector Zero => new(0, 0, 0);

    public static MprVector operator +(MprVector a, MprVector b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static MprVector operator -(MprVector a, MprVector b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static MprVector operator -(MprVector a) => new(-a.X, -a.Y, -a.Z);
    public static MprVector operator *(MprVector a, double s) => new(a.X * s, a.Y * s, a.Z * s);
    public static MprVector operator *(double s, MprVector a) => a * s;

    public double Dot(MprVector b) => X * b.X + Y * b.Y + Z * b.Z;

    public MprVector Cross(MprVector b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);

    public double Length => Math.Sqrt(Dot(this));

    /// <summary>This direction with length 1 (zero stays zero).</summary>
    public MprVector Normalised()
    {
        var l = Length;
        return l > 0 ? this * (1 / l) : this;
    }

    /// <summary>This vector turned by <paramref name="radians"/> about the unit <paramref name="axis"/> (right-hand rule; Rodrigues).</summary>
    public MprVector RotatedAbout(MprVector axis, double radians)
    {
        var c = Math.Cos(radians);
        var s = Math.Sin(radians);
        return this * c + axis.Cross(this) * s + axis * (axis.Dot(this) * (1 - c));
    }

    public double[] ToArray() => new[] { X, Y, Z };

    public static MprVector From(double[] a) => new(a[0], a[1], a[2]);
}
