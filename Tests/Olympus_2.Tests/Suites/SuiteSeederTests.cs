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
        Assert.Equal(Modalities.All.Length, SuiteManager.GetSuites().Count);
    }

    [Fact]
    public void EnsureCreated_without_suites_on_an_old_database_creates_no_suite_table_and_no_marker()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        AddSession("CT");

        DatabaseSchema.EnsureCreated(includeSuites: false);                // what start-up does when the backup failed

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
        Assert.Equal(Modalities.All.Length, Scalar(db, "SELECT COUNT(*) FROM TestSuites"));
        Assert.Equal(Modalities.All.Length, Scalar(db, "SELECT COUNT(*) FROM TestSuiteVersions"));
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
        Assert.Equal(Modalities.All.Length, Scalar(db, "SELECT COUNT(*) FROM TestSuites"));
        Assert.Equal(objects, Scalar(db, "SELECT COUNT(*) FROM sqlite_master"));
        Assert.Equal(columns, Scalar(db, "SELECT COUNT(*) FROM pragma_table_info('TestSessions')"));
    }

    // ------------------------------------------------------------------ what is seeded

    [Fact]
    public void All_the_files_become_published_version_one_with_their_source()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var tests = 0;

        foreach (var modality in Modalities.All)
        {
            var suite = SuiteManager.GetSuiteByModality(modality)!;
            var protocol = TestProtocolService.For(modality)!;
            var version = Assert.Single(SuiteManager.GetVersions(suite.Id));
            Assert.Equal(protocol.Name, suite.Name);
            Assert.Equal(1, version.VersionNumber);
            Assert.Equal(SuiteStates.Published, version.State);
            Assert.Equal(SuiteSeeder.SystemUser, version.PublishedBy);
            Assert.Equal($"Imported from {TestProtocolService.FileNames[modality]} (protocol version {protocol.Version})", version.Source);
            Assert.Equal(version.Source, version.ChangeNote);
            Assert.Equal(SuiteDefinition.CurrentSchemaVersion, version.SchemaVersion);
            Assert.Equal(SuiteJson.ComputeHash(SuiteJson.CanonicalOfStored(version.Definition)), version.ContentHash);
            var definition = version.ParseDefinition();
            Assert.Equal(protocol.Tests.Select(t => t.Id), definition.Tests.Select(t => t.Id));
            tests += definition.Tests.Count;
        }

        Assert.Equal(Modalities.All.Sum(m => TestProtocolService.For(m)!.Tests.Count), tests);
        Assert.Equal(Modalities.All.Length, SuiteManager.GetSuites().Count);
    }

    [Fact]
    public void The_imported_protocols_release_holds_all_modalities_and_is_the_practice_default()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var release = Assert.Single(ReleaseManager.GetReleases());
        Assert.Equal(SuiteSeeder.ImportedReleaseName, release.Name);
        Assert.Equal(SuiteStates.Published, release.State);
        Assert.Equal(Release.StandardTemplate, release.ReportTemplate);
        Assert.Equal(release.Id, ReleaseManager.DefaultRelease()!.Id);

        var items = ReleaseManager.GetItems(release.Id);
        Assert.Equal(Modalities.All.OrderBy(m => m, StringComparer.Ordinal), items.Select(i => i.Modality).OrderBy(m => m, StringComparer.Ordinal));
        foreach (var item in items)
        {
            var version = SuiteManager.GetVersion(item.SuiteVersionId)!;
            Assert.Equal(1, version.VersionNumber);
            Assert.Equal(item.Modality, SuiteManager.GetSuites().Single(s => s.Id == version.SuiteId).Modality);
        }
    }

    [Fact]
    public void The_seed_is_audited_under_the_system_user()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var entries = AuditTrail.Recent(1000);
        Assert.Equal(Modalities.All.Length, entries.Count(e => e.Entity == "TestSuiteVersion" && e.Action == "Published" && e.UserName == SuiteSeeder.SystemUser));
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
        var suite = SuiteManager.GetSuiteByModality(Modalities.CT)!;
        var version = SuiteManager.GetVersions(suite.Id).Single();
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
        var version = SuiteManager.GetVersions(SuiteManager.GetSuiteByModality(Modalities.CT)!.Id).Single();
        Assert.StartsWith("Built-in default; ct.json could not be imported: test id 'Bad_Id'", version.Source);
        Assert.DoesNotContain(version.ParseDefinition().Tests, t => t.Id == "Bad_Id");
        Assert.Equal(new[] { Modalities.CT }, SuiteSeeder.Fallbacks);
        Assert.Equal(Modalities.All.Length, SuiteManager.GetSuites().Count);                      // a modality is never left without a suite
    }

    [Fact]
    public void A_file_the_loader_could_not_read_is_also_a_fallback()
    {
        using var folderScope = ProtocolFolder(out _);
        Directory.CreateDirectory(TestProtocolService.Folder);
        File.WriteAllText(TestProtocolService.PathFor(Modalities.MRI), "{ not json");
        TestProtocolService.Reload();

        using var db = TestDatabase.Create(includeSuites: true);
        var version = SuiteManager.GetVersions(SuiteManager.GetSuiteByModality(Modalities.MRI)!.Id).Single();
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

        long VersionOf(int id) => Scalar(db, $"SELECT COALESCE(SuiteVersionID, 0) FROM TestSessions WHERE ID = {id}");
        string Source(int id) => Text(db, $"SELECT AssignmentSource FROM TestSessions WHERE ID = {id}")!;
        long V1(string modality) => SuiteManager.GetVersions(SuiteManager.GetSuiteByModality(modality)!.Id).Single().Id;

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
        Assert.Equal(Modalities.All.Length, Scalar(db, "SELECT COUNT(*) FROM TestSuites"));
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
        Assert.Empty(SuiteManager.GetSuites());                          // reads answer "not set up", never throw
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
        Assert.Equal(Modalities.All.Length, SuiteManager.GetSuites().Count);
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

        BackupService.Restore(stale.Path, Now.AddDays(1));                    // back to a pre-upgrade database, which the restore seeds
        using (var c = db.Open())                                             // as if that seed had not run: no suite tables, no marker
        {
            Db.Execute(c, "DROP TABLE TestSuites");
            Db.Execute(c, "DELETE FROM AppSettings WHERE Key = 'SuiteSeedCompleted'");
        }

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
        Assert.Equal(Modalities.All.Length, Scalar(db, "SELECT COUNT(*) FROM TestSuites"));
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
    public void Restoring_a_pre_upgrade_database_seeds_it_again()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        ResetBackups();
        var id = AddSession("CT");
        var preUpgrade = BackupService.CreateBackup(BackupService.AutomaticPrefix, Now);
        DatabaseSchema.EnsureCreated(includeSuites: true);                    // the live database is upgraded
        Assert.NotNull(AppSettings.Get(AppSettings.SuiteSeedCompleted));

        BackupService.Restore(preUpgrade.Path, Now.AddHours(1));

        Assert.Equal(SeedOutcome.Seeded, SuiteSeeder.LastResult!.Outcome);
        Assert.NotNull(AppSettings.Get(AppSettings.SuiteSeedCompleted));
        Assert.Equal(Modalities.All.Length, Scalar(db, "SELECT COUNT(*) FROM TestSuites"));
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
        Assert.Equal(Modalities.All.Length, Scalar(db, "SELECT COUNT(*) FROM TestSuites"));
    }

    // ------------------------------------------------------------------ content hashes (WP-64 characterisation)

    /// <summary>
    /// The content hash of every seeded suite version, pinned. A definition is saved by reflection-based JSON and hashed from that
    /// text, so a new public property on a suite model type, or any change to what the seed writes, changes these. The flag says
    /// whether the hash of the definition read back and written again still matches.
    /// </summary>
    [Fact]
    public void Seeded_version_content_hashes_are_unchanged()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var actual = string.Join("\n", Modalities.All.Select(modality =>
        {
            var version = Assert.Single(SuiteManager.GetVersions(SuiteManager.GetSuiteByModality(modality)!.Id));
            var again = SuiteJson.ComputeHash(SuiteJson.CanonicalOfStored(version.ParseDefinition().ToJson()));
            return $"{modality}={version.ContentHash} {again == version.ContentHash}";
        }));
        const string expected =
            "X-Ray (Room)=8dc8dcd1a22f57c040fa92f843ae1d4e587f509525be3eb9798693c379b11923 True\n" +
            "X-Ray (Portable)=9fb5c47a6df704f26555c7b61500453b0bd97bd330ff50709292b56ac58d4077 True\n" +
            "Fluoroscopy (Room)=085fceac489dc3a813445628e09e050e14aca12de2f3e023ad01b2140dba69f1 True\n" +
            "Fluoroscopy (C-Arm)=697a3c83c25598e029be20704fb8cde562ef7813211a96023f10eb2b3f2e6f62 True\n" +
            "Fluoroscopy (Mini C-Arm)=a8e34374e649d523fb0ad31d5d660866bc59b15f180bcb297fedec69acd51503 True\n" +
            "Fluoroscopy (Cath Lab)=d3c92022040f93bf287d55eb7b18ad8757ab2e3155baf38d1eb41ed015829f8d True\n" +
            "CT=2655c92e27765552e817cdb68e9c68263392560c0500707e3b0b80d0c4cdbaff True\n" +
            "MRI=cfe64a518b729afc62426a7f33222b55158129424acdc1b0bb1fc64ebdb35284 True\n" +
            "Ultrasound=a38251af7d20ea043a42bdf956748b9b5508cac56189ce4d6afcb575f37427eb True\n" +
            "Mammography (Room)=7889e2207916e91d7343bcbcc851103df0cc22d822ce61d62b6adbd270071e96 True\n" +
            "Mammography (Stereotactic)=b473ee6e0c986abb2a61dc79114d612851ac207ebc04c643bd34ed512b1a5ad7 True\n" +
            "Mammography (Monitor)=15edabe38c554094f8e5ea1ebbec61e8d328a1977053e75d6361bb4586b71aee True\n" +
            "Nuclear Medicine (Gamma Camera)=5640e36cb71672124c8133f3a5694d173a22b5c748eafc7e3c861e53b65d5c54 True\n" +
            "Nuclear Medicine (PET)=6f5053e8995a582a3f08d8f313285bbf7c7d2c148dabad802caaac47db3e5264 True\n" +
            "X-Ray (Cabinet)=9f3e3c0e8aa59084e94527daf06cd2be2326151c58030c6b20018a97ee2720ad True\n" +
            "Dental (Intraoral)=206d40081388570df91c818ef14ffd3fe5582ca69ead7205782651ce3a0406ac True\n" +
            "Dental (Panoramic)=49afd3a34ba3b0347c5a5389c48ee39bba67139d1545bd6e608c7fe0fed1cb7a True\n" +
            "Dental (CBCT)=1aeb5efd3424e22dea919ea250f594cdb4ca6dbd41afaa6f308580c241b3a9a0 True\n" +
            "Bone Densitometry (DEXA)=237bfea8dac3f8dfae2100ad8d8868db9efccd6faab99a362f80c87bc4bb9bd8 True";
        Assert.Equal(expected, actual);
    }
}
