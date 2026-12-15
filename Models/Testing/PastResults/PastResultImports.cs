using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Models.Testing.PastResults;

/// <summary>The file an import came from: its name, its bytes and the company whose results it holds (as typed, or null).</summary>
public sealed record PastResultSource(string Kind, string FileName, byte[] Data, string? Company)
{
    /// <summary>A spreadsheet of past results (Q37).</summary>
    public const string Spreadsheet = "Spreadsheet";

    /// <summary>The report of the company that tested the unit before (Q38).</summary>
    public const string Report = "Report";
}

/// <summary>One import of past results, with the imported tests it still has.</summary>
public sealed record PastResultImport(int? Id, string Kind, string FileName, string? FileHash, string? Company, DateTime ImportedDate, int? ImportedByUserId, string? ImportedBy)
{
    public IReadOnlyList<int> SessionIds { get; init; } = Array.Empty<int>();
    public IReadOnlyList<int> UnitIds { get; init; } = Array.Empty<int>();
    public int Results { get; init; }
    public DateTime? From { get; init; }
    public DateTime? To { get; init; }

    /// <summary>The kept source file, or null.</summary>
    public RecordAttachment? File { get; init; }

    /// <summary>"Imported by Dr Test on 2026-12-15".</summary>
    public string ImportedText => TestSession.ImportedTextOf(ImportedBy, ImportedDate);

    /// <summary>"42 results in 3 tests on 1 unit · 2019-03-02 to 2021-04-11".</summary>
    public string ContentText => SessionIds.Count == 0 ? "No test is left of this import. Undo it to remove it from the list." : $"{Results.Plural("result")} in {SessionIds.Count.Plural("test")} on {UnitIds.Count.Plural("unit")}" +
                                 (From is { } f && To is { } t ? f.Date == t.Date ? $" · {f.ToIsoDay()}" : $" · {f.ToIsoDay()} to {t.ToIsoDay()}" : string.Empty);
}

/// <summary>
/// The imports of past results (Q37, Q38; table <c>PastResultImports</c>, synced, staff only). An import adds imported tests
/// (<see cref="TestSession.IsImported"/>): never signed, never changed, marked with the account and the time. The account that imported,
/// or an administrator, undoes a whole import until something depends on it (<see cref="Dependents"/>).
/// </summary>
public static class PastResultImports
{
    public const string Table = "PastResultImports";
    private const string Entity = "PastResultImport";

    /// <summary>The test type of an imported test whose source names none.</summary>
    public const string DefaultTestType = "Past test";

    public const string UndoRefusal = "Only the account that imported it, or an administrator, can undo an import.";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS PastResultImports (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   Kind  TEXT NOT NULL,
                                   FileName  TEXT NOT NULL,
                                   FileHash  TEXT,
                                   Company  TEXT,
                                   ImportedDate  TEXT NOT NULL,
                                   ImportedByUserID  INTEGER,
                                   ImportedBy  TEXT,
                                   LastTestedBefore  TEXT);
                               """);
    }

    public static string HashOf(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));

    // ------------------------------------------------------------------ what the planner reads

    /// <summary>The results the unit already has, of drafts and completed tests as well as of imports.</summary>
    public static IReadOnlyList<PastStoredResult> StoredOf(int unitId)
    {
        using var connection = Db.Open();
        return Db.Query(connection, StoredSql, ReadStored, ("$u", unitId));
    }

    private const string StoredSql = """
                                     SELECT s.TestDate, r.TestID, s.Status FROM TestResults r JOIN TestSessions s ON s.ID = r.SessionID
                                     WHERE s.UnitID = $u
                                     """;

    private static PastStoredResult ReadStored(SqliteDataReader r) =>
        new((r.Date(0) ?? DateTime.MinValue).Date, r.Str(1) ?? string.Empty, r.Str(2) == TestSession.Imported);

    /// <summary>The suite of a unit as the signed-in account tests it, or why it has none.</summary>
    public static PastSuite SuiteOf(Units unit)
    {
        var assignment = ReleaseManager.ResolveFor(GlobalConfig.currentUser, unit);
        return assignment.Assignment?.Resolved is { } suite ? new PastSuite(suite.TestList) : new PastSuite(Array.Empty<SuiteTest>(), assignment.DisabledReason);
    }

    // ------------------------------------------------------------------ import

    /// <summary>
    /// Adds the plan's tests in one transaction (all or nothing) with the import's record and its source file, and returns the import.
    /// Refused while a row needs a choice, for a file over 10 MB, and when a unit got a result of the same test and day since the preview.
    /// </summary>
    public static int Import(PastResultPlan plan, PastResultSource source, DateTime? now = null)
    {
        ClientAccess.EnsureCanEdit();
        if (plan.Problem is { } problem) throw new InvalidOperationException(problem);
        var at = now ?? DateTime.UtcNow;
        var user = GlobalConfig.currentUser;
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = new Dictionary<string, string>();
        foreach (var unit in plan.Sessions.Select(s => s.Unit).DistinctBy(u => u.Id)) CheckUnit(transaction, unit, plan, before);

        var importId = (int)Db.Insert(transaction, """
                                                   INSERT INTO PastResultImports (Kind, FileName, FileHash, Company, ImportedDate, ImportedByUserID, ImportedBy, LastTestedBefore)
                                                   VALUES ($kind, $file, $hash, $company, $at, $user, $by, $before)
                                                   """,
            ("$kind", source.Kind), ("$file", source.FileName), ("$hash", HashOf(source.Data)), ("$company", source.Company.NullIfBlank()), ("$at", at),
            ("$user", user?.UserId), ("$by", user?.DisplayName), ("$before", before.Count == 0 ? null : JsonSerializer.Serialize(before)));
        RecordAttachments.Add(transaction, Table, importId, source.FileName, source.Data, at);
        var imported = TestSession.ImportedTextOf(user?.DisplayName, at);
        foreach (var session in plan.Sessions) Insert(transaction, importId, session, source, imported, at, user);
        foreach (var unit in plan.Sessions.GroupBy(s => s.Unit.Id))
            // Only the date: an imported result is never the unit's status, and a later date typed on the unit stays.
            Db.Execute(transaction, "UPDATE Units SET LastTested = $d WHERE ID = $id AND (LastTested IS NULL OR LastTested < $d)",
                ("$d", unit.Max(s => s.Day)), ("$id", unit.Key));
        AuditTrail.Record(transaction, Entity, Text(importId), AuditTrail.Created, null, null,
            $"{source.FileName}: {plan.Ready.Plural("result")} in {plan.Sessions.Count.Plural("imported test")}", at);
        transaction.Commit();
        return importId;
    }

    private static void CheckUnit(SqliteTransaction transaction, PastUnit unit, PastResultPlan plan, Dictionary<string, string> before)
    {
        var row = Db.Query(transaction, "SELECT Uid, LastTested, (SELECT COUNT(*) FROM TestSessions WHERE UnitID = $id AND Status IN ('Complete', 'Imported')) FROM Units WHERE ID = $id",
            r => (Uid: r.Str(0), Tested: r.Date(1), Tests: r.Int(2) ?? 0), ("$id", unit.Id));
        if (row.Count == 0) throw new InvalidOperationException($"The unit {unit.Label} no longer exists.");
        // A date typed on a unit with no test yet comes back when the import is undone.
        if (row[0] is { Tests: 0, Tested: { } typed, Uid: { } uid }) before[uid] = typed.ToIsoDay();
        var stored = Db.Query(transaction, StoredSql, ReadStored, ("$u", unit.Id)).Select(s => (s.Day, s.TestId.ToLowerInvariant())).ToHashSet();
        foreach (var session in plan.Sessions.Where(s => s.Unit.Id == unit.Id))
            foreach (var result in session.Results)
                if (ResolvedSuite.IdSet(result.Test).Any(id => stored.Contains((session.Day, id.ToLowerInvariant()))))
                    throw new InvalidOperationException($"{unit.Label} got a result of {result.Test.Name} for {session.Day.ToIsoDay()} since the preview. Go back and preview again.");
    }

    private static void Insert(SqliteTransaction transaction, int importId, PastResultSession session, PastResultSource source, string imported, DateTime at, User? user)
    {
        // The marks are in plain words too, so an older Olympus, which does not know the import columns, still says what this test is.
        var notes = $"{imported} from {source.FileName}. Not done in Olympus.{(source.Company.NullIfBlank() is { } company ? $" Tested by {company}." : string.Empty)}" +
                    (session.OverallNote is { } overall ? $" Overall result as given: {overall}." : string.Empty);
        var id = (int)Db.Insert(transaction, """
                                             INSERT INTO TestSessions (UnitID, UnitType, ProtocolName, ProtocolVersion, TestDate, TestType, Physicist, Status, OverallResult, Notes,
                                                                       CreatedDate, ModifiedDate, Version, ImportID, ImportedDate, ImportedByUserID, ImportedBy, OriginalDateText)
                                             VALUES ($unit, $type, 'Imported past results', 1, $date, $ttype, $phys, 'Imported', $overall, $notes, $at, $at, 1, $import, $at, $user, $by, $given)
                                             """,
            ("$unit", session.Unit.Id), ("$type", session.Unit.Modality), ("$date", session.Day), ("$ttype", session.TestType), ("$phys", session.Physicist), ("$overall", session.Overall),
            ("$notes", notes), ("$at", at), ("$import", importId), ("$user", user?.UserId), ("$by", user?.DisplayName), ("$given", session.DayText));
        var order = 0;
        foreach (var r in session.Results)
            Db.Execute(transaction, """
                                    INSERT INTO TestResults (SessionID, TestID, TestName, Section, Method, ResultValue, ResultUnit, Decimals, Status, LimitMin, LimitMax, Notes, InputData, SortOrder)
                                    VALUES ($s, $tid, $name, $section, $method, $value, $unit, $dec, $status, $min, $max, $notes, '{}', $order)
                                    """,
                ("$s", id), ("$tid", r.Test.Id), ("$name", r.Test.Name), ("$section", r.Test.Section), ("$method", r.Test.IsChecklist ? TestMethods.Checklist : TestMethods.Value),
                ("$value", r.Value), ("$unit", r.ResultUnit), ("$dec", r.Decimals), ("$status", r.Status), ("$min", r.LimitMin), ("$max", r.LimitMax), ("$notes", r.Note), ("$order", order++));
        AuditTrail.Record(transaction, "TestSession", Text(id), AuditTrail.Created, null, null,
            $"Imported past results: unit {AuditTrail.UnitLabel(transaction, session.Unit.Id)}, {session.TestType}, {session.Day.ToIsoDay()}, from {source.FileName}", at);
    }

    private static string Text(int id) => id.ToString(CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ the list and undo

    /// <summary>
    /// Every import with its tests, newest first, one that has no test left too (so it can be removed); only those with a test on
    /// <paramref name="unitId"/> when given. Staff only: a client gets none.
    /// </summary>
    public static List<PastResultImport> All(int? unitId = null)
    {
        if (!ClientAccess.CanEdit(GlobalConfig.currentUser) && GlobalConfig.currentUser is not null) return new List<PastResultImport>();
        var records = Db.Query("SELECT ID, Kind, FileName, FileHash, Company, ImportedDate, ImportedByUserID, ImportedBy FROM PastResultImports", r =>
            new PastResultImport(r.Int(0), r.Str(1) ?? PastResultSource.Spreadsheet, r.Str(2) ?? string.Empty, r.Str(3), r.Str(4), r.Date(5) ?? DateTime.MinValue, r.Int(6), r.Str(7)))
            .ToDictionary(i => i.Id!.Value);
        var sessions = Db.Query("""
                                SELECT s.ID, s.UnitID, s.TestDate, s.ImportID, s.ImportedDate, s.ImportedByUserID, s.ImportedBy, (SELECT COUNT(*) FROM TestResults r WHERE r.SessionID = s.ID)
                                FROM TestSessions s WHERE s.Status = 'Imported'
                                """, r => (Id: r.Int(0) ?? 0, Unit: r.Int(1) ?? 0, Day: r.Date(2) ?? DateTime.MinValue, Import: r.Int(3), At: r.Date(4) ?? DateTime.MinValue, ByUser: r.Int(5),
            By: r.Str(6), Results: r.Int(7) ?? 0));
        var list = new List<PastResultImport>();
        // A test whose import record is gone (deleted on another computer) is still listed, with the tests imported at the same moment.
        foreach (var group in sessions.GroupBy(s => s.Import is { } i && records.ContainsKey(i) ? (Import: (int?)i, At: default(DateTime), ByUser: (int?)null) : (null, s.At, s.ByUser)))
        {
            var tests = group.ToList();
            if (unitId is { } only && tests.All(t => t.Unit != only)) continue;
            var import = group.Key.Import is { } id ? records[id]
                : new PastResultImport(null, PastResultSource.Spreadsheet, "(no file kept)", null, null, group.Key.At, group.Key.ByUser, tests[0].By);
            list.Add(import with
            {
                SessionIds = tests.Select(t => t.Id).ToList(), UnitIds = tests.Select(t => t.Unit).Distinct().ToList(), Results = tests.Sum(t => t.Results),
                From = tests.Min(t => t.Day), To = tests.Max(t => t.Day), File = import.Id is { } of ? RecordAttachments.For(Table, of).FirstOrDefault() : null
            });
        }

        if (unitId is null)
            list.AddRange(records.Where(r => sessions.All(s => s.Import != r.Key)).Select(r => r.Value with { File = RecordAttachments.For(Table, r.Key).FirstOrDefault() }));
        return list.OrderByDescending(i => i.ImportedDate).ThenByDescending(i => i.Id).ToList();
    }

    /// <summary>True when the account may undo the import: its own, or any for an administrator. Nobody signed in is start-up or a test.</summary>
    public static bool MayUndo(User? user, int? importedByUserId) =>
        user is null || (ClientAccess.CanEdit(user) && Permissions.Has(user, Permission.DeleteTests) && (user.IsAdministrator || (user.UserId is { } me && me == importedByUserId)));

    /// <summary>
    /// What depends on the imported tests, in words; empty when the import can be undone. A signed test that was compared with one
    /// (<see cref="ComparedImports"/>) shows its values as previous values and trend, so they must stay. The sync service checks the same
    /// (<c>PastResultDeletes</c>): keep the two lists equal.
    /// </summary>
    public static List<string> Dependents(PastResultImport import)
    {
        using var connection = Db.Open();
        return DependentsOf((sql, p) => Db.Query(connection, sql, r => r.Int(0) ?? 0, p).FirstOrDefault(), Db.TableExists(connection, Records.RecordComments.Table), import);
    }

    private static List<string> DependentsOf(Func<string, (string, object?)[], int> count, bool comments, PastResultImport import)
    {
        var ids = string.Join(",", import.SessionIds.Select(Text));
        var list = new List<string>();
        void Add(string sql, string one, string? many = null)
        {
            if (count(sql, Array.Empty<(string, object?)>()) is > 0 and var n) list.Add(n.Plural(one, many));
        }

        if (ids.Length == 0) return list;
        Add($"""
             SELECT COUNT(DISTINCT t.ID) FROM TestSessions t JOIN TestSessions i ON i.UnitID = t.UnitID AND i.ID IN ({ids})
             WHERE t.SignedDate IS NOT NULL AND instr(t.{ComparedImports.Column}, i.Uid) > 0
             """, "signed test that compares with it", "signed tests that compare with it");
        Add($"SELECT COUNT(*) FROM TestIssues WHERE SessionID IN ({ids}) OR RetestSessionID IN ({ids})", "follow-up");
        Add($"SELECT COUNT(*) FROM TestSessions WHERE RetestOfSessionID IN ({ids})", "retest");
        Add($"SELECT COUNT(*) FROM ImageSeries WHERE TestSessionID IN ({ids}) OR ID IN (SELECT ImageSeriesID FROM ImageSeriesTests WHERE TestSessionID IN ({ids}))", "image series", "image series");
        Add($"SELECT COUNT(*) FROM ReportDeliveries WHERE SessionID IN ({ids})", "sent report");
        Add($"SELECT COUNT(*) FROM RecordAttachments WHERE EntityTable = 'TestSessions' AND EntityUid IN (SELECT Uid FROM TestSessions WHERE ID IN ({ids}))", "attached file");
        if (comments) Add($"SELECT COUNT(*) FROM {Records.RecordComments.Table} WHERE Entity = '{TestComments.Entity}' AND EntityID IN ({string.Join(",", import.SessionIds.Select(i => $"'{Text(i)}'"))})", "comment");
        return list;
    }

    /// <summary>"The import can't be undone: 1 signed test that compares with it depends on it."</summary>
    public static string? BlockedText(IReadOnlyList<string> dependents) => dependents.Count == 0 ? null
        : $"This import can't be undone any more. It is used by {string.Join(", ", dependents)}.";

    /// <summary>
    /// Undoes a whole import: its tests, its record and its kept file go in one transaction, each test audited. They sync as one delete
    /// group, so the service takes all of it or gives all of it back.
    /// </summary>
    public static void Undo(PastResultImport import)
    {
        ClientAccess.EnsureCanEdit();
        Permissions.Ensure(Permission.DeleteTests, Permissions.DeleteRefusal);
        if (!MayUndo(GlobalConfig.currentUser, import.ImportedByUserId)) throw new UnauthorizedAccessException(UndoRefusal);
        using var connection = Db.Open();
        var comments = Db.TableExists(connection, Records.RecordComments.Table);
        using var transaction = Db.BeginWrite(connection);
        // The tests as they are now: another window may have undone it, and only imported tests are ever removed here.
        var ids = import.SessionIds.Count == 0 ? new List<int>()
            : Db.Query(transaction, $"SELECT ID, ImportedByUserID FROM TestSessions WHERE Status = 'Imported' AND ID IN ({string.Join(",", import.SessionIds.Select(Text))})",
                r => (Id: r.GetInt32(0), By: r.Int(1))).Where(s => MayUndo(GlobalConfig.currentUser, s.By)).Select(s => s.Id).ToList();
        // An import without tests (what another computer left of it) is only its record and its file.
        var left = import.Id is { } record && Db.ScalarLong(transaction, "SELECT COUNT(*) FROM PastResultImports WHERE ID = $id", ("$id", record)) > 0
                   && Db.ScalarLong(transaction, "SELECT COUNT(*) FROM TestSessions WHERE ImportID = $id", ("$id", record)) == 0;
        if (ids.Count == 0 && !left) throw new InvalidOperationException("That import is already undone.");
        var now = import with { SessionIds = ids };
        if (BlockedText(DependentsOf((sql, p) => Db.Query(transaction, sql, r => r.Int(0) ?? 0, p).FirstOrDefault(), comments, now)) is { } blocked) throw new InvalidOperationException(blocked);

        var deleted = Uids(transaction, "TestSessions", string.Join(",", ids.Select(Text)));
        var units = Db.Query(transaction, $"SELECT DISTINCT UnitID FROM TestSessions WHERE ID IN ({string.Join(",", ids.Select(Text))})", r => r.GetInt32(0));
        foreach (var id in ids) TestManager.DeleteSession(transaction, id, undoImport: true);
        var typed = import.Id is { } own ? LastTestedBefore(transaction, own) : new Dictionary<string, string>();
        foreach (var unit in units) RestoreLastTested(transaction, unit, typed);
        if (import.Id is { } importId)
        {
            AuditTrail.Record(transaction, Entity, Text(importId), AuditTrail.Deleted, null, $"{import.FileName}: {ids.Count.Plural("imported test")}", null);
            var uid = Uids(transaction, Table, Text(importId)).FirstOrDefault();
            if (uid is not null) deleted.AddRange(Db.Query(transaction, "SELECT Uid FROM RecordAttachments WHERE EntityTable = $t AND EntityUid = $u AND Uid IS NOT NULL", r => r.GetString(0), ("$t", Table), ("$u", uid)));
            RecordAttachments.DeleteFor(transaction, Table, "ID = $id", ("$id", importId));
            Db.Execute(transaction, "DELETE FROM PastResultImports WHERE ID = $id", ("$id", importId));
            if (uid is not null) SyncStore.DeleteTogether(transaction, Table, uid, deleted);
        }

        transaction.Commit();
    }

    private static List<string> Uids(SqliteTransaction transaction, string table, string ids) =>
        Db.Query(transaction, $"SELECT Uid FROM {table} WHERE ID IN ({ids}) AND Uid IS NOT NULL", r => r.GetString(0));

    private static Dictionary<string, string> LastTestedBefore(SqliteTransaction transaction, int importId)
    {
        var json = Db.Query(transaction, "SELECT LastTestedBefore FROM PastResultImports WHERE ID = $id", r => r.Str(0), ("$id", importId)).FirstOrDefault();
        try { return json.NullIfBlank() is { } text ? JsonSerializer.Deserialize<Dictionary<string, string>>(text) ?? new() : new(); }
        catch (JsonException) { return new Dictionary<string, string>(); }
    }

    private static void RestoreLastTested(SqliteTransaction transaction, int unitId, Dictionary<string, string> typed)
    {
        var uid = Db.Query(transaction, "SELECT Uid FROM Units WHERE ID = $id", r => r.Str(0), ("$id", unitId)).FirstOrDefault();
        DateTime? before = uid is not null && typed.TryGetValue(uid, out var day)
                           && DateTime.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
        Db.Execute(transaction, """
                                UPDATE Units SET LastTested = COALESCE((SELECT MAX(TestDate) FROM TestSessions WHERE UnitID = $id AND Status IN ('Complete', 'Imported')), $before)
                                WHERE ID = $id
                                """, ("$id", unitId), ("$before", before));
    }

    /// <summary>
    /// The bytes of an import's kept file, or null when it is gone. Throws when it is not the file that was imported (its checksum
    /// differs), so a replaced file is never shown as the source.
    /// </summary>
    public static byte[]? SourceOf(PastResultImport import)
    {
        if (import.File is not { } file || RecordAttachments.Data(file.Id) is not { } data) return null;
        if (import.FileHash is { } hash && !string.Equals(hash, HashOf(data), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The kept file is not the file that was imported.");
        return data;
    }
}
