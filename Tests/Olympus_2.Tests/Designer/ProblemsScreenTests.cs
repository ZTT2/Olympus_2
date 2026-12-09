using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>The Problems screen: its own screen (not Publish), the rows with where each problem is, and Go To Fix.</summary>
public sealed class ProblemsScreenTests : IDisposable
{
    private readonly TestDatabase _db;

    public ProblemsScreenTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        SuiteDraftViewModel.TimerFactory = null;
        _db.Dispose();
    }

    /// <summary>A CT draft with one test that has no formula (error F101) on its suite home.</summary>
    private async Task<TestSuitesViewModel> OpenDraftWithBrokenTest()
    {
        var suite = SuiteManager.GetSuiteByModality("CT")!;
        var draft = SuiteManager.CreateDraft(suite.Id, null);
        var page = new TestSuitesViewModel();
        page.List.SelectedSuite = page.List.Suites.First(s => s.Id == suite.Id);
        page.List.SelectedVersion = page.List.Versions.First(v => v.Version.Id == draft.Id);
        page.AddSuggestedTest(page.Draft!, new SuiteTest
        {
            Id = "broken", Name = "Broken test", Section = "Geometry",
            Inputs = { new SuiteInput { Id = "x", Label = "Reading", Readings = "1" } }
        });
        await page.OpenSuiteCommand.ExecuteAsync(null);
        return page;
    }

    [AvaloniaFact]
    public async Task The_toolbar_problem_chip_opens_the_Problems_screen_not_Publish()
    {
        var page = await OpenDraftWithBrokenTest();
        Assert.True(page.Draft!.HasProblemsToShow);
        Assert.NotEqual("No problems", page.Draft.ProblemsChipText);

        await page.ShowScreenCommand.ExecuteAsync(SuiteScreen.Problems);

        Assert.True(page.IsProblemsScreen);
        Assert.False(page.IsPublishScreen);
        Assert.Equal("Problems", page.Breadcrumbs[^1].Text);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task An_error_row_names_its_test_and_Go_To_Fix_opens_that_test()
    {
        var page = await OpenDraftWithBrokenTest();
        await page.ShowScreenCommand.ExecuteAsync(SuiteScreen.Problems);

        var row = page.ProblemErrors.First(r => r.Problem.TestId == "broken");
        Assert.Equal("Broken test", row.Where);
        Assert.True(page.HasProblemErrors);
        Assert.False(page.HasNoProblems);

        await page.GoToProblemCommand.ExecuteAsync(row);

        Assert.True(page.IsEditTestScreen);
        Assert.Equal("broken", page.Draft!.SelectedTest!.Id);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task The_problems_are_one_list_with_Errors_then_Warnings_as_headings()
    {
        var page = await OpenDraftWithBrokenTest();
        await page.ShowScreenCommand.ExecuteAsync(SuiteScreen.Problems);

        var list = page.ProblemList;
        var errors = Assert.IsType<ProblemGroup>(list[0]);
        Assert.Equal("Errors", errors.Title);
        Assert.Equal("Bad", errors.Tone);
        Assert.Equal(page.ProblemErrors, list.Skip(1).Take(page.ProblemErrors.Count).Cast<ProblemRow>());
        if (page.HasProblemWarnings)
        {
            var warnings = Assert.IsType<ProblemGroup>(list[1 + page.ProblemErrors.Count]);
            Assert.Equal("Warnings", warnings.Title);
            Assert.Equal(page.ProblemWarnings, list.Skip(2 + page.ProblemErrors.Count).Cast<ProblemRow>());
        }
        else Assert.Equal(1 + page.ProblemErrors.Count, list.Count);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task A_problem_whose_test_was_removed_opens_Tests_and_Outline()
    {
        var page = await OpenDraftWithBrokenTest();
        await page.ShowScreenCommand.ExecuteAsync(SuiteScreen.Problems);
        var row = new ProblemRow(new SuiteProblem("F101", ProblemSeverity.Error, "base", "gone", "The test has no formula"), "Gone", Lucide.Avalonia.LucideIconKind.ListChecks);

        await page.GoToProblemCommand.ExecuteAsync(row);

        Assert.True(page.IsOutlineScreen);
        page.Dispose();
    }

    [Theory]
    [InlineData("W509", true)]
    [InlineData("S414", true)]
    [InlineData("F227", true)]
    [InlineData("F101", false)]
    [InlineData("S411", false)]
    public void Page_codes_are_recognised(string code, bool isPage)
        => Assert.Equal(isPage, SuiteProblem.IsPageCode(code));
}
