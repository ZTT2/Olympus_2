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

    private static ResultPoint Point(string testId, double value, int unitId = 1, int sessionId = 1, int year = 2026) =>
        new(unitId, sessionId, new DateTime(year, 1, 10), testId, testId, "Section", "formula", value, "kV", 1, TestStatus.Pass, null, null);

    [Fact]
    public void IdsOf_an_old_id_returns_the_whole_set_with_the_current_id_first_and_an_unknown_id_returns_itself()
    {
        var suite = SuiteWith(new SuiteTest { Id = "kvpAccuracy", Name = "kVp accuracy", PreviousIds = new List<string> { "kvp", "kvpOld" } });

        Assert.Equal(new[] { "kvpAccuracy", "kvp", "kvpOld" }, suite.IdsOf("kvpAccuracy"));
        Assert.Equal(new[] { "kvpAccuracy", "kvp", "kvpOld" }, suite.IdsOf("kvpOld"));
        Assert.Equal(new[] { "zzz" }, suite.IdsOf("zzz"));
    }

    [Fact]
    public void A_test_with_results_only_under_its_old_id_is_one_row_under_the_current_id()
    {
        var suite = RenamedSuite();

        var rows = TestStatistics.Summarize(new[] { Point("kvp", 80), Point("kvp", 82, sessionId: 2) }, suite);

        var row = Assert.Single(rows);
        Assert.Equal("kvpAccuracy", row.TestId);
        Assert.Equal(2, row.Results);
        Assert.Equal(81, row.Mean);
        Assert.Equal(new[] { 81.0 }, TestStatistics.ByYear(new[] { Point("kvp", 80), Point("kvp", 82, sessionId: 2) }, "kvpAccuracy", suite).Select(y => y.Mean));
    }

    [Fact]
    public void After_two_renames_results_under_both_old_ids_make_one_row()
    {
        var suite = SuiteWith(new SuiteTest { Id = "kvpAccuracy", Name = "kVp accuracy", PreviousIds = new List<string> { "kvp", "kvpOld" } });

        var rows = TestStatistics.Summarize(new[] { Point("kvp", 80), Point("kvpOld", 82, sessionId: 2) }, suite);

        var row = Assert.Single(rows);
        Assert.Equal("kvpAccuracy", row.TestId);
        Assert.Equal(2, row.Results);
    }

    [Fact]
    public void Results_under_the_old_and_the_current_id_and_an_unrelated_test_stay_two_rows()
    {
        var rows = TestStatistics.Summarize(new[] { Point("kvp", 80), Point("kvpAccuracy", 82, sessionId: 2), Point("other", 5) }, RenamedSuite());

        Assert.Equal(new[] { "kvpAccuracy", "other" }, rows.Select(r => r.TestId).OrderBy(i => i));
        Assert.Equal(2, rows.Single(r => r.TestId == "kvpAccuracy").Results);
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
