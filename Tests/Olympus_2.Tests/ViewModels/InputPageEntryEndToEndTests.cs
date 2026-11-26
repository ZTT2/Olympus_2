using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

public sealed class InputPageEntryEndToEndTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly Sites _site;
    private readonly Units _unit;
    private readonly SuiteVersion _version;
    private readonly SuiteDefinition _definition;

    private const string Fixture = """
        {
          "format":"olympus-test-suite", "schemaVersion":4,
          "suite":{"modality":"CT","name":"P3 input pages"},
          "definition":{
            "pages":[
              {"id":"p","name":"Owned page","test":"a",
               "tables":[
                 {"id":"fixed","label":"Fixed table","rows":{"mode":"fixed","labels":["First","Second"]},
                  "columns":[{"id":"r","label":"Reading","kind":"reading"},
                    {"id":"filter","label":"Filter","kind":"choice","items":["A","B"],"defaults":["A","B"]},
                    {"id":"note","label":"Note","kind":"text"},
                    {"id":"yes","label":"Selected","kind":"calculated","formula":"{filter} = \"B\""}]},
                 {"id":"open","label":"Open table","rows":{"mode":"open","start":3,"maxRows":50},
                  "columns":[{"id":"r","label":"Open reading","kind":"reading"},{"id":"note","kind":"text"}]}
               ],"cells":[{"id":"c","label":"Cell","kind":"reading"}]},
              {"id":"q","name":"Shared page","cells":[{"id":"c","label":"Shared cell","kind":"reading"}]}
            ],
            "tests":[
              {"id":"a","name":"Owner","inputs":[],"formula":"{data.p.c}"},
              {"id":"b","name":"Reader","inputs":[],"formula":"{data.q.c}"},
              {"id":"c","name":"Dependent","inputs":[],"formula":"{test.b.result} + {data.q.c}"},
              {"id":"ap","name":"Applies","inputs":[],"formula":"{data.p.c}","applies":"{data.p.fixed.filter.1} != \"A\""}
            ]
          }
        }
        """;

    public InputPageEntryEndToEndTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        TestEnvironment.UseInvariantNumbers();
        (_site, _unit) = _db.AddSiteAndUnit();
        var read = SuiteJson.Read(Fixture);
        Assert.True(read.Ok, string.Join("; ", read.Errors));
        _version = SuiteManager.ImportDraft(read, "P3 fixture", replaceExistingDraft: true);
        _definition = SuiteDefinition.FromJson(_version.Definition);
    }
    public void Dispose() { GlobalConfig.currentUser = null; _db.Dispose(); }
    private SuiteAssignment Assignment(SuiteDefinition? definition = null) => new(_version, null, AssignmentSources.Default,
        null, null, null, SuiteManager.GetSuiteByModality("CT"), SuiteResolver.Resolve(definition ?? _definition, null, null));
    private TestSession New(SuiteAssignment assignment) => TestSessionFactory.NewFromSuite(_unit.id!.Value, "CT", "Annual survey", DateTime.Today, "Admin", assignment);
    private TestSessionEditorViewModel Open(SuiteAssignment assignment, TestSession session) =>
        new(new DialogManager(), _site, _unit, assignment.Resolved!, session);

    [AvaloniaFact]
    public void Import_to_trial_run_draws_both_table_kinds_and_saves_nothing()
    {
        var draft = new SuiteDraftViewModel(_version.Id, _definition);
        var before = CountSessions();
        var trial = draft.BuildTrialDialog(new DialogManager(), _unit);
        Assert.True(trial.IsTrial);
        var page = trial.InputPages.Single(p => p.Definition.Id == "p");
        Assert.Equal(2, page.Tables[0].Rows.Count);
        Assert.Equal(3, page.Tables[1].Rows.Count);
        page.Tables[0].PasteText("12\tB\tComment", 1, 1);
        Assert.Equal("Yes", page.Tables[0].Rows[0].Cells[3].Text);
        Assert.False(trial.Tests.Single(t => t.Definition.Id == "ap").SuiteResult!.NotApplicable);
        page.Cells[0].Text = "5";
        trial.SaveDraftCommand.Execute(null); trial.CompleteCommand.Execute(null);
        Assert.Null(trial.Result); Assert.Equal(before, CountSessions());
        Assert.DoesNotContain("@p#rev", trial.BuildSession(TestSession.Draft).Results[0].Inputs.Keys);
        Assert.DoesNotContain(SuiteValidator.Validate(_definition, forPublish: true), p => p.Code == "S425");
    }
    private static long CountSessions() { using var c = Db.Open(); return Db.ScalarLong(c, "SELECT COUNT(*) FROM TestSessions"); }

    [AvaloniaFact]
    public void Stamped_real_session_round_trips_owned_shared_and_applies_data()
    {
        var assignment = Assignment(); var editor = Open(assignment, New(assignment));
        var owned = editor.InputPages.Single(p => !p.IsShared);
        var shared = editor.InputPages.Single(p => p.IsShared);
        owned.Cells[0].Text = "8"; shared.Cells[0].Text = "4";
        owned.Tables[1].PasteText("12\tfirst\n13\tsecond", 3, 1);
        Assert.Equal(5, owned.Tables[1].Rows.Count);
        Assert.Equal(TestStatus.NotPerformed, editor.Tests.Single(t => t.Definition.Id == "ap").Status);
        editor.SaveDraftCommand.Execute(null);
        var stored = TestManager.GetSession(editor.Result!.Id!.Value)!;
        Assert.Equal(_version.Id, stored.SuiteVersionId);
        Assert.Equal("1", stored.Results.Single(r => r.TestId == "a").Inputs["@p#rev"]);
        foreach (var id in new[] { "b", "c" }) Assert.Equal("1", stored.Results.Single(r => r.TestId == id).Inputs["@q#rev"]);
        var reopened = Open(assignment, stored);
        Assert.Equal("13", reopened.InputPages[0].ToKeys()["@p.open.r#4"]);
        Assert.False(reopened.Tests.Single(t => t.Definition.Id == "ap").NotPerformed);
        Assert.Equal(8, reopened.Tests[0].Evaluation.Value);
    }

    private TestSession Previous()
    {
        var assignment = Assignment(); var source = New(assignment);
        source.Status = TestSession.Complete; source.TestDate = DateTime.Today.AddDays(-1);
        source.Results[0].Inputs = new() { ["@p.c"] = "7", ["@p.fixed.r#1"] = "9", ["@p.fixed.filter#1"] = "B", ["@p#rev"] = "3" };
        source.Results[1].Inputs = new() { ["@q.c"] = "2", ["@q#rev"] = "1" };
        source.Results[2].Inputs = new() { ["@q.c"] = "5", ["@q#rev"] = "2" };
        foreach (var result in source.Results) result.Status = TestStatus.Pass;
        source.Results[1].Status = TestStatus.Fail;
        TestManager.SaveSession(source);
        return source;
    }

    [AvaloniaFact]
    public void Start_from_last_obeys_labels_and_retest_copies_only_passed_dependants()
    {
        var source = Previous();
        var changed = SuiteDefinition.FromJson(_definition.ToJson());
        changed.Pages[0].Tables[0].Rows.Labels![0] = "Different";
        var start = TestSessionFactory.StartFromLast(_unit.id!.Value, DateTime.Today, "Admin", Assignment(changed))!;
        Assert.Equal("7", start.Results[0].Inputs["@p.c"]);
        Assert.DoesNotContain("@p.fixed.r#1", start.Results[0].Inputs.Keys);
        Assert.Contains("labels changed", start.StartNotice);
        Assert.All(start.Results.Where(r => r.TestId is "b" or "c"), r => Assert.Equal("5", r.Inputs["@q.c"]));
        Assert.DoesNotContain(start.Results.SelectMany(r => r.Inputs.Keys), k => k.EndsWith("#rev"));
        var retest = TestSessionFactory.CreateRetest(source, DateTime.Today, "Admin", Assignment())!;
        Assert.Empty(retest.Results.Single(r => r.TestId == "b").Inputs);
        Assert.Equal("5", retest.Results.Single(r => r.TestId == "c").Inputs["@q.c"]);
        Assert.DoesNotContain(retest.Results.SelectMany(r => r.Inputs.Keys), k => k.EndsWith("#rev"));
        Assert.Equal("2", source.Results[1].Inputs["@q.c"]);
    }

    [AvaloniaFact]
    public void Fill_from_previous_keeps_existing_cells_and_default_choices_and_has_one_notice()
    {
        Previous();
        var assignment = Assignment(); var session = New(assignment);
        session.Results[1].Inputs["@q.c"] = "99";
        var editor = Open(assignment, session);
        editor.FillFromPreviousCommand.Execute(null);
        Assert.Equal("7", editor.InputPages[0].ToKeys()["@p.c"]);
        Assert.Equal("A", editor.InputPages[0].Tables[0].Rows[0].Cells[1].Text);
        Assert.Equal("99", editor.InputPages[1].ToKeys()["@q.c"]);
        Assert.Contains("Copied", editor.InfoMessage);
        Assert.DoesNotContain("#rev", string.Join(" ", editor.InputPages.SelectMany(p => p.ToKeys().Keys)));
    }

    [AvaloniaFact]
    public void Fill_from_previous_after_a_partial_retest_fills_the_pages_of_the_tests_it_did_not_hold()
    {
        var source = Previous();
        var assignment = Assignment();
        var retest = New(assignment);
        retest.Status = TestSession.Complete; retest.RetestOfSessionId = source.Id; retest.AssignmentSource = AssignmentSources.Retest;
        retest.Results = retest.Results.Where(r => r.TestId == "b").ToList();
        retest.Results[0].Inputs = new() { ["@q.c"] = "6", ["@q#rev"] = "4" };
        retest.Results[0].Status = TestStatus.Pass;
        TestManager.SaveSession(retest);

        var editor = Open(assignment, New(assignment));
        editor.FillFromPreviousCommand.Execute(null);

        Assert.Equal("7", editor.InputPages.Single(p => !p.IsShared).ToKeys()["@p.c"]);
        Assert.Equal("6", editor.InputPages.Single(p => p.IsShared).ToKeys()["@q.c"]);
    }

    [AvaloniaTheory]
    [InlineData("{data.p.c}", "E314")]
    [InlineData("mean({data.p.open.r})", "E316")]
    [InlineData("{data.p.open.r.2}", "E318")]
    [InlineData("{data.p.fixed.r.2}", "E315")]
    public void Entry_markers_identify_the_empty_cell_table_or_gap(string formula, string code)
    {
        var definition = SuiteDefinition.FromJson(_definition.ToJson());
        definition.Tests[0].Formula = formula;
        if (code == "E315") definition.Pages[0].Tables[0].Columns.Add(new() { Id = "other", Kind = PageColumn.Reading });
        var assignment = Assignment(definition); var session = New(assignment);
        if (code == "E315") session.Results[0].Inputs["@p.fixed.other#2"] = "1";
        if (code == "E318") session.Results[0].Inputs["@p.open.r#3"] = "4";
        session.Results[0].Inputs["@p.fixed.r#1"] = "1";
        var editor = Open(assignment, session);
        var page = editor.InputPages[0];
        Assert.Equal(code, editor.Tests[0].SuiteResult!.Error!.Code);
        switch (code)
        {
            case "E314": Assert.Contains(code, page.Cells[0].Error); break;
            case "E315": Assert.Contains(code, page.Tables[0].Rows[1].Cells[0].Error); Assert.Empty(page.Tables[0].Rows[0].Cells[0].Error); break;
            case "E316": Assert.Contains("No rows entered", page.Tables[1].Note); break;
            case "E318": Assert.Contains(code, page.Tables[1].Rows[1].Error); break;
        }
    }

    [AvaloniaTheory]
    [InlineData("E307")]
    [InlineData("E311")]
    public void Computed_not_performed_readers_keep_their_shared_page_writable(string cause)
    {
        var definition = SuiteDefinition.FromJson(_definition.ToJson());
        if (cause == "E311") definition.Tests[1].When = "1 = 2";
        var assignment = Assignment(definition); var editor = Open(assignment, New(assignment));
        if (cause == "E307") editor.Tests.Single(t => t.Definition.Id == "b").NotPerformed = true;
        var reader = editor.Tests.Single(t => t.Definition.Id == "c");
        Assert.Equal(TestStatus.NotPerformed, reader.Status);
        Assert.Equal(cause, reader.SuiteResult!.Error!.Code);
        editor.InputPages.Single(p => p.IsShared).Cells[0].Text = "6";
        editor.SaveDraftCommand.Execute(null);
        Assert.Equal("6", editor.Result!.Results.Single(r => r.TestId == "c").Inputs["@q.c"]);
        Assert.Equal("1", editor.Result.Results.Single(r => r.TestId == "c").Inputs["@q#rev"]);
    }
}
