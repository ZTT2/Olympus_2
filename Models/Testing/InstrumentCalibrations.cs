using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing;

/// <summary>
/// One calibration of a test instrument (TEQ-09): calibrated and due dates, laboratory, certificate number and the certificate
/// file. Table <c>InstrumentCalibrations</c> (staff only, like <c>TestInstruments</c>); the file is copied into
/// <c>Assets/Instruments/Certificates/&lt;instrument&gt;/</c>. The instrument itself keeps its latest calibration, which is what
/// tests check; these rows are the history.
/// </summary>
public sealed record InstrumentCalibration
{
    public int? Id { get; init; }
    public int InstrumentId { get; init; }
    public DateTime CalibrationDate { get; init; }
    public DateTime? CalibrationDue { get; init; }
    public string? CalibratedBy { get; init; }
    public string? CertificateNumber { get; init; }

    /// <summary>Portable path under the Assets folder ("Instruments/Certificates/4/Cert 2026.pdf"); null without a file.</summary>
    public string? FilePath { get; init; }

    public string? Notes { get; init; }
    public string? RecordedBy { get; init; }

    /// <summary>The calibration factor or coefficient the certificate gives (TEQ.04: charted over the calibrations); null when not recorded.</summary>
    public double? CalibrationFactor { get; init; }

    /// <summary>The certificate's uncertainty by quantity as stored (Q40, <see cref="CalibrationUncertainty"/>) and its coverage factor; null when not recorded.</summary>
    public string? Uncertainty { get; init; }

    public double? UncertaintyCoverage { get; init; }

    /// <summary>What the calibration cost (TEQ.11), in the practice's currency.</summary>
    public decimal? Cost { get; init; }

    /// <summary>Days from sending the instrument to the lab to having it back (TEQ.11).</summary>
    public int? TurnaroundDays { get; init; }

    /// <summary>
    /// The instrument's calibration as recorded on the instrument before the history was kept (no row of its own): shown in the
    /// history, never stored.
    /// </summary>
    public bool IsFromInstrument { get; init; }

    /// <summary>The certificate file, only inside the instrument's own folder (the stored path is untrusted).</summary>
    public string? ResolvedFile => GlobalConfig.ResolveAssetFileIn(FilePath, InstrumentCalibrations.InstrumentFolder(InstrumentId));

    public bool HasFile => FilePath is not null;

    /// <summary>"2026-03-01 → due 2027-03-01".</summary>
    public string DatesText => CalibrationDate.ToIsoDay() + (CalibrationDue is { } due ? $" → due {due.ToIsoDay()}" : string.Empty);

    /// <summary>"Fluke Biomedical · Cert 12345", or "No laboratory recorded".</summary>
    public string DetailText
    {
        get
        {
            var parts = new[] { CalibratedBy, string.IsNullOrWhiteSpace(CertificateNumber) ? null : "Cert " + CertificateNumber }
                .Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
            if (CalibrationFactor is { } f) parts.Add("Factor " + InstrumentCorrections.FormatFactor(f));
            if (CalibrationUncertainty.Parse(Uncertainty, UncertaintyCoverage) is { HasAny: true } uncertainty) parts.Add("± " + uncertainty.Summary);
            if (Cost is { } cost) parts.Add(cost.ToString("C", System.Globalization.CultureInfo.CurrentCulture));
            if (TurnaroundDays is { } days) parts.Add(days.Plural("day") + " at the lab");
            return parts.Count == 0 ? "No laboratory recorded" : string.Join(" · ", parts);
        }
    }
}

/// <summary>An instrument's calibration factor over its calibrations (TEQ.04); see <see cref="InstrumentCalibrations.FactorTrend"/>.</summary>
public sealed record CalibrationFactorTrend(IReadOnlyList<double> Values, string Text, double? LastChangePercent)
{
    public bool HasTrend => Values.Count >= 2;

    /// <summary>The latest change is above <see cref="InstrumentCalibrations.FactorChangeLimitPercent"/>: possible chamber damage.</summary>
    public bool IsFlagged => LastChangePercent is { } c && Math.Abs(c) > InstrumentCalibrations.FactorChangeLimitPercent;

    /// <summary>"+2.4 %" (the pill), or null.</summary>
    public string? ChangeText => LastChangePercent is { } c ? CheckSourceConstancy.FormatPercent(c) : null;
}

/// <summary>Reads and records instrument calibrations (<see cref="InstrumentCalibration"/>). Recording one also updates the instrument.</summary>
public static class InstrumentCalibrations
{
    /// <summary>The folder under Assets (portable form) that holds the certificate files, one subfolder per instrument.</summary>
    public const string AssetSubfolder = "Instruments/Certificates";

    public static string Folder => Path.Combine(GlobalConfig.assetsRoot, "Instruments", "Certificates");

    public static string InstrumentFolder(int instrumentId) => Path.Combine(Folder, instrumentId.ToString(CultureInfo.InvariantCulture));

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS InstrumentCalibrations (
                                   ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                   InstrumentID  INTEGER NOT NULL,
                                   CalibrationDate  TEXT NOT NULL,
                                   CalibrationDue  TEXT,
                                   CalibratedBy  TEXT,
                                   CertificateNumber  TEXT,
                                   FilePath  TEXT,
                                   Notes  TEXT,
                                   RecordedBy  TEXT,
                                   CreatedDate  TEXT);
                               """);
        // Calibration factor, cost and lab turnaround (TEQ.04, TEQ.11).
        Db.EnsureColumns(connection, "InstrumentCalibrations", ("CalibrationFactor", "REAL"), ("Cost", "REAL"), ("TurnaroundDays", "INTEGER"));
        // The certificate's uncertainty (Q40).
        Db.EnsureColumns(connection, "InstrumentCalibrations", ("CalibrationUncertainty", "TEXT"), ("UncertaintyCoverage", "REAL"));
    }

    private static InstrumentCalibration Read(SqliteDataReader r) => new()
    {
        Id = r.Int(0), InstrumentId = r.Int(1) ?? 0, CalibrationDate = r.Date(2) ?? DateTime.MinValue, CalibrationDue = r.Date(3),
        CalibratedBy = r.Str(4), CertificateNumber = r.Str(5), FilePath = r.Str(6), Notes = r.Str(7), RecordedBy = r.Str(8),
        CalibrationFactor = r.Real(9), Cost = r.Real(10) is { } cost ? (decimal)cost : null, TurnaroundDays = r.Int(11),
        Uncertainty = r.Str(12), UncertaintyCoverage = r.Real(13)
    };

    private const string Columns =
        "ID, InstrumentID, CalibrationDate, CalibrationDue, CalibratedBy, CertificateNumber, FilePath, Notes, RecordedBy, CalibrationFactor, Cost, TurnaroundDays, " +
        "CalibrationUncertainty, UncertaintyCoverage";

    /// <summary>The instrument's recorded calibrations, newest first.</summary>
    public static List<InstrumentCalibration> Of(int instrumentId) =>
        Db.Query("""
                 SELECT ID, InstrumentID, CalibrationDate, CalibrationDue, CalibratedBy, CertificateNumber, FilePath, Notes, RecordedBy,
                     CalibrationFactor, Cost, TurnaroundDays, CalibrationUncertainty, UncertaintyCoverage
                 FROM InstrumentCalibrations WHERE InstrumentID = $id ORDER BY CalibrationDate DESC, ID DESC
                 """, Read, ("$id", instrumentId));

    /// <summary>Every recorded calibration (the cost export), oldest first.</summary>
    public static List<InstrumentCalibration> All() =>
        Db.Query($"SELECT {Columns} FROM InstrumentCalibrations ORDER BY CalibrationDate, ID", Read);

    /// <summary>
    /// The history the Calibration tab shows: the recorded calibrations, newest first, and the instrument's own calibration when no
    /// row has its date (an instrument recorded before the history was kept, or a date typed in Edit).
    /// </summary>
    public static List<InstrumentCalibration> HistoryOf(TestInstrument instrument, IReadOnlyList<InstrumentCalibration> recorded)
    {
        var history = recorded.ToList();
        if (instrument is { Id: { } id, CalibrationDate: { } date } && history.All(c => c.CalibrationDate.Date != date.Date))
            history.Add(new InstrumentCalibration
            {
                InstrumentId = id, CalibrationDate = date.Date, CalibrationDue = instrument.CalibrationDue?.Date,
                CalibratedBy = instrument.CalibratedBy, CertificateNumber = instrument.CertificateNumber, IsFromInstrument = true
            });
        return history.OrderByDescending(c => c.CalibrationDate).ThenByDescending(c => c.Id ?? int.MaxValue).ToList();
    }

    /// <summary>A change of the calibration factor between two calibrations above this (percent) may mean chamber damage (TEQ.04).</summary>
    public const double FactorChangeLimitPercent = 2;

    /// <summary>
    /// The calibration factor over the calibrations that recorded one, oldest first (TEQ.04): the values for the sparkline, the
    /// "2024 1.004 · 2025 1.028" line, and the change of the latest from the one before in percent.
    /// </summary>
    public static CalibrationFactorTrend FactorTrend(IEnumerable<InstrumentCalibration> history)
    {
        var points = history.Where(c => c.CalibrationFactor is not null).OrderBy(c => c.CalibrationDate).ThenBy(c => c.Id ?? int.MaxValue).ToList();
        var values = points.Select(c => c.CalibrationFactor!.Value).ToList();
        double? change = values.Count >= 2 && values[^2] != 0 ? (values[^1] - values[^2]) / values[^2] * 100 : null;
        var text = string.Join(" · ", points.Select(c => $"{c.CalibrationDate.ToIsoDay()} {InstrumentCorrections.FormatFactor(c.CalibrationFactor!.Value)}"));
        return new CalibrationFactorTrend(values, text, change);
    }

    /// <summary>The calibrations as a cost list (TEQ.11): year, date, instrument, serial number, laboratory, certificate, cost, turnaround.</summary>
    public static string CostCsv(IEnumerable<InstrumentCalibration> calibrations, IReadOnlyDictionary<int, TestInstrument> instruments, int? year = null) =>
        Services.CsvWriter.Build(new[] { "Year", "Calibration date", "Instrument", "Serial number", "Laboratory", "Certificate", "Cost", "Turnaround (days)" },
            calibrations.Where(c => year is null || c.CalibrationDate.Year == year)
                .OrderBy(c => c.CalibrationDate)
                .Select(c =>
                {
                    instruments.TryGetValue(c.InstrumentId, out var i);
                    return new[]
                    {
                        c.CalibrationDate.Year.ToString(CultureInfo.InvariantCulture), c.CalibrationDate.ToIsoDay(), i?.Name ?? "Deleted instrument",
                        i?.SerialNumber, c.CalibratedBy, c.CertificateNumber, c.Cost?.ToString("0.00", CultureInfo.InvariantCulture),
                        c.TurnaroundDays?.ToString(CultureInfo.InvariantCulture)
                    };
                }));

    /// <summary>What is wrong with a calibration before it is recorded, or null.</summary>
    public static string? Problem(InstrumentCalibration calibration)
    {
        if (calibration.CalibrationDate == default) return "Enter the calibration date.";
        if (calibration.CalibrationDue is { } due && due.Date < calibration.CalibrationDate.Date)
            return "The calibration due date is before the calibration date.";
        if (calibration.CalibrationFactor is { } f && f <= 0) return "The calibration factor must be greater than zero.";
        if (calibration.UncertaintyCoverage is { } k && k is < 1 or > 4) return "The coverage factor k must be from 1 to 4.";
        if (calibration.Cost is { } cost && cost < 0) return "The cost can't be negative.";
        if (calibration.TurnaroundDays is { } days && days is < 0 or > 365) return "The lab turnaround must be from 0 to 365 days.";
        return null;
    }

    /// <summary>
    /// Records a calibration (Record Calibration): copies the certificate file (if any) into the instrument's folder, adds the
    /// history row, and gives the instrument the new dates, laboratory and certificate number when it is its latest calibration
    /// (audited through <see cref="InstrumentManager"/>), all in one write. Returns the stored calibration.
    /// </summary>
    public static InstrumentCalibration Record(InstrumentCalibration calibration, string? sourceFile, bool markReturned = false)
    {
        ClientAccess.EnsureCanEdit();
        if (Problem(calibration) is { } problem) throw new ArgumentException(problem);
        if (sourceFile is not null && !File.Exists(sourceFile)) throw new ArgumentException("The certificate file can't be found.");

        string? target = null;
        if (sourceFile is not null)
        {
            var folder = InstrumentFolder(calibration.InstrumentId);
            Directory.CreateDirectory(folder);
            var name = GlobalConfig.SafeFileName(Path.GetFileNameWithoutExtension(sourceFile), "certificate");
            var ext = Path.GetExtension(sourceFile);
            target = Path.Combine(folder, name + ext);
            for (var i = 2; File.Exists(target); i++) target = Path.Combine(folder, $"{name} ({i}){ext}");
            File.Copy(sourceFile, target);
        }

        var stored = calibration with
        {
            FilePath = target is null ? null : GlobalConfig.ToStoredAssetPath(target),
            CalibratedBy = calibration.CalibratedBy.NullIfBlank(),
            CertificateNumber = calibration.CertificateNumber.NullIfBlank(),
            Notes = calibration.Notes.NullIfBlank(),
            RecordedBy = calibration.RecordedBy ?? GlobalConfig.currentUser?.DisplayName
        };
        try
        {
            using var connection = Db.Open();
            using var transaction = Db.BeginWrite(connection);
            // Read inside the write, so an instrument deleted meanwhile (another page, a pull) gets no calibration.
            var instrument = InstrumentManager.GetInstrument(transaction, stored.InstrumentId)
                             ?? throw new InvalidOperationException("This instrument no longer exists, so the calibration was not recorded.");
            var id = (int)Db.Insert(transaction, """
                                    INSERT INTO InstrumentCalibrations (InstrumentID, CalibrationDate, CalibrationDue, CalibratedBy, CertificateNumber,
                                        FilePath, Notes, RecordedBy, CreatedDate, CalibrationFactor, Cost, TurnaroundDays, CalibrationUncertainty, UncertaintyCoverage)
                                    VALUES ($instrument, $date, $due, $by, $cert, $path, $notes, $recorded, $created, $factor, $cost, $turnaround, $unc, $unck)
                                    """,
                ("$factor", stored.CalibrationFactor), ("$cost", stored.Cost is { } c ? (double)c : null), ("$turnaround", stored.TurnaroundDays),
                ("$unc", stored.Uncertainty.NullIfBlank()), ("$unck", stored.UncertaintyCoverage),
                ("$instrument", stored.InstrumentId), ("$date", stored.CalibrationDate.Date), ("$due", stored.CalibrationDue?.Date),
                ("$by", stored.CalibratedBy), ("$cert", stored.CertificateNumber), ("$path", stored.FilePath), ("$notes", stored.Notes),
                ("$recorded", stored.RecordedBy), ("$created", DateTime.UtcNow));

            // An older certificate typed in later goes into the history only; the latest calibration is the instrument's.
            var latest = instrument.CalibrationDate is not { } current || stored.CalibrationDate.Date >= current.Date;
            if (markReturned && instrument.IsAtLab)
            {
                instrument.LabSentDate = null;
                instrument.LabReturnDue = null;
            }

            if (latest)
            {
                // The certificate's factor becomes the instrument's calibration coefficient (TEQ.03).
                if (stored.CalibrationFactor is { } factor) instrument.CalibrationCoefficient = factor;
                // Q40: the new certificate's uncertainty; one that states none keeps what the instrument has.
                if (stored.Uncertainty.NullIfBlank() is { } uncertainty)
                {
                    instrument.CalibrationUncertainty = uncertainty;
                    instrument.UncertaintyCoverage = stored.UncertaintyCoverage;
                }

                instrument.CalibrationDate = stored.CalibrationDate.Date;
                instrument.CalibrationDue = stored.CalibrationDue?.Date;
                instrument.CalibratedBy = stored.CalibratedBy;
                instrument.CertificateNumber = stored.CertificateNumber;
            }

            if (latest || markReturned) InstrumentManager.Save(transaction, instrument);
            transaction.Commit();
            return stored with { Id = id };
        }
        catch
        {
            if (target is not null) TryDelete(target);
            throw;
        }
    }

    /// <summary>Removes an instrument's calibrations (it is being deleted); returns their files, to delete once the write is committed.</summary>
    internal static List<string> ForgetInstrument(SqliteTransaction transaction, int instrumentId)
    {
        var files = Db.Query(transaction, $"SELECT {Columns} FROM InstrumentCalibrations WHERE InstrumentID = $id", Read, ("$id", instrumentId))
            .Select(c => c.ResolvedFile).OfType<string>().ToList();
        Db.Execute(transaction, "DELETE FROM InstrumentCalibrations WHERE InstrumentID = $id", ("$id", instrumentId));
        return files;
    }

    internal static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Services.LogService.Error($"Could not delete calibration certificate '{file}'", e);
        }
    }
}
