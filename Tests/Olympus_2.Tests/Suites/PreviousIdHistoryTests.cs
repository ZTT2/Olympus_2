using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Suites;

/// <summary>Stage B step 2: the unit attribute snapshot round trip, history joins over the id set of a test (id plus previous ids), and Recorded in the unit status.</summary>
public sealed class PreviousIdHistoryTests
{
    private static void SignInAsAdmin()
    {
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    private static TestSession Save(int unitId, DateTime date, params (string Id, double? Value, string Status)[] results)
    {
        var session = new TestSession
        {
            UnitId = unitId, UnitType = "CT", ProtocolName = "History", Status = TestSession.Complete, TestDate = date,
            Results = results.Select(r => new TestResult { TestId = r.Id, TestName = r.Id, ResultValue = r.Value, Status = r.Status }).ToList()
        };
        TestManager.SaveSession(session);
        return session;
    }

    private static ResolvedSuite SuiteWith(params SuiteTest[] tests) => new()
    {
        Tests = tests.Select(t => new ResolvedTest(t, ResolvedOrigin.Base)).ToList()
    };

    private static ResolvedSuite RenamedSuite() =>
        SuiteWith(new SuiteTest { Id = "kvpAccuracy", Name = "kVp accuracy", PreviousIds = new List<string> { "kvp" } });

    // ------------------------------------------------------------------ UnitAttributes

    [Fact]
    public void UnitAttributes_round_trips_through_save_and_load()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        SignInAsAdmin();
        var session = new TestSession
        {
            UnitId = 1, UnitType = "CT", ProtocolName = "Snapshot", Status = TestSession.Draft, TestDate = new DateTime(2026, 3, 12),
            UnitAttributes = "{\"make\":\"Siemens\",\"maxKvp\":150}"
        };
        TestManager.SaveSession(session);

        Assert.Equal("{\"make\":\"Siemens\",\"maxKvp\":150}", TestManager.GetSession(session.Id!.Value)!.UnitAttributes);

        session.UnitAttributes = "{\"make\":\"GE\"}";
        TestManager.SaveSession(session);

        Assert.Equal("{\"make\":\"GE\"}", TestManager.GetSession(session.Id!.Value)!.UnitAttributes);
    }

    [Fact]
    public void UnitAttributes_is_null_on_an_older_row()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        db.SkipAdminPasswordChange();
        SignInAsAdmin();
        var id = SuiteTestHelpers.AddSession("CT");

        DatabaseSchema.EnsureCreated(includeSuites: true);

        Assert.Null(TestManager.GetSession(id)!.UnitAttributes);
    }

    // ------------------------------------------------------------------ previous ids

    [Fact]
    public void The_previous_value_of_a_renamed_test_is_found_through_its_previous_id()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        SignInAsAdmin();
        Save(1, new DateTime(2026, 1, 10), ("kvp", 80.5, TestStatus.Pass));

        var ids = RenamedSuite().IdsOf("kvpAccuracy");
        var previous = TestManager.GetPreviousResult(1, null, new DateTime(2026, 6, 1), ids);

        Assert.NotNull(previous);
        Assert.Equal("kvp", previous!.TestId);
        Assert.Equal(80.5, previous.ResultValue);
    }

    [Fact]
    public void The_newest_result_under_either_id_is_the_previous_value()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        SignInAsAdmin();
        Save(1, new DateTime(2026, 1, 10), ("kvp", 80.5, TestStatus.Pass));
        Save(1, new DateTime(2026, 3, 10), ("kvpAccuracy", 81.0, TestStatus.Pass));

        var previous = TestManager.GetPreviousResult(1, null, new DateTime(2026, 6, 1), RenamedSuite().IdsOf("kvpAccuracy"));

        Assert.Equal("kvpAccuracy", previous!.TestId);
        Assert.Equal(81.0, previous.ResultValue);
    }

    [Fact]
    public void A_history_query_across_a_rename_returns_results_under_both_ids()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        SignInAsAdmin();
        Save(1, new DateTime(2026, 1, 10), ("kvp", 80.5, TestStatus.Pass), ("other", 1, TestStatus.Pass));
        Save(1, new DateTime(2026, 3, 10), ("kvpAccuracy", 81.0, TestStatus.Pass), ("other", 2, TestStatus.Pass));

        var history = TestManager.GetResults(new[] { 1 }, RenamedSuite().IdsOf("kvpAccuracy"));

        Assert.Equal(new[] { 80.5, 81.0 }, history.Select(h => h.Value!.Value).ToArray());
        Assert.DoesNotContain(history, h => h.TestId == "other");
    }

    [Fact]
    public void An_id_set_of_one_behaves_as_before()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        SignInAsAdmin();
        Save(1, new DateTime(2026, 1, 10), ("kvp", 80.5, TestStatus.Pass));
        Save(1, new DateTime(2026, 3, 10), ("kvpAccuracy", 81.0, TestStatus.Pass));
        var plain = SuiteWith(new SuiteTest { Id = "kvpAccuracy", Name = "kVp accuracy" });

        var ids = plain.IdsOf("kvpAccuracy");
        var history = TestManager.GetResults(new[] { 1 }, ids);
        var previous = TestManager.GetPreviousResult(1, null, new DateTime(2026, 6, 1), ids);

        Assert.Single(ids);
        Assert.Equal(new[] { 81.0 }, history.Select(h => h.Value!.Value).ToArray());
        Assert.Equal(81.0, previous!.ResultValue);
        Assert.Null(TestManager.GetPreviousResult(1, null, new DateTime(2026, 2, 1), ids));
        Assert.Equal(TestManager.GetResults(new[] { 1 }).Count, TestManager.GetResults(new[] { 1 }, null).Count);
    }

    // ------------------------------------------------------------------ Recorded in the unit status

    [Fact]
    public void A_unit_whose_session_has_a_Recorded_result_and_otherwise_passes_has_status_Pass()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        SignInAsAdmin();
        using (var c = db.Open())
            Db.Execute(c, "INSERT INTO Units (ID, SiteID, Modality, Make, Model, SerialNumber) VALUES (1, '1', 'CT', 'acme', 'scan', 'SN-1')");

        var session = Save(1, new DateTime(2026, 3, 10), ("a", 1.0, TestStatus.Pass), ("info", 12.0, TestStatus.Recorded));

        Assert.Equal(TestStatus.Pass, TestManager.GetSession(session.Id!.Value)!.OverallResult);
        Assert.Equal("Pass", SuiteTestHelpers.Text(db, "SELECT CurrentStatus FROM Units WHERE ID = 1"));
    }
}
