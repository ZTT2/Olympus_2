using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.TestSupport.TestUsers;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Suites;

/// <summary>
/// What <see cref="TestManager.SaveSession"/> writes to <c>TestSessions.FormulaRules</c> (WP-69): 2 on every save, except a Complete
/// or signed test session saved again without an amendment, which keeps its value; an amendment records 2.
/// </summary>
public sealed class SessionFormulaRulesTests
{
    private static TestSession Session(string status) => new()
    {
        UnitId = 1, UnitType = "CT", ProtocolName = "Rules", Status = status, TestDate = new DateTime(2026, 3, 12),
        Results = { new TestResult { TestId = "a", TestName = "A", Status = TestStatus.Pass, ResultValue = 1 } }
    };

    private static int? Stored(int id) => Db.Query("SELECT FormulaRules FROM TestSessions WHERE ID = $id", r => r.Int(0), ("$id", id)).Single();

    /// <summary>Saves the session and then clears the column, as the build before WP-69 left it.</summary>
    private static int SaveAsOldBuild(TestSession session)
    {
        TestManager.SaveSession(session);
        Db.Execute("UPDATE TestSessions SET FormulaRules = NULL WHERE ID = $id", ("$id", session.Id));
        return session.Id!.Value;
    }

    private static TestDatabase Open()
    {
        var db = TestDatabase.Create(includeSuites: true);
        SignInAsAdmin(db);
        return db;
    }

    [Fact]
    public void A_new_test_session_is_saved_with_the_revised_rules()
    {
        using var db = Open();
        foreach (var status in new[] { TestSession.Draft, TestSession.Complete })
        {
            var session = Session(status);
            TestManager.SaveSession(session);
            Assert.Equal(2, Stored(session.Id!.Value));
            Assert.Equal(2, TestManager.GetSession(session.Id.Value)!.FormulaRules);
        }
    }

    [Fact]
    public void An_old_draft_saved_again_gets_the_revised_rules()
    {
        using var db = Open();
        var id = SaveAsOldBuild(Session(TestSession.Draft));
        var loaded = TestManager.GetSession(id)!;
        Assert.Null(loaded.FormulaRules);
        Assert.Equal(FormulaRuleSet.Revised, loaded.Rules);   // a draft is evaluated with the newest rules

        TestManager.SaveSession(loaded);

        Assert.Equal(2, Stored(id));
    }

    [Fact]
    public void An_old_complete_test_session_saved_again_without_an_amendment_keeps_its_rules()
    {
        using var db = Open();
        var id = SaveAsOldBuild(Session(TestSession.Complete));
        var loaded = TestManager.GetSession(id)!;
        Assert.Equal(FormulaRuleSet.Original, loaded.Rules);
        loaded.FormulaRules = 2;   // whatever the caller carries

        TestManager.SaveSession(loaded);

        Assert.Null(Stored(id));
        Assert.Null(loaded.FormulaRules);
    }

    [Fact]
    public void An_amendment_of_an_old_signed_test_session_records_the_revised_rules()
    {
        using var db = Open();
        var id = SaveAsOldBuild(Session(TestSession.Complete));
        TestManager.Sign(id, "Tester", "PhD");
        Assert.Null(Stored(id));

        var loaded = TestManager.GetSession(id)!;
        loaded.AmendmentReason = "Corrected a reading";
        TestManager.SaveSession(loaded);

        Assert.Equal(2, Stored(id));
        Assert.Equal(2, TestManager.GetSession(id)!.Version);
    }

    [Fact]
    public void A_database_without_the_suite_schema_saves_and_reads_without_the_column()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        Assert.False(SuiteTestHelpers.HasColumn(db, "TestSessions", "FormulaRules"));
        var session = Session(TestSession.Complete);

        TestManager.SaveSession(session);

        Assert.Null(TestManager.GetSession(session.Id!.Value)!.FormulaRules);
    }

    [Fact]
    public void The_suite_schema_adds_the_column_without_a_value_for_existing_sessions()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        var session = Session(TestSession.Complete);
        TestManager.SaveSession(session);

        DatabaseSchema.EnsureCreated(includeSuites: true);

        Assert.True(SuiteTestHelpers.HasColumn(db, "TestSessions", "FormulaRules"));
        Assert.Null(Stored(session.Id!.Value));
        Assert.Equal(FormulaRuleSet.Original, TestManager.GetSession(session.Id.Value)!.Rules);
    }
}
