using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Imaging;

namespace Olympus_2.Models.Dosimetry;

/// <summary>One mammography exposure as read from a dose report event or an image header, before it is matched to a unit (B5.17).</summary>
public sealed record MammoEvent
{
    public string? Laterality { get; init; }
    public string? View { get; init; }
    public bool IsTomo { get; init; }
    public double? Kvp { get; init; }
    public string? Target { get; init; }
    public string? Filter { get; init; }
    public double? ThicknessMm { get; init; }
    public double? Mas { get; init; }
    public double? SidCm { get; init; }
    public double? ForceN { get; init; }
    public double? HeaderAgdMgy { get; init; }
    public double? EsakMgy { get; init; }
    public double? HvlMm { get; init; }

    /// <summary>True when the exposure has what the cross-check can use: a thickness and either a header dose or the numbers for the estimate.</summary>
    public bool IsUseful => ThicknessMm is > 0 && (HeaderAgdMgy is > 0 || (Kvp is > 0 && Mas is > 0));
}

/// <summary>A mammography exposure with the study it came from and the device that wrote it, ready to match to a unit.</summary>
public sealed record MammoSource(MammoEvent Event, string StudyUidHash, string ExamKeyHash, DateTime? StudyDate, string? DeviceSerial, string? StationName, string Source);

/// <summary>What a mammography import will do.</summary>
public sealed record MammoImportPlan(IReadOnlyList<MammoExam> ToAdd, int Duplicates, int NoUnit, int NotUseful)
{
    public string Summary =>
        $"{ToAdd.Count.Plural("mammography exposure")} imported." + (Duplicates > 0 ? $" {Duplicates} already imported." : string.Empty) +
        (NoUnit > 0 ? $" {NoUnit} from a device that matches no unit here: choose the unit and import again." : string.Empty) +
        (NotUseful > 0 ? $" {NotUseful} without a thickness or a dose left out." : string.Empty);
}

/// <summary>
/// Mammography exposures kept for the breast dose cross-check (B5.17). Table <c>MammoExams</c> (synced, staff only; no patient
/// identifier: the study and exposure only as SHA-256 hashes). An exposure is imported once (by its key hash); an image header is left
/// out when a dose report of the same study was imported, so one exposure is not counted twice.
/// </summary>
public static class MammoExams
{
    public const string FromReport = "RDSR", FromImage = "Image";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS MammoExams (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UnitID  INTEGER NOT NULL,
                                   StudyDate  TEXT,
                                   StudyUidHash  TEXT NOT NULL,
                                   ExamKeyHash  TEXT NOT NULL,
                                   Source  TEXT NOT NULL,
                                   Laterality  TEXT,
                                   View  TEXT,
                                   IsTomo  INTEGER NOT NULL DEFAULT 0,
                                   Kvp  REAL,
                                   Target  TEXT,
                                   Filter  TEXT,
                                   ThicknessMm  REAL,
                                   Mas  REAL,
                                   SidCm  REAL,
                                   ForceN  REAL,
                                   HeaderAgdMgy  REAL,
                                   EsakMgy  REAL,
                                   HvlMm  REAL,
                                   ImportedDate  TEXT,
                                   ImportedBy  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_MammoExams_Unit ON MammoExams(UnitID);
                               CREATE INDEX IF NOT EXISTS IX_MammoExams_Key ON MammoExams(ExamKeyHash);
                               """);
    }

    /// <summary>
    /// Which exposures to store (pure): each goes to the unit <see cref="SeriesUnitCheck.BestMatch"/> finds by device serial or station
    /// name, else <paramref name="defaultUnit"/>; one already stored (or earlier in this import) is a duplicate; an image exposure of a
    /// study that has report exposures is a duplicate too.
    /// </summary>
    public static MammoImportPlan Plan(IEnumerable<MammoSource> sources, IReadOnlyList<Units> units, Units? defaultUnit, IReadOnlySet<string> existingKeys,
        IReadOnlySet<string> reportStudies, DateTime imported, string? by)
    {
        var all = sources.ToList();
        var studiesWithReport = new HashSet<string>(reportStudies, StringComparer.Ordinal);
        foreach (var s in all.Where(s => s.Source == FromReport)) studiesWithReport.Add(s.StudyUidHash);
        var seen = new HashSet<string>(existingKeys, StringComparer.Ordinal);
        var toAdd = new List<MammoExam>();
        int duplicates = 0, noUnit = 0, notUseful = 0;
        foreach (var s in all)
        {
            if (!s.Event.IsUseful) { notUseful++; continue; }
            if (seen.Contains(s.ExamKeyHash) || (s.Source == FromImage && studiesWithReport.Contains(s.StudyUidHash))) { duplicates++; continue; }
            var unit = SeriesUnitCheck.BestMatch(s.DeviceSerial, s.StationName, units) ?? defaultUnit;
            if (unit?.id is not { } unitId) { noUnit++; continue; }
            seen.Add(s.ExamKeyHash);
            var e = s.Event;
            toAdd.Add(new MammoExam
            {
                UnitId = unitId, StudyDate = s.StudyDate?.Date, StudyUidHash = s.StudyUidHash, ExamKeyHash = s.ExamKeyHash, Source = s.Source,
                Laterality = e.Laterality, View = e.View, IsTomo = e.IsTomo, Kvp = e.Kvp, Target = e.Target, Filter = e.Filter, ThicknessMm = e.ThicknessMm,
                Mas = e.Mas, SidCm = e.SidCm, ForceN = e.ForceN, HeaderAgdMgy = e.HeaderAgdMgy, EsakMgy = e.EsakMgy, HvlMm = e.HvlMm, ImportedDate = imported,
                ImportedBy = by.NullIfBlank()
            });
        }

        return new MammoImportPlan(toAdd, duplicates, noUnit, notUseful);
    }

    public static MammoImportPlan Import(IEnumerable<MammoSource> sources, IReadOnlyList<Units> units, Units? defaultUnit, string? by)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var keys = Db.Query(transaction, "SELECT ExamKeyHash FROM MammoExams", r => r.Str(0) ?? string.Empty).ToHashSet(StringComparer.Ordinal);
        var reports = Db.Query(transaction, "SELECT StudyUidHash FROM MammoExams WHERE Source = 'RDSR'", r => r.Str(0) ?? string.Empty).ToHashSet(StringComparer.Ordinal);
        var plan = Plan(sources, units, defaultUnit, keys, reports, DateTime.UtcNow, by);
        foreach (var e in plan.ToAdd) Insert(transaction, e);
        transaction.Commit();
        return plan;
    }

    private static void Insert(SqliteTransaction transaction, MammoExam e) =>
        Db.Execute(transaction, """
                                INSERT INTO MammoExams (UnitID, StudyDate, StudyUidHash, ExamKeyHash, Source, Laterality, View, IsTomo, Kvp, Target, Filter,
                                    ThicknessMm, Mas, SidCm, ForceN, HeaderAgdMgy, EsakMgy, HvlMm, ImportedDate, ImportedBy)
                                VALUES ($unit, $date, $study, $key, $source, $lat, $view, $tomo, $kvp, $target, $filter, $thick, $mas, $sid, $force, $agd, $esak,
                                    $hvl, $imported, $by)
                                """,
            ("$unit", e.UnitId), ("$date", e.StudyDate), ("$study", e.StudyUidHash), ("$key", e.ExamKeyHash), ("$source", e.Source), ("$lat", e.Laterality),
            ("$view", e.View), ("$tomo", e.IsTomo ? 1 : 0), ("$kvp", e.Kvp), ("$target", e.Target), ("$filter", e.Filter), ("$thick", e.ThicknessMm),
            ("$mas", e.Mas), ("$sid", e.SidCm), ("$force", e.ForceN), ("$agd", e.HeaderAgdMgy), ("$esak", e.EsakMgy), ("$hvl", e.HvlMm),
            ("$imported", e.ImportedDate), ("$by", e.ImportedBy));

    /// <summary>The exposures of these units, newest first.</summary>
    public static List<MammoExam> ForUnits(IEnumerable<int> unitIds)
    {
        var ids = unitIds.Distinct().ToList();
        if (ids.Count == 0) return new List<MammoExam>();
        var list = string.Join(",", ids.Select(i => i.ToString(CultureInfo.InvariantCulture)));
        return Db.Query($"""
                         SELECT ID, UnitID, StudyDate, StudyUidHash, ExamKeyHash, Source, Laterality, View, IsTomo, Kvp, Target, Filter, ThicknessMm, Mas, SidCm,
                             ForceN, HeaderAgdMgy, EsakMgy, HvlMm, ImportedDate, ImportedBy
                         FROM MammoExams WHERE UnitID IN ({list}) ORDER BY StudyDate DESC, ID DESC
                         """, r => new MammoExam
        {
            Id = r.Int(0), UnitId = r.Int(1) ?? 0, StudyDate = r.Date(2), StudyUidHash = r.Str(3) ?? string.Empty, ExamKeyHash = r.Str(4) ?? string.Empty,
            Source = r.Str(5) ?? FromReport, Laterality = r.Str(6), View = r.Str(7), IsTomo = (r.Int(8) ?? 0) != 0, Kvp = r.Real(9), Target = r.Str(10),
            Filter = r.Str(11), ThicknessMm = r.Real(12), Mas = r.Real(13), SidCm = r.Real(14), ForceN = r.Real(15), HeaderAgdMgy = r.Real(16),
            EsakMgy = r.Real(17), HvlMm = r.Real(18), ImportedDate = r.Date(19), ImportedBy = r.Str(20)
        });
    }

    /// <summary>A deleted unit's exposures go with it (inside the unit's delete transaction).</summary>
    internal static void DeleteForUnit(SqliteTransaction transaction, int unitId) =>
        Db.Execute(transaction, "DELETE FROM MammoExams WHERE UnitID = $u", ("$u", unitId));
}
