using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Designer;

/// <summary>The Input Pages screen in the Test Suites page: opening it, Open on an owned page, the shared-page link, the leave check and Save.</summary>
public sealed class InputPagesNavigationTests : IDisposable
{
    private readonly TestDatabase _db;
    private SuiteVersion? _version;

    public InputPagesNavigationTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        SuiteDraftViewModel.TimerFactory = () => new IdleTimer();
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        SuiteDraftViewModel.TimerFactory = null;
        _db.Dispose();
    }

    private sealed class IdleTimer : IDraftTimer
    {
        public event Action? Tick;
        public void Start(TimeSpan interval) { }
        public void Stop() { }
        public void Raise() => Tick?.Invoke();
    }

    private static SuiteTest Test(string id, string formula) => new()
    {
        Id = id,
        Name = id,
        Section = "Group",
        Formula = formula,
        Decimals = 1,
        Inputs = { new SuiteInput { Id = "x", Label = "Reading", Readings = "n" } }
    };

    /// <summary>A page on the suite home of a draft with tests "ownT" (owns page "own") and "readT" (reads the shared page "shared"), saved.</summary>
    private async Task<TestSuitesViewModel> OnHomeAsync()
    {
        var suite = SuiteManager.GetSuiteByModality("CT")!;
        _version = SuiteManager.CreateDraft(suite.Id, null);
        var page = new TestSuitesViewModel();
        page.List.SelectedSuite = page.List.Suites.First(s => s.Id == suite.Id);
        page.List.SelectedVersion = page.List.Versions.First(v => v.Version.Id == _version.Id);
        page.AddSuggestedTest(page.Draft!, Test("ownT", "{x.mean}"));
        page.AddSuggestedTest(page.Draft!, Test("readT", "{x.mean}"));
        var pages = page.Draft!.Definition.Pages;
        pages.Add(new SuitePage { Id = "own", Name = "Owned", Test = "ownT" });
        pages.Add(new SuitePage { Id = "shared", Name = "Shared" });
        page.Draft.Definition.Find("readT")!.Formula = "{x.mean} + {data.shared.v}";
        page.Draft.MarkEdited(null);
        Assert.True(page.Draft.Flush());
        page.InputPages!.Refresh();
        await page.OpenSuiteCommand.ExecuteAsync(null);
        return page;
    }

    private static Task<LeaveChoice> Choice(LeaveChoice choice) => Task.FromResult(choice);

    [AvaloniaFact]
    public async Task The_flag_opens_the_screen_and_the_breadcrumb_ends_in_Input_Pages()
    {
        var page = await OnHomeAsync();
        Assert.NotNull(page.InputPages);

        await page.ShowScreenCommand.ExecuteAsync(SuiteScreen.InputPages);

        Assert.Equal(SuiteScreen.InputPages, page.Screen);
        Assert.True(page.IsInputPagesScreen);
        Assert.Equal("Input Pages", page.Breadcrumbs[^1].Text);
        Assert.Null(page.Breadcrumbs[^1].Target);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task Open_on_an_owned_page_goes_to_its_test()
    {
        var page = await OnHomeAsync();
        await page.ShowScreenCommand.ExecuteAsync(SuiteScreen.InputPages);
        var card = page.InputPages!;
        var focused = 0;
        page.FocusInputPagePanelRequested += () => focused++;
        card.SelectedPage = card.Pages.Single(p => p.Page.Id == "own");

        card.OpenCommand.Execute(null);

        Assert.Equal(SuiteScreen.EditTest, page.Screen);
        Assert.Equal("ownT", page.Draft!.SelectedTest!.Id);
        Assert.Equal(1, focused);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task The_shared_page_link_shows_the_page_and_Back_returns_to_the_test()
    {
        var page = await OnHomeAsync();
        await page.OpenTestCommand.ExecuteAsync(page.Draft!.Definition.Find("readT")!);
        Assert.Equal(SuiteScreen.EditTest, page.Screen);

        page.Draft.Editor!.EditSharedPageCommand.Execute("shared");

        Assert.Equal(SuiteScreen.InputPages, page.Screen);
        Assert.Equal("shared", page.InputPages!.SelectedPage!.Page.Id);
        await page.GoBackCommand.ExecuteAsync(null);
        Assert.Equal(SuiteScreen.EditTest, page.Screen);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task Leaving_with_pending_page_edits_saves_them_and_Undo_drops_them()
    {
        using var undo = new PendingDeletesScope();
        var page = await OnHomeAsync();
        await page.ShowScreenCommand.ExecuteAsync(SuiteScreen.InputPages);
        var asked = 0;
        page.LeaveChooser = _ => { asked++; return Choice(LeaveChoice.Discard); };
        page.InputPages!.AddInputPageCommand.Execute(null);
        Assert.Equal(3, page.Draft!.Definition.Pages.Count);

        await page.BackToSuiteCommand.ExecuteAsync(null);

        Assert.Equal(0, asked);
        Assert.Equal(SuiteScreen.Outline, page.Screen);
        Assert.Equal(3, page.Draft!.Definition.Pages.Count);
        Assert.True(Assert.Single(undo.Toasts).Undo());
        Assert.Equal(2, page.Draft!.Definition.Pages.Count);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task Save_stores_the_page_edits_and_the_screen_can_be_left_without_asking()
    {
        var page = await OnHomeAsync();
        await page.ShowScreenCommand.ExecuteAsync(SuiteScreen.InputPages);
        var asked = 0;
        page.LeaveChooser = _ => { asked++; return Choice(LeaveChoice.Stay); };
        page.InputPages!.AddInputPageCommand.Execute(null);
        Assert.True(page.PendingEdits || page.Draft!.HasPendingEdits);

        page.ActiveSaveCommand.Execute(null);

        Assert.Equal(3, SuiteDefinition.FromJson(SuiteManager.GetVersion(_version!.Id)!.Definition).Pages.Count);
        await page.BackToSuiteCommand.ExecuteAsync(null);
        Assert.Equal(0, asked);
        Assert.Equal(SuiteScreen.Outline, page.Screen);
        page.Dispose();
    }
}
