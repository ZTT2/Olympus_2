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

public class TestSessionEditorPagesTests
{
    internal static ResolvedSuite Suite(bool shared = false)
    {
        var page = InputPageViewModelTests.Page();
        if (shared) page.Test = null;
        return new ResolvedSuite { Pages = new[] { page }, Tests = new[] {
            new ResolvedTest(new SuiteTest { Id = "a", Name = "A", Formula = "{data.p.c}", Limits = new() { Max = "20" } }, ResolvedOrigin.Base),
            new ResolvedTest(new SuiteTest { Id = "b", Name = "B", Formula = "{data.p.c} * 2" }, ResolvedOrigin.Base) } };
    }
    internal static TestSession Session() => new() { UnitType = "CT", TestDate = new DateTime(2026, 10, 1),
        Results = new() { new() { TestId = "a", Method = "formula" }, new() { TestId = "b", Method = "formula" } } };
    internal static TestSessionEditorViewModel Open(Sites site, Units unit, ResolvedSuite suite, TestSession session, bool trial = false) =>
        new(new DialogManager(), site, unit, suite, session, mode: trial ? SessionMode.Trial : SessionMode.Normal);

    [AvaloniaFact]
    public void Shared_pages_use_one_view_model_and_recalculate_after_100_ms_of_quiet()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var timer = new FakeTimer(); TestSessionEditorViewModel.TimerFactory = () => timer;
        try
        {
            var editor = Open(site, unit, Suite(true), Session());
            var page = Assert.Single(editor.InputPages);
            Assert.Same(editor.Tests[0].Pages[0], editor.Tests[1].Pages[0]);
            page.Cells[0].Text = "12";
            Assert.Null(editor.Tests[0].Evaluation.Value);
            Assert.Equal(TimeSpan.FromMilliseconds(100), timer.Interval);
            timer.Fire();
            Assert.Equal(12, editor.Tests[0].Evaluation.Value);
            Assert.Equal(24, editor.Tests[1].Evaluation.Value);
            Assert.Equal(TestStatus.Pass, editor.Tests[0].Status);
            Assert.True(editor.HasUnsavedChanges);
            page.Cells[0].Text = "25"; timer.Fire();
            Assert.Equal(TestStatus.Fail, editor.Tests[0].Status);
            Assert.Equal(20, editor.Tests[0].SuiteResult!.LimitMax);
        }
        finally { TestSessionEditorViewModel.TimerFactory = null; }
    }
    /// <summary>A reference value no test reads (the x-ray ESE page's AD column) still shows in the testing dialog, like the ones tests read.</summary>
    [AvaloniaFact]
    public void A_calculated_item_no_test_reads_still_shows_its_value()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var page = new SuitePage { Id = "p", Test = "a", Tables = { new() { Id = "t", Rows = new() { Labels = new() { "One", "Two" } },
            Columns = { new() { Id = "x" }, new() { Id = "read", Kind = PageColumn.Calculated, Formula = "{x} * 2", Decimals = 1 },
                new() { Id = "unread", Kind = PageColumn.Calculated, Formula = "cases(2.8 \"if\" {row.n} = 1, 0.11 \"otherwise\")", Decimals = 2 } } } } };
        var suite = new ResolvedSuite { Pages = new[] { page }, Tests = new[] {
            new ResolvedTest(new SuiteTest { Id = "a", Name = "A", Formula = "{data.p.t.read.1}" }, ResolvedOrigin.Base) } };
        var timer = new FakeTimer(); TestSessionEditorViewModel.TimerFactory = () => timer;
        try
        {
            var editor = Open(site, unit, suite, new TestSession { UnitType = "CT", TestDate = new DateTime(2026, 10, 1), Results = new() { new() { TestId = "a", Method = "formula" } } });
            var table = Assert.Single(editor.InputPages).Tables[0];
            table.Rows[0].Cells[0].Text = "3"; table.Rows[1].Cells[0].Text = "4";
            timer.Fire();
            Assert.Equal("6.0", table.Rows[0].Cells[1].Text);
            Assert.Equal("2.80", table.Rows[0].Cells[2].Text);
            Assert.Equal("0.11", table.Rows[1].Cells[2].Text);
        }
        finally { TestSessionEditorViewModel.TimerFactory = null; }
    }
    private sealed class FakeTimer : IDraftTimer
    {
        public event Action? Tick;
        public TimeSpan Interval { get; private set; }
        public void Start(TimeSpan interval) => Interval = interval;
        public void Stop() { }
        public void Fire() => Tick?.Invoke();
    }

    [AvaloniaFact]
    public void Undo_targets_the_last_operation_across_all_pages_in_the_session()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var suite = Suite();
        var second = new SuitePage { Id = "second", Test = "b", Cells = new() { new() { Id = "c" } } };
        suite = new ResolvedSuite { Tests = suite.Tests, Pages = suite.Pages.Concat(new[] { second }).ToList() };
        var editor = Open(site, unit, suite, Session());
        var first = editor.InputPages[0]; var last = editor.InputPages[1];
        first.PasteCellText("10", 1); last.PasteCellText("20", 1);
        first.Undo();
        Assert.Empty(last.ToKeys()); Assert.Equal("10", first.ToKeys()["@p.c"]);
        first.Undo();   // the session's undo has more than one step (item 28): the first paste goes too
        Assert.Empty(first.ToKeys());
        editor.RedoCommand.Execute(null);
        Assert.Equal("10", first.ToKeys()["@p.c"]);
        first.Tables[0].Rows[0].Cells[0].Text = "8";
        first.ClearRow(first.Definition.Tables[0], 1);
        last.Undo();
        Assert.Equal("8", first.ToKeys()["@p.t.r#1"]);
    }

    [AvaloniaFact]
    public void Saves_write_every_shared_reader_with_increasing_revisions_and_keep_stray_keys()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var session = Session(); session.UnitId = unit.id!.Value;
        session.Results[0].Inputs = new() { ["@p.c"] = "3", ["@p#rev"] = "4", ["@old.c"] = "keep" };
        var editor = Open(site, unit, Suite(true), session);
        editor.Tests[1].NotPerformed = true;
        editor.InputPages[0].Cells[0].Text = "9";
        editor.SaveDraftCommand.Execute(null);
        Assert.NotNull(editor.Result);
        Assert.All(editor.Result.Results, r => { Assert.Equal("9", r.Inputs["@p.c"]); Assert.Equal("5", r.Inputs["@p#rev"]); });
        Assert.Equal("keep", editor.Result.Results[0].Inputs["@old.c"]);
        var reloaded = Open(site, unit, Suite(true), TestManager.GetSession(editor.Result.Id!.Value) !);
        Assert.True(reloaded.Tests[1].NotPerformed);
        reloaded.SaveDraftCommand.Execute(null);
        Assert.All(reloaded.Result!.Results, r => Assert.Equal("6", r.Inputs["@p#rev"]));
    }

    [AvaloniaFact]
    public void Marked_owned_page_is_frozen_and_written_without_a_revision_bump()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var session = Session(); session.UnitId = unit.id!.Value;
        session.Results[0].Inputs = new() { ["@p.c"] = "8", ["@p#rev"] = "7" };
        var editor = Open(site, unit, Suite(), session);
        Assert.False(editor.InputPages[0].HasNotPerformedNote);
        editor.Tests[0].NotPerformed = true;
        Assert.True(editor.InputPages[0].IsReadOnly);   // still on the Data Entry tab, locked
        Assert.Equal($"Not performed: {editor.Tests[0].Name}", editor.InputPages[0].NotPerformedNote);   // and says why
        editor.InputPages[0].Cells[0].Text = "99";
        editor.SaveDraftCommand.Execute(null);
        Assert.Equal("8", editor.Result!.Results[0].Inputs["@p.c"]);
        Assert.Equal("7", editor.Result.Results[0].Inputs["@p#rev"]);
    }

    [AvaloniaFact]
    public void Marking_an_owned_page_keeps_readings_entered_before_the_mark()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var session = Session(); session.UnitId = unit.id!.Value;
        var editor = Open(site, unit, Suite(), session);
        editor.InputPages[0].Cells[0].Text = "15";
        editor.Tests[0].NotPerformed = true;
        editor.SaveDraftCommand.Execute(null);
        Assert.Equal("15", editor.Result!.Results[0].Inputs["@p.c"]);
        Assert.DoesNotContain("@p#rev", editor.Result.Results[0].Inputs.Keys);
        var reopened = Open(site, unit, Suite(), TestManager.GetSession(editor.Result.Id!.Value)!);
        reopened.Tests[0].NotPerformed = false;
        Assert.Equal("15", reopened.InputPages[0].Cells[0].Text);
    }

    [AvaloniaFact]
    public void Applies_without_pages_reloads_as_computed_not_performed()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var suite = new ResolvedSuite { Tests = new[] { new ResolvedTest(new SuiteTest { Id = "a", Name = "A", Formula = "1", Applies = "1 = 2" }, ResolvedOrigin.Base) } };
        var session = Session(); session.Results.RemoveAt(1); session.UnitId = unit.id!.Value;
        var editor = Open(site, unit, suite, session);
        editor.SaveDraftCommand.Execute(null);
        var reopened = Open(site, unit, suite, TestManager.GetSession(editor.Result!.Id!.Value)!);
        Assert.Equal(TestStatus.NotPerformed, reopened.Tests[0].Status);
        Assert.False(reopened.Tests[0].NotPerformed);
        Assert.True(reopened.Tests[0].SuiteResult!.NotApplicable);
    }

    [AvaloniaTheory]
    [InlineData(2)]
    [InlineData(3)]
    public void Conflicts_block_complete_and_page_writes_until_a_version_is_kept(int versions)
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var session = Session(); session.UnitId = unit.id!.Value;
        session.Results[0].Inputs = new() { ["@p.c"] = "2", ["@p#rev"] = "4" };
        session.Results[1].Inputs = new() { ["@p.c"] = "3", ["@p#rev"] = "4" };
        if (versions == 3) session.Results.Add(new() { TestId = "former", Inputs = new() { ["@p.c"] = "4", ["@p#rev"] = "4" } });
        var editor = Open(site, unit, Suite(true), session);
        Assert.True(editor.HasPageConflicts);
        Assert.True(editor.InputPages[0].IsReadOnly);
        Assert.False(editor.CompleteCommand.CanExecute(null));
        Assert.All(editor.Tests, t => { Assert.Equal(TestStatus.Incomplete, t.Status); Assert.Contains("Resolve the page conflict", t.Detail); });
        var built = editor.BuildSession(TestSession.Draft);
        Assert.Equal("2", built.Results[0].Inputs["@p.c"]);
        Assert.Equal("3", built.Results[1].Inputs["@p.c"]);
        Assert.Equal(versions, editor.PageConflicts[0].Versions.Count);
        editor.PageConflicts[0].Versions[1].KeepCommand.Execute(null);
        Assert.False(editor.HasPageConflicts);
        Assert.True(editor.CompleteCommand.CanExecute(null));
        editor.SaveDraftCommand.Execute(null);
        Assert.All(editor.Result!.Results.Where(r => r.TestId != "former"), r => { Assert.Equal("3", r.Inputs["@p.c"]); Assert.Equal("5", r.Inputs["@p#rev"]); });
        if (versions == 3) Assert.Equal("4", editor.Result.Results.Single(r => r.TestId == "former").Inputs["@p#rev"]);
    }

    // A20-15: keeping a version unlocked the page even when its test was marked Not performed.
    [AvaloniaFact]
    public void Keeping_a_version_leaves_the_page_locked_when_its_test_is_marked_Not_performed()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var session = Session(); session.UnitId = unit.id!.Value;
        session.Results[0].Inputs = new() { ["@p.c"] = "2", ["@p#rev"] = "4" };
        session.Results.Add(new() { TestId = "former", Inputs = new() { ["@p.c"] = "4", ["@p#rev"] = "4" } });
        var editor = Open(site, unit, Suite(), session);   // the page belongs to test A
        Assert.True(editor.HasPageConflicts);
        editor.Tests[0].NotPerformed = true;
        Assert.True(editor.InputPages[0].IsReadOnly);

        editor.PageConflicts[0].Versions[1].KeepCommand.Execute(null);

        Assert.False(editor.HasPageConflicts);
        Assert.True(editor.InputPages[0].IsReadOnly);
    }

    [AvaloniaFact]
    public void Applies_false_keeps_pages_fillable_and_user_marks_win_after_reload()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var suite = Suite(); suite.TestList[0].Applies = "{data.p.t.pick.1} != \"A\"";
        var session = Session(); session.UnitId = unit.id!.Value;
        session.Results[0].Inputs = new() { ["@p.c"] = "2", ["@p.t.pick#1"] = "A" };
        var editor = Open(site, unit, suite, session);
        Assert.Equal(TestStatus.NotPerformed, editor.Tests[0].Status);
        Assert.False(editor.Tests[0].NotPerformed);
        Assert.Contains("Not applicable", editor.Tests[0].NotPerformedReason);
        Assert.False(editor.InputPages[0].IsReadOnly);
        editor.SaveDraftCommand.Execute(null);
        var reopened = Open(site, unit, suite, TestManager.GetSession(editor.Result!.Id!.Value)!);
        Assert.False(reopened.Tests[0].NotPerformed);
        reopened.Tests[0].NotPerformed = true;
        reopened.SaveDraftCommand.Execute(null);
        var marked = Open(site, unit, suite, TestManager.GetSession(reopened.Result!.Id!.Value)!);
        Assert.True(marked.Tests[0].NotPerformed);
        Assert.True(marked.InputPages[0].IsReadOnly);
        marked.Tests[0].NotPerformed = false;
        marked.InputPages[0].Tables[0].Rows[0].Cells[2].Text = "B";
        Assert.False(marked.Tests[0].SuiteResult!.NotApplicable);
    }

    [AvaloniaFact]
    public void Missing_choice_notice_stray_data_and_trial_run_are_visible_without_writes()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var suite = Suite(); suite.TestList[0].Applies = "{data.p.t.pick.1} != \"A\"";
        var session = Session(); session.Results[0].Inputs["@gone.cell"] = "stray";
        session.Results.Add(new() { TestId = "leftOut", TestName = "Left out", Inputs = new() { ["@former.c"] = "kept" } });
        var editor = Open(site, unit, suite, session, true);
        Assert.Contains("isn't chosen yet", editor.SuiteNotices);
        Assert.True(editor.Tests[0].HasRecordedPageData);
        Assert.Contains("@former.c: kept", Assert.Single(editor.ArchivedPageData).Text);
        editor.InputPages[0].Cells[0].Text = "5";
        editor.SaveDraftCommand.Execute(null);
        Assert.Null(editor.Result);
        Assert.DoesNotContain("@p#rev", editor.BuildSession(TestSession.Draft).Results[0].Inputs.Keys);
        Assert.Equal("kept", editor.BuildSession(TestSession.Draft).Results.Single(r => r.TestId == "leftOut").Inputs["@former.c"]);
    }
}
