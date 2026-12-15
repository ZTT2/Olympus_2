using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;

namespace Olympus_2.Models.Testing;

/// <summary>
/// SQLite storage for test equipment (<c>TestInstruments</c>) and the instruments each session used
/// (<c>TestSessionInstruments</c>, which keeps a copy of the name, serial number and calibration due date).
/// </summary>
public static class InstrumentManager
{
    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS TestInstruments (
                                   ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                   Name  TEXT NOT NULL,
                                   Category  TEXT,
                                   Make  TEXT,
                                   Model  TEXT,
                                   SerialNumber  TEXT,
                                   CalibrationDate  TEXT,
                                   CalibrationDue  TEXT,
                                   CalibratedBy  TEXT,
                                   CertificateNumber  TEXT,
                                   Notes  TEXT,
                                   Retired  INTEGER NOT NULL DEFAULT 0,
                                   CreatedDate  TEXT,
                                   ModifiedDate  TEXT);
                               """);
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS TestSessionInstruments (
                                   SessionID  INTEGER NOT NULL,
                                   InstrumentID  INTEGER NOT NULL,
                                   Name  TEXT NOT NULL,
                                   MakeModel  TEXT,
                                   SerialNumber  TEXT,
                                   CalibrationDue  TEXT,
                                   PRIMARY KEY (SessionID, InstrumentID));
                               """);

        // Check sources and meter ranges (shielding verification, phase 6).
        Db.EnsureColumns(connection, "TestInstruments",
            ("Nuclide", "TEXT"), ("Activity", "REAL"), ("ActivityUnit", "TEXT"), ("ActivityReferenceDate", "TEXT"),
            ("ActivityReferenceTime", "TEXT"),
            ("MaxReading", "REAL"), ("ReadingUnit", "TEXT"));

        // Lab lead time and at-the-lab status (TEQ.01, TEQ.02), pairing (TEQ.08), correction factors and calibrated range
        // (TEQ.03, TEQ.09), the exempt activity of a check source (TEQ.13) and the constancy reference (TEQ.06).
        Db.EnsureColumns(connection, "TestInstruments",
            ("CalibrationLeadDays", "INTEGER"), ("LabSentDate", "TEXT"), ("LabReturnDue", "TEXT"), ("PairedInstrumentID", "INTEGER"),
            ("CalibrationCoefficient", "REAL"), ("CoefficientUnit", "TEXT"), ("ReferenceTemperature", "REAL"), ("ReferencePressure", "REAL"),
            ("QualityFactors", "TEXT"), ("CalibratedKvpMin", "REAL"), ("CalibratedKvpMax", "REAL"), ("CalibratedRateMin", "REAL"),
            ("CalibratedRateMax", "REAL"), ("CalibratedRateUnit", "TEXT"), ("BeamQualities", "TEXT"), ("ExemptActivity", "REAL"),
            ("ConstancyReference", "REAL"), ("ConstancyUnit", "TEXT"), ("ConstancyTolerance", "REAL"));
        // The certificate's uncertainty by quantity and its coverage factor (Q40).
        Db.EnsureColumns(connection, "TestInstruments", ("CalibrationUncertainty", "TEXT"), ("UncertaintyCoverage", "REAL"));

        // Equipment kits, checkouts and bookings, check-source constancy readings.
        InstrumentKits.CreateTables();
        InstrumentBookings.CreateTables();
        CheckSourceConstancy.CreateTables();
        InstrumentCalibrations.CreateTables();
        InstrumentLog.CreateTables();
        SourceLicenceLimits.CreateTables();
    }

    private const string Columns =
        "ID, Name, Category, Make, Model, SerialNumber, CalibrationDate, CalibrationDue, CalibratedBy, CertificateNumber, Notes, " +
        "Retired, CreatedDate, ModifiedDate, Nuclide, Activity, ActivityUnit, ActivityReferenceDate, MaxReading, ReadingUnit, ActivityReferenceTime, " +
        "CalibrationLeadDays, LabSentDate, LabReturnDue, PairedInstrumentID, CalibrationCoefficient, CoefficientUnit, ReferenceTemperature, " +
        "ReferencePressure, QualityFactors, CalibratedKvpMin, CalibratedKvpMax, CalibratedRateMin, CalibratedRateMax, CalibratedRateUnit, " +
        "BeamQualities, ExemptActivity, ConstancyReference, ConstancyUnit, ConstancyTolerance, CalibrationUncertainty, UncertaintyCoverage";

    private static TestInstrument Read(SqliteDataReader r) => new()
    {
        Id = r.Int(0), Name = r.Str(1) ?? string.Empty, Category = r.Str(2), Make = r.Str(3), Model = r.Str(4),
        SerialNumber = r.Str(5), CalibrationDate = r.Date(6), CalibrationDue = r.Date(7), CalibratedBy = r.Str(8),
        CertificateNumber = r.Str(9), Notes = r.Str(10), IsRetired = r.Bool(11) ?? false, CreatedDate = r.Date(12),
        ModifiedDate = r.Date(13), Nuclide = r.Str(14), Activity = r.Real(15), ActivityUnit = r.Str(16),
        ActivityReferenceDate = r.Date(17), MaxReading = r.Real(18), ReadingUnit = r.Str(19),
        ActivityReferenceTime = ReferenceTimes.Parse(r.Str(20)),
        CalibrationLeadDays = r.Int(21), LabSentDate = r.Date(22), LabReturnDue = r.Date(23), PairedInstrumentId = r.Int(24),
        CalibrationCoefficient = r.Real(25), CoefficientUnit = r.Str(26), ReferenceTemperature = r.Real(27), ReferencePressure = r.Real(28),
        QualityFactors = r.Str(29), CalibratedKvpMin = r.Real(30), CalibratedKvpMax = r.Real(31), CalibratedRateMin = r.Real(32),
        CalibratedRateMax = r.Real(33), CalibratedRateUnit = r.Str(34), BeamQualities = r.Str(35), ExemptActivity = r.Real(36),
        ConstancyReference = r.Real(37), ConstancyUnit = r.Str(38), ConstancyTolerance = r.Real(39),
        CalibrationUncertainty = r.Str(40), UncertaintyCoverage = r.Real(41)
    };

    /// <summary>Instruments in name order (retired ones only when asked for).</summary>
    public static List<TestInstrument> GetInstruments(bool includeRetired = false) =>
        Db.Query($"SELECT {Columns} FROM TestInstruments" + (includeRetired ? "" : " WHERE Retired = 0") +
                 " ORDER BY Name COLLATE NOCASE, SerialNumber", Read);

    public static TestInstrument? GetInstrument(int id) =>
        Db.Query($"SELECT {Columns} FROM TestInstruments WHERE ID = $id", Read, ("$id", id)).FirstOrDefault();

    /// <summary>The instrument, read inside a write (Record Calibration).</summary>
    internal static TestInstrument? GetInstrument(SqliteTransaction transaction, int id) =>
        Db.Query(transaction, $"SELECT {Columns} FROM TestInstruments WHERE ID = $id", Read, ("$id", id)).FirstOrDefault();

    /// <summary>Check sources in use (not retired), in name order.</summary>
    public static List<TestInstrument> GetCheckSources() =>
        Db.Query($"SELECT {Columns} FROM TestInstruments WHERE Retired = 0 AND Category = $cat ORDER BY Name COLLATE NOCASE, SerialNumber",
            Read, ("$cat", TestInstrument.CheckSourceCategory));

    /// <summary>Why the check-source and meter fields can't be saved, or null.</summary>
    public static string? FieldProblem(TestInstrument instrument)
    {
        if (instrument.Activity is { } a && a <= 0) return "The activity must be greater than zero.";
        if (instrument.Activity is not null && string.IsNullOrWhiteSpace(instrument.ActivityUnit)) return "Choose the activity's unit.";
        if (instrument.ActivityUnit is { } au && !ActivityUnits.All.Contains(au)) return $"Unknown activity unit '{au}'.";
        if (!ReferenceTimes.IsValid(instrument.ActivityReferenceTime)) return "The reference time must be from 00:00 to 23:59.";
        if (instrument.MaxReading is { } m && m <= 0) return "The maximum reading must be greater than zero.";
        if (instrument.MaxReading is not null && string.IsNullOrWhiteSpace(instrument.ReadingUnit)) return "Choose the maximum reading's unit.";
        if (instrument.ReadingUnit is { } ru && !ReadingUnits.All.Contains(ru)) return $"Unknown reading unit '{ru}'.";
        if (instrument.CalibrationLeadDays is { } lead && lead is < 0 or > 365) return "The lab turnaround must be from 0 to 365 days.";
        if (instrument.LabSentDate is { } sent && instrument.LabReturnDue is { } back && back.Date < sent.Date)
            return "The expected return is before the day it was sent to the lab.";
        if (instrument.PairedInstrumentId is { } paired && paired == instrument.Id) return "An instrument can't be paired with itself.";
        if (instrument.CalibrationCoefficient is { } n && n <= 0) return "The calibration coefficient must be greater than zero.";
        if (instrument.UncertaintyCoverage is { } k && k is < 1 or > 4) return "The coverage factor k must be from 1 to 4.";
        if (instrument.ReferencePressure is { } p && p <= 0) return "The reference pressure must be greater than zero.";
        if ((instrument.ReferenceTemperature is null) != (instrument.ReferencePressure is null))
            return "Enter both the reference temperature and pressure (or neither).";
        if (instrument.CalibratedKvpMin is { } kLo && instrument.CalibratedKvpMax is { } kHi && kHi < kLo)
            return "The highest calibrated voltage is below the lowest.";
        if (instrument.CalibratedRateMin is { } rLo && instrument.CalibratedRateMax is { } rHi && rHi < rLo)
            return "The highest calibrated dose rate is below the lowest.";
        if ((instrument.CalibratedRateMin is not null || instrument.CalibratedRateMax is not null) && string.IsNullOrWhiteSpace(instrument.CalibratedRateUnit))
            return "Choose the unit of the calibrated dose rates.";
        if (instrument.CalibratedRateUnit is { Length: > 0 } rateUnit && !InstrumentCorrections.DoseRateUnits.Contains(rateUnit))
            return $"Unknown dose-rate unit '{rateUnit}'.";
        if (instrument.ExemptActivity is { } exempt && exempt <= 0) return "The exempt activity must be greater than zero.";
        if (instrument.ConstancyTolerance is { } tol && tol <= 0) return "The constancy tolerance must be greater than zero.";
        if (instrument.ConstancyReference is { } cref && cref == 0) return "The constancy reference reading can't be zero.";
        return null;
    }

    // ------------------------------------------------------------------ the calibration lab (TEQ.02)

    /// <summary>
    /// Send to Lab: marks the instrument as at the calibration lab from <paramref name="sent"/>, expected back on
    /// <paramref name="expectedBack"/> (audited). Refused while it is checked out.
    /// </summary>
    public static void SendToLab(int instrumentId, DateTime sent, DateTime? expectedBack)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var instrument = GetInstrument(transaction, instrumentId) ?? throw new InvalidOperationException("This instrument no longer exists.");
        var open = Db.ScalarLong(transaction, "SELECT COUNT(*) FROM InstrumentBookings WHERE InstrumentID = $id AND Kind = $kind AND EndDate IS NULL",
            ("$id", instrumentId), ("$kind", InstrumentBooking.CheckoutKind));
        if (open > 0) throw new InvalidOperationException($"{instrument.Name} is checked out. Return it before sending it to the lab.");
        instrument.LabSentDate = sent.Date;
        instrument.LabReturnDue = expectedBack?.Date;
        Save(transaction, instrument);
        transaction.Commit();
    }

    /// <summary>Mark Returned: the instrument is back from the lab (audited).</summary>
    public static void MarkReturned(int instrumentId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var instrument = GetInstrument(transaction, instrumentId) ?? throw new InvalidOperationException("This instrument no longer exists.");
        if (!instrument.IsAtLab) throw new InvalidOperationException($"{instrument.Name} is not at the lab.");
        instrument.LabSentDate = null;
        instrument.LabReturnDue = null;
        Save(transaction, instrument);
        transaction.Commit();
    }

    // ------------------------------------------------------------------ paired chamber and electrometer (TEQ.08)

    /// <summary>
    /// Pairs two instruments calibrated together (each points at the other; an earlier partner of either is unpaired), or unpairs
    /// <paramref name="instrumentId"/> when <paramref name="partnerId"/> is null. Audited on each instrument changed.
    /// </summary>
    public static void Pair(int instrumentId, int? partnerId)
    {
        ClientAccess.EnsureCanEdit();
        if (partnerId == instrumentId) throw new ArgumentException("An instrument can't be paired with itself.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var instrument = GetInstrument(transaction, instrumentId) ?? throw new InvalidOperationException("This instrument no longer exists.");
        var partner = partnerId is { } pid ? GetInstrument(transaction, pid) ?? throw new InvalidOperationException("The other instrument no longer exists.") : null;
        foreach (var old in new[] { instrument.PairedInstrumentId, partner?.PairedInstrumentId }.OfType<int>().Distinct())
        {
            if (old == instrumentId || old == partnerId) continue;
            if (GetInstrument(transaction, old) is { } former && (former.PairedInstrumentId == instrumentId || former.PairedInstrumentId == partnerId))
            {
                former.PairedInstrumentId = null;
                Save(transaction, former);
            }
        }

        instrument.PairedInstrumentId = partnerId;
        Save(transaction, instrument);
        if (partner is not null)
        {
            partner.PairedInstrumentId = instrumentId;
            Save(transaction, partner);
        }

        transaction.Commit();
    }

    /// <summary>Adds or updates an instrument (sets the id of a new one).</summary>
    public static void Save(TestInstrument instrument)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        Save(transaction, instrument);
        transaction.Commit();
    }

    /// <summary>The paired instrument as its label (name and serial number): a local row ID would point at another instrument on other devices.</summary>
    private static string? PartnerLabel(SqliteTransaction transaction, int? id) =>
        id is { } partner ? GetInstrument(transaction, partner)?.Label ?? $"#{partner}" : null;

    /// <summary>Adds or updates an instrument inside a write (Record Calibration changes the instrument with its history row).</summary>
    internal static void Save(SqliteTransaction transaction, TestInstrument instrument)
    {
        if (string.IsNullOrWhiteSpace(instrument.Name)) throw new ArgumentException("Give the instrument a name.");
        if (instrument.CalibrationDate is { } done && instrument.CalibrationDue is { } due && due.Date < done.Date)
            throw new ArgumentException("The calibration due date is before the calibration date.");
        if (FieldProblem(instrument) is { } problem) throw new ArgumentException(problem);

        var before = instrument.Id is { } existingId ? GetInstrument(transaction, existingId) : null;
        var now = DateTime.UtcNow;
        instrument.CreatedDate ??= now;
        instrument.ModifiedDate = now;
        (string, object?)[] p =
        [
            ("$id", instrument.Id), ("$name", instrument.Name.Trim()), ("$cat", instrument.Category), ("$make", instrument.Make),
            ("$model", instrument.Model), ("$sn", instrument.SerialNumber), ("$cal", instrument.CalibrationDate?.Date),
            ("$due", instrument.CalibrationDue?.Date), ("$by", instrument.CalibratedBy), ("$cert", instrument.CertificateNumber),
            ("$notes", instrument.Notes), ("$retired", instrument.IsRetired), ("$created", instrument.CreatedDate),
            ("$modified", instrument.ModifiedDate), ("$nuclide", instrument.Nuclide.NullIfBlank()), ("$activity", instrument.Activity),
            ("$aunit", instrument.ActivityUnit.NullIfBlank()), ("$aref", instrument.ActivityReferenceDate?.Date),
            ("$max", instrument.MaxReading), ("$runit", instrument.ReadingUnit.NullIfBlank()),
            ("$atime", ReferenceTimes.Text(instrument.ActivityReferenceTime)),
            ("$lead", instrument.CalibrationLeadDays), ("$labsent", instrument.LabSentDate?.Date), ("$labback", instrument.LabReturnDue?.Date),
            ("$paired", instrument.PairedInstrumentId), ("$ncal", instrument.CalibrationCoefficient), ("$ncalunit", instrument.CoefficientUnit.NullIfBlank()),
            ("$reft", instrument.ReferenceTemperature), ("$refp", instrument.ReferencePressure), ("$kq", instrument.QualityFactors.NullIfBlank()),
            ("$kvpmin", instrument.CalibratedKvpMin), ("$kvpmax", instrument.CalibratedKvpMax), ("$ratemin", instrument.CalibratedRateMin),
            ("$ratemax", instrument.CalibratedRateMax), ("$rateunit", instrument.CalibratedRateUnit.NullIfBlank()),
            ("$qualities", instrument.BeamQualities.NullIfBlank()), ("$exempt", instrument.ExemptActivity),
            ("$cref", instrument.ConstancyReference), ("$cunit", instrument.ConstancyUnit.NullIfBlank()), ("$ctol", instrument.ConstancyTolerance),
            ("$unc", instrument.CalibrationUncertainty.NullIfBlank()), ("$unck", instrument.UncertaintyCoverage)
        ];

        if (instrument.Id is null)
        {
            instrument.Id = (int)Db.Insert(transaction, """
                                   INSERT INTO TestInstruments (Name, Category, Make, Model, SerialNumber, CalibrationDate, CalibrationDue,
                                       CalibratedBy, CertificateNumber, Notes, Retired, CreatedDate, ModifiedDate,
                                       Nuclide, Activity, ActivityUnit, ActivityReferenceDate, MaxReading, ReadingUnit, ActivityReferenceTime,
                                       CalibrationLeadDays, LabSentDate, LabReturnDue, PairedInstrumentID, CalibrationCoefficient, CoefficientUnit,
                                       ReferenceTemperature, ReferencePressure, QualityFactors, CalibratedKvpMin, CalibratedKvpMax, CalibratedRateMin,
                                       CalibratedRateMax, CalibratedRateUnit, BeamQualities, ExemptActivity, ConstancyReference, ConstancyUnit, ConstancyTolerance,
                                       CalibrationUncertainty, UncertaintyCoverage)
                                   VALUES ($name, $cat, $make, $model, $sn, $cal, $due, $by, $cert, $notes, $retired, $created, $modified,
                                       $nuclide, $activity, $aunit, $aref, $max, $runit, $atime,
                                       $lead, $labsent, $labback, $paired, $ncal, $ncalunit, $reft, $refp, $kq, $kvpmin, $kvpmax, $ratemin,
                                       $ratemax, $rateunit, $qualities, $exempt, $cref, $cunit, $ctol, $unc, $unck)
                                   """, p);
            AuditTrail.Record(transaction, Entity, instrument.Id.Value.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, null, null,
                $"{instrument.Name.Trim()}{(string.IsNullOrWhiteSpace(instrument.SerialNumber) ? "" : ", S/N " + instrument.SerialNumber.Trim())}, {instrument.Category}");
        }
        else
        {
            var updated = Db.Execute(transaction, """
                                   UPDATE TestInstruments SET Name = $name, Category = $cat, Make = $make, Model = $model, SerialNumber = $sn,
                                       CalibrationDate = $cal, CalibrationDue = $due, CalibratedBy = $by, CertificateNumber = $cert,
                                       Notes = $notes, Retired = $retired, ModifiedDate = $modified, Nuclide = $nuclide,
                                       Activity = $activity, ActivityUnit = $aunit, ActivityReferenceDate = $aref, MaxReading = $max,
                                       ReadingUnit = $runit, ActivityReferenceTime = $atime, CalibrationLeadDays = $lead, LabSentDate = $labsent,
                                       LabReturnDue = $labback, PairedInstrumentID = $paired, CalibrationCoefficient = $ncal, CoefficientUnit = $ncalunit,
                                       ReferenceTemperature = $reft, ReferencePressure = $refp, QualityFactors = $kq, CalibratedKvpMin = $kvpmin,
                                       CalibratedKvpMax = $kvpmax, CalibratedRateMin = $ratemin, CalibratedRateMax = $ratemax,
                                       CalibratedRateUnit = $rateunit, BeamQualities = $qualities, ExemptActivity = $exempt,
                                       ConstancyReference = $cref, ConstancyUnit = $cunit, ConstancyTolerance = $ctol,
                                       CalibrationUncertainty = $unc, UncertaintyCoverage = $unck
                                   WHERE ID = $id
                                   """, p);
            if (updated == 0)
                throw new InvalidOperationException("This instrument no longer exists (it may have been deleted on another computer), so the change was not saved.");
            if (before is not null)
                AuditTrail.RecordChanges(transaction, Entity, instrument.Id.Value.ToString(CultureInfo.InvariantCulture), new (string, string?, string?)[]
                {
                    ("Name", before.Name, instrument.Name.Trim()),
                    ("Category", before.Category, instrument.Category),
                    ("Make", before.Make, instrument.Make),
                    ("Model", before.Model, instrument.Model),
                    ("SerialNumber", before.SerialNumber, instrument.SerialNumber),
                    ("CalibrationDate", DateText(before.CalibrationDate), DateText(instrument.CalibrationDate)),
                    ("CalibrationDue", DateText(before.CalibrationDue), DateText(instrument.CalibrationDue)),
                    ("CalibratedBy", before.CalibratedBy, instrument.CalibratedBy),
                    ("CertificateNumber", before.CertificateNumber, instrument.CertificateNumber),
                    ("Retired", before.IsRetired ? "Yes" : "No", instrument.IsRetired ? "Yes" : "No"),
                    ("Notes", before.Notes, instrument.Notes),
                    ("Nuclide", before.Nuclide, instrument.Nuclide.NullIfBlank()),
                    ("Activity", before.Activity?.ToString(CultureInfo.InvariantCulture), instrument.Activity?.ToString(CultureInfo.InvariantCulture)),
                    ("ActivityUnit", before.ActivityUnit, instrument.ActivityUnit.NullIfBlank()),
                    ("ActivityReferenceDate", DateText(before.ActivityReferenceDate), DateText(instrument.ActivityReferenceDate)),
                    ("ActivityReferenceTime", ReferenceTimes.Text(before.ActivityReferenceTime), ReferenceTimes.Text(instrument.ActivityReferenceTime)),
                    ("MaxReading", before.MaxReading?.ToString(CultureInfo.InvariantCulture), instrument.MaxReading?.ToString(CultureInfo.InvariantCulture)),
                    ("ReadingUnit", before.ReadingUnit, instrument.ReadingUnit.NullIfBlank()),
                    ("CalibrationLeadDays", Num(before.CalibrationLeadDays), Num(instrument.CalibrationLeadDays)),
                    ("LabSentDate", DateText(before.LabSentDate), DateText(instrument.LabSentDate)),
                    ("LabReturnDue", DateText(before.LabReturnDue), DateText(instrument.LabReturnDue)),
                    ("PairedInstrumentID", PartnerLabel(transaction, before.PairedInstrumentId), PartnerLabel(transaction, instrument.PairedInstrumentId)),
                    ("CalibrationCoefficient", Num(before.CalibrationCoefficient), Num(instrument.CalibrationCoefficient)),
                    ("CoefficientUnit", before.CoefficientUnit, instrument.CoefficientUnit.NullIfBlank()),
                    ("ReferenceTemperature", Num(before.ReferenceTemperature), Num(instrument.ReferenceTemperature)),
                    ("ReferencePressure", Num(before.ReferencePressure), Num(instrument.ReferencePressure)),
                    ("QualityFactors", before.QualityFactors, instrument.QualityFactors.NullIfBlank()),
                    ("CalibratedKvpMin", Num(before.CalibratedKvpMin), Num(instrument.CalibratedKvpMin)),
                    ("CalibratedKvpMax", Num(before.CalibratedKvpMax), Num(instrument.CalibratedKvpMax)),
                    ("CalibratedRateMin", Num(before.CalibratedRateMin), Num(instrument.CalibratedRateMin)),
                    ("CalibratedRateMax", Num(before.CalibratedRateMax), Num(instrument.CalibratedRateMax)),
                    ("CalibratedRateUnit", before.CalibratedRateUnit, instrument.CalibratedRateUnit.NullIfBlank()),
                    ("BeamQualities", before.BeamQualities, instrument.BeamQualities.NullIfBlank()),
                    ("ExemptActivity", Num(before.ExemptActivity), Num(instrument.ExemptActivity)),
                    ("ConstancyReference", Num(before.ConstancyReference), Num(instrument.ConstancyReference)),
                    ("ConstancyUnit", before.ConstancyUnit, instrument.ConstancyUnit.NullIfBlank()),
                    ("ConstancyTolerance", Num(before.ConstancyTolerance), Num(instrument.ConstancyTolerance)),
                    ("CalibrationUncertainty", CalibrationUncertainty.Of(before).Summary.NullIfBlank(), CalibrationUncertainty.Of(instrument).Summary.NullIfBlank()),
                });
        }
    }

    /// <summary>The audit trail's name for a test instrument.</summary>
    public const string Entity = "TestInstrument";

    private static string? DateText(DateTime? date) => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string? Num(double? d) => d?.ToString(CultureInfo.InvariantCulture);
    private static string? Num(int? i) => i?.ToString(CultureInfo.InvariantCulture);

    /// <summary>How many test sessions and shielding verifications recorded the instrument.</summary>
    public static int UsageCount(int instrumentId)
    {
        using var connection = Db.Open();
        using var transaction = connection.BeginTransaction();
        return UsageCount(transaction, instrumentId);
    }

    private static int UsageCount(SqliteTransaction transaction, int instrumentId)
    {
        var uses = Db.ScalarLong(transaction, "SELECT COUNT(*) FROM TestSessionInstruments WHERE InstrumentID = $id", ("$id", instrumentId));
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'ShieldingVerifications'") > 0)
            uses += Db.ScalarLong(transaction,
                "SELECT COUNT(*) FROM ShieldingVerifications WHERE SourceInstrumentID = $id OR MeterInstrumentID = $id", ("$id", instrumentId));
        return (int)uses;
    }

    /// <summary>
    /// Deletes an instrument no test session or shielding verification used; one that was used can only be retired
    /// (its history stays).
    /// </summary>
    public static void Delete(int instrumentId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (UsageCount(transaction, instrumentId) > 0)
            throw new InvalidOperationException("This instrument was used in recorded tests or shielding verifications, so it can't be deleted. Retire it instead.");
        var existing = GetInstrument(instrumentId);
        InstrumentKits.ForgetInstrument(transaction, instrumentId);
        InstrumentBookings.ForgetInstrument(transaction, instrumentId);
        CheckSourceConstancy.ForgetInstrument(transaction, instrumentId);
        InstrumentLog.ForgetInstrument(transaction, instrumentId);
        Db.Execute(transaction, "UPDATE TestInstruments SET PairedInstrumentID = NULL WHERE PairedInstrumentID = $id", ("$id", instrumentId));
        RecordAttachments.DeleteFor(transaction, "TestInstruments", "ID = $id", ("$id", instrumentId));
        var certificates = InstrumentCalibrations.ForgetInstrument(transaction, instrumentId);
        Db.Execute(transaction, "DELETE FROM TestInstruments WHERE ID = $id", ("$id", instrumentId));
        if (existing is not null)
            AuditTrail.Record(transaction, Entity, instrumentId.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted, "Instrument",
                $"{existing.Name}{(string.IsNullOrWhiteSpace(existing.SerialNumber) ? "" : ", S/N " + existing.SerialNumber)}", null);
        transaction.Commit();
        foreach (var file in certificates) InstrumentCalibrations.TryDelete(file);
    }

    /// <summary>Active instruments whose calibration is expired, due soon or not recorded, most urgent first.</summary>
    public static List<CalibrationDueItem> GetCalibrationsDue(DateTime today) =>
        GetInstruments()
            .Select(i => new CalibrationDueItem(i, i.StateOn(today), today.Date))
            .Where(i => i.State != CalibrationState.Current)
            .OrderBy(i => i.State switch { CalibrationState.Expired => 0, CalibrationState.DueSoon => 1, _ => 2 })
            .ThenBy(i => i.Instrument.CalibrationDue ?? DateTime.MaxValue)
            .ToList();

    // ------------------------------------------------------------------ instruments used in sessions

    private const string SessionInstrumentsSql = """
                                                 SELECT InstrumentID, Name, MakeModel, SerialNumber, CalibrationDue
                                                 FROM TestSessionInstruments WHERE SessionID = $id ORDER BY Name COLLATE NOCASE
                                                 """;

    private static SessionInstrument ReadSessionInstrument(SqliteDataReader r) =>
        new(r.Int(0) ?? 0, r.Str(1) ?? string.Empty, r.Str(2), r.Str(3), r.Date(4));

    public static List<SessionInstrument> GetSessionInstruments(SqliteConnection connection, int sessionId) =>
        Db.Query(connection, SessionInstrumentsSql, ReadSessionInstrument, ("$id", sessionId));

    /// <summary>The same as <see cref="GetSessionInstruments(SqliteConnection, int)"/> inside a session's save or sign transaction.</summary>
    internal static List<SessionInstrument> GetSessionInstruments(SqliteTransaction transaction, int sessionId) =>
        Db.Query(transaction, SessionInstrumentsSql, ReadSessionInstrument, ("$id", sessionId));

    /// <summary>Replaces the session's instrument list (inside the session's save transaction).</summary>
    internal static void SaveSessionInstruments(SqliteTransaction transaction, int sessionId, IEnumerable<SessionInstrument> instruments)
    {
        Db.Execute(transaction, "DELETE FROM TestSessionInstruments WHERE SessionID = $id", ("$id", sessionId));
        foreach (var i in instruments.GroupBy(i => i.InstrumentId).Select(g => g.First()))
            Db.Execute(transaction, """
                                    INSERT INTO TestSessionInstruments (SessionID, InstrumentID, Name, MakeModel, SerialNumber, CalibrationDue)
                                    VALUES ($s, $i, $name, $mm, $sn, $due)
                                    """,
                ("$s", sessionId), ("$i", i.InstrumentId), ("$name", i.Name), ("$mm", i.MakeModel), ("$sn", i.SerialNumber),
                ("$due", i.CalibrationDue?.Date));
    }

    /// <summary>
    /// Why the instruments can't be used for a test on <paramref name="testDate"/> (an expired calibration), or null.
    /// <paramref name="record"/> names what is being completed ("test", "verification").
    /// </summary>
    public static string? CalibrationProblem(IEnumerable<SessionInstrument> instruments, DateTime testDate, string record = "test")
    {
        var expired = instruments.Where(i => TestInstrument.StateOf(i.CalibrationDue, testDate) == CalibrationState.Expired).ToList();
        if (expired.Count == 0) return null;
        var c = CultureInfo.CurrentCulture;
        return $"Calibration expired before the {record} date: " +
               string.Join("; ", expired.Select(i => $"{i.Name}{(string.IsNullOrWhiteSpace(i.SerialNumber) ? "" : $" (S/N {i.SerialNumber})")}, " +
                                                     $"due {i.CalibrationDue!.Value.ToString("d", c)}")) +
               $". Recalibrate the instrument (or record its new calibration) before completing the {record}, or save it as a draft.";
    }

}
