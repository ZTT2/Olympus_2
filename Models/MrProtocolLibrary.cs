using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Imaging;

namespace Olympus_2.Models;

/// <summary>
/// One MR series as its header reported the scanner's safety numbers (B5.19). Table <c>MrSeriesRecords</c> (synced, staff only). These
/// are the vendor's estimates for a standard patient, not measurements; B1+rms is often absent. No patient identifier: the series only
/// as a SHA-256 hash of its Series Instance UID.
/// </summary>
public sealed record MrSeriesRecord
{
    public int? Id { get; init; }
    public int UnitId { get; init; }
    public DateTime? StudyDate { get; init; }
    public string SeriesKeyHash { get; init; } = string.Empty;

    /// <summary>Protocol Name (0018,1030), else the Series Description.</summary>
    public string? Protocol { get; init; }

    public double? FieldStrengthT { get; init; }

    /// <summary>The whole-body SAR the header reported, W/kg (the classic SAR (0018,1316) or the IEC whole-body definition).</summary>
    public double? WholeBodySarWkg { get; init; }

    public double? HeadSarWkg { get; init; }

    /// <summary>B1+rms in µT: the standard B1rms (0018,1320) when present, else a tag the practice named in Settings; often absent.</summary>
    public double? B1rmsUt { get; init; }

    /// <summary>The RF operating mode: <see cref="MrProtocolLibrary.ModeNormal"/>, FirstLevel, SecondLevel, or null when not given.</summary>
    public string? OperatingMode { get; init; }

    /// <summary>dB/dt (0018,1318) in T/s.</summary>
    public double? DbdtTPerS { get; init; }

    /// <summary>The gradient operating mode, as <see cref="OperatingMode"/>.</summary>
    public string? DbdtMode { get; init; }

    public DateTime? ImportedDate { get; init; }
    public string? ImportedBy { get; init; }
}

/// <summary>A series header's safety numbers before it is matched to a unit.</summary>
public sealed record MrSeriesSource(MrSeriesRecord Record, string? DeviceSerial, string? StationName);

/// <summary>What an MR header import did.</summary>
public sealed record MrImportPlan(IReadOnlyList<MrSeriesRecord> ToAdd, int Duplicates, int NoUnit, int WithoutNumbers)
{
    public string Summary =>
        $"{ToAdd.Count.Plural("MR series", "MR series")} imported." + (Duplicates > 0 ? $" {Duplicates} already imported." : string.Empty) +
        (NoUnit > 0 ? $" {NoUnit} from a scanner that matches no unit here: choose the unit and import again." : string.Empty) +
        (WithoutNumbers > 0 ? $" {WithoutNumbers} had no SAR, B1+rms, dB/dt or operating mode in the header." : string.Empty);
}

/// <summary>A protocol of one scanner with its observed values (B5.19): the count, the SAR spread, the B1+rms when present and the modes.</summary>
public sealed record MrProtocolStats(int UnitId, string Protocol, int Series, double? SarMedian, double? SarP95, double? SarMax, double? B1rmsMedian,
    double? B1rmsMax, int WithB1rms, double? DbdtMax, IReadOnlyDictionary<string, int> OperatingModes, IReadOnlyDictionary<string, int> DbdtModes, double? FieldStrengthT,
    double? HeadSarMax = null)
{
    private static string Num(double? v) => DoseMonitoringStats.Format(v);
    public string SeriesText => Series.ToString(CultureInfo.CurrentCulture);
    public string SarText => SarMedian is null ? "—" : $"{Num(SarMedian)} / {Num(SarP95)} / {Num(SarMax)}";
    public string B1rmsText => B1rmsMedian is null ? "Not in headers" : $"{Num(B1rmsMedian)} / {Num(B1rmsMax)}";
    public string DbdtText => DbdtMax is null ? "—" : Num(DbdtMax);
    public string ModeText => MrProtocolLibrary.ModesText(OperatingModes);
    public string DbdtModeText => MrProtocolLibrary.ModesText(DbdtModes);
}

/// <summary>An MR Conditional implant's limits (B3.17 will fill this from its form). Null means "no limit stated".</summary>
public sealed record MrImplantLimits(double? FieldStrengthT = null, double? MaxWholeBodySarWkg = null, double? MaxHeadSarWkg = null, double? MaxB1rmsUt = null,
    double? MaxDbdtTPerS = null, string? MaxOperatingMode = null);

/// <summary>
/// Whether one scanner's protocol fits an implant's limits, with the reason for each miss and each unknown. <see cref="Fits"/> is true only when every
/// limit was checked against a value and none was exceeded: a value the headers do not carry is "not known", never a pass.
/// </summary>
public sealed record MrProtocolFit(MrProtocolStats Protocol, bool Fits, IReadOnlyList<string> Misses, IReadOnlyList<string> Unknown)
{
    public string Text => Misses.Count > 0 ? "Does not fit: " + string.Join("; ", Misses) + (Unknown.Count > 0 ? "; also not known: " + string.Join(", ", Unknown) : string.Empty)
        : Unknown.Count > 0 ? "Not known to fit (what the header shows is within the limits); not known: " + string.Join(", ", Unknown)
        : "Fits";
}

/// <summary>
/// The MR protocol SAR and B1+rms library (B5.19). <see cref="Stats"/> summarises a scanner's imported series by protocol;
/// <see cref="Check"/> is the lookup the MR Conditional implant check (B3.17) calls: given an implant's limits, which protocols fit.
/// The values are the scanner's estimates for a standard patient and a protocol's highest observed value is what the check uses.
/// </summary>
public static class MrProtocolLibrary
{
    public const string ModeNormal = "Normal", ModeFirst = "First level", ModeSecond = "Second level";

    /// <summary>The setting that names the private tag(s) holding B1+rms in µT, as "gggg,eeee" (comma-free groups separated by ';'). Blank: B1+rms is not read.</summary>
    public const string B1TagSetting = "MrSafety.B1rmsTags";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS MrSeriesRecords (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UnitID  INTEGER NOT NULL,
                                   StudyDate  TEXT,
                                   SeriesKeyHash  TEXT NOT NULL,
                                   Protocol  TEXT,
                                   FieldStrengthT  REAL,
                                   WholeBodySarWkg  REAL,
                                   HeadSarWkg  REAL,
                                   B1rmsUt  REAL,
                                   OperatingMode  TEXT,
                                   DbdtTPerS  REAL,
                                   DbdtMode  TEXT,
                                   ImportedDate  TEXT,
                                   ImportedBy  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_MrSeriesRecords_Unit ON MrSeriesRecords(UnitID);
                               CREATE INDEX IF NOT EXISTS IX_MrSeriesRecords_Key ON MrSeriesRecords(SeriesKeyHash);
                               """);
    }

    /// <summary>"IEC_FIRST_LEVEL", "FIRST LEVEL MODE", "first-level" → First level; NORMAL → Normal; SECOND → Second level; else null.</summary>
    public static string? NormaliseMode(string? text)
    {
        var t = (text ?? string.Empty).ToUpperInvariant().Replace('_', ' ').Replace('-', ' ');
        return t.Contains("SECOND") ? ModeSecond : t.Contains("FIRST") ? ModeFirst : t.Contains("NORMAL") ? ModeNormal : null;
    }

    private static int Rank(string? mode) => mode switch { ModeSecond => 2, ModeFirst => 1, ModeNormal => 0, _ => -1 };

    public static string ModesText(IReadOnlyDictionary<string, int> modes) =>
        modes.Count == 0 ? "—" : string.Join(", ", modes.OrderBy(m => Rank(m.Key)).Select(m => $"{m.Key} {m.Value}"));

    // ------------------------------------------------------------------ the statistics

    /// <summary>Each unit's protocols (names compared ignoring case and spacing) with their series count and spread, most series first.</summary>
    public static IReadOnlyList<MrProtocolStats> Stats(IEnumerable<MrSeriesRecord> records) =>
        records.GroupBy(r => (r.UnitId, Key: r.Protocol.Norm()))
            .Select(g =>
            {
                var list = g.ToList();
                var name = list.Select(r => r.Protocol.NullIfBlank()).FirstOrDefault(p => p is not null) ?? "(no protocol)";
                var sar = list.Select(r => r.WholeBodySarWkg).OfType<double>().ToList();
                var head = list.Select(r => r.HeadSarWkg).OfType<double>().ToList();
                var b1 = list.Select(r => r.B1rmsUt).OfType<double>().ToList();
                var dbdt = list.Select(r => r.DbdtTPerS).OfType<double>().ToList();
                static Dictionary<string, int> Count(IEnumerable<string?> modes) =>
                    modes.OfType<string>().GroupBy(m => m).ToDictionary(m => m.Key, m => m.Count());
                return new MrProtocolStats(g.Key.UnitId, name, list.Count, DoseMonitoringStats.Percentile(sar, 50), DoseMonitoringStats.Percentile(sar, 95),
                    sar.Count > 0 ? sar.Max() : null, DoseMonitoringStats.Percentile(b1, 50), b1.Count > 0 ? b1.Max() : null, b1.Count,
                    dbdt.Count > 0 ? dbdt.Max() : null, Count(list.Select(r => r.OperatingMode)), Count(list.Select(r => r.DbdtMode)),
                    list.Select(r => r.FieldStrengthT).OfType<double>().DefaultIfEmpty().Max() is var f and > 0 ? f : null, head.Count > 0 ? head.Max() : null);
            })
            .OrderByDescending(s => s.Series).ThenBy(s => s.Protocol, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    // ------------------------------------------------------------------ the implant lookup (for B3.17)

    /// <summary>
    /// Which protocols fit an implant's limits. A limit is checked against the protocol's highest observed value; when the header
    /// carried no value for a limit (B1+rms, head SAR or the field strength) the protocol is "not known" for it, not a pass. A scanner whose field
    /// strength differs from the implant's is a miss. Call it with <see cref="Stats"/> of the scanner's records.
    /// </summary>
    public static IReadOnlyList<MrProtocolFit> Check(IEnumerable<MrProtocolStats> protocols, MrImplantLimits limits)
    {
        string T(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        return protocols.Select(p =>
        {
            var misses = new List<string>();
            var unknown = new List<string>();
            if (limits.FieldStrengthT is { } b0)
            {
                if (p.FieldStrengthT is not { } field) unknown.Add("field strength");
                else if (Math.Abs(field - b0) > 0.1) misses.Add($"{T(field)} T scanner, implant is conditional at {T(b0)} T");
            }

            if (limits.MaxWholeBodySarWkg is { } sar)
            {
                if (p.SarMax is not { } max) unknown.Add("whole-body SAR");
                else if (max > sar) misses.Add($"whole-body SAR up to {T(max)} W/kg, limit {T(sar)}");
            }

            if (limits.MaxHeadSarWkg is { } headLimit)
            {
                if (p.HeadSarMax is not { } max) unknown.Add("head SAR");
                else if (max > headLimit) misses.Add($"head SAR up to {T(max)} W/kg, limit {T(headLimit)}");
            }

            if (limits.MaxB1rmsUt is { } b1)
            {
                if (p.B1rmsMax is not { } max) unknown.Add("B1+rms");
                else if (max > b1) misses.Add($"B1+rms up to {T(max)} µT, limit {T(b1)}");
            }

            if (limits.MaxDbdtTPerS is { } dbdt)
            {
                if (p.DbdtMax is not { } max) unknown.Add("dB/dt");
                else if (max > dbdt) misses.Add($"dB/dt up to {T(max)} T/s, limit {T(dbdt)}");
            }

            if (NormaliseMode(limits.MaxOperatingMode) is { } mode)
            {
                if (p.OperatingModes.Count == 0) unknown.Add("operating mode");
                else if (p.OperatingModes.Keys.Max(Rank) > Rank(mode)) misses.Add($"{p.OperatingModes.Keys.OrderByDescending(Rank).First().ToLowerInvariant()} mode, limit {mode.ToLowerInvariant()}");
            }

            return new MrProtocolFit(p, misses.Count == 0 && unknown.Count == 0, misses, unknown);
        }).ToList();
    }

    /// <summary>The protocols of a unit's stored series that fit an implant's limits: the call the implant check makes.</summary>
    public static IReadOnlyList<MrProtocolFit> FittingProtocols(int unitId, MrImplantLimits limits) =>
        Check(Stats(ForUnits(new[] { unitId })), limits);

    // ------------------------------------------------------------------ storage

    /// <summary>Which series to store (pure): each goes to the unit its serial or station matches, else the default; duplicates by key hash.</summary>
    public static MrImportPlan Plan(IEnumerable<MrSeriesSource> sources, IReadOnlyList<Units> units, Units? defaultUnit, IReadOnlySet<string> existing,
        int withoutNumbers, DateTime imported, string? by)
    {
        var seen = new HashSet<string>(existing, StringComparer.Ordinal);
        var toAdd = new List<MrSeriesRecord>();
        int duplicates = 0, noUnit = 0;
        foreach (var s in sources)
        {
            if (seen.Contains(s.Record.SeriesKeyHash)) { duplicates++; continue; }
            var unit = SeriesUnitCheck.BestMatch(s.DeviceSerial, s.StationName, units) ?? defaultUnit;
            if (unit?.id is not { } unitId) { noUnit++; continue; }
            seen.Add(s.Record.SeriesKeyHash);
            toAdd.Add(s.Record with { UnitId = unitId, ImportedDate = imported, ImportedBy = by.NullIfBlank() });
        }

        return new MrImportPlan(toAdd, duplicates, noUnit, withoutNumbers);
    }

    public static MrImportPlan Import(IEnumerable<MrSeriesSource> sources, int withoutNumbers, IReadOnlyList<Units> units, Units? defaultUnit, string? by)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var existing = Db.Query(transaction, "SELECT SeriesKeyHash FROM MrSeriesRecords", r => r.Str(0) ?? string.Empty).ToHashSet(StringComparer.Ordinal);
        var plan = Plan(sources, units, defaultUnit, existing, withoutNumbers, DateTime.UtcNow, by);
        foreach (var r in plan.ToAdd) Insert(transaction, r);
        transaction.Commit();
        return plan;
    }

    private static void Insert(SqliteTransaction transaction, MrSeriesRecord r) =>
        Db.Execute(transaction, """
                                INSERT INTO MrSeriesRecords (UnitID, StudyDate, SeriesKeyHash, Protocol, FieldStrengthT, WholeBodySarWkg, HeadSarWkg, B1rmsUt,
                                    OperatingMode, DbdtTPerS, DbdtMode, ImportedDate, ImportedBy)
                                VALUES ($unit, $date, $key, $protocol, $b0, $sar, $head, $b1, $mode, $dbdt, $dmode, $imported, $by)
                                """,
            ("$unit", r.UnitId), ("$date", r.StudyDate), ("$key", r.SeriesKeyHash), ("$protocol", r.Protocol), ("$b0", r.FieldStrengthT),
            ("$sar", r.WholeBodySarWkg), ("$head", r.HeadSarWkg), ("$b1", r.B1rmsUt), ("$mode", r.OperatingMode), ("$dbdt", r.DbdtTPerS),
            ("$dmode", r.DbdtMode), ("$imported", r.ImportedDate), ("$by", r.ImportedBy));

    public static List<MrSeriesRecord> ForUnits(IEnumerable<int> unitIds)
    {
        var ids = unitIds.Distinct().ToList();
        if (ids.Count == 0) return new List<MrSeriesRecord>();
        var list = string.Join(",", ids.Select(i => i.ToString(CultureInfo.InvariantCulture)));
        return Db.Query($"""
                         SELECT ID, UnitID, StudyDate, SeriesKeyHash, Protocol, FieldStrengthT, WholeBodySarWkg, HeadSarWkg, B1rmsUt, OperatingMode, DbdtTPerS,
                             DbdtMode, ImportedDate, ImportedBy
                         FROM MrSeriesRecords WHERE UnitID IN ({list}) ORDER BY StudyDate DESC, ID DESC
                         """, r => new MrSeriesRecord
        {
            Id = r.Int(0), UnitId = r.Int(1) ?? 0, StudyDate = r.Date(2), SeriesKeyHash = r.Str(3) ?? string.Empty, Protocol = r.Str(4),
            FieldStrengthT = r.Real(5), WholeBodySarWkg = r.Real(6), HeadSarWkg = r.Real(7), B1rmsUt = r.Real(8), OperatingMode = r.Str(9),
            DbdtTPerS = r.Real(10), DbdtMode = r.Str(11), ImportedDate = r.Date(12), ImportedBy = r.Str(13)
        });
    }

    internal static void DeleteForUnit(SqliteTransaction transaction, int unitId) =>
        Db.Execute(transaction, "DELETE FROM MrSeriesRecords WHERE UnitID = $u", ("$u", unitId));

    public static readonly IReadOnlyList<string> CsvHeaders = new[]
    {
        "Protocol", "Series", "Whole-body SAR median (W/kg)", "SAR 95th percentile (W/kg)", "SAR highest (W/kg)", "B1+rms median (µT)", "B1+rms highest (µT)",
        "Series with B1+rms", "dB/dt highest (T/s)", "RF operating modes", "Gradient operating modes"
    };

    public static IEnumerable<IEnumerable<string?>> CsvRows(IEnumerable<MrProtocolStats> rows)
    {
        static string? N(double? v) => v?.ToString("0.###", CultureInfo.InvariantCulture);
        foreach (var r in rows)
            yield return new[]
            {
                r.Protocol, r.Series.ToString(CultureInfo.InvariantCulture), N(r.SarMedian), N(r.SarP95), N(r.SarMax), N(r.B1rmsMedian), N(r.B1rmsMax),
                r.WithB1rms.ToString(CultureInfo.InvariantCulture), N(r.DbdtMax), r.ModeText, r.DbdtModeText
            };
    }
}
