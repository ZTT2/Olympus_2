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
                                        TestIntervalMonths INTEGER,
                                        ManufactureDate DATETIME,
                                        ServiceStatus TEXT,
                                        InstallDate DATETIME,
                                        AcceptanceTestDate DATETIME,
                                        SoftwareVersion TEXT,
                                        Location TEXT,
                                        ServiceContact TEXT,
                                        ServiceContract TEXT,
                                        RetiredDate DATETIME,
                                        RetiredReason TEXT,
                                        ReplacedByUnitID INTEGER);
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
    /// Creates missing tables, applies upgrades and seeds the default administrator. With
    /// <paramref name="includeSuites"/> it also creates the test-suite tables and columns and runs
    /// <see cref="SuiteSeeder.Run"/> as the last step. Start-up passes <c>false</c> only when the backup before the
    /// test-suite upgrade failed (<see cref="SuiteSeeder.PrepareStartup"/>): no suite table, column or
    /// <c>SuiteSeedCompleted</c> marker is created then, and the next start tries again.
    /// </summary>
    /// <param name="administratorPasswordHash">For a new database: the password its administrator already chose (<c>Practices</c>, Q86).</param>
    public static void EnsureCreated(bool includeSuites = true, string? administratorPasswordHash = null)
    {
        using (var connection = Db.Open())
        {
            EnableWriteAheadLog(connection);
            Db.Execute(connection, SitesSql);
            Db.Execute(connection, UnitsSql);
            Db.Execute(connection, UsersSql);

            // Added after the first release: the reference model (Resources page) a unit is an instance of, then, with the
            // X-ray room suite, the date the unit was made, read by formulas as {unit.manufactureDate}; then (2026-12) the
            // unit's service status, install and acceptance dates, software version, location and service contact; then (2.59) the
            // retired date and reason and the unit that replaced a retired one (Retire Unit).
            Db.EnsureColumns(connection, "Units", ("ReferenceModelID", "INTEGER"), ("ManufactureDate", "DATETIME"),
                ("ServiceStatus", "TEXT"), ("InstallDate", "DATETIME"), ("AcceptanceTestDate", "DATETIME"), ("SoftwareVersion", "TEXT"),
                ("Location", "TEXT"), ("ServiceContact", "TEXT"), ("ServiceContract", "TEXT"),
                ("RetiredDate", "DATETIME"), ("RetiredReason", "TEXT"), ("ReplacedByUnitID", "INTEGER"));
            // EQM.13: the warranty and service contract end dates (staff only in sync).
            Db.EnsureColumns(connection, "Units", ("WarrantyEndDate", "DATETIME"), ("ServiceContractEndDate", "DATETIME"));
            // Q11: what the unit has or lacks (staff only in sync).
            Db.EnsureColumns(connection, "Units", ("Features", "TEXT"));
            // Q13: the detector and X-ray tube serial numbers (client-visible like the unit's own serial number).
            Db.EnsureColumns(connection, "Units", ("DetectorSerial", "TEXT"), ("TubeSerial", "TEXT"));
            // Q72: a duplicate merged into another unit.
            Db.EnsureColumns(connection, "Units", ("MergedIntoID", "INTEGER"), ("MergedDate", "TEXT"), ("MergedBy", "TEXT"), ("MergedValues", "TEXT"));
            Db.Execute(connection, IndexesSql);

            // 2.61: a site's coordinates for the Site Map (degrees, WGS 84; synced like the other Sites columns).
            Db.EnsureColumns(connection, "Sites", ("Latitude", "REAL"), ("Longitude", "REAL"));
            // Q72, Q75, Q31: a merged site, an archived site (an archived client) and the health system a site belongs to.
            Db.EnsureColumns(connection, "Sites", ("MergedIntoID", "INTEGER"), ("MergedDate", "TEXT"), ("MergedBy", "TEXT"), ("MergedValues", "TEXT"),
                ("ArchivedDate", "TEXT"), ("ArchivedBy", "TEXT"), ("ArchivedReason", "TEXT"), ("HealthSystemID", "INTEGER"));

            // A client account marked as a site technologist enters Daily QC for its sites (D305; administrators set it).
            Db.EnsureColumns(connection, "Users", ("CanEnterDailyQc", "INTEGER NOT NULL DEFAULT 0"));
            // A trainee's supervisor, the physicist who reviews and signs its tests (D306; administrators set it).
            Db.EnsureColumns(connection, "Users", ("SupervisorID", "INTEGER"));
            // ADM.03, ADM.10: a suspended account and the last day an account may sign in (administrators set both).
            Db.EnsureColumns(connection, "Users", ("SuspendedDate", "TEXT"), ("ActiveUntil", "TEXT"));
            // D326: a senior reviewer, who alone reviews tests under the reviewer rule Senior reviewers (administrators set it).
            Db.EnsureColumns(connection, "Users", ("SeniorReviewer", "INTEGER NOT NULL DEFAULT 0"));
            // ADM.16: a physicist account's permissions changed from its access level (administrators set it; see Permissions).
            Db.EnsureColumns(connection, "Users", ("PermissionOverrides", "TEXT"));
            // Q77: the modalities a client account is limited to (a JSON list; "All" or null for every modality; administrators set it).
            Db.EnsureColumns(connection, "Users", ("ClientModalities", "TEXT"));
            // B3.10: the language of the account's client pages (en, es; null: English); the account sets its own.
            Db.EnsureColumns(connection, "Users", ("Language", "TEXT"));

            SeedDefaultAdministrator(connection, administratorPasswordHash);
        }

        // Databases from earlier builds stored passwords as entered: hash them (a no-op once done).
        UserManager.UpgradeStoredPasswords();

        AuditTrail.CreateTables();
        using (var historyConnection = Db.Open()) SignInHistory.CreateTables(historyConnection);   // ADM.09, local only
        HealthSystems.CreateTables();   // the site groups (Q31)
        SiteGroupImages.CreateTables();   // their pictures (D378)
        TestIssues.CreateTables();
        SiteContacts.CreateTables();
        SiteDocumentManager.CreateTables();
        Models.FloorMaps.FloorMapManager.CreateTables();
        QualityControl.CreateTables();
        Olympus_2.Models.Qc.QcUnitStatus.CreateTables();
        Olympus_2.Models.Qc.QcChecklistLibrary.CreateTables();
        DoseReports.CreateTables();
        DoseNotificationLevels.CreateTables();
        DoseMonitoringStudies.CreateTables();
        MammoExams.CreateTables();   // B5.17
        Olympus_2.Models.MrProtocolLibrary.CreateTables();   // B5.19
        DoseDrlSets.CreateTables();   // B5.15
        CenteringAudit.CreateTables();   // B5.21
        Olympus_2.Models.Testing.ContractSpecs.CreateTables();   // B5.27
        DoseReportNotifications.CreateTables();
        DoseExamPresets.CreateTables();
        DisplayFactors.CreateTables();   // the units' KAP and Ka,r display factors (B3.07)
        DoseExplainers.CreateTables();   // patient dose pages (B3.09)
        ShieldingManager.CreateTables();
        ReferenceDataManager.CreateTables();
        ReferenceComponents.CreateTables();
        ClientAccess.CreateTables();
        UnitReportManager.CreateTables();
        TestManager.CreateTables();
        TestReviews.CreateTables();
        ReportDeliveries.CreateTables();
        ClientRequests.CreateTables();
        FetalDoseRequests.CreateTables();   // B3.08
        UnitDownMarks.CreateTables();   // a site marks a unit down or back (Q76)
        VisitRatings.CreateTables();   // a contact rates a visit (Q48)
        Models.Messages.Conversations.CreateTables();
        ServiceCalls.CreateTables();
        UnitDowntime.CreateTables();   // days out of service (B3.06)
        RecordAttachments.CreateTables();
        EngineerAnswers.CreateTables();   // what service engineers answered through an expiring link (Q91)
        Models.Testing.PastResults.PastResultImports.CreateTables();   // past results from before Olympus (Q37, Q38)
        TimeEntries.CreateTables();
        Models.Compliance.Credentials.CreateTables();   // QoL D4: compliance and people
        Models.Compliance.LeadApron.CreateTables();
        Models.Compliance.SafetyNotices.CreateTables();
        Models.Compliance.BadgeResults.CreateTables();
        Models.Compliance.BadgeReaders.CreateTables();
        Models.Compliance.TrainingLog.CreateTables();
        Models.Compliance.StateFormMaps.CreateTables();
        Models.Compliance.StandardRevisions.CreateTables();
        Models.Compliance.Regulations.CreateTables();   // the Regulations tab of Resources (D381)
        Models.Compliance.RegulatoryRequirements.CreateTables();   // its table of requirements (D382)
        Models.Compliance.RegulatorInspections.CreateTables();
        Models.Compliance.TeamSkills.CreateTables();
        Models.Compliance.Logbook.CreateTables();
        Models.RadiationSafety.RadiationIncidents.CreateTables();   // B3 G4: radiation and MR safety
        Models.RadiationSafety.NmSurveys.CreateTables();
        Models.RadiationSafety.DecayInStorage.CreateTables();
        Models.RadiationSafety.MrImplantChecks.CreateTables();
        Models.RadiationSafety.TechniqueCharts.CreateTables();
        Models.RadiationSafety.ScatterMaps.CreateTables();
        Models.Testing.OpenTestTimes.CreateTables();   // Q19, local only
        ClinicalProtocols.CreateTables();
        ProtocolReviews.CreateTables();
        VisitTravel.CreateTables();
        Models.Money.MoneySchema.CreateTables();   // agreements, quotes, invoices, visit expenses (QoL D3)
        SiteAccess.CreateTables();   // a site's access and rules card (SWS.02)
        SiteKeys.CreateTables();   // the keys and badges the practice holds for a site (B3.01)
        OnCallRota.CreateTables();   // the weekly on-call physician (B3.03)
        Models.LoneWorkerCheckIns.CreateTables();   // lone-worker check-ins (B3.02)
        SiteTestRules.CreateTables();   // a site's own test intervals and required tests (SWS.07)
        Models.Cbt.CbtLibrary.CreateTables();
        TestSchedule.CreateTables();
        InstrumentManager.CreateTables();
        StandardFindings.CreateTables();
        PracticeBrandManager.CreateTables();
        Models.Imaging.ImageSeriesManager.CreateTables();
        Models.Imaging.WindowPresetManager.CreateTables();
        Models.Simulation.SimulationSchema.CreateTables();
        Models.SimMed.SimMedSchema.CreateTables();
        Models.Simulation.ScanScoreHistory.CreateTables();
        Models.Training.TrainingSchema.CreateTables();
        AccountPreferences.CreateTables();   // roaming appearance and work defaults (SET.17, SET.09)
        Models.Planning.TimeOffStore.CreateTables();   // time off and its notes (Q14)
        Models.Planning.PublicHolidays.CreateTables();   // (Q14)
        Models.Planning.WorkCoverStore.CreateTables();   // cover for a colleague (Q16)
        Reminders.CreateTables();   // Remind me (Q8)
        PracticeNotices.CreateTables();   // the practice notice bar (Q83)
        ScheduledSends.CreateTables();   // Send later (Q34)
        ProblemReports.CreateTables();   // Report a Problem (Q23)
        VisitReminders.CreateTables();   // visit reminders with a prep list (Q65)
        Watches.CreateTables();   // Watch a unit or site (Q22)

        // The calendar tables exist before the sync schema: the Uid column and trigger need them (design §4.4).
        CalendarTaskRepository.EnsureTables();

        // Last step of the schema: the Uid of every record table, then the data fixes that depend on it.
        SyncStore.EnsureSchema();
        RecordMerges.SettleAll();   // a save made from a page that was open during a merge may still name the duplicate (Q72)

        using (var connection = Db.Open())
            Db.Execute(connection, HotPathIndexesSql);

        LinkUnitsToReferenceModels();

        if (includeSuites) SuiteSeeder.Run();

        // The built-in components (D282) and reference models (D118) need the AppSettings table the suite step
        // creates; components go first, so the models' link fields resolve. Legacy units whose make and model are
        // among the models are linked straight away.
        ReferenceComponentSeeder.Run();
        if (ReferenceModelSeeder.Run() > 0) LinkUnitsToReferenceModels();

        // The starter standard findings, once, into an empty table (needs AppSettings for its marker, like the seeders above).
        StandardFindings.Seed();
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
        // A data fix every installation computes for itself (the lowest Uid wins), so it queues nothing to sync (§4.4).
        using var connection = Db.Open();
        return SyncStore.Untracked(connection, t => Db.Execute(t, """
                                      UPDATE Units SET ReferenceModelID = (
                                          SELECT r.ID FROM ReferenceUnitModels r
                                          WHERE TRIM(r.Make) = TRIM(Units.Make) COLLATE NOCASE
                                            AND TRIM(r.Model) = TRIM(Units.Model) COLLATE NOCASE
                                          ORDER BY r.Uid LIMIT 1)
                                      WHERE ReferenceModelID IS NULL
                                        AND EXISTS (SELECT 1 FROM ReferenceUnitModels r
                                                    WHERE TRIM(r.Make) = TRIM(Units.Make) COLLATE NOCASE
                                                      AND TRIM(r.Model) = TRIM(Units.Model) COLLATE NOCASE)
                                      """));
    }

    /// <summary>
    /// A new database needs the default administrator so someone can sign in. Its password is stored
    /// hashed, and the flag makes whoever signs in first choose a new one. It is seeded only into an empty
    /// <c>Users</c> table of a database that has not joined a sync server: an account renamed or removed on
    /// purpose is not recreated at every start, and a joining installation gets its accounts from the server
    /// (design OLY-19 §4.5). (Checked first so the slow hash is only computed when the account is created.)
    /// </summary>
    /// <param name="passwordHash">The password its administrator already chose (a practice added to this computer, Q86), or null for the shipped one.</param>
    private static void SeedDefaultAdministrator(SqliteConnection connection, string? passwordHash)
    {
        if (Db.ScalarLong(connection, "SELECT COUNT(*) FROM Users") > 0 || SyncStore.IsJoined(connection))
            return;

        // The row's Uid is the same on every installation (SyncStore gives it to the row named Admin); when the
        // column exists already, name it here so the row never exists without it.
        var hasUid = Db.HasColumn(connection, "Users", SyncSchema.UidColumn);
        var uid = hasUid ? SyncStore.Seeded("Users", EquipmentManager.DefaultAdminUsername) : null;
        using var command = Db.Command(connection, $"""
                                                    INSERT INTO Users (FirstName, LastName, Username, Password, PasswordResetFlag, AccessLevel{(hasUid ? ", Uid" : "")})
                                                    VALUES ('System', 'Administrator Account', $u, $p, $reset, 0{(hasUid ? ", $uid" : "")})
                                                    """,
            ("$u", EquipmentManager.DefaultAdminUsername),
            ("$p", passwordHash ?? PasswordHasher.Hash(EquipmentManager.DefaultAdminPassword)), ("$reset", passwordHash is null ? 1 : 0));
        if (uid is not null) command.Parameters.AddWithValue("$uid", uid);
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// Write-ahead logging lets a backup or report read the database while the app writes to it, and
    /// survives a crash better than the default journal. It is a persistent setting, so this runs once.
    /// </summary>
    private static void EnableWriteAheadLog(SqliteConnection connection)
    {
        // On the connection, never in a transaction: journal_mode cannot change inside one.
        var mode = Db.Scalar<string>(connection, "PRAGMA journal_mode = WAL");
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
            first = Db.QueryFirst("PRAGMA quick_check", r => r.GetString(0)) ?? "no result";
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
