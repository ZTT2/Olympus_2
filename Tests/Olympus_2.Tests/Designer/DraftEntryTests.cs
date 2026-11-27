using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>A23-01: Open Suite, Edit Draft and every other command that passes an enter step reach the draft when a published row is selected.</summary>
public sealed class DraftEntryTests : IDisposable
{
    private readonly TestDatabase _db;

    public DraftEntryTests()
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

    /// <summary>The CT suite has a draft, but the row the user selected is a published version, so no draft is open.</summary>
    private TestSuitesViewModel PageWithPublishedRowSelected()
    {
        var suite = SuiteManager.GetSuiteByModality("CT")!;
        SuiteManager.CreateDraft(suite.Id, null);
        var page = new TestSuitesViewModel();
        page.List.SelectedSuite = page.List.Suites.First(s => s.Id == suite.Id);
        page.List.SelectedVersion = page.List.Versions.First(v => v.State != SuiteStates.Draft);
        Assert.Null(page.Draft);
        Assert.Contains(page.List.Versions, v => v.State == SuiteStates.Draft);
        return page;
    }

    [AvaloniaFact]
    public async Task Open_Suite_with_a_published_row_selected_lands_on_the_draft_home()
    {
        var page = PageWithPublishedRowSelected();

        await page.OpenSuiteCommand.ExecuteAsync(null);

        Assert.Equal(SuiteScreen.Home, page.Screen);
        Assert.NotNull(page.Draft);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task Edit_Draft_with_a_published_row_selected_lands_on_the_draft_outline()
    {
        var page = PageWithPublishedRowSelected();

        await page.EditDraftCommand.ExecuteAsync(null);

        Assert.Equal(SuiteScreen.Outline, page.Screen);
        Assert.NotNull(page.Draft);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task A_screen_that_needs_a_draft_refuses_with_a_message_when_no_draft_is_open()
    {
        var page = PageWithPublishedRowSelected();

        // Preview passes an enter step (the other callers' shape): with no draft open it must say why it stayed.
        await page.ShowScreenCommand.ExecuteAsync(SuiteScreen.Preview);

        Assert.Equal(SuiteScreen.SuiteList, page.Screen);
        Assert.False(string.IsNullOrWhiteSpace(page.List.Message));
        page.Dispose();
    }
}
