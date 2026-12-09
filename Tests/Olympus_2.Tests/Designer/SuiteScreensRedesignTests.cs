using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Olympus_2.Views.Designer;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Designer;

/// <summary>
///     Phase 4 of the UI redesign on the Test Suites screens: every Back button reads "Back To" and the screen it returns to; the filtered-empty states clear the filter.
/// </summary>
public sealed class SuiteScreensRedesignTests : AdminDatabaseTests
{
    [AvaloniaFact]
    public void Back_label_names_the_screen_it_returns_to()
    {
        var page = new TestSuitesViewModel();

        Assert.Equal("Back To Suites", page.GoBackText);
        page.PreviousScreen = SuiteScreen.EditTest;
        Assert.Equal("Back To Edit Test", page.GoBackText);
        page.PreviousScreen = SuiteScreen.Outline;
        Assert.Equal("Back To Tests and Outline", page.GoBackText);
        page.EditSource = SuiteEditSource.Library;
        Assert.Equal("Back To Test Library", page.GoBackText);
    }

    [AvaloniaFact]
    public void Clear_Filter_empties_the_filter_on_the_suite_list_and_the_test_library()
    {
        var list = new SuiteListViewModel { FilterText = "no such suite" };
        list.SelectGroup("CT");
        list.ClearFilterCommand.Execute(null);
        Assert.Equal(string.Empty, list.FilterText);
        Assert.Null(list.SelectedGroup);

        var library = new LibraryViewModel { FilterText = "nothing", ModalityFilter = "CT" };
        library.ClearFilterCommand.Execute(null);
        Assert.Equal(string.Empty, library.FilterText);
        Assert.Equal(LibraryViewModel.AllModalities, library.ModalityFilter);
    }

    // ------------------------------------------------------------------ Rework R1-E: the suite list with a preview (sample Option 2)

    /// <summary>Gives the suite of <paramref name="modality"/> a fresh draft (true) or none (false) and returns it.</summary>
    private static TestSuite PrepareSuite(string modality, bool withDraft)
    {
        var suite = SuiteManager.GetSuites().First(s => s.Modality == modality);
        if (SuiteManager.GetDraft(suite.Id) is { } old) SuiteManager.DeleteDraft(old.Id);
        if (withDraft) SuiteManager.CreateDraft(suite.Id, SuiteManager.GetLatestPublished(suite.Id)?.Id);
        return suite;
    }

    private static void Select(TestSuitesViewModel page, TestSuite suite)
    {
        page.List.SelectedSuite = null;
        page.List.SelectedSuite = page.List.Suites.First(s => s.Id == suite.Id);
    }

    [AvaloniaFact]
    public void Selecting_a_suite_fills_the_preview_with_the_numbers_of_its_draft()
    {
        var ct = PrepareSuite("CT", withDraft: true);
        using var page = new TestSuitesViewModel();
        Select(page, ct);

        Assert.True(page.HasPreview);
        Assert.True(page.PreviewIsDraft);
        Assert.Equal(ct.Name, page.PreviewTitle);
        Assert.StartsWith("CT · ", page.PreviewSubtitle);
        Assert.NotNull(page.Draft);
        Assert.Equal(page.Draft!.Definition.Tests.Count, page.PreviewTestCount);
        Assert.Equal(page.Draft.Definition.Pages.Count, page.PreviewPageCount);
        Assert.StartsWith($"{page.PreviewTestCount} in ", page.PreviewTestsText);
        var problems = page.Draft.ErrorCount + page.Draft.WarningCount;
        var (errors, warnings) = (page.Draft.ErrorsText, page.Draft.WarningsText);
        var expected = (page.Draft.ErrorCount, page.Draft.WarningCount) switch
        {
            (0, 0) => "No problems",
            (> 0, 0) => errors,
            (0, _) => warnings,
            _ => $"{errors}, {warnings}"
        };
        Assert.Equal(expected, page.Draft.ProblemsChipText);
        Assert.Equal(problems > 0, page.PreviewHasProblems);
        Assert.Equal(page.PreviewTestCount + page.PreviewGroupCount, page.PreviewOutline.Count);
        Assert.Equal(page.PreviewGroupCount, page.PreviewOutline.Count(r => r.IsGroup));
    }

    [AvaloniaFact]
    public void A_suite_without_a_draft_previews_its_published_version_and_offers_Open_Suite()
    {
        var ct = PrepareSuite("CT", withDraft: false);
        using var page = new TestSuitesViewModel();
        Select(page, ct);

        Assert.True(page.HasPreview);
        Assert.False(page.PreviewIsDraft);
        Assert.False(page.PreviewHasProblems);
        Assert.Contains("Version", page.PreviewSubtitle);
    }

    [AvaloniaFact]
    public async Task Back_To_Suites_returns_to_the_list_with_the_same_suite_previewed()
    {
        var ct = PrepareSuite("CT", withDraft: true);
        using var page = new TestSuitesViewModel();
        Select(page, ct);
        await page.OpenSuiteCommand.ExecuteAsync(null);
        Assert.Equal(SuiteScreen.Outline, page.Screen);

        await page.BackToListCommand.ExecuteAsync(null);

        Assert.Equal(SuiteScreen.SuiteList, page.Screen);
        Assert.True(page.ShowsPreview);
        Assert.Equal(ct.Name, page.PreviewTitle);
    }

    /// <summary>The page in a window through the view locator, as the app shows it.</summary>
    private static (Window Window, TestSuitesView View) Show(TestSuitesViewModel page)
    {
        var window = new Window { Width = 1456, Height = 819, Content = page };
        window.DataTemplates.Add(new ViewLocator());
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, window.GetVisualDescendants().OfType<TestSuitesView>().Single());
    }

    [AvaloniaFact]
    public void Enter_on_a_row_opens_the_suite_as_Open_did()
    {
        var ct = PrepareSuite("CT", withDraft: true);
        using var page = new TestSuitesViewModel();
        var (window, view) = Show(page);
        Select(page, ct);
        Dispatcher.UIThread.RunJobs();

        var rows = view.GetVisualDescendants().OfType<SuiteListPane>().Single().GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "SuiteRows");
        rows.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, Source = rows });
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(SuiteScreen.Outline, page.Screen);
        Assert.Same(page.OpenSuiteCommand, page.List.OpenCommand);
        window.Close();
    }

    [AvaloniaFact]
    public void The_list_has_the_page_header_row_Open_buttons_and_every_action_is_bound()
    {
        var ct = PrepareSuite("CT", withDraft: true);
        using var page = new TestSuitesViewModel();
        var (window, view) = Show(page);
        Select(page, ct);
        Dispatcher.UIThread.RunJobs();

        var texts = view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        // TST-07: the page header (New suite is the primary) and an Open button at each row's end.
        Assert.Contains("Test Suites", texts);
        Assert.Contains("New suite", texts);
        Assert.Contains("Open", texts);
        Assert.DoesNotContain("Action", texts);
        Assert.False(page.ShowsBreadcrumbBar);
        Assert.Contains("Versions", texts);
        Assert.DoesNotContain("Edit Draft", texts);
        Assert.Contains("Open Suite", texts);
        Assert.Contains("Outline", texts);

        Button Named(string text) => view.GetVisualDescendants().OfType<Button>()
            .First(b => b.IsEffectivelyVisible && b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text));
        Assert.NotNull(view.FindControl<MenuItem>("ImportSuiteItem"));
        Assert.Same(page.ShowScreenCommand, Named("Versions").Command);
        Assert.Equal(SuiteScreen.Versions, Named("Versions").CommandParameter);
        Assert.Same(page.OpenSuiteCommand, Named("Open Suite").Command);
        Assert.Same(page.NewSuiteCommand, Named("New suite").Command);
        var goToProblems = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "GoToProblemsButton");
        Assert.Same(page.ShowScreenCommand, goToProblems.Command);
        Assert.Equal(SuiteScreen.Problems, goToProblems.CommandParameter);
        window.Close();
    }

    [AvaloniaFact]
    public void With_no_suite_selected_the_preview_says_Select_a_suite()
    {
        using var page = new TestSuitesViewModel();
        var (window, view) = Show(page);
        page.List.SelectedSuite = null;
        Dispatcher.UIThread.RunJobs();

        Assert.False(page.HasPreview);
        var preview = view.GetVisualDescendants().OfType<SuitePreviewPane>().Single();
        var texts = preview.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        Assert.Contains("Select a suite", texts);
        Assert.Contains("Its tests, scope and problems show here.", texts);
        window.Close();
    }
}
