using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Olympus_2.Data;

namespace Olympus_2.Models.FloorMaps;

/// <summary>A point on a floor map's drawing, as fractions (0–1) of the original drawing's width and height.</summary>
public readonly record struct MapPoint(double X, double Y)
{
    public static MapPoint Clamp(double x, double y) => new(Math.Clamp(x, 0, 1), Math.Clamp(y, 0, 1));
}

/// <summary>A rectangle on a drawing, as fractions of its width and height.</summary>
public sealed record MapRect(double X, double Y, double W, double H)
{
    public bool Contains(MapPoint p) => p.X >= X && p.X <= X + W && p.Y >= Y && p.Y <= Y + H;

    /// <summary>The rectangle between two corners, clamped to the drawing.</summary>
    public static MapRect Between(MapPoint a, MapPoint b)
    {
        var x0 = Math.Clamp(Math.Min(a.X, b.X), 0, 1);
        var y0 = Math.Clamp(Math.Min(a.Y, b.Y), 0, 1);
        var x1 = Math.Clamp(Math.Max(a.X, b.X), 0, 1);
        var y1 = Math.Clamp(Math.Max(a.Y, b.Y), 0, 1);
        return new MapRect(x0, y0, x1 - x0, y1 - y0);
    }
}

/// <summary>
/// A shape drawn on the floor map under the markers (B3.15: MR zones and fringe-field lines; any later layer): its corners in fractions of the
/// drawing, a Site Map tone, filled or outline only, dashed or solid, and a label at its first point (a closed shape: at its top).
/// </summary>
public sealed record FloorMapOverlay(IReadOnlyList<MapPoint> Points, PinTone Tone, bool Filled, bool Dashed, string? Label, bool Closed = true);

/// <summary>A line on a drawing (a traced wall), in fractions of the original drawing.</summary>
public sealed record MapLine(double X1, double Y1, double X2, double Y2);

/// <summary>
/// The Simplify settings of a floor map (glossary: Simplify): how the stored drawing is cleaned up for the screen. The
/// original file is never changed; the settings are applied each time the drawing is shown. Blanks are in fractions of
/// the original drawing; the crop is in fractions of the straightened drawing.
/// </summary>
public sealed record FloorMapAdjustments
{
    public const int MaxFade = 70;
    public const double MaxAngle = 5;

    public bool Grayscale { get; init; }

    /// <summary>Clean Up: every pixel black or white (a threshold), so scanned grey and stains go.</summary>
    public bool CleanUp { get; init; }

    /// <summary>Dark-Friendly: light lines on a dark ground.</summary>
    public bool DarkFriendly { get; init; }

    /// <summary>Fade, 0 to <see cref="MaxFade"/> percent toward the ground colour, so markers stand out.</summary>
    public int Fade { get; init; }

    /// <summary>Straighten, in degrees (positive turns the drawing clockwise), −<see cref="MaxAngle"/> to +<see cref="MaxAngle"/>.</summary>
    public double Angle { get; init; }

    /// <summary>Quarter turns clockwise (Rotate 90°), 0 to 3.</summary>
    public int QuarterTurns { get; init; }

    public MapRect? Crop { get; init; }

    public IReadOnlyList<MapRect> Blanks { get; init; } = Array.Empty<MapRect>();

    [JsonIgnore]
    public bool IsOriginal => !Grayscale && !CleanUp && !DarkFriendly && Fade == 0 && Angle == 0 && QuarterTurns % 4 == 0 && Crop is null && Blanks.Count == 0;

    /// <summary>The settings with their values kept in range.</summary>
    public FloorMapAdjustments Normalized() => this with
    {
        Fade = Math.Clamp(Fade, 0, MaxFade),
        Angle = Math.Clamp(Math.Round(Angle, 1), -MaxAngle, MaxAngle),
        QuarterTurns = ((QuarterTurns % 4) + 4) % 4,
        Crop = Crop is { W: > 0.02, H: > 0.02 } c ? c : null
    };

    public static readonly FloorMapAdjustments None = new();

    public string? ToJson() => IsOriginal ? null : JsonSerializer.Serialize(Normalized(), FloorMapJson.Options);

    public static FloorMapAdjustments Parse(string? json) => FloorMapJson.Read<FloorMapAdjustments>(json)?.Normalized() ?? None;
}

/// <summary>The walking-route points of a floor map (glossary: Walking route): its entrance and its lift or stairs.</summary>
public sealed record FloorMapPaths
{
    public MapPoint? Entrance { get; init; }
    public MapPoint? Lift { get; init; }

    [JsonIgnore] public bool IsEmpty => Entrance is null && Lift is null;

    public string? ToJson() => IsEmpty ? null : JsonSerializer.Serialize(this, FloorMapJson.Options);
    public static FloorMapPaths Parse(string? json) => FloorMapJson.Read<FloorMapPaths>(json) ?? new FloorMapPaths();
}

/// <summary>
/// An MR safety zone painted on a floor map (B3.15; glossary: MR zone): a box in fractions of the drawing and its ACR zone, I to IV
/// (ACR Manual on MR Safety: Zone I open to the public, II the screening area, III restricted to screened people, IV the magnet room).
/// </summary>
public sealed record MrZone(int Level, MapRect Area)
{
    public const int Lowest = 1, Highest = 4;

    /// <summary>"Zone III".</summary>
    [JsonIgnore] public string Name => "Zone " + Roman(Level);

    public static string Roman(int level) => level switch { 1 => "I", 2 => "II", 3 => "III", 4 => "IV", _ => level.ToString(System.Globalization.CultureInfo.InvariantCulture) };
}

/// <summary>The traced drawing of a floor map (glossary: Traced drawing): wall lines over the import, in fractions, and the painted MR zones (B3.15).</summary>
public sealed record FloorMapTrace
{
    public IReadOnlyList<MapLine> Walls { get; init; } = Array.Empty<MapLine>();

    /// <summary>The MR zones painted on this floor (B3.15), in the order painted: a later box is drawn over an earlier one.</summary>
    public IReadOnlyList<MrZone> MrZones { get; init; } = Array.Empty<MrZone>();

    /// <summary>Door openings accepted from Find Walls (B3.33), drawn dashed with the traced walls.</summary>
    public IReadOnlyList<MapLine> Doors { get; init; } = Array.Empty<MapLine>();

    [JsonIgnore] public bool IsEmpty => Walls.Count == 0 && MrZones.Count == 0 && Doors.Count == 0;

    public string? ToJson() => IsEmpty ? null : JsonSerializer.Serialize(this, FloorMapJson.Options);
    public static FloorMapTrace Parse(string? json) => FloorMapJson.Read<FloorMapTrace>(json) ?? new FloorMapTrace();
}

internal static class FloorMapJson
{
    public static readonly JsonSerializerOptions Options = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public static T? Read<T>(string? json) where T : class
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return JsonSerializer.Deserialize<T>(json, Options);
        }
        catch (JsonException e)
        {
            Services.LogService.Warn($"A floor map's {typeof(T).Name} could not be read; it is shown as empty.", e);
            return null;
        }
    }

    public static string? Outline(IReadOnlyList<MapPoint>? points) =>
        points is { Count: >= 3 } ? JsonSerializer.Serialize(points, Options) : null;

    public static IReadOnlyList<MapPoint>? ReadOutline(string? json) =>
        Read<List<MapPoint>>(json) is { Count: >= 3 } list ? list : null;
}

/// <summary>
/// One floor of a site drawn from an imported image or PDF page (glossary: Floor map). The file is kept in
/// <c>Assets/SiteFloorMaps/&lt;site&gt;/</c> and syncs like a site document.
/// </summary>
public sealed class SiteFloorMap
{
    public int? Id { get; set; }
    public int SiteId { get; set; }

    /// <summary>The building ("Main Building"); null or blank for a site with one building.</summary>
    public string? Building { get; set; }

    /// <summary>The floor's name ("Ground floor", "Level 1").</summary>
    public string Floor { get; set; } = string.Empty;

    /// <summary>The floor's place in its building, lowest first (also the order of the stacked view).</summary>
    public int SortOrder { get; set; }

    /// <summary>Portable path under Assets ("SiteFloorMaps/4/Ground floor.png").</summary>
    public string? FilePath { get; set; }

    public int PixelWidth { get; set; }
    public int PixelHeight { get; set; }

    public FloorMapAdjustments Adjustments { get; set; } = FloorMapAdjustments.None;

    /// <summary>Metres per pixel of the original drawing (Set Scale); null until the scale is set.</summary>
    public double? MetresPerPixel { get; set; }

    public FloorMapPaths Paths { get; set; } = new();
    public FloorMapTrace Trace { get; set; } = new();

    public string? AddedBy { get; set; }
    public DateTime? AddedDate { get; set; }
    public DateTime? ModifiedDate { get; set; }

    public string BuildingName => string.IsNullOrWhiteSpace(Building) ? string.Empty : Building.Trim();

    /// <summary>"Main Building · Level 1", or the floor alone.</summary>
    public string Title => BuildingName.Length == 0 ? Floor : $"{BuildingName} · {Floor}";

    /// <summary>The drawing file, only inside its own site's folder (the stored path is untrusted).</summary>
    public string? ResolvedFile => GlobalConfig.ResolveAssetFileIn(FilePath, FloorMapManager.SiteFolder(SiteId));

    public bool HasScale => MetresPerPixel is > 0;

    /// <summary>The real distance in metres between two points of the drawing; null without a scale.</summary>
    public double? Metres(MapPoint a, MapPoint b) => MetresPerPixel is > 0 and var mpp
        ? Math.Sqrt(Math.Pow((a.X - b.X) * PixelWidth, 2) + Math.Pow((a.Y - b.Y) * PixelHeight, 2)) * mpp
        : null;
}

/// <summary>
/// A unit placed on a floor map (glossary: Unit marker): a point, and optionally the room's outline. One per unit; a
/// portable unit's marker is its home room.
/// </summary>
public sealed class UnitMapMarker
{
    public int? Id { get; set; }
    public int UnitId { get; set; }
    public int FloorMapId { get; set; }
    public double X { get; set; }
    public double Y { get; set; }

    /// <summary>The room's outline (Room outlines), corners in fractions; null for a point marker only.</summary>
    public IReadOnlyList<MapPoint>? Outline { get; set; }

    public DateTime? ModifiedDate { get; set; }

    public MapPoint Point => new(X, Y);

    /// <summary>
    /// An MR unit's bore axis on the drawing (B3.15), in degrees clockwise from the drawing's horizontal (0 to 179); null until set, drawn as 0.
    /// The fringe-field lines are stretched along it.
    /// </summary>
    public double? BoreAngle { get; set; }
}

/// <summary>A note on a floor map, about a unit's room or a spot (glossary: Room note), with an optional photo.</summary>
public sealed class FloorMapNote
{
    public int? Id { get; set; }
    public int FloorMapId { get; set; }
    public int? UnitId { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public string Text { get; set; } = string.Empty;

    /// <summary>Portable path under Assets ("SiteFloorMaps/Notes/7/key.jpg"); null for a note without a photo.</summary>
    public string? PhotoPath { get; set; }

    public string? AddedBy { get; set; }
    public DateTime? AddedDate { get; set; }

    /// <summary>The photo, only inside its floor map's notes folder.</summary>
    public string? ResolvedPhoto => GlobalConfig.ResolveAssetFileIn(PhotoPath, FloorMapManager.NotesFolder(FloorMapId));

    public bool HasPhoto => !string.IsNullOrEmpty(PhotoPath);
}

/// <summary>Everything a site's Floor Maps tab reads: its floor maps, unit markers and room notes.</summary>
public sealed record SiteFloorMaps(IReadOnlyList<SiteFloorMap> Maps, IReadOnlyList<UnitMapMarker> Markers, IReadOnlyList<FloorMapNote> Notes)
{
    public static readonly SiteFloorMaps Empty = new(Array.Empty<SiteFloorMap>(), Array.Empty<UnitMapMarker>(), Array.Empty<FloorMapNote>());

    public UnitMapMarker? MarkerOf(int unitId) => Markers.FirstOrDefault(m => m.UnitId == unitId);
    public SiteFloorMap? Map(int id) => Maps.FirstOrDefault(m => m.Id == id);
}
