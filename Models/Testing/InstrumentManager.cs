using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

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
    }

    private const string Columns =
        "ID, Name, Category, Make, Model, SerialNumber, CalibrationDate, CalibrationDue, CalibratedBy, CertificateNumber, Notes, " +
        "Retired, CreatedDate, ModifiedDate";

    private static TestInstrument Read(SqliteDataReader r) => new()
    {
        Id = r.Int(0), Name = r.Str(1) ?? string.Empty, Category = r.Str(2), Make = r.Str(3), Model = r.Str(4),
        SerialNumber = r.Str(5), CalibrationDate = r.Date(6), CalibrationDue = r.Date(7), CalibratedBy = r.Str(8),
        CertificateNumber = r.Str(9), Notes = r.Str(10), IsRetired = r.Bool(11) ?? false, CreatedDate = r.Date(12),
        ModifiedDate = r.Date(13)
    };

    /// <summary>Instruments in name order (retired ones only when asked for).</summary>
    public static List<TestInstrument> GetInstruments(bool includeRetired = false) =>
        Db.Query($"SELECT {Columns} FROM TestInstruments" + (includeRetired ? "" : " WHERE Retired = 0") +
                 " ORDER BY Name COLLATE NOCASE, SerialNumber", Read);

    public static TestInstrument? GetInstrument(int id) =>
        Db.Query($"SELECT {Columns} FROM TestInstruments WHERE ID = $id", Read, ("$id", id)).FirstOrDefault();

    /// <summary>Adds or updates an instrument (sets the id of a new one).</summary>
    public static void Save(TestInstrument instrument)
    {
        ClientAccess.EnsureCanEdit();
        if (string.IsNullOrWhiteSpace(instrument.Name)) throw new ArgumentException("Give the instrument a name.");
        if (instrument.CalibrationDate is { } done && instrument.CalibrationDue is { } due && due.Date < done.Date)
            throw new ArgumentException("The calibration due date is before the calibration date.");

        var now = DateTime.UtcNow;
        instrument.CreatedDate ??= now;
        instrument.ModifiedDate = now;
        (string, object?)[] p =
        [
            ("$id", instrument.Id), ("$name", instrument.Name.Trim()), ("$cat", instrument.Category), ("$make", instrument.Make),
            ("$model", instrument.Model), ("$sn", instrument.SerialNumber), ("$cal", instrument.CalibrationDate?.Date),
            ("$due", instrument.CalibrationDue?.Date), ("$by", instrument.CalibratedBy), ("$cert", instrument.CertificateNumber),
            ("$notes", instrument.Notes), ("$retired", instrument.IsRetired), ("$created", instrument.CreatedDate),
            ("$modified", instrument.ModifiedDate)
        ];

        using var connection = Db.Open();
        if (instrument.Id is null)
        {
            Db.Execute(connection, """
                                   INSERT INTO TestInstruments (Name, Category, Make, Model, SerialNumber, CalibrationDate, CalibrationDue,
                                       CalibratedBy, CertificateNumber, Notes, Retired, CreatedDate, ModifiedDate)
                                   VALUES ($name, $cat, $make, $model, $sn, $cal, $due, $by, $cert, $notes, $retired, $created, $modified)
                                   """, p);
            instrument.Id = (int)Db.ScalarLong(connection, "SELECT last_insert_rowid()");
        }
        else
        {
            Db.Execute(connection, """
                                   UPDATE TestInstruments SET Name = $name, Category = $cat, Make = $make, Model = $model, SerialNumber = $sn,
                                       CalibrationDate = $cal, CalibrationDue = $due, CalibratedBy = $by, CertificateNumber = $cert,
                                       Notes = $notes, Retired = $retired, ModifiedDate = $modified
                                   WHERE ID = $id
                                   """, p);
        }
    }

    /// <summary>How many test sessions recorded the instrument.</summary>
    public static int UsageCount(int instrumentId)
    {
        using var connection = Db.Open();
        return (int)Db.ScalarLong(connection, "SELECT COUNT(*) FROM TestSessionInstruments WHERE InstrumentID = $id", ("$id", instrumentId));
    }

    /// <summary>Deletes an instrument no session used; one that was used can only be retired (its history stays).</summary>
    public static void Delete(int instrumentId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        if (Db.ScalarLong(connection, "SELECT COUNT(*) FROM TestSessionInstruments WHERE InstrumentID = $id", ("$id", instrumentId)) > 0)
            throw new InvalidOperationException("This instrument was used in recorded tests, so it can't be deleted. Retire it instead.");
        Db.Execute(connection, "DELETE FROM TestInstruments WHERE ID = $id", ("$id", instrumentId));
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

    public static List<SessionInstrument> GetSessionInstruments(SqliteConnection connection, int sessionId) =>
        Db.Query(connection, """
                             SELECT InstrumentID, Name, MakeModel, SerialNumber, CalibrationDue
                             FROM TestSessionInstruments WHERE SessionID = $id ORDER BY Name COLLATE NOCASE
                             """, r => new SessionInstrument(r.Int(0) ?? 0, r.Str(1) ?? string.Empty, r.Str(2), r.Str(3), r.Date(4)),
            ("$id", sessionId));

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
    /// </summary>
    public static string? CalibrationProblem(IEnumerable<SessionInstrument> instruments, DateTime testDate)
    {
        var expired = instruments.Where(i => TestInstrument.StateOf(i.CalibrationDue, testDate) == CalibrationState.Expired).ToList();
        if (expired.Count == 0) return null;
        var c = CultureInfo.CurrentCulture;
        return "Calibration expired before the test date: " +
               string.Join("; ", expired.Select(i => $"{i.Name}{(string.IsNullOrWhiteSpace(i.SerialNumber) ? "" : $" (S/N {i.SerialNumber})")}, " +
                                                     $"due {i.CalibrationDue!.Value.ToString("d", c)}")) +
               ". Recalibrate the instrument (or record its new calibration) before completing the test, or save it as a draft.";
    }
}
