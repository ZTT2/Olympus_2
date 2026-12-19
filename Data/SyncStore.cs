using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;

namespace Olympus_2.Data;

/// <summary>
/// The local side of multi-user sync (design OLY-19 §4): the <c>Uid</c> column on every record table, its
/// unique index and fill trigger, the deterministic Uids of seeded rows (§4.5) and <c>AuditLog.EntityUid</c>.
/// <see cref="EnsureSchema()"/> is the last step of <see cref="DatabaseSchema.EnsureCreated(bool)"/> and runs again
/// when the test-suite tables are created. It is additive and idempotent (architecture §5.3): a table that doesn't
/// exist yet is skipped, and a second run changes nothing. Change tracking (Stage 1c) will build on it.
/// </summary>
public static class SyncStore
{
    /// <summary>The value of <c>PRAGMA user_version</c> once this schema is in place.</summary>
    public const int SchemaVersion = 3;   // 1: Uid columns (1b); 2: change tracking (1c, D146); 3: the engine's inbox, unresolved links and conflicts (3a, D154)

    /// <summary>The key of the deterministic Uid of the single <c>PracticeBrand</c> row.</summary>
    public const string PracticeBrandKey = "singleton";

    /// <summary>The <c>SyncState</c> key holding the signature of the installed triggers (<see cref="SyncTriggers.Install"/>).</summary>
    public const string TriggersKey = "Triggers";

    /// <summary>The tables a user's own data lives in; the pre-upgrade backup is taken when one has rows.</summary>
    private static readonly string[] UserDataTables =
    {
        "Sites", "Units", "TestSessions", "ShieldingVerifications", "ShieldingDesigns", "DoseReports", "UnitReports", "QcChecks",
        "QcRecords", "CalendarTasks", "SiteContacts", "SiteDocuments", "TestInstruments", "ReferenceUnitModels", "Resources", "ImageSeries"
    };

    public static void EnsureSchema()
    {
        using var connection = Db.Open();
        EnsureSchema(connection);
    }

    /// <summary>
    /// Adds <c>Uid</c> (nullable text, filled by a trigger on insert), its unique index and its backfill to every
    /// catalogue table that exists, then <c>AuditLog.EntityUid</c>. Takes a safety backup first when the database
    /// holds data and has not been upgraded yet.
    /// </summary>
    public static void EnsureSchema(SqliteConnection connection)
    {
        var upgrading = UserVersion(connection) < SchemaVersion;
        var pending = SyncSchema.UidTables.Where(t => Db.TableExists(connection, t.Name) && !Db.HasColumn(connection, t.Name, SyncSchema.UidColumn))
            .Select(t => t.Name).ToList();
        // Once per schema version: tables created later (the test suites) hold no data of the user's yet.
        if (upgrading && HasUserData(connection)) TryBackupBeforeUpgrade();

        foreach (var table in SyncSchema.UidTables)
        {
            if (!Db.TableExists(connection, table.Name)) continue;
            var needsColumn = !Db.HasColumn(connection, table.Name, SyncSchema.UidColumn);
            using var transaction = Db.BeginWrite(connection);
            if (needsColumn) Db.Execute(transaction, $"ALTER TABLE {table.Name} ADD COLUMN {SyncSchema.UidColumn} TEXT");
            BackfillDeterministic(transaction, table.Name);
            Db.Execute(transaction, $"UPDATE {table.Name} SET {SyncSchema.UidColumn} = lower(hex(randomblob(16))) WHERE {SyncSchema.UidColumn} IS NULL");
            Db.Execute(transaction, $"CREATE UNIQUE INDEX IF NOT EXISTS UX_{table.Name}_Uid ON {table.Name}({SyncSchema.UidColumn})");
            transaction.Commit();
        }

        if (upgrading || pending.Count > 0) BackfillAuditEntityUid(connection);

        // Stage 1c (§4.3, §4.4 steps 4 and 5): the bookkeeping tables, a stale applying row removed, the triggers last.
        foreach (var sql in TrackingTablesSql) Db.Execute(connection, sql);
        // 3b: the account a conflict belongs to (the run's signed-in account); rows from before it have none (administrators see them).
        if (!Db.HasColumn(connection, "SyncConflicts", "Account")) Db.Execute(connection, "ALTER TABLE SyncConflicts ADD COLUMN Account TEXT");
        // 3b (D192): who made each unsent change; rows from before it have none and go with whichever account syncs.
        if (!Db.HasColumn(connection, "SyncOutbox", "Account")) Db.Execute(connection, "ALTER TABLE SyncOutbox ADD COLUMN Account TEXT");
        // The catalogue version a waiting change's data was pulled with, when the app was updated since (Q40).
        if (!Db.HasColumn(connection, "SyncOutbox", "DataVersion")) Db.Execute(connection, "ALTER TABLE SyncOutbox ADD COLUMN DataVersion INTEGER");
        // The client or trainee accounts whose runs may have left this record without its client-hidden values (PassedRows); empty: it is whole.
        if (!Db.HasColumn(connection, "SyncOutbox", "HiddenFrom")) Db.Execute(connection, "ALTER TABLE SyncOutbox ADD COLUMN HiddenFrom TEXT");
        if (!Db.HasColumn(connection, "SyncDeleteMarkers", "Account")) Db.Execute(connection, "ALTER TABLE SyncDeleteMarkers ADD COLUMN Account TEXT");
        // Stage 4 (D200): the hash this file has on the sync service; a record waits in the outbox until its files are there.
        if (!Db.HasColumn(connection, "SyncAttachments", "UploadedSha256"))
            Db.Execute(connection, "ALTER TABLE SyncAttachments ADD COLUMN UploadedSha256 TEXT");
        // D213: the version held here was sent from here (and by which account; NULL: the founding upload), so this
        // installation sends it again when the service was restored to a point before it.
        if (!Db.HasColumn(connection, "SyncRowState", "SentHere"))
            Db.Execute(connection, "ALTER TABLE SyncRowState ADD COLUMN SentHere INTEGER NOT NULL DEFAULT 0");
        if (!Db.HasColumn(connection, "SyncRowState", "SentAccount"))
            Db.Execute(connection, "ALTER TABLE SyncRowState ADD COLUMN SentAccount TEXT");
        Db.Execute(connection, "DELETE FROM SyncApplying");
        Db.Execute(connection, "DELETE FROM SyncSession");   // nobody is signed in at start-up (a crash left the last one)
        SyncTriggers.Install(connection);
        MergedLinks.EnsureEndedTriggers(connection);
        if (upgrading) Db.Execute(connection, $"PRAGMA user_version = {SchemaVersion.ToString(CultureInfo.InvariantCulture)}");
    }

    /// <summary>The bookkeeping tables of design §4.3: change tracking (1c) and the engine's inbox, unresolved links and conflicts (3a).</summary>
    private static readonly string[] TrackingTablesSql =
    [
        """
        CREATE TABLE IF NOT EXISTS SyncOutbox (
            TableName TEXT NOT NULL, RowUid TEXT NOT NULL, ChangedAt TEXT NOT NULL, LocalVersion INTEGER NOT NULL DEFAULT 1,
            BaseSeq INTEGER, State TEXT NOT NULL DEFAULT 'Pending', BlockReason TEXT, Account TEXT, DataVersion INTEGER, HiddenFrom TEXT, PRIMARY KEY (TableName, RowUid))
        """,
        """
        CREATE TABLE IF NOT EXISTS SyncDeleteMarkers (
            TableName TEXT NOT NULL, RowUid TEXT NOT NULL, LocalRowId INTEGER, ParentTable TEXT, ParentUid TEXT,
            DeletedAt TEXT NOT NULL, BaseSeq INTEGER, PushedSeq INTEGER, Account TEXT, PRIMARY KEY (TableName, RowUid))
        """,
        "CREATE INDEX IF NOT EXISTS IX_SyncDeleteMarkers_LocalRowId ON SyncDeleteMarkers (TableName, LocalRowId)",
        """
        CREATE TABLE IF NOT EXISTS SyncRowState (
            TableName TEXT NOT NULL, RowUid TEXT NOT NULL, Seq INTEGER NOT NULL, UpdatedAt TEXT, UpdatedBy TEXT, AcceptedHash TEXT,
            PRIMARY KEY (TableName, RowUid))
        """,
        "CREATE TABLE IF NOT EXISTS SyncApplying (Id INTEGER PRIMARY KEY CHECK (Id = 1))",
        // The account signed in here (D192): the triggers stamp it on each outbox row and delete marker, so a run pushes only
        // its own account's changes. Local; never synced, never committed by the applier.
        "CREATE TABLE IF NOT EXISTS SyncSession (Id INTEGER PRIMARY KEY CHECK (Id = 1), Account TEXT)",
        """
        CREATE TABLE IF NOT EXISTS SyncAttachments (
            Uid TEXT NOT NULL PRIMARY KEY, OwnerTable TEXT NOT NULL, OwnerUid TEXT NOT NULL, ColumnName TEXT NOT NULL,
            LocalPath TEXT NOT NULL, Sha256 TEXT, SizeBytes INTEGER, ModifiedTicks INTEGER, State TEXT NOT NULL DEFAULT 'Present',
            UploadedSha256 TEXT, UNIQUE (OwnerTable, OwnerUid, ColumnName, LocalPath))
        """,
        // Stage 4 (D200): files a pulled delete left without a record; removed after the run unless something names them again.
        "CREATE TABLE IF NOT EXISTS SyncFileRemovals (LocalPath TEXT NOT NULL PRIMARY KEY)",
        // B5.25: sync files this computer made or applied, by the file's id, so a file is never applied twice. Local; never synced.
        "CREATE TABLE IF NOT EXISTS SyncFileReceipts (FileId TEXT NOT NULL PRIMARY KEY, Direction TEXT NOT NULL, At TEXT NOT NULL, Account TEXT, Applied INTEGER NOT NULL DEFAULT 0, Skipped INTEGER NOT NULL DEFAULT 0)",
        "CREATE TABLE IF NOT EXISTS SyncState (Key TEXT NOT NULL PRIMARY KEY, Value TEXT)",
        // 3a (D154): a pulled change whose required parent has not arrived (§6.3 step 3), retried after each batch.
        """
        CREATE TABLE IF NOT EXISTS SyncInbox (
            TableName TEXT NOT NULL, RowUid TEXT NOT NULL, Seq INTEGER NOT NULL, Payload TEXT NOT NULL, Reason TEXT,
            ReceivedAt TEXT NOT NULL, PRIMARY KEY (TableName, RowUid))
        """,
        // An optional link (or a child's link) to a record this installation does not have yet (§7): stored as NULL, fixed when it arrives.
        """
        CREATE TABLE IF NOT EXISTS SyncUnresolvedLinks (
            TableName TEXT NOT NULL, RowUid TEXT NOT NULL, ColumnName TEXT NOT NULL, TargetTable TEXT NOT NULL, TargetUid TEXT NOT NULL,
            PRIMARY KEY (TableName, RowUid, ColumnName))
        """,
        "CREATE INDEX IF NOT EXISTS IX_SyncUnresolvedLinks_Target ON SyncUnresolvedLinks (TargetTable, TargetUid)",
        MergedLinks.CreateTableSql,   // links of a merged site or unit, moved to the record it was merged into (Q72)
        MergedLinks.CreateEndedSql,   // merges and archives that were undone (D361)
        // This installation's lost or rejected changes with the losing payload (§6.2, §8.6), for the conflicts list (3b).
        """
        CREATE TABLE IF NOT EXISTS SyncConflicts (
            Uid TEXT NOT NULL PRIMARY KEY, TableName TEXT NOT NULL, RowUid TEXT NOT NULL, Kind TEXT NOT NULL, Reason TEXT,
            LocalPayload TEXT, ServerPayload TEXT, ServerSeq INTEGER, OtherUid TEXT, CreatedAt TEXT NOT NULL, Dismissed INTEGER NOT NULL DEFAULT 0,
            Account TEXT)
        """,
        "CREATE INDEX IF NOT EXISTS IX_SyncConflicts_Row ON SyncConflicts (TableName, RowUid)"
    ];

    /// <summary>
    /// The account signed in on this installation (D192), or null when nobody is: the triggers stamp it on every outbox row and
    /// delete marker they write, and a sync run pushes only its own account's. Called at sign-in and sign-out.
    /// </summary>
    public static void SetSessionAccount(SqliteConnection connection, string? username)
    {
        if (!Db.TableExists(connection, "SyncSession")) return;
        using var transaction = Db.BeginWrite(connection);
        Db.Execute(transaction, "DELETE FROM SyncSession");
        if (!string.IsNullOrEmpty(username)) Db.Execute(transaction, "INSERT INTO SyncSession (Id, Account) VALUES (1, $a)", ("$a", username));
        transaction.Commit();
    }

    /// <summary><see cref="SetSessionAccount(SqliteConnection, string?)"/> on the app's database; a failure is logged, not thrown.</summary>
    public static void SetSessionAccount(string? username)
    {
        try
        {
            using var connection = Db.Open();
            SetSessionAccount(connection, username);
        }
        catch (SqliteException e)
        {
            Services.LogService.Warn("Sync: could not record who is signed in", e);
        }
    }

    /// <summary>A value of <c>SyncState</c>, or null.</summary>
    public static string? GetState(SqliteConnection connection, string key) =>
        Db.TableExists(connection, "SyncState")
            ? Db.Query(connection, "SELECT Value FROM SyncState WHERE Key = $k", r => r.Str(0), ("$k", key)).FirstOrDefault()
            : null;

    /// <summary>Sets a value of <c>SyncState</c>.</summary>
    public static void SetState(SqliteTransaction transaction, string key, string? value) =>
        Db.Execute(transaction, "INSERT INTO SyncState (Key, Value) VALUES ($k, $v) ON CONFLICT (Key) DO UPDATE SET Value = excluded.Value",
            ("$k", key), ("$v", value));

    /// <summary>
    /// Makes the unsent deletes of <paramref name="uids"/> one delete group with the deleted record <paramref name="parentUid"/> (§8.4), for
    /// records that go together without a required link between them: the service then takes all of them or gives all of them back. A
    /// group larger than one push stays as it is.
    /// </summary>
    public static void DeleteTogether(SqliteTransaction transaction, string parentTable, string parentUid, IReadOnlyCollection<string> uids)
    {
        if (uids.Count >= PushRequest.MaxDeleteMarkers || !Db.TableExists(transaction.Connection!, "SyncDeleteMarkers")) return;
        foreach (var uid in uids)
            Db.Execute(transaction, "UPDATE SyncDeleteMarkers SET ParentTable = $t, ParentUid = $p WHERE RowUid = $u AND PushedSeq IS NULL",
                ("$t", parentTable), ("$p", parentUid), ("$u", uid));
    }

    /// <summary>
    /// Runs <paramref name="work"/> in one write transaction that the triggers don't track (a <c>SyncApplying</c> row that is
    /// never committed, §5.1): for the start-up data fixes every installation computes for itself (§4.4) and, from 3a, the
    /// applier. Returns what <paramref name="work"/> returns.
    /// </summary>
    public static T Untracked<T>(SqliteConnection connection, Func<SqliteTransaction, T> work)
    {
        using var transaction = Db.BeginWrite(connection);
        var applying = Db.TableExists(connection, "SyncApplying");
        if (applying) Db.Execute(transaction, "INSERT INTO SyncApplying (Id) VALUES (1)");
        try
        {
            var result = work(transaction);
            if (applying) Db.Execute(transaction, "DELETE FROM SyncApplying");
            transaction.Commit();
            return result;
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }

    // ------------------------------------------------------------------ Uids of seeded rows (design §4.5)

    /// <summary>The Uid of a seeded or keyed row that every installation computes for itself.</summary>
    public static string Seeded(string table, string key) => SyncUid.Deterministic(table, key);

    /// <summary>The Uid of a test suite: its modality.</summary>
    public static string SuiteUid(string modality) => Seeded("TestSuites", modality);

    /// <summary>The Uid of a seeded suite version: its suite's modality and version number.</summary>
    public static string SuiteVersionUid(string modality, int versionNumber) =>
        Seeded("TestSuiteVersions", $"{modality}:{versionNumber.ToString(CultureInfo.InvariantCulture)}");

    /// <summary>The Uid of a modality's standard test interval. Modalities compare case-insensitively.</summary>
    public static string IntervalUid(string modality) => Seeded("TestIntervals", modality.Trim().ToLowerInvariant());

    /// <summary>The Uid of an exam type's dose notification levels (the notification-levels decision). Exam types compare case-insensitively.</summary>
    public static string NotificationLevelsUid(string examType) => Seeded("DoseNotificationLevels", examType.Trim().ToLowerInvariant());

    /// <summary>The Uid of an <c>AppSettings</c> row: its key.</summary>
    public static string SettingUid(string key) => Seeded("AppSettings", key);

    public static string PracticeBrandUid() => Seeded("PracticeBrand", PracticeBrandKey);

    private static readonly Regex VerificationTestId = new(@"^verification:(\d+):(.*)$", RegexOptions.CultureInvariant | RegexOptions.Singleline);

    /// <summary>
    /// The Uid of a follow-up (<c>TestIssues</c> row): the Uid of its session plus its test ID, or for a shielding
    /// verification the test ID with the verification's row ID rewritten to its Uid (<c>verification:&lt;uid&gt;:…</c>).
    /// Two installations that open the same follow-up make one record. A random Uid when the owner is not found.
    /// </summary>
    public static string TestIssueUid(SqliteTransaction transaction, int sessionId, string testId)
    {
        if (sessionId > 0)
        {
            var sessionUid = Db.Query(transaction, "SELECT Uid FROM TestSessions WHERE ID = $id", r => r.Str(0), ("$id", sessionId)).FirstOrDefault();
            return sessionUid is null ? SyncUid.New() : Seeded("TestIssues", $"{sessionUid}:{testId}");
        }

        // A QC follow-up's TestID holds its QC record's Uid already (QC-05): the same id on every installation.
        if (testId.StartsWith("qc:", StringComparison.Ordinal)) return Seeded("TestIssues", testId);
        var match = VerificationTestId.Match(testId);
        if (!match.Success) return SyncUid.New();
        var verificationUid = Db.Query(transaction, "SELECT Uid FROM ShieldingVerifications WHERE ID = $id", r => r.Str(0),
            ("$id", long.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture))).FirstOrDefault();
        return verificationUid is null ? SyncUid.New() : Seeded("TestIssues", $"verification:{verificationUid}:{match.Groups[2].Value}");
    }

    private static void BackfillDeterministic(SqliteTransaction t, string table)
    {
        switch (table)
        {
            case "Users":
                Db.Execute(t, """
                              UPDATE Users SET Uid = $uid
                              WHERE Uid IS NULL AND ID = (SELECT MIN(ID) FROM Users WHERE Username = $name)
                              """,
                    ("$uid", Seeded("Users", EquipmentManager.DefaultAdminUsername)), ("$name", EquipmentManager.DefaultAdminUsername));
                break;
            case "AppSettings":
                foreach (var key in Db.Query(t, "SELECT Key FROM AppSettings WHERE Uid IS NULL", r => r.GetString(0)))
                    Db.Execute(t, "UPDATE AppSettings SET Uid = $uid WHERE Key = $k", ("$uid", SettingUid(key)), ("$k", key));
                break;
            case "TestIntervals":
                foreach (var modality in Db.Query(t, "SELECT Modality FROM TestIntervals WHERE Uid IS NULL", r => r.GetString(0)))
                    Db.Execute(t, "UPDATE TestIntervals SET Uid = $uid WHERE Modality = $m", ("$uid", IntervalUid(modality)), ("$m", modality));
                break;
            case "DoseNotificationLevels":
                foreach (var type in Db.Query(t, "SELECT ExamType FROM DoseNotificationLevels WHERE Uid IS NULL", r => r.GetString(0)))
                    Db.Execute(t, "UPDATE DoseNotificationLevels SET Uid = $uid WHERE ExamType = $e", ("$uid", NotificationLevelsUid(type)), ("$e", type));
                break;
            case "PracticeBrand":
                Db.Execute(t, "UPDATE PracticeBrand SET Uid = $uid WHERE Uid IS NULL AND Id = 1", ("$uid", PracticeBrandUid()));
                break;
            case "TestSuites":
                foreach (var (id, modality) in Db.Query(t, "SELECT ID, Modality FROM TestSuites WHERE Uid IS NULL", r => (r.GetInt64(0), r.GetString(1))))
                    Db.Execute(t, "UPDATE TestSuites SET Uid = $uid WHERE ID = $id", ("$uid", SuiteUid(modality)), ("$id", id));
                break;
            case "TestSuiteVersions" when Db.HasColumn(t.Connection!, table, "CreatedBy"):
                // Only the versions the seed wrote (by the system, with a number) have a computed Uid; a version a
                // person made is a new record.
                foreach (var (id, modality, number) in Db.Query(t, """
                             SELECT v.ID, s.Modality, v.VersionNumber FROM TestSuiteVersions v JOIN TestSuites s ON s.ID = v.SuiteID
                             WHERE v.Uid IS NULL AND v.CreatedBy = $sys AND v.VersionNumber IS NOT NULL
                             """, r => (r.GetInt64(0), r.GetString(1), r.GetInt32(2)), ("$sys", SuiteSeeder.SystemUser)))
                    Db.Execute(t, "UPDATE TestSuiteVersions SET Uid = $uid WHERE ID = $id", ("$uid", SuiteVersionUid(modality, number)), ("$id", id));
                break;
            case "Releases" when Db.HasColumn(t.Connection!, table, "CreatedBy"):
                Db.Execute(t, "UPDATE Releases SET Uid = $uid WHERE Uid IS NULL AND Name = $n AND CreatedBy = $sys",
                    ("$uid", Seeded("Releases", SuiteSeeder.ImportedReleaseName)), ("$n", SuiteSeeder.ImportedReleaseName),
                    ("$sys", SuiteSeeder.SystemUser));
                break;
            case "TaskBoards":
                Db.Execute(t, "UPDATE TaskBoards SET Uid = $uid WHERE Uid IS NULL AND ID = (SELECT MIN(ID) FROM TaskBoards WHERE IsDefault = 1)",
                    ("$uid", Models.Boards.TaskBoardManager.DefaultBoardUid()));
                break;
            case "TaskBoardColumns":
                foreach (var (id, seedKey) in Db.Query(t, """
                             SELECT c.ID, c.SeedKey FROM TaskBoardColumns c JOIN TaskBoards b ON b.ID = c.BoardID
                             WHERE c.Uid IS NULL AND c.SeedKey IS NOT NULL AND b.IsDefault = 1
                             """, r => (r.GetInt64(0), r.GetString(1))))
                    Db.Execute(t, "UPDATE TaskBoardColumns SET Uid = $uid WHERE ID = $id AND NOT EXISTS (SELECT 1 FROM TaskBoardColumns WHERE Uid = $uid)",
                        ("$uid", Models.Boards.TaskBoardManager.SeededColumnUid(seedKey)), ("$id", id));
                break;
            case "TestIssues":
                foreach (var (id, sessionId, testId) in Db.Query(t, "SELECT ID, SessionID, TestID FROM TestIssues WHERE Uid IS NULL ORDER BY ID",
                             r => (r.GetInt64(0), r.GetInt32(1), r.GetString(2))))
                {
                    var uid = TestIssueUid(t, sessionId, testId);
                    Db.Execute(t, "UPDATE TestIssues SET Uid = $uid WHERE ID = $id AND NOT EXISTS (SELECT 1 FROM TestIssues WHERE Uid = $uid)",
                        ("$uid", uid), ("$id", id));
                }

                break;
        }
    }

    // ------------------------------------------------------------------ AuditLog.EntityUid (design §4.3)

    /// <summary>
    /// Points each audit entry at its record by Uid, where the record still exists. An entry that already has a hash is never
    /// touched: its Uid is part of what the hash covers (B5.23), so filling it later would break the chain.
    /// </summary>
    private static void BackfillAuditEntityUid(SqliteConnection connection)
    {
        if (!Db.TableExists(connection, "AuditLog") || !Db.HasColumn(connection, "AuditLog", "EntityUid")) return;
        var hashed = Db.HasColumn(connection, "AuditLog", "Hash");
        using var transaction = Db.BeginWrite(connection);
        BackfillAuditEntityUid(transaction, hashed);
        transaction.Commit();
    }

    /// <summary>The same inside the caller's transaction (the chain fills the Uid of the entries it is about to seal first).</summary>
    internal static void BackfillAuditEntityUid(SqliteTransaction transaction, bool hashColumn)
    {
        foreach (var (entity, table) in SyncSchema.AuditEntities)
        {
            if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $n", ("$n", table)) == 0) continue;
            if (!Db.Query(transaction, $"PRAGMA table_info({table})", r => r.GetString(1)).Contains(SyncSchema.UidColumn, StringComparer.OrdinalIgnoreCase)) continue;
            Db.Execute(transaction, $"""
                                     UPDATE AuditLog SET EntityUid = (SELECT t.Uid FROM {table} t WHERE t.ID = CAST(AuditLog.EntityID AS INTEGER))
                                     WHERE Entity = $e AND EntityUid IS NULL AND CAST(CAST(EntityID AS INTEGER) AS TEXT) = EntityID{(hashColumn ? " AND Hash IS NULL" : "")}
                                     """, ("$e", entity));
        }
    }

    // ------------------------------------------------------------------ joined state and the safety backup

    /// <summary>
    /// True when this database has joined a sync server (<c>SyncState.Joined</c>). A joined database seeds no
    /// <c>Admin</c> (design §4.5): its accounts come from the server. The table exists from Stage 1c.
    /// </summary>
    public static bool IsJoined(SqliteConnection connection)
    {
        if (!Db.TableExists(connection, "SyncState")) return false;
        var value = Db.Query(connection, "SELECT Value FROM SyncState WHERE Key = 'Joined'", r => r.Str(0)).FirstOrDefault();
        return value is "1" or "true" or "True";
    }

    /// <summary>
    /// True while a joining database waits for its first full pull (<c>SyncState.JoinPending</c>, design §14.2, D166): no
    /// seeder runs, so nothing the server is about to send is made here first. The engine clears it when a pull completes.
    /// </summary>
    public static bool IsJoinPending(SqliteConnection connection) =>
        Db.TableExists(connection, "SyncState")
        && Db.Query(connection, "SELECT Value FROM SyncState WHERE Key = 'JoinPending'", r => r.Str(0)).FirstOrDefault() == "1";

    /// <summary>The same inside a transaction (a seeder that runs in one).</summary>
    public static bool IsJoinPending(SqliteTransaction transaction) =>
        Db.ScalarLong(transaction, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'SyncState'") > 0
        && Db.Query(transaction, "SELECT Value FROM SyncState WHERE Key = 'JoinPending'", r => r.Str(0)).FirstOrDefault() == "1";

    /// <summary>
    /// Marks a new, empty database as joining a sync server (§14.2), before the app builds its schema in it: the sync
    /// tables are made and <c>Joined</c> and <c>JoinPending</c> set, so <see cref="DatabaseSchema.EnsureCreated(bool)"/> seeds
    /// no administrator, suite, template or reference model. Refuses a database that already holds records.
    /// </summary>
    public static void PrepareForJoining(SqliteConnection connection)
    {
        if (Db.TableExists(connection, "Users") && Db.ScalarLong(connection, "SELECT COUNT(*) FROM Users") > 0)
            throw new InvalidOperationException("Only a new, empty database can join a sync server; this one already has records.");
        foreach (var sql in TrackingTablesSql) Db.Execute(connection, sql);
        using var transaction = Db.BeginWrite(connection);
        SetState(transaction, "Joined", "1");
        SetState(transaction, "JoinPending", "1");
        transaction.Commit();
    }

    private static long UserVersion(SqliteConnection connection) => Db.ScalarLong(connection, "PRAGMA user_version");

    private static bool HasUserData(SqliteConnection connection) =>
        UserDataTables.Any(t => Db.TableExists(connection, t) && Db.ScalarLong(connection, $"SELECT COUNT(*) FROM (SELECT 1 FROM {t} LIMIT 1)") > 0);

    /// <summary>
    /// The copy taken before the first sync-schema change. It is a manual-kind backup, so pruning keeps it. A
    /// failed backup is logged and the upgrade goes on: it only adds columns and indexes, one transaction per table.
    /// </summary>
    private static void TryBackupBeforeUpgrade()
    {
        try
        {
            if (!System.IO.File.Exists(GlobalConfig.currentDBPath)) return;
            BackupService.CreateBackup(PreUpgradePrefix, DateTime.Now);
        }
        catch (Exception e) when (e is SqliteException or System.IO.IOException or UnauthorizedAccessException)
        {
            LogService.Error("Could not back up the database before adding sync identifiers; continuing with the upgrade", e);
        }
    }

    /// <summary>Name of the pre-upgrade backup (manual kind: <see cref="BackupService.ManualPrefix"/> plus a label).</summary>
    public static string PreUpgradePrefix => BackupService.ManualPrefix + "before sync upgrade ";
}
