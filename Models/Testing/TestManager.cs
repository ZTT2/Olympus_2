using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Models.Testing;

/// <summary>
/// SQLite storage for test sessions and their results. Each result keeps the test's name, unit and
/// limits as they were when it was tested, so history doesn't change when a protocol file is edited.
///
/// A completed test can be signed off by a physicist. A signed test is locked: changing it needs a
/// reason, which is recorded with a new version number. Every change is written to the audit trail.
/// </summary>
public static partial class TestManager
{
    /// <summary>
    /// Test suite only: runs inside a save's or sign's write transaction straight after the stored row is read and
    /// checked (WP-68 tests stand in for a writer elsewhere). Always null in the app.
    /// </summary>
    internal static readonly System.Threading.AsyncLocal<Action<SqliteTransaction>?> AfterStoredRead = new();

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

        // Added with signing, versions and retests. Older databases get the columns on first start.
        Db.EnsureColumns(connection, "TestSessions", ("Version", "INTEGER NOT NULL DEFAULT 1"), ("SignedBy", "TEXT"),
            ("SignedCredentials", "TEXT"), ("SignedDate", "TEXT"), ("RetestOfSessionID", "INTEGER"));
        // D306: the account that started the test (a trainee changes only its own). Synced; set once, when the test is created.
        Db.EnsureColumns(connection, "TestSessions", (CreatorColumn, "INTEGER"));
        // TST.06: the room's temperature, pressure and humidity when the test was done (JSON, RoomConditions). Synced.
        Db.EnsureColumns(connection, "TestSessions", (RoomConditionsColumn, "TEXT"));
        // Q69: the Uids of the accounts that held the draft; none of them reviews the test (D306). Synced; only ever added to.
        Db.EnsureColumns(connection, "TestSessions", (DraftHolders.Column, "TEXT"));
        // The physicist's call on the unit when its authority verdicts leave it to them (JSON, PhysicistCall). Synced.
        Db.EnsureColumns(connection, "TestSessions", (PhysicistCallColumn, "TEXT"));
        EnsureImportColumns(connection);   // Q37: past results from before Olympus

        Db.Execute(connection, """
                               CREATE INDEX IF NOT EXISTS IX_TestSessions_Unit ON TestSessions(UnitID, TestDate);
                               CREATE INDEX IF NOT EXISTS IX_TestResults_Session ON TestResults(SessionID);
                               """);
    }

    private const string BaseSessionColumns =
        "ID, UnitID, UnitType, ProtocolName, ProtocolVersion, TestDate, TestType, Physicist, Status, OverallResult, Notes, CreatedDate, ModifiedDate, " +
        "Version, SignedBy, SignedCredentials, SignedDate, RetestOfSessionID";

    /// <summary>The suite stamp columns. The suite seeder adds them after the backup; a database without them is read and written without them.</summary>
    private const string StampColumns = "SuiteVersionID, ReleaseID, OverrideMake, OverrideModel, AssignmentSource, ReportTemplate";

    /// <summary>The number of columns in <see cref="BaseSessionColumns"/>; the stamp columns, when selected, follow them.</summary>
    private const int BaseSessionColumnCount = 18;

    /// <summary>The unit attribute snapshot column, added after the other stamp columns; a database without it is read and written without it.</summary>
    private const string UnitAttributesColumn = "UnitAttributes";

    /// <summary>The index of <see cref="UnitAttributesColumn"/> in a session row, when it is selected.</summary>
    private const int UnitAttributesIndex = BaseSessionColumnCount + 6;

    /// <summary>The template version column, added after <see cref="UnitAttributesColumn"/>; a database without it is read and written without it.</summary>
    private const string TemplateVersionColumn = "TemplateVersionID";

    /// <summary>The index of <see cref="TemplateVersionColumn"/> in a session row, when it is selected.</summary>
    private const int TemplateVersionIndex = UnitAttributesIndex + 1;

    /// <summary>
    /// The formula rules column (WP-69), added with the suite schema after the template version column. It is always selected last
    /// and read by name, so a database without it reads every test session as NULL (the original rules) and saves without it.
    /// </summary>
    private const string FormulaRulesColumn = "FormulaRules";

    private static bool HasFormulaRulesColumn(SqliteConnection connection) => Db.HasColumn(connection, "TestSessions", FormulaRulesColumn);

    private static bool HasTemplateVersionColumn(SqliteConnection connection) =>
        HasUnitAttributesColumn(connection) && Db.HasColumn(connection, "TestSessions", TemplateVersionColumn);

    private static bool HasStampColumns(SqliteConnection connection) =>
        Db.HasColumn(connection, "TestSessions", "SuiteVersionID");

    private static bool HasUnitAttributesColumn(SqliteConnection connection) =>
        Db.HasColumn(connection, "TestSessions", UnitAttributesColumn);

    private static string SessionColumns(SqliteConnection connection) =>
        (!HasStampColumns(connection) ? BaseSessionColumns
        : HasTemplateVersionColumn(connection) ? $"{BaseSessionColumns}, {StampColumns}, {UnitAttributesColumn}, {TemplateVersionColumn}"
        : HasUnitAttributesColumn(connection) ? $"{BaseSessionColumns}, {StampColumns}, {UnitAttributesColumn}"
        : $"{BaseSessionColumns}, {StampColumns}") + (HasImportColumns(connection) ? ", " + ImportColumns : string.Empty)
        + (HasFormulaRulesColumn(connection) ? ", " + FormulaRulesColumn : string.Empty);

    private static TestSession ReadSession(SqliteDataReader r)
    {
        var session = new TestSession
        {
            Id = r.Int(0), UnitId = r.Int(1) ?? 0, UnitType = r.Str(2) ?? string.Empty, ProtocolName = r.Str(3),
            ProtocolVersion = r.Int(4) ?? 1, TestDate = r.Date(5) ?? DateTime.Today, TestType = r.Str(6) ?? "Other",
            Physicist = r.Str(7), Status = r.Str(8) ?? TestSession.Draft, OverallResult = r.Str(9), Notes = r.Str(10),
            CreatedDate = r.Date(11), ModifiedDate = r.Date(12), Version = r.Int(13) ?? 1, SignedBy = r.Str(14),
            SignedCredentials = r.Str(15), SignedDate = r.Date(16), RetestOfSessionId = r.Int(17)
        };
        if (r.FieldCount > BaseSessionColumnCount && r.GetName(BaseSessionColumnCount) == "SuiteVersionID")
        {
            session.SuiteVersionId = r.Int(18);
            session.ReleaseId = r.Int(19);
            session.OverrideMake = r.Str(20);
            session.OverrideModel = r.Str(21);
            session.AssignmentSource = r.Str(22);
            session.ReportTemplate = r.Str(23);
        }

        var rules = r.GetName(r.FieldCount - 1) == FormulaRulesColumn ? r.FieldCount - 1 : -1;
        if (r.FieldCount > UnitAttributesIndex && r.GetName(UnitAttributesIndex) == UnitAttributesColumn) session.UnitAttributes = r.Str(UnitAttributesIndex);
        if (r.FieldCount > TemplateVersionIndex && r.GetName(TemplateVersionIndex) == TemplateVersionColumn) session.TemplateVersionID = r.Int(TemplateVersionIndex);
        ReadImport(r, session, rules >= 0 ? rules : r.FieldCount);
        session.FormulaRules = rules >= 0 ? r.Int(rules) : null;

        return session;
    }

    /// <summary>SQL condition on a result row <c>r</c>: not a row kept for a test the session's rules leave out (<see cref="TestResult.LeftOutByRules"/>).</summary>
    internal const string NotLeftOutByRules = "instr(COALESCE(r.InputData, ''), '\"" + TestResult.LeftOutByRulesKey + "\":\"true\"') = 0";

    private const string ResultColumns =
        "ID, SessionID, TestID, TestName, Section, Method, ResultValue, ResultUnit, Decimals, Status, LimitMin, LimitMax, Notes, InputData, SortOrder";

    private static TestResult ReadResult(SqliteDataReader r)
    {
        var inputs = TestResult.InputsFromJson(r.Str(13));
        var reserved = new TestResult();
        reserved.TakeReservedKeys(inputs);   // the review flag (TST.05) and earlier attempts (TST.16)
        return new TestResult
        {
            ReviewFlag = reserved.ReviewFlag, MissingFeature = reserved.MissingFeature, Uncertainty = reserved.Uncertainty, EarlierAttempts = reserved.EarlierAttempts,
            Verdicts = reserved.Verdicts,
            Id = r.Int(0), SessionId = r.Int(1) ?? 0, TestId = r.Str(2) ?? string.Empty, TestName = r.Str(3) ?? string.Empty,
            Section = r.Str(4), Method = r.Str(5), ResultValue = r.Real(6), ResultUnit = r.Str(7), Decimals = r.Int(8) ?? 2,
            Status = r.Str(9) ?? TestStatus.Incomplete, LimitMin = r.Real(10), LimitMax = r.Real(11), Notes = r.Str(12),
            LeftOutByRules = inputs.Remove(TestResult.LeftOutByRulesKey, out var leftOut) && leftOut == "true",
            Inputs = inputs, SortOrder = r.Int(14) ?? 0
        }.WithStrictLimits(inputs.Remove(TestResult.StrictLimitsKey, out var strict) ? strict : null);
    }

    /// <summary>A unit's sessions, newest first (without their results).</summary>
    public static List<TestSession> GetSessions(int unitId)
    {
        using var connection = Db.Open();
        return Db.Query(connection, $"SELECT {SessionColumns(connection)} FROM TestSessions WHERE UnitID = $u ORDER BY TestDate DESC, ID DESC",
            ReadSession, ("$u", unitId));
    }

    /// <summary>The sessions of every unit of a site, newest first (without their results): one query for the Site Workspace (SWS-07).</summary>
    public static List<TestSession> GetSessionsForSite(int siteId)
    {
        using var connection = Db.Open();
        return Db.Query(connection,
            $"SELECT {SessionColumns(connection)} FROM TestSessions WHERE UnitID IN (SELECT ID FROM Units WHERE SiteID = $s) ORDER BY TestDate DESC, ID DESC",
            ReadSession, ("$s", siteId));
    }

    /// <summary>The unit's newest completed session with its results, or null when it has none.</summary>
    public static TestSession? GetLatestCompleted(int unitId)
    {
        var id = Db.Query("SELECT ID FROM TestSessions WHERE UnitID = $u AND Status = 'Complete' ORDER BY TestDate DESC, ID DESC LIMIT 1",
            r => r.Int(0), ("$u", unitId)).FirstOrDefault();
        return id is { } sessionId ? GetSession(sessionId) : null;
    }

    /// <summary>
    /// The unit's newest completed test on or before the given day, other than the one being edited, with its results.
    /// This is what a new or edited test is compared with ("Previous"). An imported test counts too for staff; when the test being edited
    /// is signed, only one it was signed with (<see cref="ShownTo"/>). With <paramref name="sameUnit"/> (a report, the editor and the check before
    /// signing) only tests that name the same unit themselves count, not those of a duplicate that was merged (<see cref="RecordedPlaces"/>).
    /// </summary>
    public static TestSession? GetPreviousCompleted(int unitId, int? excludeSessionId, DateTime onOrBefore, bool sameUnit = false)
    {
        var id = Db.Query($"""
                          SELECT ID FROM TestSessions
                          WHERE UnitID = $u AND {StoredStatus("TestSessions")} AND ID IS NOT $x AND TestDate <= $d
                            AND {ShownTo("TestSessions", "$x")}{(!sameUnit ? "" : excludeSessionId is null ? $" AND {RecordedPlaces.NamesUnit("TestSessions", "$u")}" : $" AND {RecordedPlaces.SameUnit("TestSessions", "$x")}")}
                          ORDER BY TestDate DESC, ID DESC LIMIT 1
                          """,
            r => r.Int(0), ("$u", unitId), ("$x", excludeSessionId), ("$d", EndOf(onOrBefore))).FirstOrDefault();
        return id is { } sessionId ? GetSession(sessionId) : null;
    }

    /// <summary>A session with its results, or null.</summary>
    public static TestSession? GetSession(int sessionId)
    {
        using var connection = Db.Open();
        return GetSession(connection, sessionId);
    }

    private static TestSession? GetSession(SqliteConnection connection, int sessionId)
    {
        var session = Db.Query(connection, $"SELECT {SessionColumns(connection)} FROM TestSessions WHERE ID = $id", ReadSession,
            ("$id", sessionId)).FirstOrDefault();
        if (session is null) return null;
        session.Results = Db.Query(connection, $"SELECT {ResultColumns} FROM TestResults WHERE SessionID = $id ORDER BY SortOrder, ID",
            ReadResult, ("$id", sessionId));
        session.Instruments = InstrumentManager.GetSessionInstruments(connection, sessionId);
        ReadRoomConditions(connection, session);
        return session;
    }

    /// <summary>The <c>TestSessions</c> column of the room conditions (TST.06): JSON of <see cref="RoomConditions"/>.</summary>
    private const string RoomConditionsColumn = "RoomConditions";

    /// <summary>The <c>TestSessions</c> column of the physicist's call: JSON of <see cref="PhysicistCall"/>.</summary>
    private const string PhysicistCallColumn = "PhysicistCall";

    private static void ReadRoomConditions(SqliteConnection connection, TestSession session)
    {
        if (session.Id is not { } id) return;
        if (Db.HasColumn(connection, "TestSessions", RoomConditionsColumn))
            session.RoomConditions = RoomConditions.FromJson(
                Db.Query(connection, $"SELECT {RoomConditionsColumn} FROM TestSessions WHERE ID = $id", r => r.Str(0), ("$id", id)).FirstOrDefault());
        if (Db.HasColumn(connection, "TestSessions", PhysicistCallColumn))
            session.PhysicistCall = PhysicistCall.FromJson(
                Db.Query(connection, $"SELECT {PhysicistCallColumn} FROM TestSessions WHERE ID = $id", r => r.Str(0), ("$id", id)).FirstOrDefault());
    }

    /// <summary>
    /// <see cref="GetSession(SqliteConnection, int)"/> inside a write transaction (a save or sign reads the stored row
    /// under the lock it writes with). <paramref name="columns"/> is <see cref="SessionColumns"/>, read before the
    /// transaction opened.
    /// </summary>
    private static TestSession? GetSession(SqliteTransaction transaction, string columns, int sessionId)
    {
        var session = Db.Query(transaction, $"SELECT {columns} FROM TestSessions WHERE ID = $id", ReadSession,
            ("$id", sessionId)).FirstOrDefault();
        if (session is null) return null;
        session.Results = Db.Query(transaction, $"SELECT {ResultColumns} FROM TestResults WHERE SessionID = $id ORDER BY SortOrder, ID",
            ReadResult, ("$id", sessionId));
        session.Instruments = InstrumentManager.GetSessionInstruments(transaction, sessionId);
        if (Db.HasColumn(transaction.Connection!, "TestSessions", RoomConditionsColumn))
            session.RoomConditions = RoomConditions.FromJson(Db.Query(transaction,
                $"SELECT {RoomConditionsColumn} FROM TestSessions WHERE ID = $id", r => r.Str(0), ("$id", sessionId)).FirstOrDefault());
        if (Db.HasColumn(transaction.Connection!, "TestSessions", PhysicistCallColumn))
            session.PhysicistCall = PhysicistCall.FromJson(Db.Query(transaction,
                $"SELECT {PhysicistCallColumn} FROM TestSessions WHERE ID = $id", r => r.Str(0), ("$id", sessionId)).FirstOrDefault());
        return session;
    }

    /// <summary>
    /// Saves a session and replaces its results, updates the unit's last-tested date and status and, for a completed
    /// test, opens its follow-ups, all in one transaction that also reads the stored row (WP-68). Sets the session's id
    /// when it is new. Changes are written to the audit trail. A signed session can only be changed with
    /// <see cref="TestSession.AmendmentReason"/>; the save then increases its version. A supervised trainee may save too (D306),
    /// never a signed test; its completed test is asked of its supervisor for review in the same transaction.
    /// </summary>
    public static void SaveSession(TestSession session)
    {
        ClientAccess.EnsureCanTest();
        if (session.IsImported) throw new InvalidOperationException(ImportedRefusal);   // only an import adds one (PastResultImports)
        var trainee = GlobalConfig.currentUser is { IsTrainee: true } t ? t : null;
        if (trainee is not null && !string.IsNullOrWhiteSpace(session.AmendmentReason))
            throw new UnauthorizedAccessException(ClientAccess.TraineeSignedMessage);
        // A completed test must not rely on equipment whose calibration had run out (drafts may, to be fixed later).
        if (session.IsComplete && InstrumentManager.CalibrationProblem(session.Instruments, session.TestDate) is { } problem)
            throw new InvalidOperationException(problem);
        // A row kept for a test the session's rules leave out stays in the record but does not count.
        session.OverallResult = TestStatus.Overall(session.CountedResults.Select(r => r.Status));
        var now = DateTime.UtcNow;
        session.CreatedDate ??= now;
        session.ModifiedDate = now;

        using var connection = Db.Open();
        var columns = SessionColumns(connection);
        // Before the suite upgrade the database has no stamp columns: the session is then saved without them.
        var stamped = HasStampColumns(connection);
        var snapshot = stamped && HasUnitAttributesColumn(connection);
        var templateVersion = stamped && HasTemplateVersionColumn(connection);
        // The stored row is read under the write lock (BEGIN IMMEDIATE), so the signed/unsigned decision, the version and
        // the audit's "before" values can't be outdated by another writer before this save writes.
        using var transaction = Db.BeginWrite(connection);
        session.UnitId = MergedLinks.Resolve(transaction, "Units", session.UnitId);   // merged into another unit while the editor was open (Q72)
        var stored = session.Id is { } existingId ? GetSession(transaction, columns, existingId) : null;
        // The test was deleted since the editor opened it (another window): saving would write results that belong to no test.
        if (session.Id is not null && stored is null) throw new InvalidOperationException("That test no longer exists.");
        // WP-69: a newer Olympus saved it with rules this build does not have; saving here would evaluate and stamp it with older ones.
        if (stored is not null && stored.HasNewerRules) throw new InvalidOperationException(FormulaRuleSets.NewerRulesText);
        AfterStoredRead.Value?.Invoke(transaction);
        if (stored is { IsImported: true }) throw new InvalidOperationException(ImportedRefusal);
        if (trainee is not null && stored is { IsLocked: true }) throw new UnauthorizedAccessException(ClientAccess.TraineeSignedMessage);
        if (trainee is not null)
        {
            // D306 (the sync service checks the same): a trainee changes only the tests it started, never moves one to another
            // unit, and is always named as who tested.
            if (stored is not null && (CreatorOf(transaction, stored.Id!.Value) != trainee.UserId || stored.UnitId != session.UnitId))
                throw new UnauthorizedAccessException(ClientAccess.TraineeOwnTestsMessage);
            session.Physicist = trainee.DisplayName;
        }
        if (stored is not null && stored.IsLocked)
        {
            Permissions.Ensure(Permission.SignTests, Permissions.SignRefusal);   // ADM.16: an amendment signs the test again
            if (string.IsNullOrWhiteSpace(session.AmendmentReason))
                throw new InvalidOperationException("This test is signed and locked. Enter a reason to save an amendment.");
            // An amendment signs the test again, so it needs the physicist's call as a signature does.
            if (CallBlocker(session) is { } call) throw new InvalidOperationException(call);
            session.Version = stored.Version + 1;
            session.SignedBy = stored.SignedBy;
            session.SignedCredentials = stored.SignedCredentials;
            session.SignedDate = stored.SignedDate;
        }
        else
        {
            session.Version = stored?.Version ?? 1;
            session.SignedBy = null;
            session.SignedCredentials = null;
            session.SignedDate = null;
        }

        var stampColumns = stamped ? ", " + StampColumns : string.Empty;
        var stampParameters = stamped ? ", $suite, $release, $omake, $omodel, $asrc, $rtpl" : string.Empty;
        var stampAssignments = stamped
            ? ", SuiteVersionID = $suite, ReleaseID = $release, OverrideMake = $omake, OverrideModel = $omodel, AssignmentSource = $asrc, ReportTemplate = $rtpl"
            : string.Empty;
        if (snapshot)
        {
            stampColumns += ", " + UnitAttributesColumn;
            stampParameters += ", $uattr";
            stampAssignments += ", UnitAttributes = $uattr";
        }

        if (templateVersion)
        {
            stampColumns += ", " + TemplateVersionColumn;
            stampParameters += ", $tver";
            stampAssignments += ", TemplateVersionID = $tver";
        }

        var p = new List<(string, object?)>
        {
            ("$id", session.Id), ("$unit", session.UnitId), ("$type", session.UnitType), ("$pname", session.ProtocolName),
            ("$pver", session.ProtocolVersion), ("$date", session.TestDate.Date), ("$ttype", session.TestType),
            ("$phys", session.Physicist), ("$status", session.Status), ("$result", session.OverallResult),
            ("$notes", session.Notes), ("$created", session.CreatedDate), ("$modified", session.ModifiedDate),
            ("$version", session.Version), ("$sby", session.SignedBy), ("$scred", session.SignedCredentials),
            ("$sdate", session.SignedDate), ("$retest", session.RetestOfSessionId)
        };
        if (stamped)
        {
            p.Add(("$suite", session.SuiteVersionId));
            p.Add(("$release", session.ReleaseId));
            p.Add(("$omake", session.OverrideMake));
            p.Add(("$omodel", session.OverrideModel));
            p.Add(("$asrc", session.AssignmentSource));
            p.Add(("$rtpl", session.ReportTemplate));
        }
        if (snapshot) p.Add(("$uattr", session.UnitAttributes));
        // The layout is stamped once, when the test session is created: a save of a stored session (an amendment, an editor that
        // didn't carry the value) never changes it.
        if (templateVersion && stored is not null) session.TemplateVersionID = stored.TemplateVersionID;
        if (templateVersion) p.Add(("$tver", session.TemplateVersionID));
        // WP-69: every save writes the newest formula rules, except a Complete or signed test session saved again without an
        // amendment, which keeps the rules it was saved with (it was shown and evaluated with them).
        session.FormulaRules = stored is { IsComplete: true } or { IsSigned: true } && string.IsNullOrWhiteSpace(session.AmendmentReason)
            ? stored.FormulaRules
            : FormulaRuleSets.NewestStored;
        if (HasFormulaRulesColumn(connection))
        {
            stampColumns += ", " + FormulaRulesColumn;
            stampParameters += ", $frules";
            stampAssignments += ", FormulaRules = $frules";
            p.Add(("$frules", session.FormulaRules));
        }
        var parameters = p.ToArray();

        if (session.Id is null)
        {
            session.Id = (int)Db.Insert(transaction,
                "INSERT INTO TestSessions (UnitID, UnitType, ProtocolName, ProtocolVersion, TestDate, TestType, Physicist, " +
                "Status, OverallResult, Notes, CreatedDate, ModifiedDate, Version, SignedBy, SignedCredentials, SignedDate, RetestOfSessionID" +
                stampColumns + ") " +
                "VALUES ($unit, $type, $pname, $pver, $date, $ttype, $phys, $status, $result, $notes, $created, $modified, " +
                "$version, $sby, $scred, $sdate, $retest" + stampParameters + ")",
                parameters);
            if (GlobalConfig.currentUser?.UserId is { } creator && Db.HasColumn(connection, "TestSessions", CreatorColumn))
                Db.Execute(transaction, $"UPDATE TestSessions SET {CreatorColumn} = $u WHERE ID = $id", ("$u", creator), ("$id", session.Id));
        }
        else
        {
            Db.Execute(transaction,
                "UPDATE TestSessions SET UnitID = $unit, UnitType = $type, ProtocolName = $pname, ProtocolVersion = $pver, " +
                "TestDate = $date, TestType = $ttype, Physicist = $phys, Status = $status, OverallResult = $result, " +
                "Notes = $notes, ModifiedDate = $modified, Version = $version, " +
                "SignedBy = $sby, SignedCredentials = $scred, SignedDate = $sdate, RetestOfSessionID = $retest" +
                stampAssignments + " WHERE ID = $id",
                parameters);
            Db.Execute(transaction, "DELETE FROM TestResults WHERE SessionID = $id", ("$id", session.Id));
            // Another name on the test is a change of hands too (Q69): both names' accounts are kept among the holders.
            if (stored is not null && !string.Equals(stored.Physicist?.Trim(), session.Physicist?.Trim(), StringComparison.OrdinalIgnoreCase))
                DraftHandover.AddHolders(transaction, session.Id!.Value, DraftHandover.AccountsNamed(transaction, stored.Physicist, session.Physicist));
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
        if (Db.HasColumn(connection, "TestSessions", RoomConditionsColumn))
            Db.Execute(transaction, $"UPDATE TestSessions SET {RoomConditionsColumn} = $rc WHERE ID = $id",
                ("$rc", session.RoomConditions?.ToJson()), ("$id", session.Id));
        if (Db.HasColumn(connection, "TestSessions", PhysicistCallColumn))
            Db.Execute(transaction, $"UPDATE TestSessions SET {PhysicistCallColumn} = $call WHERE ID = $id",
                ("$call", session.PhysicistCall?.ToJson()), ("$id", session.Id));
        UpdateUnitStatus(transaction, session.UnitId);
        WriteAudit(transaction, session, stored, now);
        // Every failed result of a completed test is followed up until it is resolved: opened with the save or not at all.
        if (session.IsComplete) TestIssues.OpenForFailures(transaction, session, now);
        // A supervised trainee's completed test goes to its supervisor for review (D306).
        if (trainee is not null && session.IsComplete) TestReviews.RequestForTrainee(transaction, session.Id!.Value, trainee, now.ToLocalTime());
        transaction.Commit();
    }

    /// <summary>The <c>TestSessions</c> column naming the account that started the test (D306).</summary>
    private const string CreatorColumn = "CreatedByUserID";

    /// <summary>The account that started a stored test (<see cref="CreatorColumn"/>), or null.</summary>
    internal static int? CreatorOf(SqliteTransaction transaction, int sessionId) =>
        Db.Query(transaction, $"SELECT {CreatorColumn} FROM TestSessions WHERE ID = $id", r => r.Int(0), ("$id", sessionId)).FirstOrDefault();

    /// <summary>
    /// A test date as audit text: yyyy-MM-dd in the invariant culture, like every other audit writer (A09-09, decision D131),
    /// so the stored text never depends on the user's culture or calendar. Screens keep <see cref="TestSession.TestDateDisplay"/>.
    /// </summary>
    private static string AuditDate(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Writes the audit entries for a save: a new test, or the changes to an existing one.</summary>
    private static void WriteAudit(SqliteTransaction transaction, TestSession session, TestSession? before, DateTime at)
    {
        var sessionId = session.Id!.Value.ToString(CultureInfo.InvariantCulture);
        if (before is null)
        {
            AuditTrail.Record(transaction, "TestSession", sessionId, AuditTrail.Created, null, null,
                $"Unit {AuditTrail.UnitLabel(transaction, session.UnitId)}, {session.TestType}, {AuditDate(session.TestDate)}", at);
            return;
        }

        AuditTrail.RecordChanges(transaction, "TestSession", sessionId, new (string, string?, string?)[]
        {
            ("TestDate", AuditDate(before.TestDate), AuditDate(session.TestDate)),
            ("TestType", before.TestType, session.TestType),
            ("Physicist", before.Physicist, session.Physicist),
            ("ProtocolName", before.ProtocolName, session.ProtocolName),
            ("ProtocolVersion", before.ProtocolVersion.ToString(CultureInfo.InvariantCulture), session.ProtocolVersion.ToString(CultureInfo.InvariantCulture)),
            ("Status", before.Status, session.Status),
            ("OverallResult", before.OverallResult, session.OverallResult),
            ("Notes", before.Notes, session.Notes),
            ("Instruments", InstrumentNames(before), InstrumentNames(session)),
            ("RoomConditions", before.RoomConditions?.Text, session.RoomConditions?.Text),
            ("PhysicistCall", before.PhysicistCall?.Text, session.PhysicistCall?.Text),
            ("FormulaRules", before.FormulaRules?.ToString(CultureInfo.InvariantCulture), session.FormulaRules?.ToString(CultureInfo.InvariantCulture)),
        }, at);

        RecordResultChanges(transaction, session.Id!.Value, before.Results, session.Results, at);

        if (before.IsLocked)
        {
            AuditTrail.Record(transaction, "TestSession", sessionId, AuditTrail.Amended, "Version",
                before.Version.ToString(CultureInfo.InvariantCulture), session.Version.ToString(CultureInfo.InvariantCulture),
                at);
            AuditTrail.Record(transaction, "TestSession", sessionId, AuditTrail.Amended, "Reason", null,
                session.AmendmentReason, at);
        }
    }

    private static string InstrumentNames(TestSession session) =>
        string.Join(", ", session.Instruments
            .Select(i => string.IsNullOrWhiteSpace(i.SerialNumber) ? i.Name : $"{i.Name} (S/N {i.SerialNumber})")
            .OrderBy(n => n, StringComparer.Ordinal));

    private static void RecordResultChanges(SqliteTransaction transaction, int sessionId,
        IReadOnlyList<TestResult> before, IReadOnlyList<TestResult> after, DateTime at)
    {
        string Text(double? v) => v?.ToString("R", CultureInfo.InvariantCulture) ?? string.Empty;
        var previous = before.ToDictionary(r => r.TestId, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var result in after)
        {
            var entity = $"{sessionId}/{result.TestId}";
            seen.Add(result.TestId);
            if (!previous.TryGetValue(result.TestId, out var old))
            {
                AuditTrail.Record(transaction, "TestResult", entity, AuditTrail.Created, "TestName", null, result.TestName, at);
                continue;
            }

            AuditTrail.RecordChanges(transaction, "TestResult", entity, new (string, string?, string?)[]
            {
                ("ResultValue", Text(old.ResultValue), Text(result.ResultValue)),
                ("Status", old.Status, result.Status),
                ("LimitMin", Text(old.LimitMin), Text(result.LimitMin)),
                ("LimitMax", Text(old.LimitMax), Text(result.LimitMax)),
                ("Notes", old.Notes, result.Notes),
                ("Inputs", old.InputsJson(), result.InputsJson()),
            }, at);
        }

        foreach (var old in before.Where(r => !seen.Contains(r.TestId)))
            AuditTrail.Record(transaction, "TestResult", $"{sessionId}/{old.TestId}", AuditTrail.Deleted, "TestName", old.TestName, null, at);
    }

    /// <summary>
    /// Signs off a completed test. The signature records the physicist's name, credentials and the date; from then
    /// on the test is locked and can only be changed through an amendment. The test is read and signed in one write
    /// transaction, and the UPDATE only signs a row that is still unsigned (WP-68): otherwise nothing is written.
    /// </summary>
    /// <param name="confirmedWith">How the signed-in person confirmed this signature (Q33); an audit entry of its own names it.</param>
    public static void Sign(int sessionId, string signedBy, string credentials, DateTime? at = null, string? confirmedWith = null)
    {
        ClientAccess.EnsureCanEdit();
        Permissions.Ensure(Permission.SignTests, Permissions.SignRefusal);
        if (string.IsNullOrWhiteSpace(signedBy)) throw new ArgumentException("Enter the name of the physicist signing the test.", nameof(signedBy));
        if (string.IsNullOrWhiteSpace(credentials)) throw new ArgumentException("Enter the physicist's credentials.", nameof(credentials));

        using var connection = Db.Open();
        var columns = SessionColumns(connection);
        using var transaction = Db.BeginWrite(connection);
        var session = GetSession(transaction, columns, sessionId) ?? throw new InvalidOperationException("That test no longer exists.");
        if (session.IsImported) throw new InvalidOperationException(ImportedRefusal);
        if (!session.IsComplete) throw new InvalidOperationException("Only a completed test can be signed. Complete it first.");
        if (session.IsSigned) throw new InvalidOperationException("This test is already signed.");
        // WP-69: a newer Olympus evaluated it with rules this build does not have; a signature here would sign what this build cannot show.
        if (session.HasNewerRules) throw new InvalidOperationException(FormulaRuleSets.NewerRulesText);
        // D306: a test that needs a peer review is signed only with an approval of the version stored now.
        if (TestReviews.SignBlocker(transaction, session) is { } review) throw new InvalidOperationException(review);
        // TST.05: a test flagged to check later blocks signing until its flag is cleared in the testing dialog.
        if (FlagBlocker(session) is { } flagged) throw new InvalidOperationException(flagged);
        // Authority verdicts that leave the unit's safety to the physicist wait for the physicist's call.
        if (CallBlocker(session) is { } call) throw new InvalidOperationException(call);
        AfterStoredRead.Value?.Invoke(transaction);

        var when = at ?? DateTime.UtcNow;
        var signed = Db.Execute(transaction,
            $"UPDATE TestSessions SET SignedBy = $by, SignedCredentials = $cred, SignedDate = $date, {ComparedImports.Column} = $imports WHERE ID = $id AND SignedDate IS NULL",
            ("$by", signedBy.Trim()), ("$cred", credentials.Trim()), ("$date", when), ("$imports", ImportsToCompare(transaction, session)), ("$id", sessionId));
        if (signed == 0) throw new InvalidOperationException(SignedElsewhere);
        AuditTrail.Record(transaction, "TestSession", sessionId.ToString(CultureInfo.InvariantCulture), AuditTrail.Signed,
            null, null, $"{signedBy.Trim()}, {credentials.Trim()}", when);
        AuditTrail.RecordConfirmation(transaction, "TestSession", sessionId.ToString(CultureInfo.InvariantCulture), confirmedWith, when);
        transaction.Commit();
        Compliance.Logbook.RefreshAfterSigning(sessionId);   // Q98: the trainee's logbook line gets its signature when the test is signed, not when a page opens
    }

    /// <summary>
    /// Why the session can't be signed because of its review flags (TST.05): "2 tests are flagged to check: kVp accuracy, HVL. Clear
    /// the flags in the testing dialog first.", or null when none is flagged.
    /// </summary>
    public static string? FlagBlocker(TestSession session)
    {
        var flagged = session.CountedResults.Where(r => r.ReviewFlag is not null).Select(r => r.TestName).ToList();
        if (flagged.Count == 0) return null;
        return $"{TextTools.Plural(flagged.Count, "test is", "tests are")} flagged to check: {string.Join(", ", flagged)}. " +
               "Clear the flags in the testing dialog first.";
    }

    /// <summary>
    /// Why the session can't be signed without the physicist's call: "kVp accuracy needs your call: a regulatory or advisory limit is not met or is close.
    /// Choose Safe to use, Use with restrictions or Remove from service on the Summary tab first.", or null when no call is needed or one is recorded.
    /// </summary>
    public static string? CallBlocker(TestSession session)
    {
        var tests = PhysicistCall.TestsNeedingCall(session.CountedResults);
        if (tests.Count == 0) return null;
        if (session.PhysicistCall is { NeedsNote: true }) return $"Add a note to your call \"{session.PhysicistCall.Call}\" on the Summary tab first.";
        if (session.PhysicistCall is not null) return null;
        return $"{string.Join(", ", tests)} {(tests.Count == 1 ? "needs" : "need")} your call: a regulatory or advisory limit is not met, is close, or is only advisory. " +
               "Choose Safe to use, Use with restrictions or Remove from service on the Summary tab first.";
    }

    /// <summary>The refusal when a sign's guarded UPDATE finds the row no longer unsigned; nothing was written.</summary>
    internal const string SignedElsewhere = "This test was signed or changed elsewhere. Close it, open it again and check it before signing.";

    public static void DeleteSession(int sessionId)
    {
        ClientAccess.EnsureCanEdit();
        Permissions.Ensure(Permission.DeleteTests, Permissions.DeleteRefusal);
        using var connection = Db.Open();
        var existing = GetSession(connection, sessionId);
        if (existing is { IsImported: true }) throw new InvalidOperationException(ImportedDeleteRefusal);
        if (existing is not null && existing.IsLocked)
            throw new InvalidOperationException("A signed test can't be deleted. Keep it as the record of what was measured.");
        if (existing is not null && existing.HasNewerRules) throw new InvalidOperationException(FormulaRuleSets.NewerRulesText);
        using var transaction = Db.BeginWrite(connection);
        var unitId = Db.ScalarLong(transaction, "SELECT COALESCE(MAX(UnitID), 0) FROM TestSessions WHERE ID = $id", ("$id", sessionId));
        DeleteSession(transaction, sessionId);   // re-checks "signed" and "newer rules" under the write lock
        CalendarTaskRepository.ClearDanglingLinks(transaction);   // a task linked to a deleted follow-up stays, without the link
        if (unitId > 0) UpdateUnitStatus(transaction, (int)unitId);
        transaction.Commit();
    }

    /// <summary>
    /// Deletes one unsigned session with its results, instruments, follow-ups and report deliveries inside the caller's
    /// transaction, and writes its Deleted audit row (and one per follow-up), plus an unlink row for each follow-up whose
    /// retest it was and each session that was its retest. Refuses a signed session. Used by <see cref="DeleteSession(int)"/>
    /// and by the unit's deletion; the caller clears dangling task links and keeps the unit's status up to date.
    /// </summary>
    internal static void DeleteSession(SqliteTransaction transaction, int sessionId, bool undoImport = false)
    {
        if (!undoImport && IsImported(transaction, sessionId)) throw new InvalidOperationException(ImportedDeleteRefusal);
        var existing = Db.Query(transaction,
            "SELECT UnitID, TestType, TestDate, SignedDate, TestType || ', ' || substr(TestDate, 1, 10) FROM TestSessions WHERE ID = $id",
            r => (UnitId: r.Int(0) ?? 0, Type: r.Str(1), Date: r.Date(2), Signed: r.Str(3), Link: r.Str(4)), ("$id", sessionId));
        if (existing is [{ Signed.Length: > 0 }, ..])
            throw new InvalidOperationException("A signed test can't be deleted. Keep it as the record of what was measured.");
        if (HasFormulaRulesColumn(transaction.Connection!) && FormulaRuleSets.IsNewer(Db.Query(transaction,
                "SELECT FormulaRules FROM TestSessions WHERE ID = $id", r => r.Int(0), ("$id", sessionId)).FirstOrDefault()))
            throw new InvalidOperationException(FormulaRuleSets.NewerRulesText);
        var label = existing is [var s, ..]
            ? $"Unit {AuditTrail.UnitLabel(transaction, s.UnitId)}, {s.Type}, {(s.Date is { } date ? AuditDate(date) : null)}"
            : null;
        var linkLabel = existing is [var l, ..] ? l.Link : null;   // as LinkRetest names the retest
        if (label is not null)
            AuditTrail.Record(transaction, "TestSession", sessionId.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted,
                null, label, null);
        TestIssues.RecordDeleted(transaction, "SessionID = $id", ("$id", sessionId));
        foreach (var issue in Db.Query(transaction, "SELECT ID FROM TestIssues WHERE RetestSessionID = $id AND SessionID <> $id",
                     r => r.GetInt32(0), ("$id", sessionId)))
            AuditTrail.Record(transaction, "TestIssue", issue.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed,
                "RetestSession", linkLabel, null);
        foreach (var retest in Db.Query(transaction, "SELECT ID FROM TestSessions WHERE RetestOfSessionID = $id AND ID <> $id",
                     r => r.GetInt32(0), ("$id", sessionId)))
            AuditTrail.Record(transaction, "TestSession", retest.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed,
                "RetestOfSession", linkLabel, null);
        Db.Execute(transaction, "DELETE FROM TestResults WHERE SessionID = $id", ("$id", sessionId));
        Db.Execute(transaction, "DELETE FROM TestSessionInstruments WHERE SessionID = $id", ("$id", sessionId));
        Db.Execute(transaction, "DELETE FROM TestIssues WHERE SessionID = $id", ("$id", sessionId));
        Db.Execute(transaction, "DELETE FROM ReportDeliveries WHERE SessionID = $id", ("$id", sessionId));
        TestReviews.ForgetSession(transaction, sessionId);
        Db.Execute(transaction, "UPDATE TestIssues SET RetestSessionID = NULL WHERE RetestSessionID = $id", ("$id", sessionId));
        Db.Execute(transaction, "UPDATE TestSessions SET RetestOfSessionID = NULL WHERE RetestOfSessionID = $id", ("$id", sessionId));
        Imaging.ImageSeriesManager.UnlinkSession(transaction, sessionId);
        // The test photos (TST.02) and the test timer's entries (TST.03) go with the session.
        RecordAttachments.DeleteFor(transaction, "TestSessions", "ID = $id", ("$id", sessionId));
        TimeEntries.DeleteFor(transaction, "TestSessions", "ID = $id", ("$id", sessionId));
        OpenTestTimes.DeleteFor(transaction, sessionId);
        Money.OutsideWork.DeleteForSession(transaction, sessionId);
        // The reviewers' comments pinned to its tests (TST.15).
        if (Db.TableExists(transaction.Connection!, Records.RecordComments.Table))
            Records.RecordComments.DeleteAll(transaction, TestComments.Entity, sessionId);
        Db.Execute(transaction, "DELETE FROM TestSessions WHERE ID = $id", ("$id", sessionId));
    }

    /// <summary>
    /// How many of the unit's test sessions a newer Olympus saved with newer formula rules (<see cref="TestSession.HasNewerRules"/>):
    /// this build can't show them as they were, so it doesn't delete them (nor the unit). 0 when the database has no rules column.
    /// </summary>
    internal static long CountNewerRules(SqliteTransaction transaction, int unitId) =>
        HasFormulaRulesColumn(transaction.Connection!)
            ? Db.ScalarLong(transaction, "SELECT COUNT(*) FROM TestSessions WHERE UnitID = $id AND FormulaRules > $newest",
                ("$id", unitId), ("$newest", FormulaRuleSets.NewestStored))
            : 0;

    /// <summary>
    /// Keeps the unit's "Last tested" date and status (shown in the Equipment Manager) in step with its
    /// latest completed session. The date of an imported test counts as a test date (the next test is due from it); its result never
    /// becomes the unit's status, which only a test done in Olympus sets.
    /// </summary>
    /// <remarks>Internal (not private) for the sync engine, which recomputes a unit's status after a pull (OLY-19 §5.3, §11.1).</remarks>
    internal static void UpdateUnitStatus(SqliteTransaction transaction, int unitId)
    {
        Db.Execute(transaction, """
                                UPDATE Units SET
                                    LastTested = (SELECT MAX(TestDate) FROM TestSessions WHERE UnitID = $id AND Status IN ('Complete', 'Imported')),
                                    CurrentStatus = (SELECT OverallResult FROM TestSessions WHERE UnitID = $id AND Status = 'Complete'
                                                     ORDER BY TestDate DESC, ID DESC LIMIT 1)
                                WHERE ID = $id
                                """, ("$id", unitId));
    }

    /// <summary>
    /// Every result from completed sessions of the given units (oldest first), for averages and charts.
    /// Pass no units for none; a null list means every unit. A row kept for a test the session's rules leave out
    /// (<see cref="TestResult.LeftOutByRules"/>) is not one of them. With <paramref name="shownTo"/>, the id of a test, only what that
    /// test is compared with (<see cref="ShownTo"/>): the trend of its report.
    /// </summary>
    public static List<ResultPoint> GetResults(IReadOnlyCollection<int>? unitIds, int? shownTo = null, bool sameUnit = false)
    {
        if (unitIds is { Count: 0 }) return new List<ResultPoint>();
        var filter = unitIds is null ? "" : $" AND s.UnitID IN ({string.Join(",", unitIds.Distinct())})";
        if (sameUnit && shownTo is not null) filter += $" AND {RecordedPlaces.SameUnit("s", "$shown")}";
        return Db.Query($"""
                         SELECT s.UnitID, s.ID, s.TestDate, r.TestID, r.TestName, r.Section, r.Method, r.ResultValue, r.ResultUnit,
                                r.Decimals, r.Status, r.LimitMin, r.LimitMax, {ImportMarkColumns}
                         FROM TestResults r JOIN TestSessions s ON s.ID = r.SessionID
                         WHERE {StoredStatus("s")}{filter} AND {NotLeftOutByRules}{(shownTo is null ? "" : $" AND {ShownTo("s", "$shown")}")}
                         ORDER BY s.TestDate, s.ID, r.SortOrder
                         """, r => new ResultPoint(
            r.Int(0) ?? 0, r.Int(1) ?? 0, r.Date(2) ?? DateTime.MinValue, r.Str(3) ?? string.Empty, r.Str(4) ?? string.Empty,
            r.Str(5), r.Str(6), r.Real(7), r.Str(8), r.Int(9) ?? 2, r.Str(10) ?? TestStatus.Incomplete, r.Real(11), r.Real(12))
        {
            ImportedDate = r.Date(13), ImportedText = r.Date(13) is { } at ? TestSession.ImportedTextOf(r.Str(14), at) : null
        }, ("$shown", shownTo));
    }

    /// <summary>
    /// How many stored results (from completed test sessions) carry any id of the id set, and on how many units. Used by the
    /// test designer to say what a rename keeps linked or a removal leaves under "No longer in suite". An empty set gives (0, 0).
    /// A row kept for a test the session's rules leave out (<see cref="TestResult.LeftOutByRules"/>) does not count.
    /// With <paramref name="modality"/>, only sessions of units of that modality count (<see cref="Modalities.Is"/>, so legacy spellings match),
    /// because test ids repeat across the suites of different modalities; null counts every modality.
    /// </summary>
    /// <summary>
    /// The stored results of the tests named by <paramref name="testIds"/> (an id and its previous ids) in completed sessions of
    /// <paramref name="modality"/>, oldest first: unit, session, test date, status and result value (SUI.05 usage, SUI.06 limit check).
    /// </summary>
    public static List<TestHistoryRow> GetTestHistory(IReadOnlyCollection<string> testIds, string? modality = null)
    {
        if (testIds.Count == 0) return new List<TestHistoryRow>();
        var parameters = new List<(string, object?)>();
        var ids = IdParameters(testIds, parameters);
        var rows = Db.Query($"""
                             SELECT s.UnitID, s.ID, s.TestDate, r.Status, r.ResultValue, s.UnitType
                             FROM TestResults r JOIN TestSessions s ON s.ID = r.SessionID
                             WHERE {StoredStatus("s")} AND r.TestID COLLATE NOCASE IN ({ids}) AND {NotLeftOutByRules}
                             ORDER BY s.TestDate, s.ID
                             """, r => (Row: new TestHistoryRow(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Date(2) ?? DateTime.MinValue, r.Str(3) ?? string.Empty, r.Real(4)), Type: r.Str(5)),
            parameters.ToArray());
        return rows.Where(x => string.IsNullOrWhiteSpace(modality) || Modalities.Is(x.Type, modality)).Select(x => x.Row).ToList();
    }

    public static (int Results, int Units) CountStoredResults(IReadOnlyCollection<string> testIds, string? modality = null)
    {
        if (testIds.Count == 0) return (0, 0);
        var parameters = new List<(string, object?)>();
        var ids = IdParameters(testIds, parameters);
        var rows = Db.Query($"""
                             SELECT s.UnitID, s.UnitType
                             FROM TestResults r JOIN TestSessions s ON s.ID = r.SessionID
                             WHERE {StoredStatus("s")} AND r.TestID COLLATE NOCASE IN ({ids}) AND {NotLeftOutByRules}
                             """, r => (Unit: r.Int(0) ?? 0, Type: r.Str(1)), parameters.ToArray());
        if (!string.IsNullOrWhiteSpace(modality)) rows = rows.Where(row => Modalities.Is(row.Type, modality)).ToList();
        return (rows.Count, rows.Select(row => row.Unit).Distinct().Count());
    }

    /// <summary>Binds each id of an id set (<c>ResolvedSuite.IdsOf</c>) as a SQL parameter and returns the comma-separated parameter names.</summary>
    private static string IdParameters(IReadOnlyCollection<string> ids, List<(string, object?)> parameters)
    {
        var names = new List<string>();
        foreach (var id in ids.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var name = "$tid" + parameters.Count.ToString(CultureInfo.InvariantCulture);
            parameters.Add((name, id));
            names.Add(name);
        }

        return string.Join(", ", names);
    }
}
