using System;
using System.Linq;
using System.Text.Json;

namespace Olympus_2.Models.Imaging;

/// <summary>
/// Converts between the viewer's <see cref="Annotation"/>s and the rows saved for an image series
/// (<see cref="SavedAnnotation"/>, table <c>ImageAnnotations</c>). Geometry is stored as JSON: the kind and the points
/// in image pixel coordinates.
/// </summary>
public static class SavedAnnotationMapper
{
    /// <summary><see cref="SavedAnnotation.Kind"/> of a key image row (no geometry; window/level kept).</summary>
    public const string KeyImageKind = "KeyImage";

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private sealed record Geometry(string Kind, double[][] Points);

    public static SavedAnnotation ToSaved(int seriesId, int sliceIndex, Annotation a)
    {
        var geometry = new Geometry(a.Kind.ToString(), a.Points.Select(p => new[] { p.X, p.Y }).ToArray());
        return new SavedAnnotation(0, a.SavedUid ?? string.Empty, seriesId, sliceIndex, a.Kind.ToString(), JsonSerializer.Serialize(geometry, Json),
            a.Label, null, null, false);
    }

    /// <summary>The annotation a saved row describes; null for key images and rows that can't be read.</summary>
    public static Annotation? FromSaved(SavedAnnotation s)
    {
        if (s.IsKeyImage || !Enum.TryParse<AnnotationKind>(s.Kind, out var kind)) return null;
        Geometry? geometry;
        try { geometry = JsonSerializer.Deserialize<Geometry>(s.GeometryJson, Json); }
        catch (JsonException) { return null; }
        if (geometry?.Points is not { Length: > 0 } points) return null;
        var a = new Annotation(kind);
        foreach (var p in points.Where(p => p.Length >= 2)) a.Points.Add(new PixelPoint(p[0], p[1]));
        if (a.Points.Count == 0) return null;
        a.Label = s.Label;
        a.SavedUid = string.IsNullOrEmpty(s.Uid) ? null : s.Uid;
        return a;
    }

    /// <summary>
    /// A key image row for one slice, keeping the window/level and colour LUT it was marked with
    /// (the LUT's name; null for Grey).
    /// </summary>
    public static SavedAnnotation KeyImage(int seriesId, int sliceIndex, WindowLevel window, bool showInReport = false, ColourLut? lut = null) =>
        new(0, string.Empty, seriesId, sliceIndex, KeyImageKind, "{}", "Key image", window.Centre, window.Width, true, showInReport,
            lut is null || lut.Name == ColourLuts.Grey.Name ? null : lut.Name);
}
