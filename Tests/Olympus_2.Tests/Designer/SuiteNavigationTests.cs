using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>The Test Suites page's screens: each command's screen and breadcrumb trail, Open, Preview This Test, previous and next, library edits and the Input Pages card.</summary>
public sealed class SuiteNavigationTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly SuiteManager _suites = new();

    public SuiteNavigationTests()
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

    private static SuiteTest Test(string id, string name, string section) => new()
    {
        Id = id,
        Name = name,
        Section = section,
        Formula = "{x.mean}",
        Decimals = 1,
        Inputs = { new SuiteInput { Id = "x", Label = "Reading", Readings = "n" } }
    };

    private TestSuitesViewModel OpenDraftPage()
    {
        var suite = _suites.GetSuiteByModality("CT")!;
        var draft = _suites.CreateDraft(suite.Id, null);
        var page = new TestSuitesViewModel();
        page.List.SelectedSuite = page.List.Suites.First(s => s.Id == suite.Id);
        page.List.SelectedVersion = page.List.Versions.First(v => v.Version.Id == draft.Id);
        Assert.NotNull(page.Draft);
        return page;
    }

    private static void AssertCrumbsAreWellFormed(TestSuitesViewModel page)
    {
        var crumbs = page.Breadcrumbs;
        Assert.NotEmpty(crumbs);
        var last = crumbs[^1];
        Assert.Null(last.Target);
        Assert.Null(last.PageTab);
        foreach (var crumb in crumbs.Take(crumbs.Count - 1))
            Assert.True(crumb.Target is not null || crumb.PageTab is not null, $"The crumb '{crumb.Text}' must open something.");
    }

    private static string[] Texts(TestSuitesViewModel page) => page.Breadcrumbs.Select(c => c.Text).ToArray();

    [AvaloniaFact]
    public void The_page_starts_on_the_suite_list_with_one_current_crumb()
    {
        var page = new TestSuitesViewModel();
        Assert.Equal(SuiteScreen.SuiteList, page.Screen);
        Assert.True(page.IsSuiteListScreen);
        Assert.Equal(new[] { "Test Suites" }, Texts(page));
        AssertCrumbsAreWellFormed(page);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task Open_on_a_suite_with_a_draft_goes_to_the_suite_home()
    {
        var page = OpenDraftPage();

        await page.OpenSuiteCommand.ExecuteAsync(null);

        Assert.Equal(SuiteScreen.Home, page.Screen);
        Assert.True(page.IsHomeScreen);
        Assert.False(page.IsSuiteListScreen);
        Assert.Equal(2, page.Breadcrumbs.Count);
        Assert.EndsWith("Draft", page.Breadcrumbs[1].Text);
        AssertCrumbsAreWellFormed(page);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task Open_on_a_suite_with_only_released_versions_goes_to_Versions()
    {
        var suite = _suites.GetSuiteByModality("CT")!;
        var page = new TestSuitesViewModel();
        page.List.SelectedSuite = page.List.Suites.First(s => s.Id == suite.Id);
        Assert.DoesNotContain(page.List.Versions, v => v.State == SuiteStates.Draft);

        await page.OpenSuiteCommand.ExecuteAsync(null);

        Assert.Equal(SuiteScreen.Versions, page.Screen);
        Assert.True(page.IsVersionsScreen);
        Assert.Null(page.Draft);
        AssertCrumbsAreWellFormed(page);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task Each_screen_command_shows_its_screen_and_a_well_formed_trail()
    {
        var page = OpenDraftPage();
        page.AddSuggestedTest(page.Draft!, Test("navA", "Nav A", "Group A"));
        await page.OpenSuiteCommand.ExecuteAsync(null);

        await page.ShowScreenCommand.ExecuteAsync(SuiteScreen.Outline);
        Assert.Equal(SuiteScreen.Outline, page.Screen);
        Assert.True(page.IsOutlineScreen);
        Assert.Equal("Tests and Outline", page.Breadcrumbs[^1].Text);
        AssertCrumbsAreWellFormed(page);

        await page.OpenTestCommand.ExecuteAsync(page.Draft!.Definition.Find("navA"));
        Assert.Equal(SuiteScreen.EditTest, page.Screen);
        Assert.True(page.IsEditTestScreen);
        Assert.Equal(SuiteScreen.Outline, page.PreviousScreen);
        Assert.Equal(SuiteScreen.Outline, page.Breadcrumbs[^2].Target);
        Assert.Equal("Edit Test", page.Breadcrumbs[^1].Text);
        AssertCrumbsAreWellFormed(page);

        await page.GoBackCommand.ExecuteAsync(null);
        Assert.Equal(SuiteScreen.Outline, page.Screen);

        await page.ShowScreenCommand.ExecuteAsync(SuiteScreen.Scope);
        Assert.True(page.IsScopeScreen);
        Assert.Equal("Scope", page.Breadcrumbs[^1].Text);
        AssertCrumbsAreWellFormed(page);

        await page.ShowScreenCommand.ExecuteAsync(SuiteScreen.Preview);
        Assert.True(page.IsPreviewScreen);
        Assert.Equal("Preview and Try", page.Breadcrumbs[^1].Text);
        AssertCrumbsAreWellFormed(page);

        await page.PublishCommand.ExecuteAsync(null);
        Assert.Equal(SuiteScreen.Publish, page.Screen);
        Assert.True(page.IsPublishScreen);
        Assert.NotNull(page.Publishing);
        Assert.Equal("Publish", page.Breadcrumbs[^1].Text);
        AssertCrumbsAreWellFormed(page);

        page.Publishing!.CancelCommand.Execute(null);
        Assert.Equal(SuiteScreen.Home, page.Screen);
        Assert.Null(page.Publishing);

        await page.BackToListCommand.ExecuteAsync(null);
        Assert.Equal(SuiteScreen.SuiteList, page.Screen);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task A_crumb_with_a_target_opens_that_screen_and_Back_To_Suite_opens_the_home()
    {
        var page = OpenDraftPage();
        await page.OpenSuiteCommand.ExecuteAsync(null);
        await page.ShowScreenCommand.ExecuteAsync(SuiteScreen.Outline);

        await page.NavigateToCrumbCommand.ExecuteAsync(page.Breadcrumbs[1]);
        Assert.Equal(SuiteScreen.Home, page.Screen);

        await page.ShowScreenCommand.ExecuteAsync(SuiteScreen.Scope);
        await page.BackToSuiteCommand.ExecuteAsync(null);
        Assert.Equal(SuiteScreen.Home, page.Screen);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task Preview_This_Test_then_Back_returns_to_the_Edit_Test_screen()
    {
        var page = OpenDraftPage();
        page.AddSuggestedTest(page.Draft!, Test("navP", "Nav P", "Group P"));
        await page.OpenSuiteCommand.ExecuteAsync(null);
        await page.OpenTestCommand.ExecuteAsync(page.Draft!.Definition.Find("navP"));

        await page.PreviewThisTestCommand.ExecuteAsync(null);
        Assert.Equal(SuiteScreen.Preview, page.Screen);
        Assert.Equal(SuiteScreen.EditTest, page.PreviousScreen);
        AssertCrumbsAreWellFormed(page);

        await page.GoBackCommand.ExecuteAsync(null);
        Assert.Equal(SuiteScreen.EditTest, page.Screen);
        Assert.Equal("navP", page.Draft!.SelectedTest!.Id);
        Assert.Same(page.Draft.Editor, page.ActiveEditor);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task Previous_and_next_walk_the_tests_in_outline_order_group_by_group()
    {
        var page = OpenDraftPage();
        var draft = page.Draft!;
        draft.Definition.Tests.Clear();
        draft.Tests.Clear();
        foreach (var t in new[] { Test("t1", "One", "Alpha"), Test("t2", "Two", "Beta"), Test("t3", "Three", "Alpha") })
        {
            draft.Definition.Tests.Add(t);
            draft.Tests.Add(t);
        }
        draft.Outline.Rebuild();
        await page.OpenSuiteCommand.ExecuteAsync(null);
        await page.OpenTestCommand.ExecuteAsync(draft.Definition.Find("t1"));
        Assert.Equal(new[] { "t1", "t3", "t2" }, draft.OutlineOrder().Select(t => t.Id).ToArray());
        Assert.Equal("Test 1 of 3", draft.SelectedTestPosition);

        await page.NextTestCommand.ExecuteAsync(null);
        Assert.Equal("t3", draft.SelectedTest!.Id);
        Assert.Equal("Test 2 of 3", draft.SelectedTestPosition);
        await page.NextTestCommand.ExecuteAsync(null);
        Assert.Equal("t2", draft.SelectedTest!.Id);
        await page.NextTestCommand.ExecuteAsync(null);
        Assert.Equal("t2", draft.SelectedTest!.Id);
        await page.PreviousTestCommand.ExecuteAsync(null);
        Assert.Equal("t3", draft.SelectedTest!.Id);
        Assert.Equal(SuiteScreen.EditTest, page.Screen);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task A_layer_test_opens_with_the_layer_crumb_and_its_own_editor()
    {
        var page = OpenDraftPage();
        page.AddSuggestedTest(page.Draft!, Test("navL", "Nav L", "Group L"));
        await page.OpenSuiteCommand.ExecuteAsync(null);
        await page.ShowScreenCommand.ExecuteAsync(SuiteScreen.Scope);
        // Adding a layer is an edit on the Scope screen, so leaving it asks; answer Save without a dialog.
        page.LeaveChooser = _ => Task.FromResult(LeaveChoice.Save);
        page.Scope!.NewMake = "Siemens";
        page.Scope.AddLayerCommand.Execute(null);
        page.Scope.SelectedTest = page.Scope.Tests.First(t => t.Test.Id == "navL");

        await page.EditLayerTestCommand.ExecuteAsync(null);

        Assert.Equal(SuiteScreen.EditTest, page.Screen);
        Assert.Equal(SuiteEditSource.Layer, page.EditSource);
        Assert.Equal("Siemens", page.EditingLayerName);
        Assert.Same(page.Scope.Editor, page.ActiveEditor);
        Assert.Equal("Scope", page.Breadcrumbs[^2].Text);
        Assert.Equal("Edit Test (Siemens)", page.Breadcrumbs[^1].Text);
        AssertCrumbsAreWellFormed(page);

        await page.GoBackCommand.ExecuteAsync(null);
        Assert.Equal(SuiteScreen.Scope, page.Screen);
        Assert.Equal(SuiteEditSource.Suite, page.EditSource);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task A_library_test_opens_with_library_crumbs_no_suite_links_and_Back_To_Test_Library()
    {
        TestLibrary.Save("Alpha library test", "CT", Test("libA", "Alpha", "Lib"));
        var page = new TestSuitesViewModel();
        page.Library.Refresh();
        var entry = page.Library.Entries.First();

        await page.EditLibraryTestCommand.ExecuteAsync(entry);

        Assert.Equal(SuiteScreen.EditTest, page.Screen);
        Assert.Equal(SuiteEditSource.Library, page.EditSource);
        Assert.True(page.IsLibraryEdit);
        Assert.False(page.ShowSuiteLinks);
        Assert.Equal(2, page.PageTab);
        Assert.Same(page.Library.Editor, page.ActiveEditor);
        Assert.Equal(new[] { "Test Suites", "Test Library", "Alpha library test" }, Texts(page));
        Assert.Equal(2, page.Breadcrumbs[1].PageTab);
        AssertCrumbsAreWellFormed(page);

        await page.PreviewThisTestCommand.ExecuteAsync(null);
        Assert.Equal(SuiteScreen.EditTest, page.Screen);
        await page.NextTestCommand.ExecuteAsync(null);
        Assert.Equal(SuiteScreen.EditTest, page.Screen);

        await page.BackToLibraryCommand.ExecuteAsync(null);
        Assert.Equal(SuiteScreen.SuiteList, page.Screen);
        Assert.Equal(2, page.PageTab);
        Assert.Equal(SuiteEditSource.Suite, page.EditSource);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task The_Test_Library_crumb_returns_to_the_Test_Library_tab()
    {
        TestLibrary.Save("Beta library test", "CT", Test("libB", "Beta", "Lib"));
        var page = new TestSuitesViewModel();
        page.Library.Refresh();
        await page.EditLibraryTestCommand.ExecuteAsync(page.Library.Entries.First());

        await page.NavigateToCrumbCommand.ExecuteAsync(page.Breadcrumbs[1]);

        Assert.Equal(SuiteScreen.SuiteList, page.Screen);
        Assert.Equal(2, page.PageTab);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task The_Input_Pages_card_is_enabled_by_default()
    {
        var page = OpenDraftPage();
        await page.OpenSuiteCommand.ExecuteAsync(null);
        var cards = page.Home!.Cards;

        Assert.Equal(new[] { "Tests and Outline", "Input Pages", "Scope", "Preview and Try", "Problems", "Publish" }, cards.Select(c => c.Title).ToArray());
        var inputPages = cards[1];
        Assert.True(page.Home.InputPagesAvailable);
        Assert.True(inputPages.IsAvailable);
        Assert.True(inputPages.OpenCommand.CanExecute(null));
        Assert.All(cards, c => Assert.True(c.IsAvailable));
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task The_Input_Pages_card_is_disabled_when_input_pages_are_not_available()
    {
        var page = OpenDraftPage();
        await page.OpenSuiteCommand.ExecuteAsync(null);
        var inputPages = page.Home!.Cards[1];

        page.Home.InputPagesAvailable = false;

        Assert.False(inputPages.IsAvailable);
        Assert.Equal("Coming with input pages", inputPages.UnavailableText);
        Assert.False(inputPages.OpenCommand.CanExecute(null));
        Assert.All(page.Home.Cards.Where(c => c.Title != "Input Pages"), c => Assert.True(c.IsAvailable));
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task The_Input_Pages_card_summary_shows_the_page_count()
    {
        var page = OpenDraftPage();
        await page.OpenSuiteCommand.ExecuteAsync(null);
        var inputPages = page.Home!.Cards[1];

        page.Home.Update(0, 0, 0, 0, 0, 3);
        Assert.Equal("3 input pages", inputPages.Summary);

        page.Home.Update(0, 0, 0, 0, 0, 1);
        Assert.Equal("1 input page", inputPages.Summary);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task Home_cards_show_counts_and_open_their_screens()
    {
        var page = OpenDraftPage();
        page.AddSuggestedTest(page.Draft!, Test("navC", "Nav C", "Group C"));
        await page.OpenSuiteCommand.ExecuteAsync(null);
        var cards = page.Home!.Cards;
        Assert.Contains("test", cards[0].Summary);
        Assert.Contains("group", cards[0].Summary);

        await cards[2].OpenCommand.ExecuteAsync(null);
        Assert.Equal(SuiteScreen.Scope, page.Screen);
        page.Dispose();
    }
}
