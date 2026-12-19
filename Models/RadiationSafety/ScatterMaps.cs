using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models.RadiationSafety;

/// <summary>A scatter reading in the room: where (metres from the room's top-left corner) and what the meter read.</summary>
public sealed record ScatterPoint(string Label, double X, double Y, double Value);

/// <summary>Where a member of staff stands during the procedure (metres from the room's top-left corner).</summary>
public sealed record StaffPosition(string Name, double X, double Y);

/// <summary>A scatter map of a fluoroscopy, C-arm or portable room (B3.20).</summary>
public sealed record ScatterMap(int Id, int UnitId, string Title, string Source, double RoomWidth, double RoomLength, double CentreX, double CentreY,
    string? Distribution, double? PatientsPerWeek, string ReadingUnit, IReadOnlyList<ScatterPoint> Points, IReadOnlyList<StaffPosition> Staff, string? Notes,
    DateTime? ModifiedDate)
{
    public bool IsMeasured => Source == ScatterMaps.Measured;

    /// <summary>The unit the map's values are in: the readings' unit, or µGy per patient for the NCRP 147 model.</summary>
    public string ValueUnit => IsMeasured ? ReadingUnit : ScatterMaps.ModelUnit;
}

/// <summary>A staff position with the value there.</summary>
public sealed record StaffValue(StaffPosition Position, double Value, double Distance);

/// <summary>
/// In-room scatter maps (B3.20; table <c>ScatterMaps</c>, synced, staff only; points and staff positions are JSON): the air kerma around the table of a
/// fluoroscopy, C-arm or portable room, as bands with isodose lines, staff positions and a poster for the room.
/// <para>
/// The patient is the scatter source (NCRP Report No. 147, secondary barriers), at the scatter centre. Two sources:
/// Measured: survey meter readings round the table, all with the same technique and phantom. Each reading gives the kerma at 1 m by the inverse square
/// law (k = value × d²); the map uses their geometric mean, corrected by direction (the log ratio of the readings, interpolated by angle with inverse
/// squared angular distance weights), over d². Readings nearer than <see cref="MinDistance"/> m are not used (the source is not a point there).
/// Model: NCRP 147 Table 4.7's leakage plus side-scatter air kerma per patient at 1 m for the chosen workload distribution (built in as
/// <see cref="NcrpTable47"/>), over d². These are unshielded air kerma values: no apron, no ceiling shield, no table drape.
/// </para>
/// </summary>
public static class ScatterMaps
{
    public const string Table = "ScatterMaps", Entity = "ScatterMap";

    public const string Measured = "Measured", Model = "Model";

    public const string ModelUnit = "µGy per patient";

    /// <summary>Readings and map points nearer the scatter centre than this are held at this distance.</summary>
    public const double MinDistance = 0.3;

    public static readonly IReadOnlyList<string> ReadingUnits = ["µGy/h", "µSv/h", "mR/h", "µGy per exposure", "µGy per minute"];

    /// <summary>The NCRP 147 Table 4.7 distributions that suit a room with a fluoroscopy or C-arm table.</summary>
    public static readonly IReadOnlyList<string> Distributions = ["Fluoroscopy Tube (R&F room)", "Cardiac Angiography", "Peripheral Angiography", "Rad Room (all barriers)"];

    private static readonly JsonSerializerOptions Json = new();

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS ScatterMaps (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UnitID  INTEGER NOT NULL,
                                   Title  TEXT NOT NULL,
                                   Source  TEXT NOT NULL,
                                   RoomWidth  REAL NOT NULL,
                                   RoomLength  REAL NOT NULL,
                                   CentreX  REAL NOT NULL,
                                   CentreY  REAL NOT NULL,
                                   Distribution  TEXT,
                                   PatientsPerWeek  REAL,
                                   ReadingUnit  TEXT,
                                   Points  TEXT,
                                   Staff  TEXT,
                                   Notes  TEXT,
                                   ModifiedDate  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_ScatterMaps_Unit ON ScatterMaps(UnitID);
                               """);
    }

    private const string Columns = "m.ID, m.UnitID, m.Title, m.Source, m.RoomWidth, m.RoomLength, m.CentreX, m.CentreY, m.Distribution, m.PatientsPerWeek, m.ReadingUnit, m.Points, m.Staff, m.Notes, m.ModifiedDate";

    private static ScatterMap Read(SqliteDataReader r) => new(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) ?? "", r.Str(3) ?? Measured, r.Real(4) ?? 6, r.Real(5) ?? 6, r.Real(6) ?? 3,
        r.Real(7) ?? 3, r.Str(8), r.Real(9), r.Str(10) ?? ReadingUnits[0], ReadJson<ScatterPoint>(r.Str(11)), ReadJson<StaffPosition>(r.Str(12)), r.Str(13), r.Date(14));

    private static IReadOnlyList<T> ReadJson<T>(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<T>>(json, Json) ?? []; }
        catch (JsonException e)
        {
            Services.LogService.Warn("A scatter map's values could not be read; they are shown as empty.", e);
            return [];
        }
    }

    public static List<(ScatterMap Map, int SiteId)> ForSites(IReadOnlySet<int>? sites)
    {
        ClientAccess.EnsureCanEdit();
        return Db.Query($"SELECT {Columns}, CAST(u.SiteID AS INTEGER) FROM ScatterMaps m JOIN Units u ON u.ID = m.UnitID ORDER BY m.Title COLLATE NOCASE, m.ID",
                r => (Read(r), r.Int(15) ?? 0))
            .Where(x => sites is null || sites.Contains(x.Item2)).ToList();
    }

    public static ScatterMap? Get(int id) => Db.QueryFirst($"SELECT {Columns} FROM ScatterMaps m WHERE m.ID = $id", Read, ("$id", id));

    private static double Distance(ScatterMap map, double x, double y) => Math.Max(MinDistance, Math.Sqrt(Math.Pow(x - map.CentreX, 2) + Math.Pow(y - map.CentreY, 2)));

    private static double Angle(ScatterMap map, double x, double y) => Math.Atan2(y - map.CentreY, x - map.CentreX);

    /// <summary>The model's kerma per patient at 1 m in µGy (NCRP 147 Table 4.7, leakage + side-scatter), or null for an unknown distribution.</summary>
    public static double? ModelAt1M(string? distribution) =>
        NcrpTable47.Get(distribution)?.Kerma(NcrpTable47.LeakageSideScatter) is { } mGy ? mGy * 1000 : null;

    /// <summary>
    /// How much higher the model's kerma is toward the beam-entry side than the side-scatter value it maps (pure): NCRP 147 Table 4.7 leakage +
    /// forward/backscatter over leakage + side-scatter for the distribution (about 1.4 to 1.5 for radiographic rooms); null for an unknown distribution.
    /// </summary>
    public static double? ForwardBackscatterRatio(string? distribution) =>
        NcrpTable47.Get(distribution) is { } row && row.Kerma(NcrpTable47.LeakageSideScatter) is > 0 and var side && row.Kerma(NcrpTable47.LeakageForwardBackscatter) is { } fb
            ? fb / side : null;

    /// <summary>The value at a point of the room (pure), in <see cref="ScatterMap.ValueUnit"/>; null when the map has nothing to work from.</summary>
    public static double? ValueAt(ScatterMap map, double x, double y)
    {
        var d = Distance(map, x, y);
        if (!map.IsMeasured) return ModelAt1M(map.Distribution) is { } k ? k / (d * d) : null;
        var used = map.Points.Where(p => p.Value > 0 && Math.Sqrt(Math.Pow(p.X - map.CentreX, 2) + Math.Pow(p.Y - map.CentreY, 2)) >= MinDistance).ToList();
        if (used.Count == 0) return null;
        var ks = used.Select(p => (Angle: Angle(map, p.X, p.Y), LogK: Math.Log(p.Value * Math.Pow(Distance(map, p.X, p.Y), 2)))).ToList();
        var meanLog = ks.Average(k => k.LogK);
        var correction = 0.0;
        if (ks.Count > 1)
        {
            var theta = Angle(map, x, y);
            double weights = 0, sum = 0;
            foreach (var k in ks)
            {
                var delta = Math.Abs(Math.IEEERemainder(theta - k.Angle, 2 * Math.PI));
                var w = 1 / (delta * delta + 1e-3);
                weights += w;
                sum += w * (k.LogK - meanLog);
            }

            correction = sum / weights;
        }

        return Math.Exp(meanLog + correction) / (d * d);
    }

    /// <summary>Each staff position with its value (pure).</summary>
    public static IReadOnlyList<StaffValue> StaffValues(ScatterMap map) =>
        map.Staff.Select(s => ValueAt(map, s.X, s.Y) is { } v ? new StaffValue(s, v, Distance(map, s.X, s.Y)) : null).OfType<StaffValue>().ToList();

    /// <summary>
    /// The isodose levels for a map (pure): 1, 2 and 5 times a power of ten between the lowest value at the room's corners and four times the value
    /// at 1 m (0.5 m from the patient), at most <paramref name="count"/>, highest first. A room so small that its corners are all near the patient
    /// still gets the levels just below the highest value, so the map is never blank.
    /// </summary>
    public static IReadOnlyList<double> Levels(ScatterMap map, int count = 5)
    {
        if (ValueAt(map, map.CentreX + 1, map.CentreY) is not { } atOneMetre) return [];
        var corners = new[] { (0.0, 0.0), (map.RoomWidth, 0.0), (0.0, map.RoomLength), (map.RoomWidth, map.RoomLength) };
        var lowest = corners.Select(c => ValueAt(map, c.Item1, c.Item2) ?? atOneMetre).Min();
        var levels = new List<double>();
        for (var exponent = (int)Math.Floor(Math.Log10(atOneMetre * 4)); exponent >= Math.Floor(Math.Log10(lowest)) - 1 && levels.Count < 40; exponent--)
            foreach (var m in new[] { 5.0, 2.0, 1.0 })
            {
                var v = m * Math.Pow(10, exponent);
                if (v <= atOneMetre * 4 && v >= lowest) levels.Add(v);
            }

        if (levels.Count == 0)
        {
            var top = Math.Max(atOneMetre * 4, lowest);
            for (var exponent = (int)Math.Floor(Math.Log10(top)); levels.Count < count && exponent > Math.Floor(Math.Log10(top)) - 4; exponent--)
                foreach (var m in new[] { 5.0, 2.0, 1.0 })
                    if (m * Math.Pow(10, exponent) <= top) levels.Add(m * Math.Pow(10, exponent));
        }

        return levels.OrderByDescending(v => v).Take(count).ToList();
    }

    /// <summary>The band of a value (pure): 0 for at or above the highest level, up to levels.Count for below the lowest.</summary>
    public static int Band(IReadOnlyList<double> levels, double value)
    {
        for (var i = 0; i < levels.Count; i++)
            if (value >= levels[i]) return i;
        return levels.Count;
    }

    public static string? Problem(string? title, string source, double width, double length, double cx, double cy, string? distribution, IReadOnlyList<ScatterPoint> points,
        IReadOnlyList<StaffPosition> staff)
    {
        if (string.IsNullOrWhiteSpace(title)) return "Give the map a title (the room, for example Cath lab 2).";
        if (source is not (Measured or Model)) return "Choose measured readings or the NCRP 147 model.";
        if (width is <= 0 or > 50 || length is <= 0 or > 50) return "The room's width and length are 0.5 to 50 m.";
        if (cx < 0 || cy < 0 || cx > width || cy > length) return "The scatter centre (the patient at the table) must be inside the room.";
        if (source == Model && ModelAt1M(distribution) is null) return "Choose the NCRP 147 workload distribution for the model.";
        if (points.Any(p => p.X < 0 || p.Y < 0 || p.X > width || p.Y > length || p.Value < 0)) return "Each reading is inside the room with a value of zero or more.";
        if (staff.Any(p => p.X < 0 || p.Y < 0 || p.X > width || p.Y > length)) return "Each staff position is inside the room.";
        return null;
    }

    public static int Save(int id, int unitId, string title, string source, double width, double length, double cx, double cy, string? distribution, double? patientsPerWeek,
        string? unit, IReadOnlyList<ScatterPoint> points, IReadOnlyList<StaffPosition> staff, string? notes)
    {
        if (Problem(title, source, width, length, cx, cy, distribution, points, staff) is { } problem) throw new ArgumentException(problem);
        return SafetyStore.Save(Table, Entity, id,
        [
            ("UnitID", unitId), ("Title", title.Trim()), ("Source", source), ("RoomWidth", width), ("RoomLength", length), ("CentreX", cx), ("CentreY", cy),
            ("Distribution", source == Model ? distribution : null), ("PatientsPerWeek", patientsPerWeek), ("ReadingUnit", ReadingUnits.Contains(unit) ? unit : ReadingUnits[0]),
            ("Points", JsonSerializer.Serialize(points, Json)), ("Staff", JsonSerializer.Serialize(staff, Json)), ("Notes", notes.NullIfBlank()),
            ("ModifiedDate", DateTime.Now.ToString("s", CultureInfo.InvariantCulture))
        ], $"{title.Trim()}, {(source == Measured ? points.Count.Plural("reading") : "NCRP 147 model")}");
    }

    public static void Delete(int id) => SafetyStore.Delete(Table, Entity, id);

    /// <summary>"Value" lines: "label: x, y: value" for readings, "name: x, y" for staff (pure); a sentence when a line is not one.</summary>
    public static IReadOnlyList<ScatterPoint> ParsePoints(string? text, out string? problem)
    {
        problem = null;
        var list = new List<ScatterPoint>();
        foreach (var line in Lines(text))
        {
            var parts = line.Split(':', StringSplitOptions.TrimEntries);
            if (parts.Length != 3 || XY(parts[1]) is not { } xy || SafetyStore.Number(parts[2]) is not { } value)
            {
                problem = $"Write each reading as \"label: x, y: value\" (metres from the room's top-left corner). This line is not: {line}";
                return [];
            }

            list.Add(new ScatterPoint(parts[0], xy.X, xy.Y, value));
        }

        return list;
    }

    public static IReadOnlyList<StaffPosition> ParseStaff(string? text, out string? problem)
    {
        problem = null;
        var list = new List<StaffPosition>();
        foreach (var line in Lines(text))
        {
            var parts = line.Split(':', StringSplitOptions.TrimEntries);
            if (parts.Length != 2 || parts[0].Length == 0 || XY(parts[1]) is not { } xy)
            {
                problem = $"Write each position as \"name: x, y\" (metres from the room's top-left corner). This line is not: {line}";
                return [];
            }

            list.Add(new StaffPosition(parts[0], xy.X, xy.Y));
        }

        return list;
    }

    private static IEnumerable<string> Lines(string? text) => (text ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0);

    private static (double X, double Y)? XY(string text)
    {
        var parts = text.Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 2 && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                                 && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y) ? (x, y) : null;
    }

    public static string PointsText(IEnumerable<ScatterPoint> points) =>
        string.Join(Environment.NewLine, points.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Label}: {p.X:0.##}, {p.Y:0.##}: {p.Value:0.####}")));

    public static string StaffText(IEnumerable<StaffPosition> staff) =>
        string.Join(Environment.NewLine, staff.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Name}: {p.X:0.##}, {p.Y:0.##}")));
}
