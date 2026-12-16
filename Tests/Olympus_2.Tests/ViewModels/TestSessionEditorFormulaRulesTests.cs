using Avalonia.Headless.XUnit;
using System.Text.Json.Nodes;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Olympus_2.Tests.Reporting;
using Olympus_2.ViewModels;
using ShadUI;
using TestResult = Olympus_2.Models.Testing.TestResult;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Formula rules of a stored test session (WP-69, architecture.md D139). A signed test session saved before the rules changed
/// (<c>FormulaRules</c> NULL) shows, resolves its test list, calculates its page cells, exports its CSV and reports exactly as it did,
/// for the edge cases of A07-05 (comparison tolerance), A07-06 (and / or) and A07-09 (repeated constants); an amendment re-evaluates it
/// with the revised rules, naming the results that change first; a new test session uses and saves the revised rules.
/// </summary>
public sealed class TestSessionEditorFormulaRulesTests
{
    private static readonly DateTime SignedDate = new(2026, 3, 12);

    private static SuiteTest Test(string id, string name, string formula = "{x}", string? max = "10", string? pass = null, bool input = true) => new()
    {
        Id = id, Name = name, Section = "Section", Formula = formula, Decimals = 3,
        Inputs = input ? new List<SuiteInput> { new() { Id = "x", Label = "x" } } : new List<SuiteInput>(),
        Limits = pass is null ? new SuiteLimits { Min = "0", Max = max } : new SuiteLimits { Pass = pass }
    };

    /// <summary>
    /// One test per edge case; the comments give the original and the revised answer. <paramref name="added"/> adds a test that only the
    /// revised rules keep; <paramref name="conditions"/> false drops the two conditions, so both rules give the same test list.
    /// </summary>
    private static SuiteDefinition Definition(bool added = false, bool conditions = true)
    {
        var definition = new SuiteDefinition
        {
            Constants = { new SuiteConstant { Id = "k", Value = 5 }, new SuiteConstant { Id = "k", Value = 10 }, new SuiteConstant { Id = "tiny", Value = 1e-10 } },
            Pages = { new SuitePage { Id = "p", Name = "Page", Cells = { new PageCell { Id = "c", Label = "C", Kind = PageColumn.Calculated, Formula = "{const.k}" } } } },
            Tests =
            {
                Test("lt", "Less than", pass: "{x} < 1"),                                // A07-05: exact < passes 0.999999999999; one tolerance fails it
                Test("or", "Either side", pass: "{x} > 0 or 1 / 0 > 0"),               // A07-06: E302 (Incomplete); short-circuit passes
                Test("ap", "Applies"),                                                   // A07-09: applies read the last k (10): Not performed; then the first (5)
                Test("pc", "Page cell", "{data.p.c}", "20", input: false),               // A07-09: the page cell read 10; then 5
                Test("wn", "Tiny when"),                                                 // A07-05: 1e-10 = 0 held; then it does not: left out
                Test("wa", "And when")                                                   // A07-06: E310 on the right kept it with a notice; then left out
            }
        };
        definition.Tests[2].Applies = "{const.k} = 5";
        if (conditions)
        {
            definition.Tests[4].When = "{const.tiny} = 0";
            definition.Tests[5].When = "{const.k} > 7 and {unit.nothing} = 1";
        }

        if (added)
        {
            var only = Test("ad", "Added when");                                  // A07-05: 1e-10 != 0 failed: left out; then it holds
            only.When = "{const.tiny} != 0";
            definition.Tests.Add(only);
        }

        return definition;
    }

    private static TestResult Row(string id, string name, string status, double? value, string? x = "3")
    {
        var row = new TestResult { TestId = id, TestName = name, Section = "Section", Method = "formula", ResultValue = value, Status = status, Decimals = 3 };
        if (x is not null) row.Inputs["x"] = x;
        return row;
    }

    private static SuiteVersion StoreVersion(SuiteDefinition definition)
    {
        var suite = SuiteManager.GetSuites().First();
        var version = SuiteManager.CreateDraft(suite.Id, null, replaceExistingDraft: true);
        SuiteManager.SaveDraft(version.Id, definition);
        return version;
    }

    /// <summary>A signed test session stored by the build before WP-69: its results as the original rules gave them, FormulaRules NULL.</summary>
    private static TestSession OldSignedSession(Units unit, SuiteDefinition? definition = null, bool sign = true, TestResult[]? results = null)
    {
        var version = StoreVersion(definition ?? Definition());
        var session = new TestSession
        {
            UnitId = unit.id!.Value, UnitType = "CT", ProtocolName = "CT annual survey", TestDate = SignedDate, TestType = "Annual survey",
            Status = TestSession.Complete, SuiteVersionId = version.Id, AssignmentSource = AssignmentSources.Default,
            Results = results?.ToList() ?? new List<TestResult>
            {
                Row("lt", "Less than", TestStatus.Pass, 1, "0.999999999999"), Row("or", "Either side", TestStatus.Incomplete, null),
                Row("ap", "Applies", TestStatus.NotPerformed, null), Row("pc", "Page cell", TestStatus.Pass, 10, null),
                Row("wn", "Tiny when", TestStatus.Pass, 3), Row("wa", "And when", TestStatus.Pass, 3)
            }
        };
        TestManager.SaveSession(session);
        if (sign) TestManager.Sign(session.Id!.Value, "Tester", "PhD", SignedDate);
        Db.Execute("UPDATE TestSessions SET FormulaRules = NULL WHERE ID = $id", ("$id", session.Id));
        return TestManager.GetSession(session.Id!.Value)!;
    }

    private static int? StoredRules(int id) => Db.Query("SELECT FormulaRules FROM TestSessions WHERE ID = $id", r => r.Int(0), ("$id", id)).Single();

    private static TestEntryViewModel Entry(TestSessionEditorViewModel editor, string id) => editor.Tests.Single(t => t.Definition.Id == id);

    private static string PrintedCell(TestSession session, ResolvedSuite suite)
    {
        var pages = ReportContextBuilder.PagesOf(new[] { ReportTestContext.Block("readings", "{}", "r1") }, session, suite);
        var page = Assert.Single(new ReportContext { Pages = pages }.PagesFor("r1", "pc"));
        return Assert.Single(page.Cells).Value;
    }

    [AvaloniaFact]
    public void An_old_signed_test_session_shows_resolves_calculates_and_reports_as_it_was_signed()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var session = OldSignedSession(unit);
            Assert.Null(session.FormulaRules);
            Assert.Equal(FormulaRuleSet.Original, session.Rules);

            // Its test list: the conditions as they were.
            var suite = ReleaseManager.AssignmentFor(session)!.Resolved!;
            Assert.Equal(new[] { "lt", "or", "ap", "pc", "wn", "wa" }, suite.TestList.Select(t => t.Id));
            Assert.Contains(suite.Notices, n => n.Contains("'And when'", StringComparison.Ordinal));

            // Shown in the testing dialog as signed.
            var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, suite, session);
            Assert.Equal(new[] { TestStatus.Pass, TestStatus.Incomplete, TestStatus.NotPerformed, TestStatus.Pass, TestStatus.Pass, TestStatus.Pass },
                editor.Tests.Select(t => t.Status));
            Assert.Equal("E302", Entry(editor, "or").SuiteResult!.Error!.Code);
            Assert.Equal(10, Entry(editor, "pc").SuiteResult!.StoredValue);
            foreach (var stored in session.Results) Assert.Equal(stored.Status, Entry(editor, stored.TestId).Status);

            // Its page cell, in the dialog's CSV export and in the report.
            Assert.Equal("10.00", PageCsvRows.PageCells(Assert.Single(editor.InputPages))[1][1]);
            Assert.StartsWith("10", PrintedCell(session, suite));

            // A report block's condition, as it was: 0 = 1e-10 held, and the right side of "and" was evaluated (an error keeps the block).
            var context = new ReportContext { Session = session };
            Assert.True(ReportRenderer.WhenHolds(new ReportBlock { Type = "text", Id = "a", When = "{session.failCount} = 0.0000000001" }, context));
            Assert.True(ReportRenderer.WhenHolds(new ReportBlock { Type = "text", Id = "b", When = "not {session.isSigned} and {session.nothing} = 1" }, context));
        }
    }

    [AvaloniaFact]
    public void Opening_an_old_signed_test_session_names_the_results_an_amendment_would_change()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var session = OldSignedSession(unit);
            var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, ReleaseManager.AssignmentFor(session)!.Resolved!, session);

            var notice = editor.InfoMessage!;
            Assert.StartsWith("Saving an amendment re-evaluates this test with the current formula rules", notice);
            foreach (var name in new[] { "Less than", "Either side", "Applies", "Page cell" }) Assert.Contains(name + ":", notice);
            Assert.DoesNotContain("Tiny when:", notice);
            Assert.Contains("Pass → ", notice);
            Assert.Contains("leaves out Tiny when, And when", notice);   // the test list changes too (WP-69 review F1)
            Assert.Contains("Page › C: 10.00 → 5.00", notice);           // and the calculated page cell (F3)
            Assert.Equal(TestStatus.Pass, Entry(editor, "lt").Status);   // nothing shown changes until the amendment is saved
            Assert.Null(StoredRules(session.Id!.Value));
        }
    }

    [AvaloniaFact]
    public void Saving_an_amendment_re_evaluates_with_the_revised_rules_and_records_them()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var session = OldSignedSession(unit);
            var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, ReleaseManager.AssignmentFor(session)!.Resolved!, session);
            TestSessionEditorViewModel? next = null;
            editor.Replaced += replacement => next = replacement;

            editor.AmendmentReason = "Re-checked the readings";
            editor.CompleteCommand.Execute(null);

            // The revised rules leave out two tests: nothing is saved yet, and the dialog reopens on the revised test list.
            Assert.NotNull(next);
            Assert.Null(StoredRules(session.Id!.Value));
            Assert.Equal(1, TestManager.GetSession(session.Id.Value)!.Version);
            Assert.Equal(new[] { "lt", "or", "ap", "pc" }, next!.Tests.Select(t => t.Definition.Id));
            Assert.Contains("leaves out Tiny when, And when", next.InfoMessage);
            Assert.Equal("Re-checked the readings", next.AmendmentReason);
            Assert.True(next.HasUnsavedChanges);
            Assert.Equal(TestStatus.Fail, Entry(next, "lt").Status);   // shown with the revised rules before it is saved

            next.CompleteCommand.Execute(null);

            Assert.False(next.HasValidationMessage, next.ValidationMessage);
            var saved = TestManager.GetSession(session.Id.Value)!;
            Assert.Equal(2, StoredRules(session.Id.Value));
            Assert.Equal(2, saved.Version);
            Assert.Equal(FormulaRuleSet.Revised, saved.Rules);
            string Status(string id) => saved.Results.Single(r => r.TestId == id).Status;
            Assert.Equal(TestStatus.Fail, Status("lt"));
            Assert.Equal(TestStatus.Pass, Status("or"));
            Assert.Equal(TestStatus.Pass, Status("ap"));
            Assert.Equal(5, saved.Results.Single(r => r.TestId == "pc").ResultValue);

            var suite = ReleaseManager.AssignmentFor(saved)!.Resolved!;
            Assert.Equal(new[] { "wn", "wa" }, suite.LeftOutIds);
            Assert.Equal(next.Tests.Select(t => t.Definition.Id), suite.TestList.Select(t => t.Id));   // reopens with the tests amended
            Assert.StartsWith("5", PrintedCell(saved, suite));
            var context = new ReportContext { Session = new TestSession { Status = TestSession.Complete, SignedDate = SignedDate, FormulaRules = saved.FormulaRules } };
            Assert.False(ReportRenderer.WhenHolds(new ReportBlock { Type = "text", Id = "a", When = "{session.failCount} = 0.0000000001" }, context));
            Assert.False(ReportRenderer.WhenHolds(new ReportBlock { Type = "text", Id = "b", When = "not {session.isSigned} and {session.nothing} = 1" }, context));
        }
    }

    [AvaloniaFact]
    public void A_new_test_session_uses_the_revised_rules_and_saves_them()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var definition = Definition();
            var version = StoreVersion(definition);
            var assignment = new SuiteAssignment(SuiteManager.GetVersion(version.Id)!, new Release { Id = 7, Name = "Spring", ReportTemplate = "standard" },
                AssignmentSources.Default, null, null, null, new TestSuite { Name = "CT annual survey" }, SuiteResolver.Resolve(definition, null, null));
            var session = TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", SignedDate, "Physicist", assignment);
            Assert.Equal(FormulaRuleSets.NewestStored, session.FormulaRules);
            var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, assignment.Resolved!, session);

            Assert.Equal(new[] { "lt", "or", "ap", "pc" }, editor.Tests.Select(t => t.Definition.Id));   // wn and wa are left out
            Entry(editor, "lt").Inputs[0].Value = "0.999999999999";
            Entry(editor, "or").Inputs[0].Value = "3";
            Entry(editor, "ap").Inputs[0].Value = "3";
            Assert.Equal(TestStatus.Fail, Entry(editor, "lt").Status);
            Assert.Equal(TestStatus.Pass, Entry(editor, "or").Status);
            Assert.Equal(TestStatus.Pass, Entry(editor, "ap").Status);
            Assert.Equal(5, Entry(editor, "pc").SuiteResult!.StoredValue);
            Assert.Null(editor.InfoMessage);

            editor.SaveDraftCommand.Execute(null);

            Assert.False(editor.HasValidationMessage, editor.ValidationMessage);
            Assert.Equal(2, StoredRules(editor.Result!.Id!.Value));
            Assert.Equal(2, TestManager.GetSession(editor.Result.Id.Value)!.FormulaRules);
        }
    }

    [AvaloniaFact]
    public void A_test_the_revised_rules_add_is_shown_and_entered_before_the_amendment_is_saved()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var session = OldSignedSession(unit, Definition(added: true));
            var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, ReleaseManager.AssignmentFor(session)!.Resolved!, session);
            Assert.DoesNotContain(editor.Tests, t => t.Definition.Id == "ad");
            Assert.Contains("adds Added when", editor.InfoMessage);
            TestSessionEditorViewModel? next = null;
            editor.Replaced += replacement => next = replacement;

            editor.AmendmentReason = "Re-checked the readings";
            editor.CompleteCommand.Execute(null);

            Assert.NotNull(next);
            Assert.Equal(new[] { "lt", "or", "ap", "pc", "ad" }, next!.Tests.Select(t => t.Definition.Id));
            Assert.Contains("adds Added when", next.InfoMessage);
            Entry(next, "ad").Inputs[0].Value = "4";
            next.CompleteCommand.Execute(null);

            Assert.False(next.HasValidationMessage, next.ValidationMessage);
            var saved = TestManager.GetSession(session.Id!.Value)!;
            Assert.Equal(TestStatus.Pass, saved.Results.Single(r => r.TestId == "ad").Status);
            Assert.Equal(next.Tests.Select(t => t.Definition.Id), ReleaseManager.AssignmentFor(saved)!.Resolved!.TestList.Select(t => t.Id));
        }
    }

    [AvaloniaFact]
    public void A_failed_amendment_save_goes_back_to_the_stored_rules()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var session = OldSignedSession(unit, Definition(conditions: false));
            var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, ReleaseManager.AssignmentFor(session)!.Resolved!, session);
            TestSessionEditorViewModel? next = null;
            editor.Replaced += replacement => next = replacement;
            Db.Execute("DELETE FROM TestSessions WHERE ID = $id", ("$id", session.Id));   // the save fails: the test no longer exists

            editor.AmendmentReason = "Re-checked the readings";
            editor.CompleteCommand.Execute(null);

            Assert.Null(next);   // the same test list under both rules
            Assert.Contains("Could not save the test", editor.ValidationMessage);
            Assert.Equal(FormulaRuleSet.Original, editor.Rules);
            Assert.Equal(TestStatus.Pass, Entry(editor, "lt").Status);
            Assert.Equal(10, Entry(editor, "pc").SuiteResult!.StoredValue);
            Assert.Null(editor.BuildSession(TestSession.Complete).FormulaRules);   // what Export PDF reports
        }
    }

    [AvaloniaFact]
    public void Re_saving_an_unsigned_complete_old_test_session_keeps_the_original_rules()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var session = OldSignedSession(unit, sign: false);
            var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, ReleaseManager.AssignmentFor(session)!.Resolved!, session);
            Assert.Null(editor.InfoMessage);

            editor.CompleteCommand.Execute(null);

            Assert.False(editor.HasValidationMessage, editor.ValidationMessage);
            Assert.Null(StoredRules(session.Id!.Value));
            var saved = TestManager.GetSession(session.Id.Value)!;
            foreach (var stored in session.Results)
            {
                var row = saved.Results.Single(r => r.TestId == stored.TestId);
                Assert.Equal(stored.Status, row.Status);
                Assert.Equal(stored.ResultValue, row.ResultValue);
            }
        }
    }

    [AvaloniaFact]
    public async Task Reports_and_the_client_report_viewer_read_the_test_list_with_the_session_rules()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var id = OldSignedSession(unit).Id!.Value;
            // A layout whose block shows only when 0 = 1e-10 holds: under the original rules.
            var template = ReportTemplateManager.CreateTemplate("Rules " + Guid.NewGuid().ToString("N"), "Any", null);
            var draft = ReportTemplateManager.CreateDraft(template.Id, null);
            var layout = new ReportLayout();
            layout.Body.Add(new ReportBlock { Type = "text", Id = "b1", When = "{session.failCount} = 0.0000000001", Props = new JsonObject { ["text"] = "Kept by the original rules" } });
            ReportTemplateManager.SaveDraft(draft.Id, layout);
            Assert.True(ReportTemplateManager.Publish(draft.Id, "Rules test").Published);
            Db.Execute("UPDATE TestSessions SET TemplateVersionID = $v WHERE ID = $id", ("$v", draft.Id), ("$id", id));

            var session = TestManager.GetSession(id)!;
            Assert.Equal(new[] { "lt", "or", "ap", "pc", "wn", "wa" }, TestReportService.ProtocolFor(session)!.Tests.Select(t => t.Id));
            var revised = TestManager.GetSession(id)!;
            revised.FormulaRules = 2;
            Assert.Equal(new[] { "lt", "or", "ap", "pc" }, TestReportService.ProtocolFor(revised)!.Tests.Select(t => t.Id));

            var previous = GlobalConfig.currentUser;
            try
            {
                GlobalConfig.currentUser = AddAccount("client", AccessLevels.Client);
                var viewer = new UnitTestingViewModel(new DialogManager(), readOnly: true, (_, _, _) => { });
                Assert.Contains("Kept by the original rules", Text(await viewer.CreateReportPdfAsync(site, unit, session)));
                Db.Execute("UPDATE TestSessions SET FormulaRules = 2 WHERE ID = $id", ("$id", id));   // a signed test's report reads the stored test
                Assert.DoesNotContain("Kept by the original rules", Text(await viewer.CreateReportPdfAsync(site, unit, session)));
            }
            finally { GlobalConfig.currentUser = previous; }
        }
    }

    [AvaloniaFact]
    public async Task A_test_session_saved_with_newer_rules_opens_read_only_cannot_be_saved_and_reports_with_a_note()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var id = OldSignedSession(unit).Id!.Value;
            Db.Execute("UPDATE TestSessions SET FormulaRules = 3 WHERE ID = $id", ("$id", id));   // saved by a newer Olympus, over sync
            var session = TestManager.GetSession(id)!;
            Assert.True(session.HasNewerRules);
            Assert.Equal(FormulaRuleSet.Revised, session.Rules);

            var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, ReleaseManager.AssignmentFor(session)!.Resolved!, session);
            Assert.True(editor.IsReadOnly);
            Assert.Equal(FormulaRuleSets.NewerRulesText, editor.InfoMessage);

            session.AmendmentReason = "Corrected a reading";
            var refused = Assert.Throws<InvalidOperationException>(() => TestManager.SaveSession(session));
            Assert.Equal(FormulaRuleSets.NewerRulesText, refused.Message);
            Assert.Equal(3, StoredRules(id));

            var pdf = await TestReportService.GeneratePdfAsync(site, unit, TestManager.GetSession(id)!, new RenderOptions(), CancellationToken.None);
            Assert.Contains("evaluated with newer formula rules", Text(pdf));
        }
    }

    /// <summary>Stored rows whose tests the revised rules keep all pass with them; Tiny when, which they leave out, failed.</summary>
    private static TestResult[] RowsWithFailedLeftOut() => new[]
    {
        Row("lt", "Less than", TestStatus.Pass, 0.5, "0.5"), Row("or", "Either side", TestStatus.Incomplete, null),
        Row("ap", "Applies", TestStatus.NotPerformed, null), Row("pc", "Page cell", TestStatus.Pass, 10, null),
        Row("wn", "Tiny when", TestStatus.Fail, 30, "30"), Row("wa", "And when", TestStatus.Pass, 3)
    };

    [AvaloniaFact]
    public async Task An_amendment_keeps_the_stored_rows_of_tests_the_revised_rules_leave_out_without_counting_them()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var session = OldSignedSession(unit, results: RowsWithFailedLeftOut());
            Assert.Equal(TestStatus.Fail, session.OverallResult);
            var stored = session.Results.Single(r => r.TestId == "wn");
            Db.Execute("DELETE FROM TestIssues WHERE SessionID = $s", ("$s", session.Id));   // its follow-up from the signed save: resolved
            var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, ReleaseManager.AssignmentFor(session)!.Resolved!, session);
            TestSessionEditorViewModel? next = null;
            editor.Replaced += replacement => next = replacement;
            Entry(editor, "wn").Inputs[0].Value = "4";   // an edit to a test the amendment leaves out: the stored row is kept, not this

            editor.AmendmentReason = "Re-checked the readings";
            editor.CompleteCommand.Execute(null);
            Assert.Equal(TestStatus.Pass, next!.Summary.OverallResult);
            Assert.Equal(0, next.Summary.FailCount);
            next.CompleteCommand.Execute(null);

            Assert.False(next.HasValidationMessage, next.ValidationMessage);
            var saved = TestManager.GetSession(session.Id!.Value)!;
            Assert.Equal(TestStatus.Pass, saved.OverallResult);   // as the dialog's summary showed it
            var kept = saved.Results.Single(r => r.TestId == "wn");
            Assert.Equal((stored.TestName, stored.Section, stored.Method, stored.ResultValue, stored.ResultUnit, stored.Decimals, stored.Status, stored.LimitMin, stored.LimitMax, stored.Notes),
                (kept.TestName, kept.Section, kept.Method, kept.ResultValue, kept.ResultUnit, kept.Decimals, kept.Status, kept.LimitMin, kept.LimitMax, kept.Notes));
            Assert.Equal(stored.Inputs.OrderBy(p => p.Key), kept.Inputs.OrderBy(p => p.Key));
            Assert.Equal("30", kept.Inputs["x"]);
            Assert.Empty(Db.Query("SELECT TestID FROM TestIssues WHERE SessionID = $s", r => r.Str(0), ("$s", session.Id)));   // the amendment opens none for it
            Assert.Equal(new[] { (string?)null, "2" }, Db.Query("SELECT OldValue, NewValue FROM AuditLog WHERE Entity = 'TestSession' AND EntityID = $id AND Field = 'FormulaRules'",
                r => new[] { r.Str(0), r.Str(1) }, ("$id", session.Id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture))).Single());

            // Every report block, counter and token reads the counted rows only.
            var context = await ReportContextBuilder.CreateAsync(site, unit, saved, new ReportLayout(), CancellationToken.None);
            Assert.DoesNotContain(context.Session.Results, r => r.TestId is "wn" or "wa");
            Assert.Equal(TestStatus.Pass, context.Session.OverallResult);
            Assert.True(ReportRenderer.WhenHolds(new ReportBlock { Type = "text", Id = "a", When = "{session.failCount} = 0" }, context));
            var text = Text(await TestReportService.GeneratePdfAsync(site, unit, saved, new RenderOptions(), CancellationToken.None));
            Assert.Contains("Less than", text);
            Assert.DoesNotContain("Tiny when", text);

            // A later amendment keeps it as it is, still not counted.
            var again = new TestSessionEditorViewModel(new DialogManager(), site, unit, ReleaseManager.AssignmentFor(saved)!.Resolved!, saved);
            Assert.Equal(TestStatus.Pass, again.BuildSession(TestSession.Complete).OverallResult);
            again.AmendmentReason = "Second check";
            again.SessionNotes = "Checked";
            again.CompleteCommand.Execute(null);
            Assert.False(again.HasValidationMessage, again.ValidationMessage);
            var second = TestManager.GetSession(session.Id.Value)!;
            Assert.Equal(3, second.Version);
            Assert.Equal(TestStatus.Pass, second.OverallResult);
            Assert.Equal("30", second.Results.Single(r => r.TestId == "wn").Inputs["x"]);
            Assert.Null(TestSessionFactory.CreateRetest(second, DateTime.Today));   // nothing it counts failed
        }
    }

    [AvaloniaFact]
    public void After_an_amendment_the_csv_export_start_from_last_and_counts_leave_out_the_kept_rows_and_its_follow_up_stays_open()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var session = OldSignedSession(unit, results: RowsWithFailedLeftOut());   // its signed save opened a follow-up for Tiny when
            var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, ReleaseManager.AssignmentFor(session)!.Resolved!, session);
            Assert.Contains("Tiny when's open follow-up stays open", editor.InfoMessage);
            TestSessionEditorViewModel? next = null;
            editor.Replaced += replacement => next = replacement;
            editor.AmendmentReason = "Re-checked the readings";
            editor.CompleteCommand.Execute(null);
            Assert.Contains("Tiny when's open follow-up stays open", next!.InfoMessage);
            next.CompleteCommand.Execute(null);
            Assert.False(next.HasValidationMessage, next.ValidationMessage);

            Assert.Contains("Less than", CsvWriter.Results(new[] { unit.id!.Value }));
            Assert.DoesNotContain("Tiny when", CsvWriter.Results(new[] { unit.id!.Value }));
            Assert.Equal((0, 0), TestManager.CountStoredResults(new[] { "wn" }));
            Assert.Equal((1, 1), TestManager.CountStoredResults(new[] { "lt" }));
            var latest = LatestResults.For(unit.id.Value, ReleaseManager.AssignmentFor(session)!.Resolved)!;
            Assert.NotNull(latest.Find("lt"));
            Assert.Null(latest.Find("wn"));
            // The follow-up is not closed for it: the physicist decides.
            Assert.Equal(new[] { "wn" }, Db.Query("SELECT TestID FROM TestIssues WHERE SessionID = $s AND ResolvedDate IS NULL", r => r.Str(0), ("$s", session.Id)));
        }
    }

    [AvaloniaFact]
    public void A_unit_with_a_test_session_saved_with_newer_rules_cannot_be_deleted()
    {
        var (db, _, unit) = Setup();
        using (db)
        {
            var id = OldSignedSession(unit, sign: false).Id!.Value;
            Db.Execute("UPDATE TestSessions SET FormulaRules = 3 WHERE ID = $id", ("$id", id));

            var refused = Assert.Throws<InvalidOperationException>(() => EquipmentManager.DeleteUnit(unit.id));
            Assert.Contains(unit.SerialNumber!, refused.Message);
            Assert.Contains("newer formula rules", refused.Message);
            Assert.NotNull(TestManager.GetSession(id));
            Assert.Single(Db.Query("SELECT ID FROM Units WHERE ID = $id", r => r.Int(0), ("$id", unit.id)));
        }
    }

    [AvaloniaFact]
    public void A_test_session_saved_with_newer_rules_cannot_be_signed_deleted_or_retested()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var id = OldSignedSession(unit, sign: false, results: RowsWithFailedLeftOut()).Id!.Value;
            Db.Execute("UPDATE TestSessions SET FormulaRules = 3 WHERE ID = $id", ("$id", id));   // saved by a newer Olympus, over sync
            var session = TestManager.GetSession(id)!;
            var toasts = new List<string>();
            var testing = new UnitTestingViewModel(new DialogManager(), false, (_, message, _) => toasts.Add(message));
            testing.Load(unit, site);
            testing.SelectedSession = session;

            Assert.False(testing.CanSign);
            Assert.Equal(FormulaRuleSets.NewerRulesText, Assert.Throws<InvalidOperationException>(() => TestManager.Sign(id, "Tester", "PhD")).Message);
            Assert.Equal(FormulaRuleSets.NewerRulesText, Assert.Throws<InvalidOperationException>(() => TestManager.DeleteSession(id)).Message);
            Assert.Equal(FormulaRuleSets.NewerRulesText, Assert.Throws<InvalidOperationException>(() => TestSessionFactory.CreateRetest(session, DateTime.Today)).Message);
            var assignment = ReleaseManager.AssignmentFor(session, AssignmentSources.Retest, FormulaRuleSets.Newest)!;
            Assert.Equal(FormulaRuleSets.NewerRulesText,
                Assert.Throws<InvalidOperationException>(() => TestSessionFactory.CreateRetest(session, DateTime.Today, null, assignment)).Message);
            testing.RetestCommand.Execute(null);
            Assert.Contains(FormulaRuleSets.NewerRulesText, toasts);

            var after = TestManager.GetSession(id)!;
            Assert.False(after.IsSigned);
            Assert.Equal(3, StoredRules(id));
        }
    }

    [AvaloniaFact]
    public void A_failure_opening_the_follow_ups_of_an_amendment_saves_nothing_and_goes_back_to_the_stored_rules()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var session = OldSignedSession(unit, Definition(conditions: false));
            var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, ReleaseManager.AssignmentFor(session)!.Resolved!, session);
            Db.Execute("DROP TABLE TestIssues");   // the follow-ups are opened in the save's transaction (WP-68): the whole save fails

            editor.AmendmentReason = "Re-checked the readings";
            editor.CompleteCommand.Execute(null);

            Assert.StartsWith("Could not save the test", editor.ValidationMessage);
            Assert.Null(StoredRules(session.Id!.Value));
            Assert.Equal(1, TestManager.GetSession(session.Id.Value)!.Version);
            Assert.Equal(FormulaRuleSet.Original, editor.Rules);   // back on what is stored
            Assert.Equal(TestStatus.Pass, Entry(editor, "lt").Status);
            Assert.Null(editor.BuildSession(TestSession.Complete).FormulaRules);   // what Export PDF reports
        }
    }

    [AvaloniaFact]
    public void A_failure_linking_the_retest_after_the_amendment_is_saved_keeps_the_dialog_on_the_saved_rules()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var original = new TestSession
            {
                UnitId = unit.id!.Value, UnitType = "CT", ProtocolName = "CT annual survey", TestDate = SignedDate.AddDays(-30),
                TestType = "Annual survey", Status = TestSession.Complete, Results = { Row("lt", "Less than", TestStatus.Fail, 2) }
            };
            TestManager.SaveSession(original);   // opens a follow-up for the retest to link
            var stored = OldSignedSession(unit, Definition(conditions: false));
            Db.Execute("UPDATE TestSessions SET RetestOfSessionID = $o WHERE ID = $id", ("$o", original.Id), ("$id", stored.Id));
            var session = TestManager.GetSession(stored.Id!.Value)!;
            var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, ReleaseManager.AssignmentFor(session)!.Resolved!, session);
            // The retest link is the only step after the save has committed; make it fail.
            Db.Execute("CREATE TRIGGER FailLinks BEFORE UPDATE ON TestIssues BEGIN SELECT RAISE(ABORT, 'link failed'); END;");

            editor.AmendmentReason = "Re-checked the readings";
            editor.CompleteCommand.Execute(null);

            Assert.StartsWith("The test was saved", editor.ValidationMessage);
            Assert.Equal(2, StoredRules(session.Id!.Value));
            Assert.Equal(2, TestManager.GetSession(session.Id.Value)!.Version);
            Assert.Equal(FormulaRuleSet.Revised, editor.Rules);   // what is stored now
            Assert.Equal(TestStatus.Fail, Entry(editor, "lt").Status);
            Assert.Equal(2, editor.BuildSession(TestSession.Complete).FormulaRules);   // what Export PDF reports
            Assert.False(editor.HasUnsavedChanges);

            editor.CompleteCommand.Execute(null);   // not the same amendment a second time
            Assert.Equal(2, TestManager.GetSession(session.Id.Value)!.Version);
        }
    }

    [Fact]
    public void A_test_session_has_no_rules_until_a_factory_gives_it_the_newest()
    {
        Assert.Null(new TestSession().FormulaRules);
        var original = new TestSession { Id = 4, Status = TestSession.Complete, Results = { Row("lt", "Less than", TestStatus.Fail, 2) } };
        Assert.Equal(FormulaRuleSets.NewestStored, TestSessionFactory.CreateRetest(original, DateTime.Today)!.FormulaRules);
    }

    private static string Text(byte[] pdf) => string.Join(" ", string.Join(" ", PdfText.PageTexts(pdf)).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
