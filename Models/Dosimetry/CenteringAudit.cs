using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models.Dosimetry;

/// <summary>One CT series' patient centering as kept (B5.21): numbers only, never pixels, a patient name or ID.</summary>
public sealed record CenteringSeries
{
    public int? Id { get; init; }
    public int UnitId { get; init; }
    public DateTime? SeriesDate { get; init; }

    /// <summary>SHA-256 of the Series Instance UID: the duplicate check.</summary>
    public string SeriesKeyHash { get; init; } = string.Empty;

    public string? Protocol { get; init; }

    /// <summary>Patient below (+) or above (−) the isocentre, mm.</summary>
    public double VerticalMm { get; init; }

    public double LateralMm { get; init; }
    public double ApMm { get; init; }

    /// <summary>The header's Table Height (0018,1130) in mm, when the scanner wrote it.</summary>
    public double? TableHeightMm { get; init; }

    public double? Kvp { get; init; }
    public DateTime? ImportedDate { get; init; }
}

/// <summary>One row of the patient centering table: a scanner's series of a protocol (or of every protocol).</summary>
public sealed record CenteringRow(string Scanner, string Protocol, int Series, double MedianVerticalMm, double SpreadMm, double P5, double P95,
    double OutsidePercent, double LowPercent, double MedianApMm, string TrendText, double LimitMm)
{
    public bool IsTotal => Protocol.Length == 0;
    public string ProtocolText => IsTotal ? "All protocols" : Protocol;
    public string SeriesText => Series.ToString(CultureInfo.CurrentCulture);
    public string MedianText => MedianVerticalMm.ToString("+0.#;−0.#;0", CultureInfo.CurrentCulture);
    public string SpreadText => $"{SpreadMm.ToString("0.#", CultureInfo.CurrentCulture)} (5th to 95th: {P5.ToString("+0;−0;0", CultureInfo.CurrentCulture)} to {P95.ToString("+0;−0;0", CultureInfo.CurrentCulture)})";
    public string OutsideText => $"{OutsidePercent.ToString("0", CultureInfo.CurrentCulture)} % (low {LowPercent.ToString("0", CultureInfo.CurrentCulture)} %)";
    public string ApText => MedianApMm.ToString("0", CultureInfo.CurrentCulture);

    /// <summary>Fail when most series are off by more than the limit, Warning when the median is, Pass otherwise.</summary>
    public string StateClass => OutsidePercent >= 50 ? "Fail" : Math.Abs(MedianVerticalMm) > LimitMm ? "Warning" : "Pass";
}

/// <summary>
/// The patient centering audit's data (B5.21). Table <c>CtCenteringSeries</c> (synced, staff only): one row per CT series with the vertical and
/// lateral offset of the patient from the isocentre and the patient's front-to-back size, the protocol, the date, the table height and kVp;
/// no pixels, patient name or ID (the series only as a SHA-256 hash). Table <c>CtCenteringUnits</c> (synced, staff only): the units whose
/// received series are audited; none by default (opt-in per unit).
/// </summary>
public static class CenteringAudit
{
    /// <summary>A patient further than this from the isocentre vertically counts as off-centre, mm (editable).</summary>
    public const double DefaultLimitMm = 10;

    public const string LimitKey = "Dose.Centering.LimitMm";

    public const string Note = "Vertical off-centre is the patient's centroid compared with the isocentre on the image, positive below it. Published work (Li et al., AJR 2007;188:547; Kaasalainen et al., AJR 2014;203:123) " +
                               "shows the effect with a bowtie filter and tube current modulation: a patient placed too low is magnified on the localizer, so the scanner asks for more tube current and the dose rises; " +
                               "one placed too high is made to look smaller, the current falls and the noise rises; a patient off-centre also gets an uneven dose around the body. The size of the effect depends on the scanner and the protocol. " +
                               "It reads the images as they arrive, keeps only these numbers and assumes the image is reconstructed about the isocentre.";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS CtCenteringSeries (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UnitID  INTEGER NOT NULL,
                                   SeriesDate  TEXT,
                                   SeriesKeyHash  TEXT NOT NULL,
                                   Protocol  TEXT,
                                   VerticalMm  REAL NOT NULL,
                                   LateralMm  REAL NOT NULL,
                                   ApMm  REAL NOT NULL,
                                   TableHeightMm  REAL,
                                   Kvp  REAL,
                                   ImportedDate  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_CtCenteringSeries_Unit ON CtCenteringSeries(UnitID);
                               CREATE INDEX IF NOT EXISTS IX_CtCenteringSeries_Key ON CtCenteringSeries(SeriesKeyHash);
                               CREATE TABLE IF NOT EXISTS CtCenteringUnits (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UnitID  INTEGER NOT NULL,
                                   Enabled  INTEGER NOT NULL DEFAULT 0,
                                   EnabledDate  TEXT,
                                   EnabledBy  TEXT);
                               CREATE UNIQUE INDEX IF NOT EXISTS IX_CtCenteringUnits_Unit ON CtCenteringUnits(UnitID);
                               """);
    }

    // ------------------------------------------------------------------ the units that are audited

    /// <summary>The units whose received series are audited (none until a unit is switched on).</summary>
    public static HashSet<int> EnabledUnits()
    {
        try
        {
            return Db.Query("SELECT UnitID FROM CtCenteringUnits WHERE Enabled = 1", r => r.Int(0) ?? 0).ToHashSet();
        }
        catch (Exception e) when (DatabaseSchema.IsMissingTable(e))
        {
            return [];
        }
    }

    public static void SetEnabled(int unitId, bool enabled, string? by)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        Db.Execute(connection, """
                               INSERT INTO CtCenteringUnits (UnitID, Enabled, EnabledDate, EnabledBy) VALUES ($unit, $on, $date, $by)
                               ON CONFLICT(UnitID) DO UPDATE SET Enabled = excluded.Enabled, EnabledDate = excluded.EnabledDate, EnabledBy = excluded.EnabledBy
                               """, ("$unit", unitId), ("$on", enabled ? 1 : 0), ("$date", DateTime.UtcNow), ("$by", by.NullIfBlank()));
    }

    // ------------------------------------------------------------------ the measured series

    /// <summary>Stores a measured series unless that series (by its hash) is already stored; returns whether it was added.</summary>
    public static bool Add(CenteringSeries series)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.Scalar<long>(transaction, "SELECT COUNT(*) FROM CtCenteringSeries WHERE SeriesKeyHash = $h", ("$h", series.SeriesKeyHash)) > 0) return false;
        Db.Execute(transaction, """
                                INSERT INTO CtCenteringSeries (UnitID, SeriesDate, SeriesKeyHash, Protocol, VerticalMm, LateralMm, ApMm, TableHeightMm, Kvp, ImportedDate)
                                VALUES ($unit, $date, $hash, $protocol, $v, $l, $ap, $table, $kvp, $imported)
                                """, ("$unit", series.UnitId), ("$date", series.SeriesDate), ("$hash", series.SeriesKeyHash), ("$protocol", series.Protocol),
            ("$v", series.VerticalMm), ("$l", series.LateralMm), ("$ap", series.ApMm), ("$table", series.TableHeightMm), ("$kvp", series.Kvp), ("$imported", DateTime.UtcNow));
        transaction.Commit();
        return true;
    }

    public static List<CenteringSeries> ForUnits(IEnumerable<int> unitIds)
    {
        var ids = unitIds.Distinct().ToList();
        if (ids.Count == 0) return [];
        var list = string.Join(",", ids.Select(i => i.ToString(CultureInfo.InvariantCulture)));
        return Db.Query($"""
                         SELECT ID, UnitID, SeriesDate, SeriesKeyHash, Protocol, VerticalMm, LateralMm, ApMm, TableHeightMm, Kvp, ImportedDate
                         FROM CtCenteringSeries WHERE UnitID IN ({list}) ORDER BY SeriesDate DESC, ID DESC
                         """, r => new CenteringSeries
        {
            Id = r.Int(0), UnitId = r.Int(1) ?? 0, SeriesDate = r.Date(2), SeriesKeyHash = r.Str(3) ?? string.Empty, Protocol = r.Str(4), VerticalMm = r.Real(5) ?? 0,
            LateralMm = r.Real(6) ?? 0, ApMm = r.Real(7) ?? 0, TableHeightMm = r.Real(8), Kvp = r.Real(9), ImportedDate = r.Date(10)
        });
    }

    /// <summary>A deleted unit's rows go with it (inside the unit's delete transaction).</summary>
    internal static void DeleteForUnit(SqliteTransaction transaction, int unitId)
    {
        Db.Execute(transaction, "DELETE FROM CtCenteringSeries WHERE UnitID = $u", ("$u", unitId));
        Db.Execute(transaction, "DELETE FROM CtCenteringUnits WHERE UnitID = $u", ("$u", unitId));
    }

    public static double ReadLimitMm() => DoseSettingValues.Number(LimitKey, DefaultLimitMm) is > 0 and var l ? l : DefaultLimitMm;

    public static void SaveLimitMm(double? limit) => DoseSettingValues.Save(LimitKey, limit is > 0 ? limit : null);

    // ------------------------------------------------------------------ the statistics

    /// <summary>
    /// Rows per scanner: first its total over every protocol, then each protocol with at least <paramref name="minimumSeries"/> series. The spread is the
    /// standard deviation; "outside" is the share of series further than <paramref name="limitMm"/> from the isocentre; the trend compares the median of the
    /// last 90 days (relative to the newest series) with the earlier series, when each has at least 5.
    /// </summary>
    public static IReadOnlyList<CenteringRow> Rows(IEnumerable<CenteringSeries> series, Func<int, string> scannerOf, double limitMm, int minimumSeries = 3)
    {
        var rows = new List<CenteringRow>();
        foreach (var scanner in series.GroupBy(s => s.UnitId).OrderBy(g => scannerOf(g.Key), StringComparer.CurrentCultureIgnoreCase))
        {
            var name = scannerOf(scanner.Key);
            rows.Add(Roll(name, string.Empty, scanner.ToList(), limitMm));
            foreach (var protocol in scanner.GroupBy(s => (s.Protocol ?? string.Empty).Norm()).Where(g => g.Count() >= minimumSeries).OrderByDescending(g => g.Count()))
                rows.Add(Roll(name, protocol.Select(s => s.Protocol.NullIfBlank()).FirstOrDefault(p => p is not null) ?? "(no protocol)", protocol.ToList(), limitMm));
        }

        return rows;
    }

    private static CenteringRow Roll(string scanner, string protocol, IReadOnlyList<CenteringSeries> list, double limitMm)
    {
        var v = list.Select(s => s.VerticalMm).ToList();
        var mean = v.Average();
        var sd = v.Count > 1 ? Math.Sqrt(v.Sum(x => (x - mean) * (x - mean)) / (v.Count - 1)) : 0;
        return new CenteringRow(scanner, protocol, list.Count, DoseMonitoringStats.Percentile(v, 50)!.Value, sd, DoseMonitoringStats.Percentile(v, 5)!.Value,
            DoseMonitoringStats.Percentile(v, 95)!.Value, 100.0 * v.Count(x => Math.Abs(x) > limitMm) / v.Count, 100.0 * v.Count(x => x > limitMm) / v.Count,
            DoseMonitoringStats.Percentile(list.Select(s => s.ApMm).ToList(), 50)!.Value, TrendText(list), limitMm);
    }

    internal static string TrendText(IReadOnlyList<CenteringSeries> list)
    {
        var dated = list.Where(s => s.SeriesDate is not null).ToList();
        if (dated.Count == 0) return "—";
        var cut = dated.Max(s => s.SeriesDate!.Value).AddDays(-90);
        var recent = dated.Where(s => s.SeriesDate > cut).Select(s => s.VerticalMm).ToList();
        var before = dated.Where(s => s.SeriesDate <= cut).Select(s => s.VerticalMm).ToList();
        if (recent.Count < 5 || before.Count < 5) return "—";
        double Md(List<double> x) => DoseMonitoringStats.Percentile(x, 50)!.Value;
        static string F(double d) => d.ToString("+0.#;−0.#;0", CultureInfo.CurrentCulture);
        return $"Median {F(Md(recent))} mm in the last 90 days, {F(Md(before))} mm before";
    }

    public static readonly IReadOnlyList<string> CsvHeaders =
        ["Scanner", "Protocol", "Series", "Median vertical offset (mm, + is low)", "Spread (SD, mm)", "5th percentile (mm)", "95th percentile (mm)", "Outside the limit (%)", "Too low (%)", "Median front-to-back size (mm)", "Trend"];

    public static IEnumerable<IEnumerable<string?>> CsvRows(IEnumerable<CenteringRow> rows)
    {
        static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
        foreach (var r in rows)
            yield return [r.Scanner, r.IsTotal ? "All protocols" : r.Protocol, r.Series.ToString(CultureInfo.InvariantCulture), N(r.MedianVerticalMm), N(r.SpreadMm), N(r.P5), N(r.P95),
                N(r.OutsidePercent), N(r.LowPercent), N(r.MedianApMm), r.TrendText];
        yield return Array.Empty<string?>();
        yield return [Note];
    }
}
