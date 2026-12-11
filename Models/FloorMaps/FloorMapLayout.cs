using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models.FloorMaps;

/// <summary>What a unit marker shows under its dot (Label: Room, Modality, Next due, None); kept per account.</summary>
public enum MarkerLabel
{
    Room,
    Modality,
    NextDue,
    None
}

/// <summary>The order of a walking route's stops.</summary>
public enum RouteOrder
{
    ShortestWalk,
    MostUrgentFirst
}

/// <summary>A unit of the site as the Floor Maps tab shows it: its due state as a Site Map tone, its texts and follow-ups.</summary>
public sealed record MapUnit(int UnitId, string Name, string Modality, string? Room, string? Location, string? SerialNumber,
    PinTone Tone, string StateText, string NextDueText, int OpenFollowUps, bool IsPortable)
{
    /// <summary>From a unit's due item (the Site Workspace's read) and its open follow-ups.</summary>
    public static MapUnit From(DueItem due, int openFollowUps) => new(
        due.Unit.id ?? 0, Units.MakeModelLabel(due.Unit), Modalities.Normalize(due.Unit.Modality) ?? due.Unit.Modality ?? "Unit",
        due.Unit.Room.NullIfBlank(), due.Unit.Location.NullIfBlank(), due.Unit.SerialNumber.NullIfBlank(),
        SiteMap.ToneOf(UnitWork.Of(due.State, default, false)), due.StateText,
        due.NextDue is { } next ? "Next due " + next.ToIsoDay() : due.StateText, openFollowUps, FloorMapLayout.IsPortable(due.Unit.Modality));

    /// <summary>The room, else the make and model.</summary>
    public string RoomOrName => Room ?? Name;
}

/// <summary>A walking route's stop: the unit, where it is, its number and the walk to it from the stop before.</summary>
public sealed record RouteStop(int UnitId, MapPoint Point, int Number, double? LegMetres);

/// <summary>
/// A walking route through the units on one floor (glossary: Walking route): straight lines from the entrance through the
/// stops and on to the lift or stairs when set. Corridors are not modelled, so distances are as the crow flies.
/// </summary>
public sealed record WalkingRoute(IReadOnlyList<MapPoint> Path, IReadOnlyList<RouteStop> Stops, double? TotalMetres)
{
    /// <summary>Walking pace for the minutes: 1.2 metres a second.</summary>
    public const double MetresPerMinute = 72;

    public int? Minutes => TotalMetres is { } m ? (int)Math.Max(1, Math.Ceiling(m / MetresPerMinute)) : null;
}

/// <summary>The rules of the Floor Maps tab that need no screen or database: labels, filters, placing, floors, routes. Pure.</summary>
public static class FloorMapLayout
{
    /// <summary>Units that move between rooms (their marker is a home room, drawn dashed).</summary>
    public static bool IsPortable(string? modality) =>
        Modalities.Is(modality, Modalities.XRayPortable) || Modalities.Is(modality, Modalities.FluoroCArm)
                                                         || Modalities.Is(modality, Modalities.FluoroMiniCArm);

    /// <summary>The text under a marker for the chosen label.</summary>
    public static string LabelOf(MapUnit unit, MarkerLabel label) => label switch
    {
        MarkerLabel.Room => unit.RoomOrName,
        MarkerLabel.Modality => unit.Modality,
        MarkerLabel.NextDue => unit.NextDueText,
        _ => string.Empty
    };

    /// <summary>Two or three letters inside a marker: the modality's short form.</summary>
    public static string Initials(string modality)
    {
        var m = modality.ToUpperInvariant();
        if (m.StartsWith("CT", StringComparison.Ordinal)) return "CT";
        if (m.StartsWith("MR", StringComparison.Ordinal)) return "MR";
        if (m.Contains("MAMMO", StringComparison.Ordinal)) return "MG";
        if (m.Contains("C-ARM", StringComparison.Ordinal)) return "CA";
        if (m.Contains("CATH", StringComparison.Ordinal)) return "XA";
        if (m.StartsWith("FLUORO", StringComparison.Ordinal)) return "RF";
        if (m.Contains("DENTAL", StringComparison.Ordinal)) return "DX";
        if (m.Contains("DEXA", StringComparison.Ordinal) || m.Contains("BONE", StringComparison.Ordinal)) return "BD";
        if (m.Contains("PET", StringComparison.Ordinal)) return "PT";
        if (m.StartsWith("NUCLEAR", StringComparison.Ordinal) || m.Contains("GAMMA", StringComparison.Ordinal)) return "NM";
        if (m.StartsWith("ULTRA", StringComparison.Ordinal)) return "US";
        if (m.StartsWith("X-RAY", StringComparison.Ordinal)) return "DR";
        var letters = new string(modality.Where(char.IsLetter).Take(2).ToArray()).ToUpperInvariant();
        return letters.Length == 0 ? "U" : letters;
    }

    /// <summary>The filter chips' tones, worst first, and their labels.</summary>
    public static readonly IReadOnlyList<(PinTone Tone, string Label)> ToneChips = new[]
    {
        (PinTone.Error, "Overdue"), (PinTone.Warning, "Due soon"), (PinTone.Success, "Up to date"), (PinTone.Muted, "Nothing scheduled")
    };

    /// <summary>The site's units with no marker, the ones whose Location suggests <paramref name="floor"/> first.</summary>
    public static List<MapUnit> Unplaced(IEnumerable<MapUnit> units, IEnumerable<UnitMapMarker> markers, SiteFloorMap? floor)
    {
        var placed = markers.Select(m => m.UnitId).ToHashSet();
        return units.Where(u => !placed.Contains(u.UnitId))
            .OrderByDescending(u => floor is not null && Suggests(u, floor))
            .ThenBy(u => u.RoomOrName, StringComparer.CurrentCultureIgnoreCase).ThenBy(u => u.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// True when the unit's Location names the floor ("Main Building · Level 1" suggests Level 1 of Main Building; a floor
    /// map without a building matches on the floor alone).
    /// </summary>
    public static bool Suggests(MapUnit unit, SiteFloorMap floor)
    {
        if (string.IsNullOrWhiteSpace(unit.Location) || string.IsNullOrWhiteSpace(floor.Floor)) return false;
        var location = Words(unit.Location);
        if (!ContainsWords(location, Words(floor.Floor))) return false;
        // A location that names a building must name this one.
        return floor.BuildingName.Length == 0 || ContainsWords(location, Words(floor.BuildingName))
               || !location.Any(w => w is "building" or "block" or "wing" or "tower");
    }

    private static List<string> Words(string text) =>
        text.ToLowerInvariant().Split(new[] { ' ', '·', ',', '-', '/', '.', '(', ')' }, StringSplitOptions.RemoveEmptyEntries).ToList();

    private static bool ContainsWords(IReadOnlyList<string> text, IReadOnlyList<string> words)
    {
        if (words.Count == 0) return false;
        for (var i = 0; i + words.Count <= text.Count; i++)
            if (!words.Where((w, k) => text[i + k] != w).Any()) return true;
        return false;
    }

    /// <summary>A floor's unit count and the worst tone among its markers (muted when it has none).</summary>
    public static (int Count, PinTone Worst) Summary(SiteFloorMap floor, IEnumerable<MapUnit> units, IEnumerable<UnitMapMarker> markers)
    {
        var ids = markers.Where(m => m.FloorMapId == floor.Id).Select(m => m.UnitId).ToHashSet();
        var tones = units.Where(u => ids.Contains(u.UnitId)).Select(u => u.Tone).ToList();
        return (tones.Count, tones.DefaultIfEmpty(PinTone.Muted).Max());
    }

    /// <summary>
    /// Where a unit dropped at <paramref name="drop"/> goes: the centre of the room outline it fell in when that outline is
    /// the unit's own or belongs to no unit yet and the room text matches, else the drop point.
    /// </summary>
    public static MapPoint Snap(MapPoint drop, MapUnit unit, IEnumerable<(string? Room, IReadOnlyList<MapPoint> Outline)> rooms)
    {
        foreach (var (room, outline) in rooms)
        {
            if (!FloorMapGeometry.Contains(outline, drop)) continue;
            if (room is null || unit.Room is null || string.Equals(room.Trim(), unit.Room.Trim(), StringComparison.CurrentCultureIgnoreCase))
                return FloorMapGeometry.Centre(outline);
        }

        return drop;
    }

    // ------------------------------------------------------------------ walking route

    /// <summary>
    /// A route from <paramref name="start"/> through the stops: the shortest walk (nearest stop next, then improved by
    /// swapping legs) or the most urgent first (worst tone first, nearest next within a tone), ending at the lift when set.
    /// </summary>
    public static WalkingRoute Route(MapPoint start, IReadOnlyList<(int UnitId, MapPoint Point, PinTone Tone)> stops, RouteOrder order,
        int pixelWidth, int pixelHeight, double? metresPerPixel, MapPoint? end = null)
    {
        double D(MapPoint a, MapPoint b) => FloorMapGeometry.Pixels(a, b, pixelWidth, pixelHeight);

        var ordered = new List<(int UnitId, MapPoint Point, PinTone Tone)>();
        var here = start;
        var groups = order == RouteOrder.MostUrgentFirst
            ? stops.GroupBy(s => s.Tone).OrderByDescending(g => g.Key).Select(g => g.ToList()).ToList()
            : new List<List<(int UnitId, MapPoint Point, PinTone Tone)>> { stops.ToList() };
        foreach (var group in groups)
        {
            var left = group.ToList();
            while (left.Count > 0)
            {
                var next = left.OrderBy(s => D(here, s.Point)).ThenBy(s => s.UnitId).First();
                left.Remove(next);
                ordered.Add(next);
                here = next.Point;
            }
        }

        if (order == RouteOrder.ShortestWalk) TwoOpt(ordered, start, end, D);

        var path = new List<MapPoint> { start };
        var result = new List<RouteStop>();
        double total = 0;
        var previous = start;
        for (var i = 0; i < ordered.Count; i++)
        {
            var leg = D(previous, ordered[i].Point);
            total += leg;
            result.Add(new RouteStop(ordered[i].UnitId, ordered[i].Point, i + 1, metresPerPixel is > 0 ? leg * metresPerPixel : null));
            path.Add(ordered[i].Point);
            previous = ordered[i].Point;
        }

        if (end is { } lift)
        {
            total += D(previous, lift);
            path.Add(lift);
        }

        return new WalkingRoute(path, result, metresPerPixel is > 0 ? total * metresPerPixel : null);
    }

    private static void TwoOpt(List<(int UnitId, MapPoint Point, PinTone Tone)> route, MapPoint start, MapPoint? end, Func<MapPoint, MapPoint, double> d)
    {
        MapPoint At(int i) => i < 0 ? start : i >= route.Count ? end ?? route[^1].Point : route[i].Point;
        var improved = true;
        for (var pass = 0; improved && pass < 50; pass++)
        {
            improved = false;
            for (var i = 0; i < route.Count - 1; i++)
            for (var k = i + 1; k < route.Count; k++)
            {
                var hasNext = k + 1 < route.Count || end is not null;
                var before = d(At(i - 1), At(i)) + (hasNext ? d(At(k), At(k + 1)) : 0);
                var after = d(At(i - 1), At(k)) + (hasNext ? d(At(i), At(k + 1)) : 0);
                if (after + 1e-9 >= before) continue;
                route.Reverse(i, k - i + 1);
                improved = true;
            }
        }
    }
}
