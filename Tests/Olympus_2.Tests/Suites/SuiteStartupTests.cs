using Avalonia.Headless.XUnit;
using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.Suites.SuiteTestHelpers;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Suites;

/// <summary>The seed turned on: the default, the start-up order, the restore path and the self-check (spec §2.3).</summary>
public class SuiteStartupTests
{
    private static readonly DateTime Now = new(2026, 11, 9, 10, 0, 0);

    // ------------------------------------------------------------------ the default

    [Fact]
    public void EnsureCreated_creates_the_suites_by_default()
    {
        using var db = TestDatabase.Create();
        var id = AddSession("CT");

        DatabaseSchema.EnsureCreated();

        Assert.Equal(SeedOutcome.Seeded, SuiteSeeder.LastResult!.Outcome);
        Assert.Equal(Modalities.All.Length, Scalar(db, "SELECT COUNT(*) FROM TestSuites"));
        Assert.Equal(1, Scalar(db, $"SELECT COUNT(*) FROM TestSessions WHERE ID = {id} AND SuiteVersionID IS NOT NULL"));
    }

    [Fact]
    public void A_test_database_made_without_suites_is_still_without_them()
    {
        using var db = TestDatabase.Create();
        Assert.False(HasTable(db, "TestSuites"));
        Assert.False(HasTable(db, "AppSettings"));
        Assert.False(HasColumn(db, "TestSessions", "SuiteVersionID"));
    }

    // ------------------------------------------------------------------ start-up order

    [Fact]
    public void Start_up_backs_up_before_the_schema_changes_then_creates_and_seeds()
    {
        using var db = TestDatabase.Create();
        ResetBackups();
        var id = AddSession("CT");
        SuiteSeeder.ResetState();

        var includeSuites = SuiteSeeder.PrepareStartup(desktopLifetime: true, Now);
        Assert.True(includeSuites);
        DatabaseSchema.EnsureCreated(includeSuites);

        Assert.Equal(1, Scalar(db, $"SELECT COUNT(*) FROM TestSessions WHERE ID = {id} AND SuiteVersionID IS NOT NULL"));
        Assert.False(DatabaseSchema.SuiteSeedPending());
        Assert.False(SuiteSeeder.State.Pending);

        using var copy = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Assert.Single(UpgradeBackups()).Path, Mode = SqliteOpenMode.ReadOnly, Pooling = false
        }.ToString());
        copy.Open();
        Assert.Equal(0, Db.ScalarLong(copy, "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('TestSuites', 'AppSettings')"));
        Assert.False(Db.HasColumn(copy, "TestSessions", "SuiteVersionID"));
        Assert.Equal(1, Db.ScalarLong(copy, $"SELECT COUNT(*) FROM TestSessions WHERE ID = {id}"));
    }

    [Fact]
    public void A_headless_start_seeds_without_a_backup()
    {
        using var db = TestDatabase.Create();
        ResetBackups();
        AddSession("CT");
        SuiteSeeder.ResetState();

        DatabaseSchema.EnsureCreated(SuiteSeeder.PrepareStartup(desktopLifetime: false, Now));

        Assert.Empty(UpgradeBackups());
        Assert.Equal(Modalities.All.Length, Scalar(db, "SELECT COUNT(*) FROM TestSuites"));
    }

    [Fact]
    public void A_failed_backup_leaves_the_database_without_suites_and_its_sessions_intact()
    {
        using var db = TestDatabase.Create();
        var id = AddSession("CT");
        SuiteSeeder.ResetState();

        bool includeSuites;
        using (BlockBackups()) includeSuites = SuiteSeeder.PrepareStartup(desktopLifetime: true, Now);
        DatabaseSchema.EnsureCreated(includeSuites);

        Assert.False(includeSuites);
        Assert.False(HasTable(db, "TestSuites"));
        Assert.Equal(1, Scalar(db, $"SELECT COUNT(*) FROM TestSessions WHERE ID = {id}"));
        Assert.True(SuiteSeeder.State.Pending);
    }

    // ------------------------------------------------------------------ restore

    // On the UI thread: a restore signs out every open MainViewModel, which updates bound views.
    [AvaloniaFact]
    public void Restoring_a_pre_upgrade_backup_seeds_it_and_takes_no_before_upgrade_backup()
    {
        using var db = TestDatabase.Create();
        ResetBackups();
        var id = AddSession("CT");
        var preUpgrade = BackupService.CreateBackup(BackupService.AutomaticPrefix, Now);

        var safety = BackupService.Restore(preUpgrade.Path, Now.AddHours(1));

        Assert.True(safety.IsBeforeRestore);
        Assert.Empty(UpgradeBackups());
        Assert.Equal(SeedOutcome.Seeded, SuiteSeeder.LastResult!.Outcome);
        Assert.Equal(1, Scalar(db, $"SELECT COUNT(*) FROM TestSessions WHERE ID = {id} AND SuiteVersionID IS NOT NULL"));
        ResetBackups();
    }

    [AvaloniaFact]
    public void A_seed_failure_during_a_restore_does_not_stop_the_restore()
    {
        using var db = TestDatabase.Create();
        ResetBackups();
        var id = AddSession("CT");
        using (var c = db.Open()) Db.Execute(c, "CREATE TABLE Releases (ID INTEGER PRIMARY KEY, Name TEXT)");   // an old shape breaks the seed
        var backup = BackupService.CreateBackup(BackupService.AutomaticPrefix, Now);

        BackupService.Restore(backup.Path, Now.AddHours(1));

        Assert.Equal(SeedOutcome.Failed, SuiteSeeder.LastResult!.Outcome);
        Assert.Equal(1, Scalar(db, $"SELECT COUNT(*) FROM TestSessions WHERE ID = {id}"));
        Assert.Equal(0, Scalar(db, "SELECT COUNT(*) FROM TestSuites"));
        Assert.Null(AppSettings.Get(AppSettings.SuiteSeedCompleted));
        Assert.True(SuiteSeeder.State.Pending);                              // the restored database is pending, not the old answer
        ResetBackups();
    }

    // ------------------------------------------------------------------ self-check

    /// <summary>A numeric CT test that gives a result from made-up readings, with the readings and what version 1 stores.</summary>
    private static (string TestId, Dictionary<string, string?> Inputs, double Stored, string Status, int Decimals) NumericCtTest()
    {
        var definition = LegacyProtocolMapper.Map(TestProtocolService.Default(Modalities.CT)!).Definition!;
        foreach (var test in definition.Tests.Where(t => !t.IsChecklist && t.Inputs.Count > 0))
        {
            var inputs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < test.Inputs.Count; i++)
                inputs[test.Inputs[i].Id] = ((i + 2) * 1.5).ToString(CultureInfo.InvariantCulture);
            var result = SuiteTestEvaluator.Evaluate(test, inputs, definition.Constants);
            if (result.StoredValue is { } stored && result.Evaluation.Status is TestStatus.Pass or TestStatus.Fail)
                return (test.Id, inputs, stored, result.Evaluation.Status, test.Decimals);
        }

        throw new InvalidOperationException("No numeric CT test gives a result from these readings.");
    }

    private static int AddCompletedCtSession(string testId, Dictionary<string, string?> inputs, double? stored, string status)
    {
        var session = new TestSession
        {
            UnitId = 1, UnitType = Modalities.CT, ProtocolName = "CT", ProtocolVersion = 1, Status = TestSession.Complete,
            TestDate = new DateTime(2026, 1, 5),
            Results = new List<TestResult> { new() { TestId = testId, TestName = testId, ResultValue = stored, Status = status, Inputs = inputs } }
        };
        TestManager.SaveSession(session);
        return session.Id!.Value;
    }

    [Fact]
    public void The_self_check_finds_no_difference_when_version_one_reproduces_the_stored_result()
    {
        var test = NumericCtTest();
        using var db = TestDatabase.Create();
        AddCompletedCtSession(test.TestId, test.Inputs, test.Stored, test.Status);

        DatabaseSchema.EnsureCreated();

        Assert.Equal(SeedOutcome.Seeded, SuiteSeeder.LastResult!.Outcome);
        Assert.Empty(SuiteSeeder.LastSelfCheck);
    }

    [Fact]
    public void The_self_check_compares_at_stored_precision_and_changes_no_data()
    {
        var test = NumericCtTest();
        using var db = TestDatabase.Create();
        var offByOneUnit = test.Stored + Math.Pow(10, -(test.Decimals + 2));   // the same at compared precision
        var id = AddCompletedCtSession(test.TestId, test.Inputs, offByOneUnit, test.Status);

        DatabaseSchema.EnsureCreated();

        var line = Assert.Single(SuiteSeeder.LastSelfCheck);
        var imported = TestProtocolService.For(Modalities.CT)!.Version;
        Assert.StartsWith($"Suite self-check: session {id} (protocol version 1, imported version {imported}) test {test.TestId}: stored ", line);
        Assert.Contains($", v1 gives {test.Stored.ToString("0.########", CultureInfo.InvariantCulture)} {test.Status}", line);
        Assert.Equal(offByOneUnit, TestManager.GetSession(id)!.Results.Single().ResultValue);
    }

    [Fact]
    public void Draft_test_sessions_are_not_self_checked()
    {
        var test = NumericCtTest();
        using var db = TestDatabase.Create();
        var id = AddCompletedCtSession(test.TestId, test.Inputs, test.Stored + 1, test.Status);
        using (var c = db.Open()) Db.Execute(c, "UPDATE TestSessions SET Status = 'Draft' WHERE ID = $id", ("$id", id));

        DatabaseSchema.EnsureCreated();

        Assert.Empty(SuiteSeeder.LastSelfCheck);
    }

    [Fact]
    public void A_protocol_file_edited_before_the_upgrade_is_imported_and_the_self_check_lists_the_difference()
    {
        var test = NumericCtTest();
        using var folderScope = ProtocolFolder(out _);
        var edited = TestProtocolService.Default(Modalities.CT)!;
        edited.Version += 3;
        edited.Tests.Single(t => t.Id == test.TestId).Limits = new TestLimits { Min = 1_000_000, Max = 2_000_000 };   // v1 now fails it
        Directory.CreateDirectory(TestProtocolService.Folder);
        File.WriteAllText(TestProtocolService.PathFor(Modalities.CT), JsonSerializer.Serialize(edited, TestProtocolService.Json));
        TestProtocolService.Reload();

        using var db = TestDatabase.Create();
        var id = AddCompletedCtSession(test.TestId, test.Inputs, test.Stored, TestStatus.Pass);

        DatabaseSchema.EnsureCreated();

        Assert.Equal(SeedOutcome.Seeded, SuiteSeeder.LastResult!.Outcome);
        Assert.Empty(SuiteSeeder.Fallbacks);
        Assert.Equal(1, Scalar(db, $"SELECT COUNT(*) FROM TestSessions WHERE ID = {id} AND SuiteVersionID IS NOT NULL"));
        var line = Assert.Single(SuiteSeeder.LastSelfCheck);
        Assert.Contains($"(protocol version 1, imported version {edited.Version})", line);
        Assert.EndsWith($"{TestStatus.Fail}", line);
        Assert.Equal(TestStatus.Pass, TestManager.GetSession(id)!.Results.Single().Status);
    }

    [Fact]
    public void A_protocol_file_that_falls_back_keeps_its_sessions_linked_and_the_self_check_lists_the_lost_test()
    {
        var test = NumericCtTest();
        using var folderScope = ProtocolFolder(out _);
        var broken = TestProtocolService.Default(Modalities.CT)!;
        broken.Tests[0].Id = "Bad_Id";                                      // the loader accepts it, suites don't
        Directory.CreateDirectory(TestProtocolService.Folder);
        File.WriteAllText(TestProtocolService.PathFor(Modalities.CT), JsonSerializer.Serialize(broken, TestProtocolService.Json));
        TestProtocolService.Reload();

        using var db = TestDatabase.Create();
        var id = AddCompletedCtSession("Bad_Id", test.Inputs, 1.5, TestStatus.Pass);   // run on the local file

        DatabaseSchema.EnsureCreated();

        Assert.Equal(SeedOutcome.Seeded, SuiteSeeder.LastResult!.Outcome);
        Assert.Equal(new[] { Modalities.CT }, SuiteSeeder.Fallbacks);
        Assert.Equal(1, Scalar(db, $"SELECT COUNT(*) FROM TestSessions WHERE ID = {id} AND SuiteVersionID IS NOT NULL"));
        var line = Assert.Single(SuiteSeeder.LastSelfCheck);
        Assert.Contains("test Bad_Id: stored 1.5 Pass, v1 gives nothing", line);
    }
}
