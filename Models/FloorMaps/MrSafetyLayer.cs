using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.FloorMaps;

/// <summary>One fringe-field line of a magnet: its label ("5 G line") and its extents from isocentre, in metres, across and along the bore.</summary>
public sealed record FringeLine(string Label, double RadialMetres, double AxialMetres, bool IsControlledAreaLine);

/// <summary>An MR unit's fringe-field lines from its reference model (B3.15), or why it has none to draw.</summary>
public sealed record MagnetFringe(int UnitId, string? ModelName, IReadOnlyList<FringeLine> Lines, string? Missing)
{
    public bool CanDraw => Lines.Count > 0;
}

/// <summary>
/// The MR safety layer of a floor map (B3.15; glossary: MR safety layer). Each MR unit placed on the floor gets its magnet model's fringe-field
/// lines drawn round its marker, and the painted MR zones (I to IV) show under them. Nothing here is a built-in field value: the extents are the ones
/// typed on the reference model from the vendor's siting drawing (fields <see cref="RadialKey"/>, <see cref="AxialKey"/> and the second line), so a
/// model without them draws nothing and says what to fill in.
/// <para>
/// Geometry: the iso-field contour of a shielded cylindrical magnet is longest along the bore. The vendor's siting drawing gives its extent
/// along the bore (axial, z) and across it (radial, x/y); the layer draws the ellipse through those four points, turned to the bore angle set on the
/// marker. This is a planning outline only: the vendor's drawing is the reference, and the line also reaches the floors above and below.
/// </para>
/// <para>
/// The controlled-access line is 0.5 mT (5 G) in IEC 60601-2-33 up to edition 3 and 0.9 mT (9 G) from edition 4; the model's
/// <c>fringeContour</c> says which one its extents are for. The ACR Manual on MR Safety asks for the area inside that line to be restricted
/// (Zone III or IV); <see cref="OutsideControlledZones"/> checks the drawn line against the painted zones.
/// </para>
/// </summary>
public static class MrSafetyLayer
{
    /// <summary>Reference model keys (Models/ReferenceModelFields.cs, MRI group).</summary>
    public const string RadialKey = "fringeField", AxialKey = "fringeAxial", ContourKey = "fringeContour",
        OtherLevelKey = "fringeOtherLevel", OtherRadialKey = "fringeOtherRadial", OtherAxialKey = "fringeOtherAxial";

    /// <summary>Points on a drawn contour (every 5°).</summary>
    public const int ContourSteps = 72;

    /// <summary>True for an MR unit (the modalities that have a magnet).</summary>
    public static bool IsMagnet(string? modality) =>
        (Modalities.Normalize(modality) ?? modality ?? string.Empty).StartsWith("MR", StringComparison.OrdinalIgnoreCase);

    /// <summary>The fringe-field lines a model's values give (pure). Missing extents are named, never guessed.</summary>
    public static MagnetFringe Fringe(int unitId, ReferenceModel? model)
    {
        if (model is null) return new MagnetFringe(unitId, null, [], "Link the unit to its magnet's reference model to draw the 5 G line.");
        var lines = new List<FringeLine>();
        var main = Number(model[RadialKey]);
        var axial = Number(model[AxialKey]);
        var mainLabel = MainLineLabel(model[ContourKey]);
        if (main is > 0 && axial is > 0) lines.Add(new FringeLine(mainLabel, main.Value, axial.Value, true));
        var level = Number(model[OtherLevelKey]);
        var otherRadial = Number(model[OtherRadialKey]);
        var otherAxial = Number(model[OtherAxialKey]);
        if (level is > 0 && otherRadial is > 0 && otherAxial is > 0)
            lines.Add(new FringeLine($"{level.Value.ToString("0.###", CultureInfo.CurrentCulture)} mT line", otherRadial.Value, otherAxial.Value, false));
        var missing = lines.Any(l => l.IsControlledAreaLine) ? null
            : $"{model.DisplayName} has no fringe-field extents. Type the radial and axial extents of its {mainLabel} from the vendor's siting drawing on the model (Resources).";
        return new MagnetFringe(unitId, model.DisplayName, lines, missing);
    }

    /// <summary>"5 G line" or "9 G line", from the model's quoted contour (5 G when it says nothing).</summary>
    public static string MainLineLabel(string? contour) =>
        contour is { } c && c.Contains("0.9", StringComparison.Ordinal) ? "9 G line (0.9 mT)" : "5 G line (0.5 mT)";

    private static double? Number(string? text) =>
        double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v
        : double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out v) && double.IsFinite(v) ? v : null;

    /// <summary>
    /// The contour of a line round <paramref name="centre"/> in fractions of the drawing (pure): the ellipse with semi-axes
    /// <see cref="FringeLine.AxialMetres"/> along the bore and <see cref="FringeLine.RadialMetres"/> across it, the bore turned
    /// <paramref name="boreAngle"/> degrees clockwise from the drawing's horizontal. Null without a scale.
    /// </summary>
    public static IReadOnlyList<MapPoint>? Contour(MapPoint centre, FringeLine line, double? boreAngle, double? metresPerPixel, int pixelWidth, int pixelHeight)
    {
        if (metresPerPixel is not > 0 || pixelWidth <= 0 || pixelHeight <= 0) return null;
        var turn = (boreAngle ?? 0) * Math.PI / 180;
        var (cos, sin) = (Math.Cos(turn), Math.Sin(turn));
        var points = new MapPoint[ContourSteps];
        for (var i = 0; i < ContourSteps; i++)
        {
            var t = 2 * Math.PI * i / ContourSteps;
            var along = line.AxialMetres * Math.Cos(t);
            var across = line.RadialMetres * Math.Sin(t);
            // Drawing pixels have y down, so a clockwise turn on screen is the usual rotation in pixel space.
            var xm = along * cos - across * sin;
            var ym = along * sin + across * cos;
            points[i] = new MapPoint(centre.X + xm / metresPerPixel.Value / pixelWidth, centre.Y + ym / metresPerPixel.Value / pixelHeight);
        }

        return points;
    }

    /// <summary>The bore axis as a short line through the centre (the axial extent each way), for the drawn axis tick.</summary>
    public static (MapPoint A, MapPoint B)? Axis(MapPoint centre, double lengthMetres, double? boreAngle, double? metresPerPixel, int pixelWidth, int pixelHeight)
    {
        if (metresPerPixel is not > 0 || pixelWidth <= 0 || pixelHeight <= 0) return null;
        var turn = (boreAngle ?? 0) * Math.PI / 180;
        var dx = lengthMetres * Math.Cos(turn) / metresPerPixel.Value / pixelWidth;
        var dy = lengthMetres * Math.Sin(turn) / metresPerPixel.Value / pixelHeight;
        return (new MapPoint(centre.X - dx, centre.Y - dy), new MapPoint(centre.X + dx, centre.Y + dy));
    }

    /// <summary>The zone painted last that holds the point (the one on top), or null.</summary>
    public static MrZone? ZoneAt(IReadOnlyList<MrZone> zones, MapPoint point) => zones.LastOrDefault(z => z.Area.Contains(point));

    /// <summary>
    /// How many points of a controlled-access contour lie outside every painted Zone III or IV (the zone on top decides), on the drawing.
    /// Points off the drawing are not counted (that part of the line is on no floor map). Zero when no zone is painted: nothing to check.
    /// </summary>
    public static int OutsideControlledZones(IReadOnlyList<MapPoint> contour, IReadOnlyList<MrZone> zones)
    {
        if (zones.Count == 0) return 0;
        return contour.Count(p => p.X is >= 0 and <= 1 && p.Y is >= 0 and <= 1 && ZoneAt(zones, p) is not { Level: >= 3 });
    }

    /// <summary>A zone box from a drag (fractions of the drawing), or null when it is too small to be meant.</summary>
    public static MrZone? ZoneFrom(MapPoint a, MapPoint b, int level)
    {
        if (level is < MrZone.Lowest or > MrZone.Highest) throw new ArgumentOutOfRangeException(nameof(level), "An MR zone is I, II, III or IV.");
        var rect = MapRect.Between(a, b);
        return rect.W < 0.005 || rect.H < 0.005 ? null : new MrZone(level, rect);
    }
}
