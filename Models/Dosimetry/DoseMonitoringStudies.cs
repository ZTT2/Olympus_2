using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Imaging;

namespace Olympus_2.Models.Dosimetry;

/// <summary>What an RDSR import will do: the studies to store, and those left out (already imported, no unit, no Study Instance UID).</summary>
public sealed record DoseMonitoringImportPlan(IReadOnlyList<DoseMonitoringStudy> ToAdd, int Duplicates, IReadOnlyList<string> NoUnit, int NoStudyUid, int OperatorsAdded = 0)
{
    /// <summary>"12 studies imported. 3 already imported. 2 from a device not at this site (serial 12345, CT-2)."</summary>
    public string Summary(int notDoseReports)
    {
        var parts = new List<string> { $"{ToAdd.Count.Plural("study", "studies")} imported." };
        if (Duplicates > 0) parts.Add($"{Duplicates} already imported.");
        if (NoUnit.Count > 0)
        {
            var devices = NoUnit.Distinct(StringComparer.OrdinalIgnoreCase).Take(3).ToList();
            parts.Add($"{NoUnit.Count} from a device that matches no unit here ({string.Join(", ", devices)}): choose the unit and import again.");
        }
        if (NoStudyUid > 0) parts.Add($"{NoStudyUid} without a Study Instance UID left out.");
        if (OperatorsAdded > 0) parts.Add($"{OperatorsAdded.Plural("operator name")} added to studies imported before.");
        if (notDoseReports > 0) parts.Add($"{notDoseReports.Plural("file")} not a dose report.");
        return string.Join(" ", parts);
    }
}

/// <summary>
/// Dose monitoring (glossary): studies imported from radiation dose structured reports (RDSR) by unit, for the per-protocol
/// comparison with DRLs. Table <c>DoseMonitoringStudies</c> (synced, staff only; the accession hash stays local). No patient
/// name or ID is stored; the Study Instance UID and accession number only as SHA-256 hashes. A study is imported once (by its UID hash).
/// </summary>
public static class DoseMonitoringStudies
{
    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS DoseMonitoringStudies (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UnitID  INTEGER NOT NULL,
                                   StudyDate  TEXT,
                                   StudyUidHash  TEXT NOT NULL,
                                   AccessionHash  TEXT,
                                   Kind  TEXT NOT NULL,
                                   Protocol  TEXT,
                                   TargetRegion  TEXT,
                                   CtdivolMgy  REAL,
                                   DlpMgyCm  REAL,
                                   SsdeMgy  REAL,
                                   PhantomCm  INTEGER,
                                   KapGyCm2  REAL,
                                   AirKermaMgy  REAL,
                                   AcquisitionCount  INTEGER NOT NULL DEFAULT 0,
                                   ImportedDate  TEXT,
                                   ImportedBy  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_DoseMonitoringStudies_Unit ON DoseMonitoringStudies(UnitID);
                               CREATE INDEX IF NOT EXISTS IX_DoseMonitoringStudies_StudyUidHash ON DoseMonitoringStudies(StudyUidHash);
                               """);
        // DOS.15: the patient's age and weight from the report's header, for the paediatric size bands (no identifier).
        Db.EnsureColumns(connection, "DoseMonitoringStudies", ("PatientAgeYears", "REAL"), ("PatientWeightKg", "REAL"),
            ("OperatorName", "TEXT"),   // B5.22
            ("ScanLengthCm", "REAL"), ("ScanLengthDerived", "INTEGER"));   // B5.20
    }

    /// <summary>SHA-256 of a trimmed identifier (lower-case hex); null for a blank one.</summary>
    public static string? Hash(string? identifier) =>
        string.IsNullOrWhiteSpace(identifier)
            ? null
            : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identifier.Trim()))).ToLowerInvariant();

    /// <summary>The stored study of a dose report, for <paramref name="unitId"/>.</summary>
    public static DoseMonitoringStudy FromReport(RdsrStudy report, int unitId, DateTime imported, string? by) => new()
    {
        UnitId = unitId,
        StudyDate = report.StudyDate?.Date,
        StudyUidHash = Hash(report.StudyInstanceUid) ?? string.Empty,
        AccessionHash = Hash(report.AccessionNumber),
        Kind = report.IsCt ? DoseMonitoringStats.KindCt : DoseMonitoringStats.KindProjection,
        Protocol = report.Protocol,
        TargetRegion = (report.Main?.TargetRegion).NullIfBlank(),
        CtdivolMgy = report.PeakCtdivolMgy,
        DlpMgyCm = report.TotalDlpMgyCm,
        SsdeMgy = report.PeakSsdeMgy,
        PhantomCm = report.Peak?.PhantomCm,
        KapGyCm2 = report.KapTotalGyCm2,
        AirKermaMgy = report.AirKermaTotalMgy,
        AcquisitionCount = report.Acquisitions.Count,
        ImportedDate = imported,
        ImportedBy = by.NullIfBlank(),
        PatientAgeYears = report.PatientAgeYears,
        PatientWeightKg = report.PatientWeightKg,
        OperatorName = report.OperatorName.NullIfBlank(),
        ScanLengthCm = report.ScanLengthCm,
        ScanLengthDerived = report.ScanLengthCm is not null && report.ScanLengthDerived,
    };

    /// <summary>
    /// Which reports to store (pure): each goes to the unit <see cref="SeriesUnitCheck.BestMatch"/> finds among
    /// <paramref name="units"/> by its device serial number or station name, else to <paramref name="defaultUnit"/> (the unit
    /// chosen in the dialog); one already in <paramref name="existingHashes"/> or earlier in this import is a duplicate.
    /// </summary>
    public static DoseMonitoringImportPlan Plan(IEnumerable<RdsrStudy> reports, IReadOnlyList<Units> units, Units? defaultUnit,
        IReadOnlySet<string> existingHashes, DateTime imported, string? by)
    {
        var seen = new HashSet<string>(existingHashes, StringComparer.Ordinal);
        var toAdd = new List<DoseMonitoringStudy>();
        var noUnit = new List<string>();
        int duplicates = 0, noUid = 0;
        foreach (var report in reports)
        {
            if (Hash(report.StudyInstanceUid) is not { } hash)
            {
                noUid++;
                continue;
            }
            if (seen.Contains(hash))
            {
                duplicates++;
                continue;
            }
            var unit = SeriesUnitCheck.BestMatch(report.DeviceSerial, report.StationName, units) ?? defaultUnit;
            if (unit?.id is not { } unitId)
            {
                noUnit.Add(report.DeviceSerial.NullIfBlank() is { } serial ? $"serial {serial}" : report.StationName.NullIfBlank() ?? "no serial number");
                continue;
            }
            seen.Add(hash);
            toAdd.Add(FromReport(report, unitId, imported, by));
        }
        return new DoseMonitoringImportPlan(toAdd, duplicates, noUnit, noUid);
    }

    /// <summary>The Study Instance UID hashes already stored (every unit).</summary>
    public static HashSet<string> StoredHashes() =>
        Db.Query("SELECT StudyUidHash FROM DoseMonitoringStudies", r => r.Str(0) ?? string.Empty).ToHashSet(StringComparer.Ordinal);

    /// <summary>Imports the reports (<see cref="Plan"/> against the stored studies) in one transaction; returns the plan carried out.</summary>
    public static DoseMonitoringImportPlan Import(IEnumerable<RdsrStudy> reports, IReadOnlyList<Units> units, Units? defaultUnit, string? by)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var existing = Db.Query(transaction, "SELECT StudyUidHash FROM DoseMonitoringStudies", r => r.Str(0) ?? string.Empty)
            .ToHashSet(StringComparer.Ordinal);
        var plan = Plan(reports, units, defaultUnit, existing, DateTime.UtcNow, by);
        foreach (var s in plan.ToAdd) Insert(transaction, s);
        var added = FillOperators(transaction, reports, plan);
        transaction.Commit();
        return added == 0 ? plan : plan with { OperatorsAdded = added };
    }

    /// <summary>B5.22: a study imported before operator names were read gets its name when the report is imported again; returns how many did.</summary>
    private static int FillOperators(SqliteTransaction transaction, IEnumerable<RdsrStudy> reports, DoseMonitoringImportPlan plan)
    {
        var added = new HashSet<string>(plan.ToAdd.Select(a => a.StudyUidHash), StringComparer.Ordinal);
        var changed = 0;
        foreach (var report in reports)
        {
            if (report.OperatorName.NullIfBlank() is not { } name || Hash(report.StudyInstanceUid) is not { } hash || added.Contains(hash)) continue;
            changed += Db.Execute(transaction, "UPDATE DoseMonitoringStudies SET OperatorName = $o WHERE StudyUidHash = $h AND (OperatorName IS NULL OR OperatorName = '')",
                ("$o", name), ("$h", hash));
        }

        return changed;
    }

    private static void Insert(SqliteTransaction transaction, DoseMonitoringStudy s) =>
        Db.Execute(transaction, """
                                INSERT INTO DoseMonitoringStudies (UnitID, StudyDate, StudyUidHash, AccessionHash, Kind, Protocol,
                                    TargetRegion, CtdivolMgy, DlpMgyCm, SsdeMgy, PhantomCm, KapGyCm2, AirKermaMgy, AcquisitionCount, ImportedDate, ImportedBy,
                                    PatientAgeYears, PatientWeightKg, OperatorName, ScanLengthCm, ScanLengthDerived)
                                VALUES ($unit, $date, $uid, $accession, $kind, $protocol, $region, $ctdi, $dlp, $ssde, $phantom, $kap,
                                    $kerma, $count, $imported, $by, $age, $weight, $operator, $length, $derived)
                                """,
            ("$unit", s.UnitId), ("$date", s.StudyDate), ("$uid", s.StudyUidHash), ("$accession", s.AccessionHash),
            ("$kind", s.Kind), ("$protocol", s.Protocol), ("$region", s.TargetRegion), ("$ctdi", s.CtdivolMgy), ("$dlp", s.DlpMgyCm),
            ("$ssde", s.SsdeMgy), ("$phantom", s.PhantomCm), ("$kap", s.KapGyCm2), ("$kerma", s.AirKermaMgy), ("$count", s.AcquisitionCount),
            ("$imported", s.ImportedDate), ("$by", s.ImportedBy), ("$age", s.PatientAgeYears), ("$weight", s.PatientWeightKg), ("$operator", s.OperatorName), ("$length", s.ScanLengthCm), ("$derived", s.ScanLengthDerived ? 1 : 0));

    /// <summary>The studies of these units, newest first.</summary>
    public static List<DoseMonitoringStudy> ForUnits(IEnumerable<int> unitIds)
    {
        var ids = unitIds.Distinct().ToList();
        if (ids.Count == 0) return new List<DoseMonitoringStudy>();
        var list = string.Join(",", ids.Select(i => i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        return Db.Query($"""
                         SELECT ID, UnitID, StudyDate, StudyUidHash, AccessionHash, Kind, Protocol, TargetRegion, CtdivolMgy,
                             DlpMgyCm, SsdeMgy, PhantomCm, KapGyCm2, AirKermaMgy, AcquisitionCount, ImportedDate, ImportedBy, PatientAgeYears, PatientWeightKg, OperatorName, ScanLengthCm, ScanLengthDerived
                         FROM DoseMonitoringStudies WHERE UnitID IN ({list})
                         ORDER BY StudyDate DESC, ID DESC
                         """, r => new DoseMonitoringStudy
        {
            Id = r.Int(0), UnitId = r.Int(1) ?? 0, StudyDate = r.Date(2), StudyUidHash = r.Str(3) ?? string.Empty, AccessionHash = r.Str(4),
            Kind = r.Str(5) ?? DoseMonitoringStats.KindCt, Protocol = r.Str(6), TargetRegion = r.Str(7),
            CtdivolMgy = r.Real(8), DlpMgyCm = r.Real(9), SsdeMgy = r.Real(10), PhantomCm = r.Int(11), KapGyCm2 = r.Real(12),
            AirKermaMgy = r.Real(13), AcquisitionCount = r.Int(14) ?? 0, ImportedDate = r.Date(15), ImportedBy = r.Str(16),
            PatientAgeYears = r.Real(17), PatientWeightKg = r.Real(18), OperatorName = r.Str(19), ScanLengthCm = r.Real(20), ScanLengthDerived = (r.Int(21) ?? 0) != 0
        });
    }

    /// <summary>A deleted unit's studies go with it (inside the unit's delete transaction).</summary>
    internal static void DeleteForUnit(SqliteTransaction transaction, int unitId) =>
        Db.Execute(transaction, "DELETE FROM DoseMonitoringStudies WHERE UnitID = $u", ("$u", unitId));
}
