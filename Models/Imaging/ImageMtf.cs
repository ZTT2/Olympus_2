using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus.Simulation.Truth;

namespace Olympus_2.Models.Imaging;

/// <summary>The unit of a measured spatial frequency: line pairs per cm (CT), per mm (X-ray), or cycles per pixel (no pixel spacing).</summary>
public enum SpatialFrequencyUnit
{
    LpPerCm,
    LpPerMm,
    CyclesPerPixel,
}

/// <summary>How a measured MTF was taken: a wire or bead, a rod's circular edge, or a straight slanted edge.</summary>
public enum ImageMtfMethod
{
    Wire,
    CircularEdge,
    SlantedEdge,
}

/// <summary>
/// An MTF measured on real images. <see cref="Curve"/>'s frequencies are in <see cref="Unit"/> (not always lp/cm, whatever its property
/// name says); <see cref="F50"/> and <see cref="F10"/> are where it falls to 0.5 and 0.1 (NaN if it never does). <see cref="Centre"/> is
/// the refined wire or rod centre (pixels), null for a slanted edge; <see cref="EdgeAngleDegrees"/> is the slanted edge's angle from the
/// pixel grid, NaN for the other methods. <see cref="Warnings"/> are short sentences for the user.
/// </summary>
public sealed record ImageMtfResult(
    ImageMtfMethod Method,
    SpatialFrequencyUnit Unit,
    MtfCurve Curve,
    double F50,
    double F10,
    PixelPoint? Centre,
    double EdgeAngleDegrees,
    IReadOnlyList<string> Warnings);

/// <summary>
/// The MTF of real images (pure; no Avalonia or fo-dicom). It reuses the simulation's measurement code: <see cref="Mtf.Wire"/>,
/// <see cref="Mtf.RodEdge"/> and <see cref="Olympus.Simulation.Truth.SlantedEdge"/>. ROIs are in image pixel coordinates. Frequencies are in
/// the requested unit when the frame has a pixel spacing, otherwise in cycles per pixel (with a warning). Bad input (an ROI outside the
/// image, no signal) throws <see cref="ArgumentException"/> with a message the user can read.
/// </summary>
public static class ImageMtf
{
    /// <summary>Millimetres per centimetre.</summary>
    public const double MmPerCm = 10.0;

    /// <summary>Under this many pixels (wire ROI radius, rod radius, slanted-edge ROI side) the result gets a "ROI too small" warning.</summary>
    public const double SmallRoiPixels = 5.0;

    /// <summary>The slanted-edge ROI side under which the result gets a "ROI too small" warning, pixels.</summary>
    public const int SmallEdgeRoiPixels = 20;

    /// <summary>Slanted edges closer than this to the pixel grid are not oversampled well (IEC 62220-1 asks for about 1.5–3°, ISO 12233 for about 5°).</summary>
    public const double MinEdgeAngleDegrees = 2.0;

    /// <summary>Slanted edges steeper than this give a less reliable result.</summary>
    public const double MaxEdgeAngleDegrees = 15.0;

    /// <summary>Row and column spacings further apart than this fraction count as non-square pixels.</summary>
    public const double SquarePixelTolerance = 0.01;

    /// <summary>lp/cm to lp/mm.</summary>
    public static double ToLpPerMm(double lpPerCm) => lpPerCm / MmPerCm;

    /// <summary>lp/mm to lp/cm.</summary>
    public static double ToLpPerCm(double lpPerMm) => lpPerMm * MmPerCm;

    /// <summary>The short label of a frequency unit: "lp/cm", "lp/mm" or "cycles/pixel".</summary>
    public static string UnitLabel(SpatialFrequencyUnit unit) => unit switch
    {
        SpatialFrequencyUnit.LpPerCm => "lp/cm",
        SpatialFrequencyUnit.LpPerMm => "lp/mm",
        _ => "cycles/pixel",
    };

    /// <summary>
    /// The MTF of a wire or bead inside the circular ROI (<paramref name="roiCentre"/>, <paramref name="roiRadiusPixels"/>): the extreme
    /// pixel in the ROI (bright or dark against the ring around the ROI) is found, the centre refined to the centroid around it, and
    /// <see cref="Mtf.Wire"/> run there. <paramref name="wireDiameterMm"/> &gt; 0 corrects for the wire's own size.
    /// </summary>
    public static ImageMtfResult Wire(ImageFrame frame, PixelPoint roiCentre, double roiRadiusPixels,
        SpatialFrequencyUnit unit = SpatialFrequencyUnit.LpPerCm, double wireDiameterMm = 0.0)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var warnings = new List<string>();
        (double pixelMm, SpatialFrequencyUnit used) = PixelSize(frame, unit, warnings);
        if (!(roiRadiusPixels >= 2.0)) throw new ArgumentException("The wire ROI must have a radius of at least 2 pixels.", nameof(roiRadiusPixels));
        if (roiRadiusPixels < SmallRoiPixels) warnings.Add("ROI too small: the wire's tails are cut off.");

        int w = frame.Width, h = frame.Height;
        float[] v = frame.Values;
        double outer = Mtf.WireBackgroundOuterFactor * roiRadiusPixels;
        double bgSum = 0, max = double.NegativeInfinity, min = double.PositiveInfinity;
        int bgCount = 0, maxAt = -1, minAt = -1;
        int reach = (int)Math.Ceiling(outer);
        int rc = (int)Math.Round(roiCentre.Y), cc = (int)Math.Round(roiCentre.X);
        for (int y = Math.Max(0, rc - reach); y <= Math.Min(h - 1, rc + reach); y++)
            for (int x = Math.Max(0, cc - reach); x <= Math.Min(w - 1, cc + reach); x++)
            {
                double d = Math.Sqrt((x - roiCentre.X) * (x - roiCentre.X) + (y - roiCentre.Y) * (y - roiCentre.Y));
                double value = v[y * w + x];
                if (d < roiRadiusPixels)
                {
                    if (value > max) (max, maxAt) = (value, y * w + x);
                    if (value < min) (min, minAt) = (value, y * w + x);
                }
                else if (d <= outer)
                {
                    bgSum += value;
                    bgCount++;
                }
            }
        if (maxAt < 0 || bgCount == 0) throw new ArgumentException("The wire ROI lies outside the image.", nameof(roiCentre));
        double background = bgSum / bgCount;
        bool bright = max - background >= background - min;
        int peak = bright ? maxAt : minAt;
        double sign = bright ? 1.0 : -1.0;
        if (!(sign * (v[peak] - background) > 0)) throw new ArgumentException("The ROI holds no wire (no signal above its background).", nameof(roiCentre));

        // Centroid of the signal above the background within a few pixels of the peak.
        int px = peak % w, py = peak / w, half = (int)Math.Clamp(Math.Round(roiRadiusPixels / 2), 1, 3);
        double sw = 0, sx = 0, sy = 0;
        for (int y = Math.Max(0, py - half); y <= Math.Min(h - 1, py + half); y++)
            for (int x = Math.Max(0, px - half); x <= Math.Min(w - 1, px + half); x++)
            {
                double s = Math.Max(0.0, sign * (v[y * w + x] - background));
                sw += s;
                sx += s * x;
                sy += s * y;
            }
        var centre = new PixelPoint(sx / sw, sy / sw);
        double moved = Distance(centre, roiCentre);
        if (moved > roiRadiusPixels / 2) warnings.Add("The wire lies far from the ROI centre: centre the ROI on it.");

        float[] image = bright ? v : v.Select(x => -x).ToArray();
        MtfCurve curve = Mtf.Wire(image, w, pixelMm, centre.X, centre.Y, roiRadiusPixels * pixelMm, wireDiameterMm);
        return Result(ImageMtfMethod.Wire, used, pixelMm, curve, centre, double.NaN, warnings);
    }

    /// <summary>
    /// The circular-edge MTF (task transfer function) of a rod or insert of about <paramref name="rodRadiusPixels"/> centred near
    /// <paramref name="rodCentre"/>, over one or more frames on the same grid (several slices give an ensemble). The centre and radius are
    /// refined from the first frame (the centroid and area of the pixels past half-way between the rod and its background) before
    /// <see cref="Mtf.RodEdge"/> runs.
    /// </summary>
    public static ImageMtfResult CircularEdge(IReadOnlyList<ImageFrame> frames, PixelPoint rodCentre, double rodRadiusPixels,
        SpatialFrequencyUnit unit = SpatialFrequencyUnit.LpPerCm)
    {
        ArgumentNullException.ThrowIfNull(frames);
        if (frames.Count == 0) throw new ArgumentException("At least one frame is needed.", nameof(frames));
        ImageFrame first = frames[0];
        if (frames.Any(f => f is null || f.Width != first.Width || f.Height != first.Height))
            throw new ArgumentException("Every frame must have the same size.", nameof(frames));
        var warnings = new List<string>();
        (double pixelMm, SpatialFrequencyUnit used) = PixelSize(first, unit, warnings);
        if (!(rodRadiusPixels >= 2.0)) throw new ArgumentException("The rod must have a radius of at least 2 pixels.", nameof(rodRadiusPixels));

        (PixelPoint centre, double radius) = RefineRod(first, rodCentre, rodRadiusPixels);
        if (Math.Abs(radius - rodRadiusPixels) > 0.2 * rodRadiusPixels)
            warnings.Add($"The rod's measured radius ({radius.ToString("0.0", CultureInfo.InvariantCulture)} pixels) differs from the ROI by more than 20 %.");
        if (Distance(centre, rodCentre) > rodRadiusPixels / 2) warnings.Add("The rod lies far from the ROI centre: centre the ROI on it.");
        if (radius < SmallRoiPixels) warnings.Add("ROI too small: the rod is only a few pixels across.");

        double halfRangeMm = Math.Max(Mtf.DefaultEdgeHalfRangeMm, 8.0 * pixelMm);
        CircularEdge edge = Mtf.RodEdge(frames.Select(f => f.Values).ToList(), first.Width, pixelMm, centre.X, centre.Y, radius * pixelMm, halfRangeMm);
        return Result(ImageMtfMethod.CircularEdge, used, pixelMm, edge.Ttf, centre, double.NaN, warnings);
    }

    /// <summary>
    /// The presampled MTF of a straight edge tilted a few degrees from the pixel grid inside the rectangle with opposite corners
    /// <paramref name="corner"/> and <paramref name="oppositeCorner"/> (ISO 12233 / IEC 62220-1 style, <see cref="SlantedEdge.Measure"/>):
    /// for X-ray, DX and mammography images.
    /// </summary>
    public static ImageMtfResult SlantedEdge(ImageFrame frame, PixelPoint corner, PixelPoint oppositeCorner,
        SpatialFrequencyUnit unit = SpatialFrequencyUnit.LpPerMm)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var warnings = new List<string>();
        (double pixelMm, SpatialFrequencyUnit used) = PixelSize(frame, unit, warnings);
        int x0 = Math.Clamp((int)Math.Ceiling(Math.Min(corner.X, oppositeCorner.X)), 0, frame.Width - 1);
        int x1 = Math.Clamp((int)Math.Floor(Math.Max(corner.X, oppositeCorner.X)), 0, frame.Width - 1);
        int y0 = Math.Clamp((int)Math.Ceiling(Math.Min(corner.Y, oppositeCorner.Y)), 0, frame.Height - 1);
        int y1 = Math.Clamp((int)Math.Floor(Math.Max(corner.Y, oppositeCorner.Y)), 0, frame.Height - 1);
        int columns = x1 - x0 + 1, rows = y1 - y0 + 1;
        if (columns < 3 || rows < 3) throw new ArgumentException("The edge ROI must be at least 3 × 3 pixels inside the image.", nameof(corner));
        if (Math.Min(columns, rows) < SmallEdgeRoiPixels) warnings.Add("ROI too small: make it at least 20 pixels on each side.");

        SlantedEdgeMeasurement edge = Olympus.Simulation.Truth.SlantedEdge.Measure(frame.Values, frame.Width, pixelMm, y0, x0, rows, columns);
        double angle = Math.Abs(edge.AngleDegrees);
        if (angle < MinEdgeAngleDegrees) warnings.Add("Edge angle under 2°: tilt the edge 2–5° from the pixel grid.");
        else if (angle > MaxEdgeAngleDegrees) warnings.Add("Edge angle over 15°: the result is less reliable.");
        return Result(ImageMtfMethod.SlantedEdge, used, pixelMm, edge.Mtf, null, edge.AngleDegrees, warnings);
    }

    /// <summary>
    /// The pixel size to measure with (mm; 1 when the frame has no spacing) and the unit the result will be in: cycles per pixel without
    /// spacing (with a warning); the geometric mean of the two spacings, with a warning, when the pixels are not square.
    /// </summary>
    internal static (double PixelMm, SpatialFrequencyUnit Unit) PixelSize(ImageFrame frame, SpatialFrequencyUnit unit, List<string> warnings)
    {
        if (!frame.HasSpacing)
        {
            warnings.Add("No pixel spacing: frequencies in cycles/pixel.");
            return (1.0, SpatialFrequencyUnit.CyclesPerPixel);
        }
        double row = frame.RowSpacingMm!.Value, column = frame.ColumnSpacingMm!.Value;
        if (Math.Abs(row - column) > SquarePixelTolerance * Math.Max(row, column))
            warnings.Add("The pixels are not square: the mean pixel size is used.");
        return (Math.Sqrt(row * column), unit);
    }

    /// <summary>Factor from lp/cm, as the simulation code gives them with <paramref name="pixelMm"/>, to <paramref name="unit"/>.</summary>
    internal static double FrequencyScale(SpatialFrequencyUnit unit, double pixelMm) => unit switch
    {
        SpatialFrequencyUnit.LpPerCm => 1.0,
        SpatialFrequencyUnit.LpPerMm => 1.0 / MmPerCm,
        _ => pixelMm / MmPerCm,
    };

    private static ImageMtfResult Result(ImageMtfMethod method, SpatialFrequencyUnit unit, double pixelMm, MtfCurve curve, PixelPoint? centre,
        double angle, List<string> warnings)
    {
        double scale = FrequencyScale(unit, pixelMm);
        var scaled = scale == 1.0 ? curve : new MtfCurve(curve.FrequenciesLpPerCm.Select(f => f * scale).ToList(), curve.Values);
        return new ImageMtfResult(method, unit, scaled, scaled.FrequencyAt(0.5), scaled.FrequencyAt(0.1), centre, angle, warnings);
    }

    /// <summary>
    /// A rod's centre and radius (pixels) from a first guess: twice, the background is the mean of the ring between 1.3 and 1.6 radii, the
    /// rod's level the mean inside half a radius, and the pixels within 1.25 radii past half-way between them give the centroid and the
    /// radius (from their area).
    /// </summary>
    private static (PixelPoint Centre, double Radius) RefineRod(ImageFrame frame, PixelPoint centre, double radius)
    {
        int w = frame.Width, h = frame.Height;
        float[] v = frame.Values;
        for (int pass = 0; pass < 2; pass++)
        {
            double bg = 0, inside = 0;
            int nBg = 0, nIn = 0;
            int reach = (int)Math.Ceiling(1.6 * radius) + 1;
            int rc = (int)Math.Round(centre.Y), cc = (int)Math.Round(centre.X);
            for (int y = Math.Max(0, rc - reach); y <= Math.Min(h - 1, rc + reach); y++)
                for (int x = Math.Max(0, cc - reach); x <= Math.Min(w - 1, cc + reach); x++)
                {
                    double d = Math.Sqrt((x - centre.X) * (x - centre.X) + (y - centre.Y) * (y - centre.Y));
                    if (d <= 0.5 * radius) { inside += v[y * w + x]; nIn++; }
                    else if (d >= 1.3 * radius && d <= 1.6 * radius) { bg += v[y * w + x]; nBg++; }
                }
            if (nIn == 0 || nBg == 0) throw new ArgumentException("The rod ROI lies outside the image.", nameof(centre));
            bg /= nBg;
            inside /= nIn;
            double sign = Math.Sign(inside - bg), threshold = 0.5 * (inside + bg);
            if (sign == 0) throw new ArgumentException("The rod has no contrast against its background.", nameof(frame));
            double n = 0, sx = 0, sy = 0;
            for (int y = Math.Max(0, rc - reach); y <= Math.Min(h - 1, rc + reach); y++)
                for (int x = Math.Max(0, cc - reach); x <= Math.Min(w - 1, cc + reach); x++)
                {
                    double d = Math.Sqrt((x - centre.X) * (x - centre.X) + (y - centre.Y) * (y - centre.Y));
                    if (d > 1.25 * radius || sign * (v[y * w + x] - threshold) <= 0) continue;
                    n++;
                    sx += x;
                    sy += y;
                }
            if (n < 4) break;
            centre = new PixelPoint(sx / n, sy / n);
            radius = Math.Sqrt(n / Math.PI);
        }
        return (centre, radius);
    }

    private static double Distance(PixelPoint a, PixelPoint b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
