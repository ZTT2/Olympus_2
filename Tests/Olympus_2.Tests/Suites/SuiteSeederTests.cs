using Avalonia.Headless.XUnit;
using System.Text.Json;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.Suites.SuiteTestHelpers;

namespace Olympus_2.Tests.Suites;

/// <summary>Migration, seed, back-fill, backup gate and the postponed / failed states (spec §2.3).</summary>
public class SuiteSeederTests
{
    private static readonly DateTime Now = new(2026, 11, 8, 10, 0, 0);

    // ------------------------------------------------------------------ migration

    [Fact]
    public void A_fresh_database_gets_the_tables_the_columns_and_the_seed()
    {
        using var db = TestDatabase.Create(includeSuites: true, fromEmpty: true);
        foreach (var table in new[] { "TestSuites", "TestSuiteVersions", "Releases", "ReleaseItems", "UserReleasePins", "AppSettings" })
            Assert.True(HasTable(db, table), table);
        foreach (var column in new[] { "SuiteVersionID", "ReleaseID", "OverrideMake", "OverrideModel", "AssignmentSource", "ReportTemplate" })
            Assert.True(HasColumn(db, "TestSessions", column), column);

        Assert.NotNull(AppSettings.Get(AppSettings.SuiteSeedCompleted));
        Assert.Null(AppSettings.Get(AppSettings.SuiteSeedLastError));
        Assert.Equal(SeedOutcome.Seeded, SuiteSeeder.LastResult!.Outcome);
        Assert.False(SuiteSeeder.State.Pending);
        Assert.Empty(SuiteSeeder.Fallbacks);
    }

    [Fact]
    public void An_old_database_is_upgraded_and_its_sessions_are_linked()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        var id = AddSession("CT");
        Assert.False(HasColumn(db, "TestSessions", "SuiteVersionID"));

        DatabaseSchema.EnsureCreated(includeSuites: true);

        Assert.True(HasColumn(db, "TestSessions", "SuiteVersionID"));
        Assert.Equal(1, Scalar(db, $"SELECT COUNT(*) FROM TestSessions WHERE ID = {id} AND SuiteVersionID IS NOT NULL"));
        Assert.Equal(14, new SuiteManager().GetSuites().Count);
    }

    [Fact]
    public void Parameterless_EnsureCreated_on_an_old_database_creates_no_suite_table_and_no_marker()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        AddSession("CT");

        DatabaseSchema.EnsureCreated();                                    // what start-up, restore and createTables call today
        EquipmentManager.createTables();

        foreach (var table in new[] { "TestSuites", "TestSuiteVersions", "Releases", "ReleaseItems", "UserReleasePins", "AppSettings" })
            Assert.False(HasTable(db, table), table);
        Assert.False(HasColumn(db, "TestSessions", "SuiteVersionID"));
        Assert.Null(AppSettings.Get(AppSettings.SuiteSeedCompleted));
    }

    [Fact]
    public void Running_the_suite_steps_again_changes_nothing()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var marker = AppSettings.Get(AppSettings.SuiteSeedCompleted);
        var audit = Scalar(db, "SELECT COUNT(*) FROM AuditLog");

        DatabaseSchema.EnsureCreated(includeSuites: true);

        Assert.Equal(SeedOutcome.AlreadySeeded, SuiteSeeder.LastResult!.Outcome);
        Assert.Equal(marker, AppSettings.Get(AppSettings.SuiteSeedCompleted));
        Assert.Equal(14, Scalar(db, "SELECT COUNT(*) FROM TestSuites"));
        Assert.Equal(14, Scalar(db, "SELECT COUNT(*) FROM TestSuiteVersions"));
        Assert.Equal(1, Scalar(db, "SELECT COUNT(*) FROM Releases"));
        Assert.Equal(audit, Scalar(db, "SELECT COUNT(*) FROM AuditLog"));
    }

    [Fact]
    public void The_suite_schema_step_can_run_again_over_an_existing_set_without_changing_it()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        DatabaseSchema.EnsureCreated(includeSuites: true);
        var objects = Scalar(db, "SELECT COUNT(*) FROM sqlite_master");
        var columns = Scalar(db, "SELECT COUNT(*) FROM pragma_table_info('TestSessions')");

        // The tables are additive: running the schema step again over an existing set is harmless.
        using (var c = db.Open()) SuiteSeeder.CreateSuiteSchema(c);
        Assert.Equal(14, Scalar(db, "SELECT COUNT(*) FROM TestSuites"));
        Assert.Equal(objects, Scalar(db, "SELECT COUNT(*) FROM sqlite_master"));
        Assert.Equal(columns, Scalar(db, "SELECT COUNT(*) FROM pragma_table_info('TestSessions')"));
    }

    // ------------------------------------------------------------------ what is seeded

    [Fact]
    public void All_fourteen_files_become_published_version_one_with_their_source()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var manager = new SuiteManager();
        var tests = 0;

        foreach (var modality in Modalities.All)
        {
            var suite = manager.GetSuiteByModality(modality)!;
            var protocol = TestProtocolService.For(modality)!;
            var version = Assert.Single(manager.GetVersions(suite.Id));
            Assert.Equal(protocol.Name, suite.Name);
            Assert.Equal(1, version.VersionNumber);
            Assert.Equal(SuiteStates.Published, version.State);
            Assert.Equal(SuiteSeeder.SystemUser, version.PublishedBy);
            Assert.Equal($"Imported from {TestProtocolService.FileNames[modality]} (protocol version {protocol.Version})", version.Source);
            Assert.Equal(version.Source, version.ChangeNote);
            Assert.Equal(SuiteDefinition.CurrentSchemaVersion, version.SchemaVersion);
            Assert.Equal(SuiteDefinition.Hash(version.Definition), version.ContentHash);
            var definition = version.ParseDefinition();
            Assert.Equal(protocol.Tests.Select(t => t.Id), definition.Tests.Select(t => t.Id));
            tests += definition.Tests.Count;
        }

        Assert.Equal(Modalities.All.Sum(m => TestProtocolService.For(m)!.Tests.Count), tests);
        Assert.Equal(14, manager.GetSuites().Count);
    }

    [Fact]
    public void The_imported_protocols_release_holds_all_fourteen_and_is_the_practice_default()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var releases = new ReleaseManager();
        var release = Assert.Single(releases.GetReleases());
        Assert.Equal(SuiteSeeder.ImportedReleaseName, release.Name);
        Assert.Equal(SuiteStates.Published, release.State);
        Assert.Equal(Release.StandardTemplate, release.ReportTemplate);
        Assert.Equal(release.Id, releases.DefaultRelease()!.Id);

        var items = releases.GetItems(release.Id);
        Assert.Equal(Modalities.All.OrderBy(m => m, StringComparer.Ordinal), items.Select(i => i.Modality).OrderBy(m => m, StringComparer.Ordinal));
        var manager = new SuiteManager();
        foreach (var item in items)
        {
            var version = manager.GetVersion(item.SuiteVersionId)!;
            Assert.Equal(1, version.VersionNumber);
            Assert.Equal(item.Modality, manager.GetSuites().Single(s => s.Id == version.SuiteId).Modality);
        }
    }

    [Fact]
    public void The_seed_is_audited_under_the_system_user()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var entries = AuditTrail.Recent(1000);
        Assert.Equal(14, entries.Count(e => e.Entity == "TestSuiteVersion" && e.Action == "Published" && e.UserName == SuiteSeeder.SystemUser));
        Assert.Contains(entries, e => e.Entity == "Release" && e.UserName == SuiteSeeder.SystemUser);
        Assert.Contains(entries, e => e.Entity == "PracticeDefaultRelease" && e.UserName == SuiteSeeder.SystemUser);
    }

    [Fact]
    public void The_effective_protocol_is_imported_so_an_edited_data_folder_file_wins()
    {
        using var folderScope = ProtocolFolder(out _);
        var edited = TestProtocolService.Default(Modalities.CT)!;
        edited.Name = "Edited CT survey";
        edited.Version = 4;
        edited.Tests[0].Limits = new TestLimits { Min = -4, Max = 4 };
        Directory.CreateDirectory(TestProtocolService.Folder);
        File.WriteAllText(TestProtocolService.PathFor(Modalities.CT), JsonSerializer.Serialize(edited, TestProtocolService.Json));
        TestProtocolService.Reload();

        using var db = TestDatabase.Create(includeSuites: true);
        var manager = new SuiteManager();
        var suite = manager.GetSuiteByModality(Modalities.CT)!;
        var version = manager.GetVersions(suite.Id).Single();
        Assert.Equal("Edited CT survey", suite.Name);
        Assert.Equal("Imported from ct.json (protocol version 4)", version.Source);
        Assert.Equal("4", version.ParseDefinition().Tests[0].Limits!.Max);
        Assert.Empty(SuiteSeeder.Fallbacks);
    }

    [Fact]
    public void A_file_that_cannot_be_mapped_falls_back_to_the_built_in_protocol_and_says_why()
    {
        using var folderScope = ProtocolFolder(out _);
        var broken = TestProtocolService.Default(Modalities.CT)!;
        broken.Tests[0].Id = "Bad_Id";                                      // the loader accepts it, suites don't
        Directory.CreateDirectory(TestProtocolService.Folder);
        File.WriteAllText(TestProtocolService.PathFor(Modalities.CT), JsonSerializer.Serialize(broken, TestProtocolService.Json));
        TestProtocolService.Reload();

        using var db = TestDatabase.Create(includeSuites: true);
        var manager = new SuiteManager();
        var version = manager.GetVersions(manager.GetSuiteByModality(Modalities.CT)!.Id).Single();
        Assert.StartsWith("Built-in default; ct.json could not be imported: test id 'Bad_Id'", version.Source);
        Assert.DoesNotContain(version.ParseDefinition().Tests, t => t.Id == "Bad_Id");
        Assert.Equal(new[] { Modalities.CT }, SuiteSeeder.Fallbacks);
        Assert.Equal(14, manager.GetSuites().Count);                      // a modality is never left without a suite
    }

    [Fact]
    public void A_file_the_loader_could_not_read_is_also_a_fallback()
    {
        using var folderScope = ProtocolFolder(out _);
        Directory.CreateDirectory(TestProtocolService.Folder);
        File.WriteAllText(TestProtocolService.PathFor(Modalities.MRI), "{ not json");
        TestProtocolService.Reload();

        using var db = TestDatabase.Create(includeSuites: true);
        var manager = new SuiteManager();
        var version = manager.GetVersions(manager.GetSuiteByModality(Modalities.MRI)!.Id).Single();
        Assert.StartsWith("Built-in default; mri.json could not be imported:", version.Source);
        Assert.Equal(new[] { Modalities.MRI }, SuiteSeeder.Fallbacks);
    }

    // ------------------------------------------------------------------ back-fill

    [Fact]
    public void Back_fill_links_known_unit_types_and_leaves_unknown_ones_unlinked()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        var ct = AddSession("CT");
        var legacySpelling = AddSession("Mammography");                      // legacy spelling of Mammography (Room)
        var unknown = AddSession("Hovercraft");
        var empty = AddSession("");

        DatabaseSchema.EnsureCreated(includeSuites: true);

        var manager = new SuiteManager();
        long VersionOf(int id) => Scalar(db, $"SELECT COALESCE(SuiteVersionID, 0) FROM TestSessions WHERE ID = {id}");
        string Source(int id) => Text(db, $"SELECT AssignmentSource FROM TestSessions WHERE ID = {id}")!;
        long V1(string modality) => manager.GetVersions(manager.GetSuiteByModality(modality)!.Id).Single().Id;

        Assert.Equal(V1(Modalities.CT), VersionOf(ct));
        Assert.Equal(V1(Modalities.MammoRoom), VersionOf(legacySpelling));
        Assert.Equal(0, VersionOf(unknown));
        Assert.Equal(0, VersionOf(empty));
        foreach (var id in new[] { ct, legacySpelling, unknown, empty })
            Assert.Equal("legacy", Source(id));
        Assert.Equal(0, Scalar(db, "SELECT COUNT(*) FROM TestSessions WHERE ReleaseID IS NOT NULL OR ReportTemplate IS NOT NULL"));
    }

    [Fact]
    public void Back_fill_leaves_a_session_that_is_already_linked_alone()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        var linked = AddSession("CT");
        var unlinked = AddSession("MRI");
        using (var c = db.Open())
        {
            SuiteSeeder.CreateSuiteSchema(c);
            Db.Execute(c, "UPDATE TestSessions SET SuiteVersionID = 99, AssignmentSource = 'default' WHERE ID = $id", ("$id", linked));
        }

        var result = SuiteSeeder.Run();

        Assert.Equal(SeedOutcome.Seeded, result.Outcome);
        Assert.Equal(99, Scalar(db, $"SELECT SuiteVersionID FROM TestSessions WHERE ID = {linked}"));
        Assert.Equal("default", Text(db, $"SELECT AssignmentSource FROM TestSessions WHERE ID = {linked}"));
        Assert.Equal("legacy", Text(db, $"SELECT AssignmentSource FROM TestSessions WHERE ID = {unlinked}"));
        Assert.Equal(1, Scalar(db, $"SELECT COUNT(*) FROM TestSessions WHERE ID = {unlinked} AND SuiteVersionID IS NOT NULL AND SuiteVersionID <> 99"));
    }

    [Fact]
    public void A_reseed_over_existing_suites_fails_and_leaves_the_linked_sessions_and_suites_as_they_were()
    {
        using var db = TestDatabase.Create(includeSuites: true);                                // seeded: v1 exists
        var already = AddSession("CT");                                      // saved after the seed, not stamped by the old code path
        using (var c = db.Open())
            Db.Execute(c, "UPDATE TestSessions SET SuiteVersionID = 99, AssignmentSource = 'default' WHERE ID = $id", ("$id", already));

        using (var c = db.Open())
            Db.Execute(c, "DELETE FROM AppSettings WHERE Key = 'SuiteSeedCompleted'");
        // With the marker gone the seed would run again; the suites already exist, so it fails and rolls back.
        var result = SuiteSeeder.Run();

        Assert.Equal(SeedOutcome.Failed, result.Outcome);
        Assert.Equal(99, Scalar(db, $"SELECT SuiteVersionID FROM TestSessions WHERE ID = {already}"));
        Assert.Equal(14, Scalar(db, "SELECT COUNT(*) FROM TestSuites"));
    }

    // ------------------------------------------------------------------ SuiteSeedPending

    [Fact]
    public void Seed_pending_is_false_for_a_missing_file_and_creates_nothing()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        var previous = GlobalConfig.dbLocation_test;
        GlobalConfig.dbLocation_test = Path.Combine(TestEnvironment.Root, "does-not-exist-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            SuiteSeeder.ResetState();
            Assert.False(DatabaseSchema.SuiteSeedPending());
            Assert.False(File.Exists(GlobalConfig.dbLocation_test));          // read-only: it didn't create the database
        }
        finally
        {
            GlobalConfig.dbLocation_test = previous;
        }
    }

    [Fact]
    public void Seed_pending_is_false_for_a_new_or_empty_database()
    {
        using var db = TestDatabase.Create(includeSuites: false);            // no test sessions yet: nothing to protect
        SuiteSeeder.ResetState();
        Assert.False(DatabaseSchema.SuiteSeedPending());
    }

    [Fact]
    public void Seed_pending_is_true_with_sessions_and_no_marker_and_false_once_the_marker_is_set()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        AddSession("CT");
        SuiteSeeder.ResetState();
        Assert.True(DatabaseSchema.SuiteSeedPending());                       // no AppSettings table at all
        Assert.False(HasTable(db, "AppSettings"));                           // and asking didn't create it

        SuiteSeeder.ResetState();
        using (var c = db.Open())
        {
            Db.Execute(c, AppSettings.TableSql);                              // table, but no SuiteSeedCompleted row
        }
        Assert.True(DatabaseSchema.SuiteSeedPending());

        SuiteSeeder.ResetState();
        DatabaseSchema.EnsureCreated(includeSuites: true);
        SuiteSeeder.ResetState();
        Assert.False(DatabaseSchema.SuiteSeedPending());
    }

    [Fact]
    public void Seed_pending_is_read_once_per_run_until_the_seed_succeeds()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        AddSession("CT");
        SuiteSeeder.ResetState();
        Assert.True(DatabaseSchema.SuiteSeedPending());

        using (var c = db.Open()) Db.Execute(c, "DELETE FROM TestSessions");   // the cached answer doesn't follow the data
        Assert.True(DatabaseSchema.SuiteSeedPending());

        DatabaseSchema.EnsureCreated(includeSuites: true);                    // a successful seed clears it
        Assert.False(DatabaseSchema.SuiteSeedPending());
        Assert.False(SuiteSeeder.State.Pending);
    }

    // ------------------------------------------------------------------ the backup gate

    [Fact]
    public void Start_up_takes_a_before_upgrade_backup_only_when_a_seed_is_pending_in_the_desktop_lifetime()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        ResetBackups();
        AddSession("CT");
        SuiteSeeder.ResetState();

        Assert.True(SuiteSeeder.PrepareStartup(desktopLifetime: false, Now));    // headless and tests: no backup
        Assert.Empty(UpgradeBackups());
        Assert.True(SuiteSeeder.State.Pending);

        Assert.True(SuiteSeeder.PrepareStartup(desktopLifetime: true, Now));
        var backup = Assert.Single(UpgradeBackups());
        Assert.StartsWith(BackupService.BeforeUpgradePrefix, backup.FileName);
        Assert.Equal("Before upgrade", backup.Kind);
        Assert.False(HasTable(db, "TestSuites"));                              // the backup comes before any schema change
    }

    [Fact]
    public void A_fresh_install_takes_no_backup()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        ResetBackups();
        SuiteSeeder.ResetState();
        Assert.True(SuiteSeeder.PrepareStartup(desktopLifetime: true, Now));
        Assert.Empty(UpgradeBackups());
        Assert.False(SuiteSeeder.State.Pending);
    }

    [Fact]
    public void A_before_upgrade_backup_is_never_pruned()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        ResetBackups();
        var keep = BackupService.Settings.KeepCount;
        BackupService.Settings.KeepCount = 1;
        try
        {
            BackupService.CreateBackup(BackupService.BeforeUpgradePrefix, Now);
            for (var i = 0; i < 3; i++) BackupService.CreateBackup(BackupService.AutomaticPrefix, Now.AddDays(i + 1));
            BackupService.Prune();
            Assert.Single(UpgradeBackups());
            Assert.Single(BackupService.GetBackups(), b => b.IsAutomatic);
        }
        finally { BackupService.Settings.KeepCount = keep; }
    }

    [Fact]
    public void A_failed_backup_postpones_the_upgrade_and_leaves_the_database_as_it_was()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        AddSession("CT");
        SuiteSeeder.ResetState();
        bool includeSuites;
        using (BlockBackups())
            includeSuites = SuiteSeeder.PrepareStartup(desktopLifetime: true, Now);

        Assert.False(includeSuites);
        Assert.True(SuiteSeeder.State.Pending);
        Assert.False(string.IsNullOrWhiteSpace(SuiteSeeder.State.PostponedReason));

        DatabaseSchema.EnsureCreated(includeSuites);                          // what start-up then does
        Assert.False(HasTable(db, "TestSuites"));
        Assert.False(HasTable(db, "AppSettings"));
        Assert.False(HasColumn(db, "TestSessions", "SuiteVersionID"));
        Assert.Empty(new SuiteManager().GetSuites());                          // reads answer "not set up", never throw
        Assert.True(DatabaseSchema.SuiteSeedPending());                        // the next start tries again
    }

    [Fact]
    public void The_next_start_after_a_postponed_one_takes_the_backup_and_seeds()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        AddSession("CT");
        SuiteSeeder.ResetState();
        using (BlockBackups()) Assert.False(SuiteSeeder.PrepareStartup(true, Now));

        SuiteSeeder.ResetState();                                              // a restart
        Assert.True(SuiteSeeder.PrepareStartup(true, Now.AddMinutes(5)));
        Assert.Null(SuiteSeeder.State.PostponedReason);
        DatabaseSchema.EnsureCreated(includeSuites: true);

        Assert.Single(UpgradeBackups());
        Assert.Equal(14, new SuiteManager().GetSuites().Count);
    }

    [Fact]
    public void A_seed_that_keeps_failing_reuses_one_backup_instead_of_piling_up_copies()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        ResetBackups();
        AddSession("CT");
        SuiteSeeder.ResetState();

        BreakReleasesTable(db);
        Assert.True(SuiteSeeder.PrepareStartup(true, Now));
        DatabaseSchema.EnsureCreated(includeSuites: true);                    // the seed fails after the backup
        SuiteSeeder.ResetState();                                              // restart 1
        Assert.True(SuiteSeeder.PrepareStartup(true, Now.AddHours(1)));
        DatabaseSchema.EnsureCreated(includeSuites: true);
        SuiteSeeder.ResetState();                                              // restart 2
        Assert.True(SuiteSeeder.PrepareStartup(true, Now.AddHours(2)));

        Assert.Single(UpgradeBackups());
    }

    [Fact]
    public void A_backup_taken_after_the_upgrade_is_not_taken_for_the_pending_one()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        ResetBackups();
        AddSession("CT");
        DatabaseSchema.EnsureCreated(includeSuites: true);                    // upgraded: the marker is set
        BackupService.CreateBackup(BackupService.BeforeUpgradePrefix, Now);   // a copy that already has the marker

        Assert.Null(SuiteSeeder.FindPendingUpgradeBackup());
    }

    [Fact]
    public void A_copy_of_another_database_in_the_same_Backups_folder_is_never_reused()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        ResetBackups();
        AddSession("CT");
        const string otherDatabase = "Olympus2_Other";
        var other = BackupService.CreateBackup(BackupService.BeforeUpgradePrefix + otherDatabase + " ", Now);
        BreakReleasesTable(db);
        DatabaseSchema.EnsureCreated(includeSuites: true);                    // the live database is part-way through its upgrade
        Assert.Null(SuiteSeeder.FindPendingUpgradeBackup());                  // the other copy is a valid, unmarked copy, but not ours

        SuiteSeeder.ResetState();
        Assert.True(SuiteSeeder.PrepareStartup(true, Now.AddHours(1)));

        var own = Assert.Single(UpgradeBackups(), b => b.Path != other.Path);
        Assert.StartsWith(SuiteSeeder.UpgradePrefix(), own.FileName);
        Assert.Equal(own.Path, SuiteSeeder.FindPendingUpgradeBackup()!.Path);
    }

    [AvaloniaFact]
    public void A_stale_copy_from_an_earlier_upgrade_is_not_reused_after_a_restore()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        ResetBackups();
        AddSession("CT");
        SuiteSeeder.ResetState();
        Assert.True(SuiteSeeder.PrepareStartup(true, Now));                   // copy 1, before the first upgrade
        DatabaseSchema.EnsureCreated(includeSuites: true);                    // the upgrade succeeds
        var stale = Assert.Single(UpgradeBackups());

        BackupService.Restore(stale.Path, Now.AddDays(1));                    // back to a pre-upgrade database
        SuiteSeeder.ResetState();
        Assert.Null(SuiteSeeder.FindPendingUpgradeBackup());                  // no suite tables yet: copy 1 is stale

        Assert.True(SuiteSeeder.PrepareStartup(true, Now.AddDays(1).AddHours(1)));
        Assert.Equal(2, UpgradeBackups().Count);                              // a new copy was taken
    }

    // ------------------------------------------------------------------ seed failure

    /// <summary>Makes the seed fail halfway: an old-shaped Releases table breaks the insert after the suites went in.</summary>
    private static void BreakReleasesTable(TestDatabase db)
    {
        using var c = db.Open();
        Db.Execute(c, "CREATE TABLE Releases (ID INTEGER PRIMARY KEY, Name TEXT)");
    }

    [Fact]
    public void A_seed_failure_rolls_back_stores_the_error_and_keeps_the_marker_unset()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        AddSession("CT");
        BreakReleasesTable(db);

        DatabaseSchema.EnsureCreated(includeSuites: true);                    // never throws

        Assert.Equal(SeedOutcome.Failed, SuiteSeeder.LastResult!.Outcome);
        Assert.True(HasTable(db, "TestSuites"));                              // the schema step stays
        Assert.Equal(0, Scalar(db, "SELECT COUNT(*) FROM TestSuites"));       // the seed transaction rolled back
        Assert.Equal(0, Scalar(db, "SELECT COUNT(*) FROM TestSuiteVersions"));
        Assert.Equal(0, Scalar(db, "SELECT COUNT(*) FROM TestSessions WHERE SuiteVersionID IS NOT NULL OR AssignmentSource IS NOT NULL"));
        Assert.Null(AppSettings.Get(AppSettings.SuiteSeedCompleted));
        Assert.False(string.IsNullOrWhiteSpace(SuiteSeeder.LastError));       // written outside the rolled-back transaction
        Assert.Equal(SuiteSeeder.LastResult.Error, SuiteSeeder.LastError);
    }

    [Fact]
    public void The_next_run_after_a_seed_failure_retries_and_clears_the_error()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        AddSession("CT");
        BreakReleasesTable(db);
        DatabaseSchema.EnsureCreated(includeSuites: true);
        Assert.NotNull(SuiteSeeder.LastError);

        using (var c = db.Open()) Db.Execute(c, "DROP TABLE Releases");       // the cause is fixed
        DatabaseSchema.EnsureCreated(includeSuites: true);                    // the next start

        Assert.Equal(SeedOutcome.Seeded, SuiteSeeder.LastResult!.Outcome);
        Assert.Null(SuiteSeeder.LastError);
        Assert.Equal(14, Scalar(db, "SELECT COUNT(*) FROM TestSuites"));
        Assert.Equal(1, Scalar(db, "SELECT COUNT(*) FROM TestSessions WHERE SuiteVersionID IS NOT NULL"));
    }

    // ------------------------------------------------------------------ Try again

    [Fact]
    public void Try_again_stops_postponed_when_no_backup_exists_and_taking_one_fails()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        AddSession("CT");
        SuiteSeeder.ResetState();
        SeedResult result;
        using (BlockBackups()) result = SuiteSeeder.TryAgain(Now);

        Assert.Equal(SeedOutcome.Postponed, result.Outcome);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
        Assert.Equal(result.Error, SuiteSeeder.State.PostponedReason);
        Assert.False(HasTable(db, "TestSuites"));                              // nothing was changed
    }

    [Fact]
    public void Try_again_takes_the_missing_backup_then_seeds_and_clears_the_pending_state_in_the_same_run()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        ResetBackups();
        AddSession("CT");
        SuiteSeeder.ResetState();
        using (BlockBackups()) Assert.False(SuiteSeeder.PrepareStartup(true, Now));
        Assert.True(DatabaseSchema.SuiteSeedPending());
        Assert.True(SuiteSeeder.State.Pending);

        var result = SuiteSeeder.TryAgain(Now.AddMinutes(1));

        Assert.Equal(SeedOutcome.Seeded, result.Outcome);
        Assert.Single(UpgradeBackups());
        Assert.False(DatabaseSchema.SuiteSeedPending());                      // R4 (ii): the cached answer was cleared
        Assert.False(SuiteSeeder.State.Pending);
        Assert.Null(SuiteSeeder.State.PostponedReason);
    }

    [Fact]
    public void Try_again_after_a_restart_finds_the_existing_backup_and_takes_no_second_one()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        ResetBackups();
        AddSession("CT");
        BreakReleasesTable(db);
        SuiteSeeder.ResetState();
        Assert.True(SuiteSeeder.PrepareStartup(true, Now));
        DatabaseSchema.EnsureCreated(includeSuites: true);                    // fails after the backup
        Assert.Equal(SeedOutcome.Failed, SuiteSeeder.LastResult!.Outcome);

        SuiteSeeder.ResetState();                                              // the app restarted: memory is gone
        using (var c = db.Open()) Db.Execute(c, "DROP TABLE Releases");
        var result = SuiteSeeder.TryAgain(Now.AddHours(3));                   // R4 (i): the backup is found on disk

        Assert.Equal(SeedOutcome.Seeded, result.Outcome);
        Assert.Single(UpgradeBackups());
    }

    [Fact]
    public void Only_an_administrator_can_use_Try_again()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        GlobalConfig.currentUser = new User { Username = "phys", AccessLevel = AccessLevels.Physicist };
        Assert.Throws<UnauthorizedAccessException>(() => SuiteSeeder.TryAgain(Now));
    }

    // ------------------------------------------------------------------ restore

    // On the UI thread: a restore signs out every open MainViewModel, which updates bound views.
    [AvaloniaFact]
    public void Restoring_a_pre_upgrade_database_leaves_it_unseeded_by_default_and_seeds_it_again_when_asked()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        ResetBackups();
        var id = AddSession("CT");
        var preUpgrade = BackupService.CreateBackup(BackupService.AutomaticPrefix, Now);
        DatabaseSchema.EnsureCreated(includeSuites: true);                    // the live database is upgraded
        Assert.NotNull(AppSettings.Get(AppSettings.SuiteSeedCompleted));

        BackupService.Restore(preUpgrade.Path, Now.AddHours(1));

        // The restore path's default is unchanged until Step 5: it calls EnsureCreated() and seeds nothing.
        Assert.False(HasTable(db, "TestSuites"));
        Assert.Null(AppSettings.Get(AppSettings.SuiteSeedCompleted));

        // After Step 5 the restore path passes includeSuites: true; the seed then runs again.
        SuiteSeeder.ResetState();
        DatabaseSchema.EnsureCreated(includeSuites: true);
        Assert.NotNull(AppSettings.Get(AppSettings.SuiteSeedCompleted));
        Assert.Equal(14, Scalar(db, "SELECT COUNT(*) FROM TestSuites"));
        Assert.Equal(1, Scalar(db, $"SELECT COUNT(*) FROM TestSessions WHERE ID = {id} AND SuiteVersionID IS NOT NULL"));
    }

    // On the UI thread: a restore signs out every open MainViewModel, which updates bound views.
    [AvaloniaFact]
    public void Restoring_a_post_upgrade_database_finds_the_marker_and_changes_nothing()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        ResetBackups();
        var postUpgrade = BackupService.CreateBackup(BackupService.AutomaticPrefix, Now);
        var marker = AppSettings.Get(AppSettings.SuiteSeedCompleted);

        BackupService.Restore(postUpgrade.Path, Now.AddHours(1));
        DatabaseSchema.EnsureCreated(includeSuites: true);

        Assert.Equal(SeedOutcome.AlreadySeeded, SuiteSeeder.LastResult!.Outcome);
        Assert.Equal(marker, AppSettings.Get(AppSettings.SuiteSeedCompleted));
        Assert.Equal(14, Scalar(db, "SELECT COUNT(*) FROM TestSuites"));
    }
}
