using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models.RadiationSafety;

/// <summary>One place surveyed: where, what the instrument read and the action level there (null: the survey's own).</summary>
public sealed record SurveyPoint(string Location, double Reading, double? ActionLevel = null, string? Note = null);

/// <summary>A point with its result: the net value compared (dpm/100 cm² for a wipe, the reading for an area survey) and whether it is over.</summary>
public sealed record SurveyPointResult(SurveyPoint Point, double Value, double? Level, bool Over)
{
    public string ResultText => Level is null ? "No action level" : Over ? "Over the action level" : "Below the action level";
}

/// <summary>
/// One wipe test or area survey at a client site's nuclear medicine area (B3.16). A wipe test counts each wipe in a well counter or with a probe
/// (gross counts per minute) and gives removable contamination as net dpm per wipe (taken over 100 cm²): (gross − background) ÷ counting efficiency.
/// An area survey reads the ambient dose rate with a survey meter. Each point is compared with its action level, or the survey's.
/// </summary>
public sealed record NmSurvey(int Id, int SiteId, string Kind, DateTime SurveyDate, string? Area, string? Nuclide, string? Instrument, double? Background,
    double? Efficiency, string ReadingUnit, double? ActionLevel, IReadOnlyList<SurveyPoint> Points, string? SurveyedBy, string? Notes)
{
    public bool IsWipe => Kind == NmSurveys.Wipe;

    public string KindText => IsWipe ? "Wipe test" : "Area survey";

    /// <summary>The unit results are compared in: dpm/100 cm² for a wipe, the reading's unit for an area survey.</summary>
    public string ResultUnit => IsWipe ? NmSurveys.DpmUnit : ReadingUnit;

    public IReadOnlyList<SurveyPointResult> Results => Points.Select(p => NmSurveys.Evaluate(this, p)).ToList();

    public int OverCount => Results.Count(r => r.Over);
}

/// <summary>
/// Wipe tests and area surveys of nuclear medicine areas at client sites (B3.16; table <c>NmSurveys</c>, synced, staff only; the points are JSON in the row).
/// <para>
/// Action levels are the licence's: the person types them. <see cref="SuggestedLevels"/> offers the trigger levels of the NRC's model survey procedure
/// (NUREG-1556 Vol. 9, model procedure for area surveys): removable contamination in restricted areas 2,000 dpm/100 cm² for the group of P-32, Co-58, Fe-59, Co-60,
/// Se-75, Sr-85, In-111, I-123, I-125, I-131, Sm-153, Yb-169, Hg-197, Au-198 and Tl-201, and 20,000 dpm/100 cm² for Cr-51, Co-57, Ga-67, Tc-99m and Xe-133;
/// in unrestricted areas a tenth of those. A licence or an Agreement State rule that says otherwise wins. Surveys are kept 3 years (10 CFR 35.2070).
/// </para>
/// </summary>
public static class NmSurveys
{
    public const string Table = "NmSurveys", Entity = "NmSurvey";

    public const string Wipe = "Wipe", Area = "Area";

    public const string DpmUnit = "dpm/100 cm²";

    /// <summary>The units an area survey meter reads in, and the counts a wipe counter gives.</summary>
    public static readonly IReadOnlyList<string> AreaUnits = ["µSv/h", "mR/h", "µR/h", "mrem/h"];

    public const string CpmUnit = "cpm";

    /// <summary>The nuclides of NUREG-1556 Vol. 9 model area-survey procedure's higher-level group (Cr-51, Co-57, Ga-67, Tc-99m, Xe-133).</summary>
    public static readonly IReadOnlySet<string> HigherLevelGroup = new HashSet<string>(["Cr-51", "Co-57", "Ga-67", "Tc-99m", "Xe-133"], StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The suggested removable contamination action level in dpm/100 cm² (NUREG-1556 Vol. 9, model procedure for area surveys): restricted area 2,000 (20,000 for the
    /// <see cref="HigherLevelGroup"/>), unrestricted area a tenth. Null for a nuclide in neither group: the licence must say.
    /// </summary>
    public static double? SuggestedLevels(string? nuclide, bool restricted)
    {
        if (string.IsNullOrWhiteSpace(nuclide)) return null;
        var n = nuclide.Trim();
        double? level = HigherLevelGroup.Contains(n) ? 20_000 : LowerLevelGroup.Contains(n) ? 2_000 : null;
        return level is { } l ? restricted ? l : l / 10 : null;
    }

    private static readonly IReadOnlySet<string> LowerLevelGroup = new HashSet<string>(
        ["P-32", "Co-58", "Fe-59", "Co-60", "Se-75", "Sr-85", "In-111", "I-123", "I-125", "I-131", "Sm-153", "Yb-169", "Hg-197", "Au-198", "Tl-201"], StringComparer.OrdinalIgnoreCase);

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS NmSurveys (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   SiteID  INTEGER NOT NULL,
                                   Kind  TEXT NOT NULL,
                                   SurveyDate  TEXT NOT NULL,
                                   Area  TEXT,
                                   Nuclide  TEXT,
                                   Instrument  TEXT,
                                   Background  REAL,
                                   Efficiency  REAL,
                                   ReadingUnit  TEXT,
                                   ActionLevel  REAL,
                                   Points  TEXT,
                                   SurveyedBy  TEXT,
                                   Notes  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_NmSurveys_Site ON NmSurveys(SiteID, SurveyDate);
                               """);
    }

    private const string Columns = "ID, SiteID, Kind, SurveyDate, Area, Nuclide, Instrument, Background, Efficiency, ReadingUnit, ActionLevel, Points, SurveyedBy, Notes";

    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    private static NmSurvey Read(SqliteDataReader r) => new(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) ?? Area, r.Date(3) ?? DateTime.MinValue, r.Str(4), r.Str(5), r.Str(6),
        r.Real(7), r.Real(8), r.Str(9) ?? AreaUnits[0], r.Real(10), ReadPoints(r.Str(11)), r.Str(12), r.Str(13));

    public static IReadOnlyList<SurveyPoint> ReadPoints(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<SurveyPoint>>(json, Json) ?? []; }
        catch (JsonException e)
        {
            Services.LogService.Warn("A survey's points could not be read; they are shown as empty.", e);
            return [];
        }
    }

    public static List<NmSurvey> ForSites(IReadOnlySet<int>? sites)
    {
        ClientAccess.EnsureCanEdit();
        return Db.Query($"SELECT {Columns} FROM NmSurveys ORDER BY SurveyDate DESC, ID DESC", Read).Where(s => sites is null || sites.Contains(s.SiteId)).ToList();
    }

    public static NmSurvey? Get(int id) => Db.QueryFirst($"SELECT {Columns} FROM NmSurveys WHERE ID = $id", Read, ("$id", id));

    /// <summary>A point's result (pure). A wipe's value is (gross − background) ÷ efficiency in dpm, never below zero.</summary>
    public static SurveyPointResult Evaluate(NmSurvey survey, SurveyPoint point)
    {
        var value = point.Reading;
        if (survey.IsWipe)
        {
            var net = point.Reading - (survey.Background ?? 0);
            value = survey.Efficiency is > 0 and <= 1 and var e ? Math.Max(0, net) / e : Math.Max(0, net);
        }

        var level = point.ActionLevel ?? survey.ActionLevel;
        return new SurveyPointResult(point, value, level, level is { } l && value > l);
    }

    /// <summary>"Kitchen sink: 1200" lines to points: one point per line, "location: reading" or "location: reading: action level".</summary>
    public static IReadOnlyList<SurveyPoint> ParsePoints(string? text, out string? problem)
    {
        problem = null;
        var points = new List<SurveyPoint>();
        foreach (var raw in (text ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0))
        {
            var parts = raw.Split(':').Select(p => p.Trim()).ToArray();
            if (parts.Length < 2 || parts[0].Length == 0 || SafetyStore.Number(parts[1]) is not { } reading || reading < 0)
            {
                problem = $"Write each point as \"place: reading\" (optionally \": action level\"). This line is not: {raw}";
                return [];
            }

            points.Add(new SurveyPoint(parts[0], reading, parts.Length > 2 ? SafetyStore.Number(parts[2]) : null));
        }

        return points;
    }

    /// <summary>The points as the form shows them, one per line.</summary>
    public static string PointsText(IEnumerable<SurveyPoint> points) =>
        string.Join(Environment.NewLine, points.Select(p => $"{p.Location}: {SafetyStore.Show(p.Reading, "0.####")}" + (p.ActionLevel is { } l ? $": {SafetyStore.Show(l, "0.####")}" : "")));

    public static string? Problem(string kind, DateTime? date, double? efficiency, IReadOnlyList<SurveyPoint> points)
    {
        if (kind is not (Wipe or Area)) return "Choose a wipe test or an area survey.";
        if (date is null) return "Enter the day of the survey.";
        if (date.Value.Date > DateTime.Today) return "A survey can't be dated in the future.";
        if (kind == Wipe && efficiency is not (> 0 and <= 1)) return "Type the counter's efficiency for the nuclide as a fraction, for example 0.75.";
        if (points.Count == 0) return "Add at least one point: \"place: reading\", one per line.";
        return null;
    }

    public static int Save(int id, int siteId, string kind, DateTime? date, string? area, string? nuclide, string? instrument, double? background, double? efficiency,
        string? unit, double? actionLevel, IReadOnlyList<SurveyPoint> points, string? by, string? notes)
    {
        if (Problem(kind, date, efficiency, points) is { } problem) throw new ArgumentException(problem);
        return SafetyStore.Save(Table, Entity, id,
        [
            ("SiteID", siteId), ("Kind", kind), ("SurveyDate", date!.Value.ToIsoDay()), ("Area", area.NullIfBlank()), ("Nuclide", nuclide.NullIfBlank()),
            ("Instrument", instrument.NullIfBlank()), ("Background", background), ("Efficiency", kind == Wipe ? efficiency : null),
            ("ReadingUnit", kind == Wipe ? CpmUnit : AreaUnits.Contains(unit) ? unit : AreaUnits[0]), ("ActionLevel", actionLevel),
            ("Points", JsonSerializer.Serialize(points, Json)), ("SurveyedBy", by.NullIfBlank() ?? GlobalConfig.currentUser?.DisplayName), ("Notes", notes.NullIfBlank())
        ], $"{(kind == Wipe ? "Wipe test" : "Area survey")} {date:yyyy-MM-dd}, {points.Count.Plural("point")}");
    }

    public static void Delete(int id) => SafetyStore.Delete(Table, Entity, id, "Only an administrator deletes a survey record. It is kept for 3 years (10 CFR 35.2070).");
}
