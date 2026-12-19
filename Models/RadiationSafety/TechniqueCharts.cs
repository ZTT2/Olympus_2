using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Dosimetry;

namespace Olympus_2.Models.RadiationSafety;

/// <summary>A measured tube output: kV and air kerma per mAs at the chart's output distance.</summary>
public sealed record OutputPoint(double Kv, double MgyPerMas);

/// <summary>One line of a technique chart: the view and patient size, the technique, and what is posted in the room (null: not checked).</summary>
public sealed record TechniqueRow(string BodyPart, string Size, double? ThicknessCm, double Kv, double Mas, double SidCm, bool Grid, double? PostedKv = null, double? PostedMas = null);

/// <summary>A row worked out: the incident air kerma and entrance surface dose at the skin, the guidance level, and the posted technique's dose.</summary>
public sealed record TechniqueResult(TechniqueRow Row, double? EsakMgy, double? EsdMgy, double? GuidanceMgy, double? PostedEsdMgy, IReadOnlyList<string> Flags)
{
    public bool HasFlags => Flags.Count > 0;
}

/// <summary>A unit's technique chart (B3.19).</summary>
public sealed record TechniqueChart(int Id, int UnitId, string Title, string? Receptor, IReadOnlyList<OutputPoint> Outputs, double OutputDistanceCm, double BackscatterFactor,
    IReadOnlyList<TechniqueRow> Rows, string? Notes, DateTime? ModifiedDate);

/// <summary>
/// Technique charts for radiography, dental and portable units (B3.19; table <c>TechniqueCharts</c>, synced, staff only; rows and outputs are JSON).
/// The physicist enters the unit's measured output, builds the chart rows (or fills Small and Large from Medium) and checks the chart posted in the room
/// against the measurement; the chart prints for the room.
/// <para>
/// Physics, every step written out:
/// output at kV: from the measured points, a power law between the two nearest (log–log interpolation), the end segment beyond them; one point only:
/// output ∝ kV² (the usual approximation for a radiographic tube, for example Bushong, Radiologic Science for Technologists, ch. "X-ray emission").
/// Incident air kerma at the skin ESAK = output(kV) × mAs × (d_output ÷ (SID − thickness))², the inverse square law (as <see cref="DoseCalculator"/>).
/// Entrance surface dose ESD = ESAK × backscatter factor (typically 1.3 to 1.4 for diagnostic beams, IAEA TRS-457; the chart's own value is used).
/// Guidance levels: <see cref="RadiographyReferenceLevels"/> (IAEA Safety Series No. 115), matched by the row's view name.
/// Fill sizes: the radiographers' rule of thumb that mAs doubles for every <see cref="CmPerDoubling"/> cm more tissue at the same kV
/// (Carlton and Adler, Principles of Radiographic Imaging; Bushong).
/// </para>
/// </summary>
public static class TechniqueCharts
{
    public const string Table = "TechniqueCharts", Entity = "TechniqueChart";

    public const double DefaultOutputDistanceCm = 100, DefaultBackscatter = 1.35;

    /// <summary>The 4 cm rule: mAs × 2 for every 4 cm more patient thickness.</summary>
    public const double CmPerDoubling = 4;

    /// <summary>A posted technique whose dose differs from the built one by more than this is flagged.</summary>
    public const double PostedTolerance = 0.25;

    public static readonly IReadOnlyList<string> Sizes = ["Small", "Medium", "Large"];

    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS TechniqueCharts (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UnitID  INTEGER NOT NULL,
                                   Title  TEXT NOT NULL,
                                   Receptor  TEXT,
                                   Outputs  TEXT,
                                   OutputDistanceCm  REAL NOT NULL DEFAULT 100,
                                   BackscatterFactor  REAL NOT NULL DEFAULT 1.35,
                                   Rows  TEXT,
                                   Notes  TEXT,
                                   ModifiedDate  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_TechniqueCharts_Unit ON TechniqueCharts(UnitID);
                               """);
    }

    private const string Columns = "c.ID, c.UnitID, c.Title, c.Receptor, c.Outputs, c.OutputDistanceCm, c.BackscatterFactor, c.Rows, c.Notes, c.ModifiedDate";

    private static TechniqueChart Read(SqliteDataReader r) => new(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) ?? "", r.Str(3), ReadJson<OutputPoint>(r.Str(4)),
        r.Real(5) ?? DefaultOutputDistanceCm, r.Real(6) ?? DefaultBackscatter, ReadJson<TechniqueRow>(r.Str(7)), r.Str(8), r.Date(9));

    private static IReadOnlyList<T> ReadJson<T>(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<T>>(json, Json) ?? []; }
        catch (JsonException e)
        {
            Services.LogService.Warn("A technique chart's values could not be read; they are shown as empty.", e);
            return [];
        }
    }

    /// <summary>The charts of the units at these sites (null: every site), with the unit's site.</summary>
    public static List<(TechniqueChart Chart, int SiteId)> ForSites(IReadOnlySet<int>? sites)
    {
        ClientAccess.EnsureCanEdit();
        return Db.Query($"SELECT {Columns}, CAST(u.SiteID AS INTEGER) FROM TechniqueCharts c JOIN Units u ON u.ID = c.UnitID ORDER BY c.Title COLLATE NOCASE, c.ID",
                r => (Read(r), r.Int(10) ?? 0))
            .Where(x => sites is null || sites.Contains(x.Item2)).ToList();
    }

    public static TechniqueChart? Get(int id) => Db.QueryFirst($"SELECT {Columns} FROM TechniqueCharts c WHERE c.ID = $id", Read, ("$id", id));

    /// <summary>Output at <paramref name="kv"/> in mGy/mAs at the output distance (pure); null without a measured point.</summary>
    public static double? OutputAt(IReadOnlyList<OutputPoint> outputs, double kv)
    {
        var points = outputs.Where(p => p.Kv > 0 && p.MgyPerMas > 0).GroupBy(p => p.Kv).Select(g => g.First()).OrderBy(p => p.Kv).ToList();
        if (points.Count == 0 || kv <= 0) return null;
        if (points.Count == 1) return points[0].MgyPerMas * Math.Pow(kv / points[0].Kv, 2);
        var i = points.FindIndex(p => p.Kv >= kv);
        var (a, b) = i switch { -1 => (points[^2], points[^1]), 0 => (points[0], points[1]), _ => (points[i - 1], points[i]) };
        var exponent = Math.Log(b.MgyPerMas / a.MgyPerMas) / Math.Log(b.Kv / a.Kv);
        return a.MgyPerMas * Math.Pow(kv / a.Kv, exponent);
    }

    /// <summary>ESAK in mGy (pure): output(kV) × mAs × (d_output ÷ (SID − thickness))²; null without output or with the skin at or behind the focus.</summary>
    public static double? Esak(IReadOnlyList<OutputPoint> outputs, double outputDistanceCm, double kv, double mas, double sidCm, double? thicknessCm)
    {
        var skin = sidCm - (thicknessCm ?? 0);
        if (OutputAt(outputs, kv) is not { } output || skin <= 0 || mas <= 0) return null;
        return output * mas * Math.Pow(outputDistanceCm / skin, 2);
    }

    /// <summary>Works out every row of a chart (pure).</summary>
    public static IReadOnlyList<TechniqueResult> Evaluate(TechniqueChart chart) => chart.Rows.Select(r => Evaluate(chart, r)).ToList();

    public static TechniqueResult Evaluate(TechniqueChart chart, TechniqueRow row)
    {
        var esak = Esak(chart.Outputs, chart.OutputDistanceCm, row.Kv, row.Mas, row.SidCm, row.ThicknessCm);
        var esd = esak * chart.BackscatterFactor;
        var guidance = RadiographyReferenceLevels.For(row.BodyPart)?.EsdMgy;
        // A posted chart may list only one of kV and mAs: the other is the row's own.
        double? posted = row.PostedKv is not null || row.PostedMas is not null
            ? Esak(chart.Outputs, chart.OutputDistanceCm, row.PostedKv ?? row.Kv, row.PostedMas ?? row.Mas, row.SidCm, row.ThicknessCm) * chart.BackscatterFactor
            : null;
        var flags = new List<string>();
        if (esd is null) flags.Add(chart.Outputs.Count == 0 ? "No measured output" : "Check SID and thickness");
        if (esd is { } d && guidance is { } g && d > g && row.Size != "Large") flags.Add($"Above the {Show(g)} mGy guidance level");
        if (posted is { } p && esd is { } e && e > 0 && Math.Abs(p / e - 1) > PostedTolerance)
            flags.Add($"Posted chart gives {(p > e ? "+" : "")}{(p / e - 1) * 100:0} % dose");
        if (posted is { } p2 && guidance is { } g2 && p2 > g2 && row.Size != "Large") flags.Add("Posted technique above the guidance level");
        return new TechniqueResult(row, esak, esd, guidance, posted, flags);
    }

    /// <summary>
    /// Adds Small and Large rows from each Medium row with a thickness that has none yet (pure): thickness ∓ <paramref name="stepCm"/> and
    /// mAs × 2^(Δt ÷ <see cref="CmPerDoubling"/>), the same kV, SID and grid.
    /// </summary>
    public static IReadOnlyList<TechniqueRow> FillSizes(IReadOnlyList<TechniqueRow> rows, double stepCm = CmPerDoubling)
    {
        var list = rows.ToList();
        foreach (var medium in rows.Where(r => r.Size == "Medium" && r.ThicknessCm is > 0))
            foreach (var (size, delta) in new[] { ("Small", -stepCm), ("Large", stepCm) })
            {
                if (list.Any(r => string.Equals(r.BodyPart, medium.BodyPart, StringComparison.CurrentCultureIgnoreCase) && r.Size == size)) continue;
                var thickness = medium.ThicknessCm!.Value + delta;
                if (thickness <= 0) continue;
                var mas = Math.Round(medium.Mas * Math.Pow(2, delta / CmPerDoubling), 2);
                var at = list.IndexOf(medium) + (size == "Large" ? 1 : 0);
                list.Insert(at, medium with { Size = size, ThicknessCm = thickness, Mas = mas, PostedKv = null, PostedMas = null });
            }

        return list;
    }

    public static string? Problem(string? title, IReadOnlyList<OutputPoint> outputs, double outputDistance, double backscatter, IReadOnlyList<TechniqueRow> rows)
    {
        if (string.IsNullOrWhiteSpace(title)) return "Give the chart a title (the room and receptor, for example Room 2 table).";
        if (outputs.Any(o => o.Kv is <= 20 or > 160 || o.MgyPerMas <= 0)) return "Each output is a kV between 20 and 160 and an output above zero.";
        if (outputDistance <= 0) return "The output distance must be above zero.";
        if (backscatter is < 1 or > 2) return "The backscatter factor is between 1 and 2 (typically 1.3 to 1.4).";
        if (rows.FirstOrDefault(r => string.IsNullOrWhiteSpace(r.BodyPart) || r.Kv is <= 20 or > 160 || r.Mas <= 0 || r.SidCm <= 0 || r.ThicknessCm is < 0 || r.ThicknessCm >= r.SidCm) is { } bad)
            return $"Check the row {bad.BodyPart} {bad.Size}: a view name, kV 20 to 160, mAs and SID above zero, thickness below the SID.";
        return null;
    }

    public static int Save(int id, int unitId, string title, string? receptor, IReadOnlyList<OutputPoint> outputs, double outputDistance, double backscatter,
        IReadOnlyList<TechniqueRow> rows, string? notes)
    {
        if (Problem(title, outputs, outputDistance, backscatter, rows) is { } problem) throw new ArgumentException(problem);
        return SafetyStore.Save(Table, Entity, id,
        [
            ("UnitID", unitId), ("Title", title.Trim()), ("Receptor", receptor.NullIfBlank()), ("Outputs", JsonSerializer.Serialize(outputs, Json)),
            ("OutputDistanceCm", outputDistance), ("BackscatterFactor", backscatter), ("Rows", JsonSerializer.Serialize(rows, Json)), ("Notes", notes.NullIfBlank()),
            ("ModifiedDate", DateTime.Now.ToString("s", CultureInfo.InvariantCulture))
        ], $"{title.Trim()}, {rows.Count.Plural("row")}");
    }

    public static void Delete(int id) => SafetyStore.Delete(Table, Entity, id);

    /// <summary>"60: 0.032; 80: 0.058" to output points (kV: mGy/mAs), with a sentence when a part is not one.</summary>
    public static IReadOnlyList<OutputPoint> ParseOutputs(string? text, out string? problem)
    {
        problem = null;
        var list = new List<OutputPoint>();
        foreach (var part in (text ?? "").Split([';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var pair = part.Split([':', '='], StringSplitOptions.TrimEntries);
            if (pair.Length != 2 || SafetyStore.Number(pair[0].Replace("kV", "", StringComparison.OrdinalIgnoreCase)) is not { } kv
                                 || SafetyStore.Number(pair[1].Replace("mGy/mAs", "", StringComparison.OrdinalIgnoreCase)) is not { } output)
            {
                problem = $"Write the outputs as \"kV: mGy/mAs\" pairs, for example 80: 0.058; 100: 0.090. This part is not: {part}";
                return [];
            }

            list.Add(new OutputPoint(kv, output));
        }

        return list.OrderBy(o => o.Kv).ToList();
    }

    /// <summary>
    /// Chart lines to rows (pure), one per line: "view | size | thickness cm | kV | mAs | SID cm | grid or no grid | posted kV | posted mAs"; the thickness and
    /// the posted technique may stay empty; size is Small, Medium or Large (Medium when empty).
    /// </summary>
    public static IReadOnlyList<TechniqueRow> ParseRows(string? text, out string? problem)
    {
        problem = null;
        var rows = new List<TechniqueRow>();
        foreach (var line in (text ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0))
        {
            var p = line.Split('|', StringSplitOptions.TrimEntries);
            var size = p.Length > 1 ? Sizes.FirstOrDefault(s => s.Equals(p[1], StringComparison.OrdinalIgnoreCase)) ?? (p[1].Length == 0 ? "Medium" : null) : null;
            double? Cell(int i) => p.Length > i && p[i].Length > 0 ? SafetyStore.Number(p[i]) : null;
            var grid = p.Length > 6 ? p[6].ToLowerInvariant() : "";
            if (p.Length < 6 || p[0].Length == 0 || size is null || (p[2].Length > 0 && Cell(2) is null) || Cell(3) is not { } kv || Cell(4) is not { } mas || Cell(5) is not { } sid
                || grid is not ("" or "grid" or "yes" or "no grid" or "no" or "none") || (p.Length > 7 && p[7].Length > 0 && Cell(7) is null) || (p.Length > 8 && p[8].Length > 0 && Cell(8) is null))
            {
                problem = $"Write each row as \"view | size | thickness cm | kV | mAs | SID cm | grid | posted kV | posted mAs\" (the thickness and posted technique may be empty). This line is not: {line}";
                return [];
            }

            rows.Add(new TechniqueRow(p[0], size, Cell(2), kv, mas, sid, grid is "grid" or "yes", Cell(7), Cell(8)));
        }

        return rows;
    }

    /// <summary>The rows as the form shows them, one per line.</summary>
    public static string RowsText(IEnumerable<TechniqueRow> rows) =>
        string.Join(Environment.NewLine, rows.Select(r => string.Join(" | ", r.BodyPart, r.Size, r.ThicknessCm is { } t ? Show(t, "0.#") : "", Show(r.Kv, "0.#"), Show(r.Mas, "0.###"),
            Show(r.SidCm, "0.#"), r.Grid ? "grid" : "no grid", r.PostedKv is { } pk ? Show(pk, "0.#") : "", r.PostedMas is { } pm ? Show(pm, "0.###") : "").TrimEnd(' ', '|')));

    public static string OutputsText(IEnumerable<OutputPoint> outputs) =>
        string.Join("; ", outputs.Select(o => $"{Show(o.Kv, "0.#")}: {Show(o.MgyPerMas, "0.####")}"));

    public static string Show(double value, string format = "0.##") => value.ToString(format, CultureInfo.CurrentCulture);
}
