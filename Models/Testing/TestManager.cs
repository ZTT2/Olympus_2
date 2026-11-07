using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing;

/// <summary>
/// SQLite storage for test sessions and their results. Each result keeps the test's name, unit and
/// limits as they were when it was tested, so history doesn't change when a protocol file is edited.
/// </summary>
public static class TestManager
{
    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS TestSessions (
                                   ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                   UnitID  INTEGER NOT NULL,
                                   UnitType  TEXT NOT NULL,
                                   ProtocolName  TEXT,
                                   ProtocolVersion  INTEGER NOT NULL DEFAULT 1,
                                   TestDate  TEXT NOT NULL,
                                   TestType  TEXT,
                                   Physicist  TEXT,
                                   Status  TEXT NOT NULL,
                                   OverallResult  TEXT,
                                   Notes  TEXT,
                                   CreatedDate  TEXT,
                                   ModifiedDate  TEXT);
                               """);
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS TestResults (
                                   ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                   SessionID  INTEGER NOT NULL,
                                   TestID  TEXT NOT NULL,
                                   TestName  TEXT NOT NULL,
                                   Section  TEXT,
                                   Method  TEXT,
                                   ResultValue  REAL,
                                   ResultUnit  TEXT,
                                   Decimals  INTEGER NOT NULL DEFAULT 2,
                                   Status  TEXT NOT NULL,
                                   LimitMin  REAL,
                                   LimitMax  REAL,
                                   Notes  TEXT,
                                   InputData  TEXT,
                                   SortOrder  INTEGER NOT NULL DEFAULT 0);
                               """);
        Db.Execute(connection, """
                               CREATE INDEX IF NOT EXISTS IX_TestSessions_Unit ON TestSessions(UnitID, TestDate);
                               CREATE INDEX IF NOT EXISTS IX_TestResults_Session ON TestResults(SessionID);
                               """);
    }

    private const string SessionColumns =
        "ID, UnitID, UnitType, ProtocolName, ProtocolVersion, TestDate, TestType, Physicist, Status, OverallResult, Notes, CreatedDate, ModifiedDate";

    private static TestSession ReadSession(SqliteDataReader r) => new()
    {
        Id = r.Int(0), UnitId = r.Int(1) ?? 0, UnitType = r.Str(2) ?? string.Empty, ProtocolName = r.Str(3),
        ProtocolVersion = r.Int(4) ?? 1, TestDate = r.Date(5) ?? DateTime.Today, TestType = r.Str(6) ?? "Other",
        Physicist = r.Str(7), Status = r.Str(8) ?? TestSession.Draft, OverallResult = r.Str(9), Notes = r.Str(10),
        CreatedDate = r.Date(11), ModifiedDate = r.Date(12)
    };

    /// <summary>A unit's sessions, newest first (without their results).</summary>
    public static List<TestSession> GetSessions(int unitId) =>
        Db.Query($"SELECT {SessionColumns} FROM TestSessions WHERE UnitID = $u ORDER BY TestDate DESC, ID DESC",
            ReadSession, ("$u", unitId));

    /// <summary>A session with its results, or null.</summary>
    public static TestSession? GetSession(int sessionId)
    {
        using var connection = Db.Open();
        var session = Db.Query(connection, $"SELECT {SessionColumns} FROM TestSessions WHERE ID = $id", ReadSession,
            ("$id", sessionId)).FirstOrDefault();
        if (session is null) return null;
        session.Results = Db.Query(connection, """
                                               SELECT ID, SessionID, TestID, TestName, Section, Method, ResultValue, ResultUnit, Decimals,
                                                      Status, LimitMin, LimitMax, Notes, InputData, SortOrder
                                               FROM TestResults WHERE SessionID = $id ORDER BY SortOrder, ID
                                               """, r => new TestResult
        {
            Id = r.Int(0), SessionId = r.Int(1) ?? 0, TestId = r.Str(2) ?? string.Empty, TestName = r.Str(3) ?? string.Empty,
            Section = r.Str(4), Method = r.Str(5), ResultValue = r.Real(6), ResultUnit = r.Str(7), Decimals = r.Int(8) ?? 2,
            Status = r.Str(9) ?? TestStatus.Incomplete, LimitMin = r.Real(10), LimitMax = r.Real(11), Notes = r.Str(12),
            Inputs = TestResult.InputsFromJson(r.Str(13)), SortOrder = r.Int(14) ?? 0
        }, ("$id", sessionId));
        session.Instruments = InstrumentManager.GetSessionInstruments(connection, sessionId);
        return session;
    }

    /// <summary>
    /// Saves a session and replaces its results (one transaction), then updates the unit's last-tested
    /// date and status. Sets the session's id when it is new.
    /// </summary>
    public static void SaveSession(TestSession session)
    {
        ClientAccess.EnsureCanEdit();
        // A completed test must not rely on equipment whose calibration had run out (drafts may, to be fixed later).
        if (session.IsComplete && InstrumentManager.CalibrationProblem(session.Instruments, session.TestDate) is { } problem)
            throw new InvalidOperationException(problem);
        session.OverallResult = TestStatus.Overall(session.Results.Select(r => r.Status));
        var now = DateTime.UtcNow;
        session.CreatedDate ??= now;
        session.ModifiedDate = now;

        using var connection = Db.Open();
        using var transaction = connection.BeginTransaction();
        (string, object?)[] p =
        [
            ("$id", session.Id), ("$unit", session.UnitId), ("$type", session.UnitType), ("$pname", session.ProtocolName),
            ("$pver", session.ProtocolVersion), ("$date", session.TestDate.Date), ("$ttype", session.TestType),
            ("$phys", session.Physicist), ("$status", session.Status), ("$result", session.OverallResult),
            ("$notes", session.Notes), ("$created", session.CreatedDate), ("$modified", session.ModifiedDate)
        ];

        if (session.Id is null)
        {
            Db.Execute(transaction, """
                                    INSERT INTO TestSessions (UnitID, UnitType, ProtocolName, ProtocolVersion, TestDate, TestType, Physicist,
                                                              Status, OverallResult, Notes, CreatedDate, ModifiedDate)
                                    VALUES ($unit, $type, $pname, $pver, $date, $ttype, $phys, $status, $result, $notes, $created, $modified)
                                    """, p);
            session.Id = (int)Db.ScalarLong(transaction, "SELECT last_insert_rowid()");
        }
        else
        {
            Db.Execute(transaction, """
                                    UPDATE TestSessions SET UnitID = $unit, UnitType = $type, ProtocolName = $pname, ProtocolVersion = $pver,
                                        TestDate = $date, TestType = $ttype, Physicist = $phys, Status = $status, OverallResult = $result,
                                        Notes = $notes, ModifiedDate = $modified
                                    WHERE ID = $id
                                    """, p);
            Db.Execute(transaction, "DELETE FROM TestResults WHERE SessionID = $id", ("$id", session.Id));
        }

        var order = 0;
        foreach (var r in session.Results)
        {
            r.SessionId = session.Id!.Value;
            r.SortOrder = order++;
            Db.Execute(transaction, """
                                    INSERT INTO TestResults (SessionID, TestID, TestName, Section, Method, ResultValue, ResultUnit, Decimals,
                                                             Status, LimitMin, LimitMax, Notes, InputData, SortOrder)
                                    VALUES ($s, $tid, $name, $section, $method, $value, $unit, $dec, $status, $min, $max, $notes, $inputs, $order)
                                    """,
                ("$s", r.SessionId), ("$tid", r.TestId), ("$name", r.TestName), ("$section", r.Section), ("$method", r.Method),
                ("$value", r.ResultValue), ("$unit", r.ResultUnit), ("$dec", r.Decimals), ("$status", r.Status),
                ("$min", r.LimitMin), ("$max", r.LimitMax), ("$notes", r.Notes), ("$inputs", r.InputsJson()), ("$order", r.SortOrder));
        }

        InstrumentManager.SaveSessionInstruments(transaction, session.Id!.Value, session.Instruments);
        UpdateUnitStatus(transaction, session.UnitId);
        transaction.Commit();
    }

    public static void DeleteSession(int sessionId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        var unitId = Db.ScalarLong(connection, "SELECT COALESCE(MAX(UnitID), 0) FROM TestSessions WHERE ID = $id", ("$id", sessionId));
        using var transaction = connection.BeginTransaction();
        Db.Execute(transaction, "DELETE FROM TestResults WHERE SessionID = $id", ("$id", sessionId));
        Db.Execute(transaction, "DELETE FROM TestSessionInstruments WHERE SessionID = $id", ("$id", sessionId));
        Db.Execute(transaction, "DELETE FROM TestSessions WHERE ID = $id", ("$id", sessionId));
        if (unitId > 0) UpdateUnitStatus(transaction, (int)unitId);
        transaction.Commit();
    }

    /// <summary>
    /// Keeps the unit's "Last tested" date and status (shown in the Equipment Manager) in step with its
    /// latest completed session.
    /// </summary>
    private static void UpdateUnitStatus(SqliteTransaction transaction, int unitId)
    {
        Db.Execute(transaction, """
                                UPDATE Units SET
                                    LastTested = (SELECT MAX(TestDate) FROM TestSessions WHERE UnitID = $id AND Status = 'Complete'),
                                    CurrentStatus = (SELECT OverallResult FROM TestSessions WHERE UnitID = $id AND Status = 'Complete'
                                                     ORDER BY TestDate DESC, ID DESC LIMIT 1)
                                WHERE ID = $id
                                """, ("$id", unitId));
    }

    /// <summary>
    /// Every result from completed sessions of the given units (oldest first), for averages and charts.
    /// Pass no units for none; a null list means every unit.
    /// </summary>
    public static List<ResultPoint> GetResults(IReadOnlyCollection<int>? unitIds)
    {
        if (unitIds is { Count: 0 }) return new List<ResultPoint>();
        var filter = unitIds is null ? "" : $" AND s.UnitID IN ({string.Join(",", unitIds.Distinct())})";
        return Db.Query($"""
                         SELECT s.UnitID, s.ID, s.TestDate, r.TestID, r.TestName, r.Section, r.Method, r.ResultValue, r.ResultUnit,
                                r.Decimals, r.Status, r.LimitMin, r.LimitMax
                         FROM TestResults r JOIN TestSessions s ON s.ID = r.SessionID
                         WHERE s.Status = 'Complete'{filter}
                         ORDER BY s.TestDate, s.ID, r.SortOrder
                         """, r => new ResultPoint(
            r.Int(0) ?? 0, r.Int(1) ?? 0, r.Date(2) ?? DateTime.MinValue, r.Str(3) ?? string.Empty, r.Str(4) ?? string.Empty,
            r.Str(5), r.Str(6), r.Real(7), r.Str(8), r.Int(9) ?? 2, r.Str(10) ?? TestStatus.Incomplete, r.Real(11), r.Real(12)));
    }

    /// <summary>The ids of every unit that is an instance of the reference model.</summary>
    public static List<int> UnitsOfModel(int referenceModelId) =>
        Db.Query("SELECT ID FROM Units WHERE ReferenceModelID = $r", r => r.Int(0) ?? 0, ("$r", referenceModelId));
}
