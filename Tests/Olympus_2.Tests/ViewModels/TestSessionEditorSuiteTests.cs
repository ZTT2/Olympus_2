using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The testing dialog on a resolved suite (spec §4.8, §6, §6.1).</summary>
public class TestSessionEditorSuiteTests
{
    private static readonly DateTime LastDate = new(2025, 3, 12);
    private static readonly DateTime NewDate = new(2025, 9, 1);

    private static SuiteTest Numeric(string id, string formula = "{x}", string max = "5", params SuiteInput[] inputs) => new()
    {
        Id = id, Name = "New " + id, Section = "Section", Formula = formula, ResultUnit = "kV", Decimals = 3, Inputs = inputs.ToList(),
        Limits = new SuiteLimits { Min = "1", Max = max }
    };

    private static SuiteInput In(string id, double? nominal = null) => new() { Id = id, Label = id, Nominal = nominal };

    private static SuiteTest Reading(string id) => Numeric(id, "{x}", "5", In("x"));

    /// <summary>a is measured; b reads a; c reads b.</summary>
    private static SuiteDefinition Chain() => new()
    {
        Tests = new List<SuiteTest>
        {
            Reading("a"),
            Numeric("b", "{test.a.result} * 2", "20"),
            Numeric("c", "{test.b.result} + 1", "20")
        }
    };

    private static SuiteAssignment Assignment(SuiteDefinition definition) => new(
        new SuiteVersion { Id = 30, VersionNumber = 3, State = SuiteStates.Published, Definition = definition.ToJson() },
        new Release { Id = 7, Name = "Spring", ReportTemplate = "standard" },
        AssignmentSources.Default, null, null, null, new TestSuite { Name = "CT annual survey" },
        SuiteResolver.Resolve(definition, null, null));

    private static (TestDatabase Db, Sites Site, Units Unit) Setup()
    {
        var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        TestEnvironment.UseInvariantNumbers();
        var (site, unit) = db.AddSiteAndUnit();
        return (db, site, unit);
    }

    private static TestSessionEditorViewModel Open(Sites site, Units unit, SuiteAssignment assignment, TestSession session) =>
        new(new DialogManager(), site, unit, assignment.Resolved!, session);

    private static TestSessionEditorViewModel OpenNew(Sites site, Units unit, SuiteAssignment assignment) =>
        Open(site, unit, assignment, TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", NewDate, "Physicist", assignment));

    private static TestEntryViewModel Entry(TestSessionEditorViewModel editor, string id) => editor.Tests.Single(t => t.Definition.Id == id);

    private static TestResult Row(string id, string status, double? value, params (string Key, string? Value)[] inputs)
    {
        var result = new TestResult
        {
            TestId = id, TestName = "Old " + id, Section = "Section", Method = "formula", ResultValue = value, ResultUnit = "kV", Status = status, Decimals = 3
        };
        foreach (var (key, text) in inputs) result.Inputs[key] = text;
        return result;
    }

    private static TestSession SaveCompleted(Units unit, int? versionId, params TestResult[] rows)
    {
        var session = new TestSession
        {
            UnitId = unit.id!.Value, UnitType = "CT", ProtocolName = "CT annual survey", ProtocolVersion = 2, TestDate = LastDate,
            TestType = "Annual survey", Status = TestSession.Complete, SuiteVersionId = versionId, Results = rows.ToList()
        };
        TestManager.SaveSession(session);
        return session;
    }

    [AvaloniaFact]
    public void A_changed_reading_re_evaluates_the_test_and_its_dependants_in_order()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit, Assignment(Chain()));

            Assert.Equal(TestStatus.Incomplete, Entry(editor, "b").Status);
            Assert.Equal("E306", Entry(editor, "b").SuiteResult!.Error!.Code);

            Entry(editor, "a").Inputs[0].Value = "3";

            Assert.Equal(TestStatus.Pass, Entry(editor, "a").Status);
            Assert.Equal(6, Entry(editor, "b").SuiteResult!.StoredValue);
            Assert.Equal(7, Entry(editor, "c").SuiteResult!.StoredValue);
            Assert.Equal(3, editor.PassCount);
            Assert.Equal(TestStatus.Pass, editor.OverallResult);

            Entry(editor, "a").Inputs[0].Value = "12";

            Assert.Equal(TestStatus.Fail, Entry(editor, "a").Status);
            Assert.Equal(24, Entry(editor, "b").SuiteResult!.StoredValue);
            Assert.Equal(TestStatus.Fail, Entry(editor, "b").Status);
            Assert.Equal(25, Entry(editor, "c").SuiteResult!.StoredValue);
            Assert.Equal(TestStatus.Fail, editor.OverallResult);
        }
    }

    [AvaloniaFact]
    public void Not_performed_propagates_with_its_reason_and_clears_when_the_test_gets_a_result()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit, Assignment(Chain()));
            var a = Entry(editor, "a");
            var c = Entry(editor, "c");

            a.NotPerformed = true;

            Assert.False(a.IsPropagatedNotPerformed);
            Assert.Equal(TestStatus.NotPerformed, c.Status);
            Assert.True(c.IsPropagatedNotPerformed);
            Assert.False(c.NotPerformed);
            Assert.Equal("Not performed: needs \"New a\", which was not performed", c.NotPerformedReason);
            Assert.Equal(3, editor.NotPerformedCount);

            a.NotPerformed = false;
            a.Inputs[0].Value = "3";

            Assert.False(c.IsPropagatedNotPerformed);
            Assert.Equal(string.Empty, c.NotPerformedReason);
            Assert.Equal(TestStatus.Pass, c.Status);
        }
    }

    [AvaloniaFact]
    public void A_stored_propagated_row_is_not_reopened_as_marked()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var assignment = Assignment(Chain());
            var editor = OpenNew(site, unit, assignment);
            Entry(editor, "a").NotPerformed = true;
            var built = editor.BuildSession(TestSession.Draft);
            Assert.All(built.Results, r => Assert.Equal(TestStatus.NotPerformed, r.Status));

            var reopened = Open(site, unit, assignment, built);

            Assert.True(Entry(reopened, "a").NotPerformed);
            Assert.False(Entry(reopened, "b").NotPerformed);
            Assert.True(Entry(reopened, "b").IsPropagatedNotPerformed);

            Entry(reopened, "a").NotPerformed = false;
            Entry(reopened, "a").Inputs[0].Value = "2";

            Assert.Equal(4, Entry(reopened, "b").SuiteResult!.StoredValue);
        }
    }

    [AvaloniaFact]
    public void Fill_from_previous_matches_by_test_id_and_input_id_and_leaves_typed_values()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            SaveCompleted(unit, 20,
                Row("a", TestStatus.Pass, 3, ("x", "3"), ("gone", "9")),
                Row("t", TestStatus.Pass, 10, ("r", "10"), ("r:target", "12")),
                Row("k", TestStatus.Pass, 2, ("x", "2")),
                Row("removed", TestStatus.Pass, 1, ("x", "1")));
            var definition = new SuiteDefinition
            {
                Tests = new List<SuiteTest>
                {
                    Numeric("a", "{x} + {y}", "20", In("x"), In("y")),
                    Numeric("t", "{r}", "20", In("r", 10)),
                    Reading("k"),
                    Reading("fresh")
                }
            };
            var editor = OpenNew(site, unit, Assignment(definition));
            Entry(editor, "k").Inputs[0].Value = "4";

            Assert.True(editor.CanFillFromPrevious);
            editor.FillFromPreviousCommand.Execute(null);

            Assert.Equal("3", Entry(editor, "a").Inputs.Single(i => i.Input.Id == "x").Value);
            Assert.Null(Entry(editor, "a").Inputs.Single(i => i.Input.Id == "y").Value);
            Assert.Equal("10", Entry(editor, "t").Inputs[0].Value);
            Assert.True(Entry(editor, "t").Inputs[0].HasTarget);
            Assert.Equal("12", Entry(editor, "t").Inputs[0].Target);
            Assert.Equal("4", Entry(editor, "k").Inputs[0].Value);
            Assert.Null(Entry(editor, "fresh").Inputs[0].Value);
            Assert.Equal(TestStatus.Incomplete, Entry(editor, "a").Status);
            Assert.Equal(TestStatus.Pass, Entry(editor, "t").Status);
        }
    }

    [AvaloniaFact]
    public void Start_from_last_shows_its_notice_and_evaluates_against_the_new_version_on_opening()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            SaveCompleted(unit, null, Row("a", TestStatus.Pass, 3, ("x", "6")));
            var assignment = Assignment(new SuiteDefinition { Tests = new List<SuiteTest> { Reading("a") } });
            var session = TestSessionFactory.StartFromLast(unit.id!.Value, NewDate, "Physicist", assignment)!;

            var editor = Open(site, unit, assignment, session);

            Assert.True(editor.HasStartNotice);
            Assert.NotNull(session.StartNotice);
            Assert.Equal(session.StartNotice, editor.StartNotice);
            Assert.Equal(TestStatus.Fail, Entry(editor, "a").Status);
            Assert.Equal(1, Entry(editor, "a").SuiteResult!.LimitMin);
            Assert.Equal(5, Entry(editor, "a").SuiteResult!.LimitMax);
            Assert.Equal(3, Entry(editor, "a").PreviousValue);
        }
    }

    [AvaloniaFact]
    public void A_retest_shows_carried_results_read_only_and_reads_them_in_formulas()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var definition = new SuiteDefinition
            {
                Tests = new List<SuiteTest> { Reading("e"), Reading("a"), Numeric("b", "{test.a.result} + {test.e.result}", "20") }
            };
            var assignment = Assignment(definition);
            var original = SaveCompleted(unit, 30,
                Row("e", TestStatus.Pass, 2.5, ("x", "2.5")),
                Row("a", TestStatus.Fail, 9, ("x", "9")),
                Row("b", TestStatus.Pass, 11.5));
            var retest = TestSessionFactory.CreateRetest(original, NewDate, "Physicist", assignment)!;

            var editor = Open(site, unit, assignment, retest);

            Assert.True(editor.IsRetest);
            Assert.Equal(new[] { "a", "b" }, editor.Tests.Select(t => t.Definition.Id));
            Assert.True(editor.HasCarriedResults);
            var carried = Assert.Single(editor.CarriedResults);
            Assert.Equal("from the 12 March 2025 test", carried.FromText);

            Entry(editor, "a").Inputs[0].Value = "3";

            Assert.Equal(TestStatus.Pass, Entry(editor, "a").Status);
            Assert.Equal(5.5, Entry(editor, "b").ToResult().ResultValue);

            var built = editor.BuildSession(TestSession.Draft);
            Assert.Equal(new[] { "a", "b" }, built.Results.Select(r => r.TestId));
            TestManager.SaveSession(built);

            var reopened = Open(site, unit, assignment, TestManager.GetSession(built.Id!.Value)!);

            Assert.Equal("from the 12 March 2025 test", Assert.Single(reopened.CarriedResults).FromText);
            Assert.Equal(5.5, Entry(reopened, "b").ToResult().ResultValue);
        }
    }

    [AvaloniaFact]
    public void A_retest_of_a_retest_carries_the_newest_stored_result_along_the_chain()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var definition = new SuiteDefinition
            {
                Tests = new List<SuiteTest> { Reading("e"), Reading("a"), Numeric("b", "{test.a.result} + {test.e.result}", "20") }
            };
            var assignment = Assignment(definition);
            var original = SaveCompleted(unit, 30,
                Row("e", TestStatus.Pass, 2.5, ("x", "2.5")),
                Row("a", TestStatus.Fail, 9, ("x", "9")),
                Row("b", TestStatus.Pass, 11.5));
            var first = Open(site, unit, assignment, TestSessionFactory.CreateRetest(original, NewDate, "Physicist", assignment)!);
            Entry(first, "a").Inputs[0].Value = "8";
            var firstBuilt = first.BuildSession(TestSession.Complete);
            TestManager.SaveSession(firstBuilt);
            var storedFirst = TestManager.GetSession(firstBuilt.Id!.Value)!;
            Assert.Equal(new[] { "a", "b" }, storedFirst.Results.Select(r => r.TestId));

            var second = TestSessionFactory.CreateRetest(storedFirst, NewDate.AddDays(7), "Physicist", assignment)!;

            var carriedRow = Assert.Single(second.CarriedResults);
            Assert.Equal("e", carriedRow.TestId);
            Assert.Equal(2.5, carriedRow.ResultValue);
            var editor = Open(site, unit, assignment, second);
            Assert.Equal("from the 12 March 2025 test", Assert.Single(editor.CarriedResults).FromText);
            Entry(editor, "a").Inputs[0].Value = "3";
            Assert.Equal(TestStatus.Pass, Entry(editor, "a").Status);
            Assert.Equal(5.5, Entry(editor, "b").ToResult().ResultValue);
            Assert.Equal(TestStatus.Pass, editor.OverallResult);

            var built = editor.BuildSession(TestSession.Draft);
            TestManager.SaveSession(built);
            var reopened = Open(site, unit, assignment, TestManager.GetSession(built.Id!.Value)!);

            Assert.Equal("from the 12 March 2025 test", Assert.Single(reopened.CarriedResults).FromText);
            Assert.Equal(5.5, Entry(reopened, "b").ToResult().ResultValue);
        }
    }

    [AvaloniaFact]
    public void The_walk_along_the_chain_of_retests_stops_at_a_cycle()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var definition = new SuiteDefinition
            {
                Tests = new List<SuiteTest> { Reading("e"), Reading("a"), Numeric("b", "{test.a.result} + {test.e.result}", "20") }
            };
            var assignment = Assignment(definition);
            var first = SaveCompleted(unit, 30, Row("a", TestStatus.Fail, 9, ("x", "9")));
            var second = SaveCompleted(unit, 30, Row("a", TestStatus.Fail, 8, ("x", "8")));
            using (var c = db.Open())
            {
                Db.Execute(c, "UPDATE TestSessions SET RetestOfSessionID = $r WHERE ID = $id", ("$r", first.Id), ("$id", second.Id));
                Db.Execute(c, "UPDATE TestSessions SET RetestOfSessionID = $r WHERE ID = $id", ("$r", second.Id), ("$id", first.Id));
            }

            var retest = TestSessionFactory.CreateRetest(TestManager.GetSession(second.Id!.Value)!, NewDate, "Physicist", assignment)!;

            Assert.Empty(retest.CarriedResults);
        }
    }

    [AvaloniaFact]
    public void A_failed_test_not_in_the_suite_version_is_left_out_of_the_retest_with_a_notice()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var assignment = Assignment(new SuiteDefinition { Tests = new List<SuiteTest> { Reading("a") } });
            var original = SaveCompleted(unit, 30, Row("a", TestStatus.Fail, 9, ("x", "9")), Row("gone", TestStatus.Fail, 7, ("x", "7")));

            var retest = TestSessionFactory.CreateRetest(original, NewDate, "Physicist", assignment)!;

            Assert.Equal("a", Assert.Single(retest.Results).TestId);
            Assert.Equal("Not in this retest: Old gone. This test's suite version doesn't have them, so they can't be entered.", retest.StartNotice);
            var editor = Open(site, unit, assignment, retest);
            Assert.Equal(retest.StartNotice, editor.StartNotice);
            Entry(editor, "a").Inputs[0].Value = "3";
            Assert.Equal(TestStatus.Pass, editor.OverallResult);
            Assert.Equal("a", Assert.Single(editor.BuildSession(TestSession.Complete).Results).TestId);

            var onlyGone = SaveCompleted(unit, 30, Row("gone", TestStatus.Fail, 7, ("x", "7")));
            Assert.Null(TestSessionFactory.CreateRetest(onlyGone, NewDate, "Physicist", assignment));
        }
    }

    [AvaloniaFact]
    public void Saving_keeps_the_stamp_and_the_evaluated_limits()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit, Assignment(Chain()));
            Entry(editor, "a").Inputs[0].Value = "3";

            var built = editor.BuildSession(TestSession.Draft);

            Assert.Equal(30, built.SuiteVersionId);
            Assert.Equal(7, built.ReleaseId);
            Assert.Equal(AssignmentSources.Default, built.AssignmentSource);
            Assert.Equal("standard", built.ReportTemplate);
            Assert.Equal("CT annual survey", built.ProtocolName);
            Assert.Equal(3, built.ProtocolVersion);
            var a = built.Results.Single(r => r.TestId == "a");
            Assert.Equal(3, a.ResultValue);
            Assert.Equal(1, a.LimitMin);
            Assert.Equal(5, a.LimitMax);
            Assert.Equal("formula", a.Method);
        }
    }

    [AvaloniaFact]
    public void A_session_from_before_suites_keeps_working_through_the_protocol_path()
    {
        using var db = TestDatabase.Create();
        TestEnvironment.UseInvariantNumbers();
        var (site, unit) = db.AddSiteAndUnit();
        var protocol = TestProtocolService.For(unit.Modality)!;
        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, protocol);
        var hvl = Entry(editor, "hvl");

        hvl.Inputs[0].Value = "3.3";

        Assert.Null(hvl.SuiteTest);
        Assert.True(hvl.IsPass);

        var built = editor.BuildSession(TestSession.Draft);
        Assert.Null(built.SuiteVersionId);

        var reopened = new TestSessionEditorViewModel(new DialogManager(), site, unit, protocol, built);
        Assert.Null(Entry(reopened, "hvl").SuiteTest);
        Assert.Equal("3.3", Entry(reopened, "hvl").Inputs[0].Value);
        Assert.True(Entry(reopened, "hvl").IsPass);
    }
}
