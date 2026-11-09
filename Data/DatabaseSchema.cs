using System;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Qc;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;

namespace Olympus_2.Data;

/// <summary>
/// Creates and upgrades the database in one place. Safe to run at every start-up: tables are created
/// only when missing, columns added by later versions are added to older databases, and data
/// conversions only touch rows that still need them.
/// </summary>
public static class DatabaseSchema
{
    private const string SitesSql = """
                                    CREATE TABLE IF NOT EXISTS Sites (
                                        ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                        FacilityName  TEXT NOT NULL,
                                        SiteName  TEXT NOT NULL,
                                        AddressLine1  TEXT NOT NULL,
                                        AddressLine2  TEXT,
                                        City  TEXT NOT NULL,
                                        State  TEXT NOT NULL,
                                        ZIP  TEXT NOT NULL,
                                        Photopath TEXT,
                                        Shortcode TEXT NOT NULL,
                                        CurrentTestStatus TEXT,
                                        Owner  TEXT);
                                    """;

    private const string UnitsSql = """
                                    CREATE TABLE IF NOT EXISTS Units (
                                        ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                        SiteID  TEXT NOT NULL,
                                        Modality  TEXT NOT NULL,
                                        Make  TEXT NOT NULL,
                                        Model  TEXT NOT NULL,
                                        SerialNumber  TEXT NOT NULL,
                                        ModelNumber  TEXT,
                                        LocalID  TEXT,
                                        Department TEXT,
                                        Photopath  TEXT,
                                        Room TEXT,
                                        LastTested DATETIME,
                                        CurrentStatus TEXT,
                                        Notes TEXT,
                                        Owner  TEXT,
                                        ReferenceModelID INTEGER,
                                        TestIntervalMonths INTEGER);
                                    """;

    private const string UsersSql = """
                                    CREATE TABLE IF NOT EXISTS Users (
                                        ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                        FirstName  TEXT,
                                        LastName  TEXT,
                                        Username  TEXT NOT NULL,
                                        Password  TEXT NOT NULL,
                                        PasswordResetFlag INTEGER NOT NULL,
                                        AccessLevel INTEGER NOT NULL,
                                        Title  TEXT,
                                        Role  TEXT,
                                        Photopath  TEXT,
                                        AddressLine1 TEXT,
                                        AddressLine2  TEXT,
                                        City TEXT,
                                        State DATETIME,
                                        ZIP TEXT ,
                                        OfficeNumber TEXT,
                                        Email  TEXT,
                                        Phone  TEXT,
                                        LastLoggedIn DATETIME);
                                    """;

    private const string IndexesSql = """
                                      CREATE INDEX IF NOT EXISTS IX_Units_Site ON Units(SiteID);
                                      CREATE INDEX IF NOT EXISTS IX_Units_Reference ON Units(ReferenceModelID);
                                      """;

    /// <summary>
    /// Indexes for lookups that had none: a unit's dose reports and the calendar's day and month queries. They are
    /// created after every manager has made its tables. (Follow-ups, test session instruments and client sites are
    /// already found through the leading column of their table's own key.)
    /// </summary>
    private const string HotPathIndexesSql = """
                                             CREATE INDEX IF NOT EXISTS IX_UnitReports_Unit ON UnitReports(UnitID);
                                             CREATE INDEX IF NOT EXISTS IX_CalendarTasks_Start ON CalendarTasks(StartAt);
                                             """;

    /// <summary>
    /// The schema this build creates, stored in <c>PRAGMA user_version</c>. A database stamped with it takes the
    /// fast path at start-up. Any schema change (a table, column, index or trigger, including the sync schema)
    /// raises it and <see cref="SchemaHash"/>. It starts above <see cref="SyncStore.SchemaVersion"/>, which earlier
    /// builds stored in the same place.
    /// </summary>
    public const int Version = 2;

    /// <summary>
    /// SHA-256 of what <see cref="EnsureCreated"/> (default arguments) creates in a new database: every row of
    /// <c>sqlite_master</c> except SQLite's own, as <c>type|name|tbl_name|sql</c> with whitespace collapsed. The
    /// test-suite tables are not included: <see cref="SuiteSeeder.Run"/> creates them at every call that asks for them.
    /// </summary>
    internal const string SchemaHash = "81c5d8f647cbaf371667f3ef611706ee208d1ce5ad4ca2e842a720cc4ceb7ee4";

    /// <summary>True when the latest <see cref="EnsureCreated"/> found the database at <see cref="Version"/>.</summary>
    internal static bool LastRunWasFastPath { get; private set; }

    /// <summary>
    /// Creates missing tables, applies upgrades and seeds the default administrator. A database already stamped
    /// with <see cref="Version"/> skips the schema steps and runs only the steps that depend on its rows: the
    /// default administrator, linking units to reference models and the suite seed. With
    /// <paramref name="includeSuites"/> it also creates the test-suite tables and columns and runs
    /// <see cref="SuiteSeeder.Run"/> as the last step. It defaults to <c>false</c> until Step 5 of the
    /// test-suites work, so existing callers (start-up, restore, <c>createTables</c>) create no suite table and
    /// no <c>SuiteSeedCompleted</c> marker.
    /// </summary>
    public static void EnsureCreated(bool includeSuites = false)
    {
        long stored;
        using (var connection = Db.Open())
        {
            stored = Db.ScalarLong(connection, "PRAGMA user_version");
            LastRunWasFastPath = stored == Version;
            // An empty Users table is seeded again at every start, so an installation is never locked out.
            if (LastRunWasFastPath) SeedDefaultAdministrator(connection);
        }

        if (LastRunWasFastPath)
        {
            LinkUnitsToReferenceModels();
            if (includeSuites) SuiteSeeder.Run();
            return;
        }

        using (var connection = Db.Open())
        {
            EnableWriteAheadLog(connection);
            Db.Execute(connection, SitesSql);
            Db.Execute(connection, UnitsSql);
            Db.Execute(connection, UsersSql);

            // Added after the first release: the reference model (Resources page) a unit is an instance of.
            if (!Db.HasColumn(connection, "Units", "ReferenceModelID"))
                Db.Execute(connection, "ALTER TABLE Units ADD COLUMN ReferenceModelID INTEGER");
            Db.Execute(connection, IndexesSql);

            SeedDefaultAdministrator(connection);
        }

        // Databases from earlier builds stored passwords as entered: hash them (a no-op once done).
        new UserManager().UpgradeStoredPasswords();

        AuditTrail.CreateTables();
        TestIssues.CreateTables();
        SiteContacts.CreateTables();
        QualityControl.CreateTables();
        DoseReports.CreateTables();
        new ShieldingManager().CreateTables();
        new ReferenceDataManager().CreateTables();
        new ClientAccess().CreateTables();
        new UnitReportManager().CreateTables();
        TestManager.CreateTables();
        TestSchedule.CreateTables();
        InstrumentManager.CreateTables();
        PracticeBrandManager.CreateTables();
        Models.Imaging.ImageSeriesManager.CreateTables();
        Models.Imaging.WindowPresetManager.CreateTables();

        // The calendar tables exist before the sync schema: the Uid column and trigger need them (design §4.4).
        CalendarTaskRepository.EnsureTables();

        // Last step of the schema: the Uid of every record table, then the data fixes that depend on it.
        SyncStore.EnsureSchema();

        using (var connection = Db.Open())
        {
            Db.Execute(connection, HotPathIndexesSql);
            // A database from a newer build keeps its number (this build may lack what that one added).
            if (stored > Version)
                LogService.Warn($"The database's schema version ({stored.ToString(System.Globalization.CultureInfo.InvariantCulture)}) is newer than this build's ({Version.ToString(System.Globalization.CultureInfo.InvariantCulture)}); it was checked in full and left at its own number.");
            else
                Db.Execute(connection, $"PRAGMA user_version = {Version.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        }

        LinkUnitsToReferenceModels();

        if (includeSuites) SuiteSeeder.Run();
    }

    private static bool? _suiteSeedPending;

    /// <summary>
    /// True when this database has test sessions to protect and the suite seed hasn't completed: the file
    /// exists, <c>TestSessions</c> has a row, and there is no <c>SuiteSeedCompleted</c> marker (or no
    /// <c>AppSettings</c> table at all). Read-only: it creates nothing. The first answer is cached for the
    /// run, and stays the single source of "seed pending or postponed" until the seed succeeds
    /// (<see cref="SuiteSeeder"/> then clears it). A new or empty database answers false (nothing to protect).
    /// </summary>
    public static bool SuiteSeedPending() => _suiteSeedPending ??= ReadSuiteSeedPending();

    /// <summary>Forgets the cached <see cref="SuiteSeedPending"/> answer, or sets it (the seed just succeeded).</summary>
    internal static void SetSuiteSeedPendingCache(bool? value) => _suiteSeedPending = value;

    private static bool ReadSuiteSeedPending()
    {
        if (!System.IO.File.Exists(GlobalConfig.currentDBPath)) return false;
        using var connection = Db.Open();
        try
        {
            if (Db.ScalarLong(connection, "SELECT COUNT(*) FROM (SELECT 1 FROM TestSessions LIMIT 1)") == 0) return false;
        }
        catch (Exception e) when (IsMissingTable(e))
        {
            return false;
        }

        return AppSettings.Get(connection, AppSettings.SuiteSeedCompleted) is null;
    }

    /// <summary>
    /// Links units that aren't linked yet to the reference model with the same make and model
    /// (units created before the link existed, or before their model was added to Resources). When several
    /// models match, the one with the lowest Uid wins, not the lowest local row ID, so every installation
    /// links the same model (design OLY-19 §4.4).
    /// </summary>
    public static int LinkUnitsToReferenceModels()
    {
        using var connection = Db.Open();
        return Db.Execute(connection, """
                                      UPDATE Units SET ReferenceModelID = (
                                          SELECT r.ID FROM ReferenceUnitModels r
                                          WHERE TRIM(r.Make) = TRIM(Units.Make) COLLATE NOCASE
                                            AND TRIM(r.Model) = TRIM(Units.Model) COLLATE NOCASE
                                          ORDER BY r.Uid LIMIT 1)
                                      WHERE ReferenceModelID IS NULL
                                        AND EXISTS (SELECT 1 FROM ReferenceUnitModels r
                                                    WHERE TRIM(r.Make) = TRIM(Units.Make) COLLATE NOCASE
                                                      AND TRIM(r.Model) = TRIM(Units.Model) COLLATE NOCASE)
                                      """);
    }

    /// <summary>
    /// A new database needs the default administrator so someone can sign in. Its password is stored
    /// hashed, and the flag makes whoever signs in first choose a new one. It is seeded only into an empty
    /// <c>Users</c> table of a database that has not joined a sync server: an account renamed or removed on
    /// purpose is not recreated at every start, and a joining installation gets its accounts from the server
    /// (design OLY-19 §4.5). (Checked first so the slow hash is only computed when the account is created.)
    /// </summary>
    private static void SeedDefaultAdministrator(SqliteConnection connection)
    {
        if (Db.ScalarLong(connection, "SELECT COUNT(*) FROM Users") > 0 || SyncStore.IsJoined(connection))
            return;

        // The row's Uid is the same on every installation (SyncStore gives it to the row named Admin); when the
        // column exists already, name it here so the row never exists without it.
        var hasUid = Db.HasColumn(connection, "Users", SyncSchema.UidColumn);
        var uid = hasUid ? SyncStore.Seeded("Users", EquipmentManager.DefaultAdminUsername) : null;
        using var command = Db.Command(connection, $"""
                                                    INSERT INTO Users (FirstName, LastName, Username, Password, PasswordResetFlag, AccessLevel{(hasUid ? ", Uid" : "")})
                                                    VALUES ('System', 'Administrator Account', $u, $p, 1, 0{(hasUid ? ", $uid" : "")})
                                                    """,
            ("$u", EquipmentManager.DefaultAdminUsername),
            ("$p", PasswordHasher.Hash(EquipmentManager.DefaultAdminPassword)));
        if (uid is not null) command.Parameters.AddWithValue("$uid", uid);
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// Write-ahead logging lets a backup or report read the database while the app writes to it, and
    /// survives a crash better than the default journal. It is a persistent setting, so this runs once.
    /// </summary>
    private static void EnableWriteAheadLog(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode = WAL";
        var mode = Convert.ToString(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
        if (!string.Equals(mode, "wal", StringComparison.OrdinalIgnoreCase))
            LogService.Warn($"Could not switch the database to write-ahead logging (mode is '{mode}').");
    }

    /// <summary>
    /// A quick structural check, run after the first frame at start-up (<see cref="StartupTasks.RunDeferred"/>).
    /// Returns null when the database is sound, otherwise SQLite's first finding (also logged), so the damage is
    /// found before a backup is needed; the app still opens so the user can restore from a backup.
    /// </summary>
    public static string? CheckIntegrity()
    {
        string first;
        try
        {
            using var connection = Db.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA quick_check";
            using var reader = command.ExecuteReader();
            first = reader.Read() ? reader.GetString(0) : "no result";
        }
        catch (SqliteException e)
        {
            first = e.Message;
        }

        if (string.Equals(first, "ok", StringComparison.OrdinalIgnoreCase)) return null;
        LogService.Error($"Database integrity check failed at start-up: {first}. Restore from a backup if the data looks wrong.");
        return first;
    }

    /// <summary>True when the error is SQLite's "no such table" (an older database being cleaned up).</summary>
    public static bool IsMissingTable(Exception e) =>
        e is SqliteException && e.Message.Contains("no such table", StringComparison.OrdinalIgnoreCase);
}
