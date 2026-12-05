using System;

namespace Olympus_2.Models.Imaging.Mpr;

/// <summary>
/// A reformatted image's place in patient space: its centre, the unit directions of screen right (<see cref="U"/>) and screen down
/// (<see cref="V"/>), the pixel size and the pixel count. Pixel centres sit at half-pixel coordinates, as in <see cref="ImageGeometry"/>.
/// </summary>
public sealed record MprPlane(MprVector Centre, MprVector U, MprVector V, double PixelMm, int Width, int Height)
{
    /// <summary>The plane's normal (U × V).</summary>
    public MprVector Normal => U.Cross(V).Normalised();

    /// <summary>The patient position of the first pixel's centre.</summary>
    public MprVector TopLeft => Centre - U * ((Width / 2.0 - 0.5) * PixelMm) - V * ((Height / 2.0 - 0.5) * PixelMm);

    /// <summary>The patient position of a pixel coordinate (pixel centres at +0.5).</summary>
    public MprVector ToPatient(PixelPoint p) => TopLeft + U * ((p.X - 0.5) * PixelMm) + V * ((p.Y - 0.5) * PixelMm);

    /// <summary>The pixel coordinate of a patient position projected onto the plane.</summary>
    public PixelPoint ToPixel(MprVector p)
    {
        var d = p - TopLeft;
        return new PixelPoint(d.Dot(U) / PixelMm + 0.5, d.Dot(V) / PixelMm + 0.5);
    }

    /// <summary>The signed distance of a patient position from the plane, mm (+ along <see cref="Normal"/>).</summary>
    public double DistanceMm(MprVector p) => (p - Centre).Dot(Normal);

    /// <summary>
    /// Where <paramref name="other"/> crosses this plane, as a point and a unit direction in this plane's pixel coordinates; null when
    /// the planes are parallel.
    /// </summary>
    public (PixelPoint Point, double Dx, double Dy)? Intersection(MprPlane other)
    {
        var dir = Normal.Cross(other.Normal);
        if (dir.Length < 1e-9) return null;
        dir = dir.Normalised();
        // A point on both planes: from this centre, step within this plane toward the other plane along the in-plane direction
        // perpendicular to the line.
        var across = Normal.Cross(dir);
        var denom = across.Dot(other.Normal);
        var point = Centre + across * ((other.Centre - Centre).Dot(other.Normal) / denom);
        double du = dir.Dot(U), dv = dir.Dot(V), l = Math.Sqrt(du * du + dv * dv);
        return (ToPixel(point), du / l, dv / l);
    }
}

/// <summary>How a slab's samples become one pixel.</summary>
public enum MprSlabMode
{
    /// <summary>The mean of the samples (a thick slice).</summary>
    Average,
    /// <summary>The largest sample (maximum intensity projection, MIP).</summary>
    Maximum,
    /// <summary>The smallest sample (minimum intensity projection, MinIP).</summary>
    Minimum,
}
