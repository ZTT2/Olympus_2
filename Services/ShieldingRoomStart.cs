using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models;
using Olympus_2.Models.FloorMaps;

namespace Olympus_2.Services;

/// <summary>A room on a floor map beside the design's room: its name and where it is (fractions of the drawing).</summary>
public sealed record RoomStartNeighbour(string Name, MapPoint Point, IReadOnlyList<MapPoint>? Outline = null);

/// <summary>What <see cref="ShieldingRoomStart.From"/> drew: the room's walls, an area beyond each wall and a summary line.</summary>
public sealed record RoomStart(IReadOnlyList<FloorplanWall> Walls, IReadOnlyList<FloorplanZone> Zones, string Summary);

/// <summary>
/// Start a shielding design from a Floor maps room outline (SHD.17, pure): one wall per outline edge, at the drawing's scale and named by
/// the side it faces, and an area 2 m deep beyond each wall, named after the room or room note found there (else "Beyond the north
/// wall") with its occupancy factor T suggested from that name. The floors above and below are named in the summary.
/// </summary>
public static class ShieldingRoomStart
{
    /// <summary>Depth of the area drawn beyond a wall, and the room around the outline, in metres.</summary>
    public const double AreaDepth = 2.0;

    /// <summary>How far beyond a wall a neighbouring room or note may be to name its area, in metres.</summary>
    public const double SearchDistance = 6.0;

    /// <summary>Why a room can't start a design, or null when it can.</summary>
    public static string? Problem(SiteFloorMap? map, UnitMapMarker? marker) =>
        marker is null ? "This unit has no place on a floor map yet (Site › Floor Maps)."
        : marker.Outline is not { Count: >= 3 } ? "This unit's room has no outline on its floor map yet (Room outlines)."
        : map is null ? "The unit's floor map was not found."
        : !map.HasScale ? "The floor map has no scale yet (Set Scale)."
        : null;

    /// <summary>The walls and areas of the unit's room; null when <see cref="Problem"/> has a reason.</summary>
    public static RoomStart? From(SiteFloorMap map, UnitMapMarker marker, IEnumerable<RoomStartNeighbour> neighbours,
        IEnumerable<FloorMapNote> notes, IEnumerable<SiteFloorMap> floors)
    {
        if (Problem(map, marker) is not null) return null;
        var mpp = map.MetresPerPixel!.Value;
        (double X, double Y) ToMetres(MapPoint p) => (p.X * map.PixelWidth * mpp, p.Y * map.PixelHeight * mpp);

        var corners = marker.Outline!.Select(ToMetres).ToList();
        var minX = corners.Min(c => c.X) - AreaDepth - 1;
        var minY = corners.Min(c => c.Y) - AreaDepth - 1;
        corners = corners.Select(c => (Math.Round(c.X - minX, 3), Math.Round(c.Y - minY, 3))).ToList();
        var centre = (X: corners.Average(c => c.X), Y: corners.Average(c => c.Y));
        var around = neighbours.Select(n => (n.Name, At: Shift(ToMetres(Centre(n)), minX, minY)))
            .Concat(notes.Where(n => n.FloorMapId == map.Id && n.UnitId != marker.UnitId && !string.IsNullOrWhiteSpace(n.Text))
                .Select(n => (Name: FirstLine(n.Text), At: Shift(ToMetres(new MapPoint(n.X, n.Y)), minX, minY))))
            .ToList();

        var walls = new List<FloorplanWall>();
        var zones = new List<FloorplanZone>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < corners.Count; i++)
        {
            var a = corners[i];
            var b = corners[(i + 1) % corners.Count];
            var length = Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2));
            if (length < 0.05) continue;

            var mid = (X: (a.X + b.X) / 2, Y: (a.Y + b.Y) / 2);
            // Outward normal: the side of the edge away from the room's centre.
            var normal = (X: (b.Y - a.Y) / length, Y: -(b.X - a.X) / length);
            if (normal.X * (mid.X - centre.X) + normal.Y * (mid.Y - centre.Y) < 0) normal = (-normal.X, -normal.Y);
            var side = Side(normal.X, normal.Y);
            var name = Unique(names, $"{Capital(side)} wall");
            walls.Add(new FloorplanWall { X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y, Name = name });

            var beyond = around
                .Select(n => (n.Name, Depth: (n.At.X - mid.X) * normal.X + (n.At.Y - mid.Y) * normal.Y,
                    Across: Math.Abs((n.At.X - mid.X) * normal.Y - (n.At.Y - mid.Y) * normal.X)))
                .Where(n => n.Depth > 0 && n.Depth <= SearchDistance && n.Across <= length / 2 + 1)
                .OrderBy(n => n.Depth + n.Across)
                .Select(n => n.Name)
                .FirstOrDefault();
            var far = (X: normal.X * AreaDepth, Y: normal.Y * AreaDepth);
            var xs = new[] { a.X, b.X, a.X + far.X, b.X + far.X };
            var ys = new[] { a.Y, b.Y, a.Y + far.Y, b.Y + far.Y };
            var suggestion = OccupancySuggestions.For(beyond);
            zones.Add(new FloorplanZone
            {
                X = xs.Min(), Y = ys.Min(), Width = Math.Max(0.1, xs.Max() - xs.Min()), Height = Math.Max(0.1, ys.Max() - ys.Min()),
                Name = beyond ?? $"Beyond the {side} wall",
                Description = beyond is null ? "From the floor map: nothing named beyond this wall; check the area and its T."
                    : $"From the floor map: {beyond}" + (suggestion is null ? "; check its T." : $"; {suggestion.Display}."),
                Occupancy = suggestion?.Occupancy ?? 1
            });
        }

        return new RoomStart(walls, zones, Summary(map, floors, walls.Count, zones.Count(z => !z.Name!.StartsWith("Beyond the", StringComparison.Ordinal))));
    }

    private static string Summary(SiteFloorMap map, IEnumerable<SiteFloorMap> floors, int walls, int named)
    {
        var building = floors.Where(f => f.Id != map.Id && f.BuildingName.Equals(map.BuildingName, StringComparison.OrdinalIgnoreCase)).ToList();
        var above = building.Where(f => f.SortOrder > map.SortOrder).OrderBy(f => f.SortOrder).FirstOrDefault();
        var below = building.Where(f => f.SortOrder < map.SortOrder).OrderByDescending(f => f.SortOrder).FirstOrDefault();
        var text = $"Drew {walls} walls from the {map.Title} floor map; {named} areas beyond them are named from the map.";
        if (above is not null) text += $" Floor above: {above.Floor}.";
        if (below is not null) text += $" Floor below: {below.Floor}.";
        return text + " Check each area's occupancy factor T and add the floors above and below as barriers if occupied.";
    }

    private static MapPoint Centre(RoomStartNeighbour n) => n.Outline is { Count: >= 3 } o
        ? new MapPoint(o.Average(p => p.X), o.Average(p => p.Y))
        : n.Point;

    private static (double X, double Y) Shift((double X, double Y) p, double minX, double minY) => (p.X - minX, p.Y - minY);

    /// <summary>The compass side an outward normal faces; the drawing's top is north.</summary>
    internal static string Side(double nx, double ny)
    {
        var angle = Math.Atan2(nx, -ny) * 180 / Math.PI;   // 0 = up (north), 90 = right (east)
        if (angle < 0) angle += 360;
        string[] sides = ["north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west"];
        return sides[(int)Math.Round(angle / 45) % 8];
    }

    private static string Capital(string s) => char.ToUpperInvariant(s[0]) + s[1..];

    private static string Unique(HashSet<string> taken, string name)
    {
        var candidate = name;
        for (var i = 2; !taken.Add(candidate); i++) candidate = $"{name} {i}";
        return candidate;
    }

    private static string FirstLine(string text)
    {
        var line = text.Trim().Split('\n')[0].Trim();
        return line.Length <= 40 ? line : line[..40].TrimEnd() + "…";
    }
}
