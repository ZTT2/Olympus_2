using Avalonia.Headless.XUnit;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>
/// WP-22a on the Test Suites page: with the validation pause on, whatever reads the problems right after an edit (the Problems screen,
/// Publish, the suite home) sees fresh ones, and the Input Pages card and its page editor wait for the pause.
/// </summary>
public sealed class TestSuitesValidationPauseTests : AdminDatabaseTests
{
    private readonly List<FakeTimer> _timers = new();

    public TestSuitesValidationPauseTests()
    {
        SuiteDraftViewModel.ValidationTimerFactory = () =>
        {
            var timer = new FakeTimer();
            _timers.Add(timer);
            return timer;
        };
    }

    public override void Dispose()
    {
        SuiteDraftViewModel.ValidationTimerFactory = null;
        base.Dispose();
    }

    private void FireRunningTimers()
    {
        foreach (var timer in _timers.Where(t => t.Running).ToList()) timer.Fire();
    }

    /// <summary>A CT draft with one valid test reading a shared page, and one make layer; the page is on the suite home.</summary>
    private async Task<TestSuitesViewModel> OpenAsync()
    {
        var suite = SuiteManager.GetSuiteByModality("CT")!;
        var version = SuiteManager.CreateDraft(suite.Id, null);
        var definition = SuiteDefinition.FromJson(version.Definition);
        definition.Tests.Add(new SuiteTest
        {
            Id = "v1", Name = "Valid", Section = "Group", Formula = "mean({data.p.t.x})", Decimals = 1
        });
        definition.Pages.Add(new SuitePage
        {
            Id = "p", Name = "Shared",
            Tables = { new PageTable { Id = "t", Label = "Readings", Rows = new PageRows { Labels = new List<string> { "A" } }, Columns = { new PageColumn { Id = "x", Label = "Reading", Kind = PageColumn.Reading } } } }
        });
        definition.Overrides.Add(new OverrideLayer { Make = "Siemens" });
        SuiteManager.SaveDraft(version.Id, definition);
        var page = new TestSuitesViewModel();
        page.List.SelectedSuite = page.List.Suites.First(s => s.Id == suite.Id);
        page.List.SelectedVersion = page.List.Versions.First(v => v.Version.Id == version.Id);
        await page.OpenSuiteCommand.ExecuteAsync(null);
        Assert.Equal(SuiteScreen.Outline, page.Screen);
        return page;
    }

    private static async Task BreakAsync(TestSuitesViewModel page)
    {
        await page.OpenTestCommand.ExecuteAsync(page.Draft!.Definition.Find("v1")!);
        page.Draft!.Editor!.Formula = "{nosuchvariable} + 1";
    }

    private static bool Broken(SuiteDraftViewModel draft) => draft.Problems.Any(p => p.IsError && p.TestId == "v1" && p.Code.StartsWith("F2"));

    [AvaloniaFact]
    public async Task Edit_then_open_Problems_shows_the_fresh_problems()
    {
        var page = await OpenAsync();
        page.LeaveChooser = _ => Task.FromResult(LeaveChoice.Save);
        await BreakAsync(page);
        Assert.False(Broken(page.Draft!));

        await page.ShowScreenCommand.ExecuteAsync(SuiteScreen.Problems);

        Assert.Contains(page.ProblemErrors, r => r.Problem.TestId == "v1");
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task Edit_then_Publish_at_once_is_blocked_by_the_fresh_problems()
    {
        var page = await OpenAsync();
        page.LeaveChooser = _ => Task.FromResult(LeaveChoice.Save);
        await BreakAsync(page);

        await page.PublishCommand.ExecuteAsync(null);

        Assert.True(Broken(page.Draft!));
        Assert.True(page.Draft!.HasErrors);
        Assert.NotNull(page.Publishing);
        Assert.Contains(page.Publishing!.Errors, e => e.Contains("v1"));
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task Edit_then_back_to_Tests_and_Outline_counts_the_fresh_errors()
    {
        var page = await OpenAsync();
        page.LeaveChooser = _ => Task.FromResult(LeaveChoice.Save);
        await BreakAsync(page);

        await page.BackToSuiteCommand.ExecuteAsync(null);

        Assert.Equal(SuiteScreen.Outline, page.Screen);
        Assert.True(page.Draft!.HasProblemsToShow);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task A_page_editor_edit_waits_for_the_pause_and_the_pause_runs_one_validation()
    {
        var page = await OpenAsync();
        await page.ShowScreenCommand.ExecuteAsync(SuiteScreen.InputPages);
        var card = page.InputPages!;
        card.SelectedPage = card.Pages.First(p => p.Page.Id == "p");
        card.OpenCommand.Execute(null);
        var editor = card.Editor!;
        static bool ReadsMissing(IEnumerable<SuiteProblem> problems) => problems.Any(p => p.IsError && p.TestId == "v1");
        Assert.False(ReadsMissing(editor.Problems));
        Assert.False(ReadsMissing(card.PageProblems));
        var before = SuiteValidator.ValidateCount;

        Assert.True(editor.Tables[0].RemoveColumn("x"));   // v1 still reads {data.p.t.x}

        Assert.Empty(page.Draft!.Definition.Pages.Single(p => p.Id == "p").Tables[0].Columns);   // the edit is written at once
        Assert.True(page.Draft.IsDirty);
        Assert.Equal(0, SuiteValidator.ValidateCount - before);
        Assert.False(ReadsMissing(editor.Problems));
        Assert.False(ReadsMissing(card.PageProblems));

        FireRunningTimers();

        Assert.Equal(1, SuiteValidator.ValidateCount - before);   // the draft's; the card and the page editor filter its problems
        Assert.True(ReadsMissing(editor.Problems));
        Assert.True(ReadsMissing(card.PageProblems));
        Assert.Contains(page.Draft.Problems, p => p.IsError && p.TestId == "v1");
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task Edit_a_base_page_through_the_base_scope_and_the_layer_pages_show_it()
    {
        var page = await OpenAsync();
        var scope = page.Scope!;
        scope.SelectedLayer = scope.Layers.Single();
        Assert.Equal("Readings", scope.Pages.Single(p => p.Page.Id == "p").Page.Tables[0].Label);
        Assert.Same(scope.Pages, scope.Pages);   // cached until the next edit

        var edited = TestPageCopier.Clone(page.Draft!.Definition.Pages.Single(p => p.Id == "p"));
        edited.Tables[0].Label = "Base edit";
        page.InputPages!.Scope!.Write("p", edited);

        Assert.Equal("Base edit", scope.Pages.Single(p => p.Page.Id == "p").Page.Tables[0].Label);
        page.Dispose();
    }
}
