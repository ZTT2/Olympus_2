using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Olympus_2.Views.Designer;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Designer;

/// <summary>
///     Redesign C1, stage 0: Open Suite always lands in a draft (made from the latest version when the suite has none), there is no
///     suite home, and the suite toolbar (draft chip, problems chip, Save Draft, Publish, Add Test, More) sits over the draft's screens.
/// </summary>
public sealed class SuiteToolbarTests : AdminDatabaseTests
{
    private static TestSuite Suite(string modality, bool withDraft)
    {
        var suite = SuiteManager.GetSuites().First(s => s.Modality == modality);
        if (SuiteManager.GetDraft(suite.Id) is { } old) SuiteManager.DeleteDraft(old.Id);
        if (withDraft) SuiteManager.CreateDraft(suite.Id, SuiteManager.GetLatestPublished(suite.Id)?.Id);
        return suite;
    }

    private static TestSuitesViewModel PageOn(TestSuite suite)
    {
        var page = new TestSuitesViewModel();
        page.List.SelectedSuite = page.List.Suites.First(s => s.Id == suite.Id);
        return page;
    }

    [AvaloniaFact]
    public async Task Open_Suite_without_a_draft_makes_one_from_the_latest_published_version()
    {
        var ct = Suite("CT", withDraft: false);
        var latest = SuiteManager.GetLatestPublished(ct.Id)!;
        using var page = PageOn(ct);

        await page.OpenSuiteCommand.ExecuteAsync(null);

        var draft = SuiteManager.GetDraft(ct.Id);
        Assert.NotNull(draft);
        Assert.Equal(latest.Id, draft!.BasedOnVersionId);
        Assert.Equal(latest.Definition, draft.Definition);
        Assert.Equal(SuiteScreen.Outline, page.Screen);
        Assert.Equal(draft.Id, page.Draft!.VersionId);
        Assert.True(page.Draft.MadeOnOpen);
        Assert.Equal(latest.VersionNumber, page.Draft.BasedOnNumber);
        Assert.Equal(latest.VersionNumber + 1, page.Draft.DraftNumber);
        Assert.Contains("Opening the suite made this draft", page.Draft.DraftChipTip);
    }

    [AvaloniaFact]
    public async Task Open_Suite_with_a_draft_opens_it_and_makes_no_other()
    {
        var ct = Suite("CT", withDraft: true);
        var existing = SuiteManager.GetDraft(ct.Id)!;
        using var page = PageOn(ct);

        await page.OpenSuiteCommand.ExecuteAsync(null);

        Assert.Equal(existing.Id, SuiteManager.GetDraft(ct.Id)!.Id);
        Assert.Single(SuiteManager.GetVersions(ct.Id), v => v.State == SuiteStates.Draft);
        Assert.Equal(existing.Id, page.Draft!.VersionId);
        Assert.False(page.Draft.MadeOnOpen);
        Assert.Equal(SuiteScreen.Outline, page.Screen);
    }

    [AvaloniaFact]
    public async Task The_draft_chip_names_the_draft_its_source_and_the_save_state()
    {
        var ct = Suite("CT", withDraft: false);
        var latest = SuiteManager.GetLatestPublished(ct.Id)!.VersionNumber!.Value;
        using var page = PageOn(ct);
        await page.OpenSuiteCommand.ExecuteAsync(null);
        var draft = page.Draft!;

        Assert.Matches($@"^Draft v{latest + 1} · from v{latest} · saved \d\d:\d\d$", draft.DraftChipText);
        Assert.Equal($"Draft v{latest + 1}", draft.StateText);
        Assert.Matches(@"^Saved \d\d:\d\d$", draft.SaveStateText);

        draft.Definition.Tests[0].Name += " (edited)";
        draft.MarkEdited(null);
        Assert.Equal($"Draft v{latest + 1} · from v{latest} · unsaved changes", draft.DraftChipText);
        Assert.Matches(@"^Unsaved changes, last saved \d\d:\d\d$", draft.SaveStateText);

        draft.SaveCommand.Execute(null);
        Assert.False(draft.IsDirty);
        Assert.Matches(@"· saved \d\d:\d\d$", draft.DraftChipText);
    }

    [AvaloniaFact]
    public async Task The_toolbar_shows_on_the_draft_screens_and_the_breadcrumb_on_the_others()
    {
        using var page = PageOn(Suite("CT", withDraft: true));
        Assert.False(page.ShowsSuiteToolbar);

        await page.OpenSuiteCommand.ExecuteAsync(null);
        Assert.True(page.ShowsSuiteToolbar);
        Assert.False(page.ShowsBreadcrumbBar);

        await page.ShowScreenCommand.ExecuteAsync(SuiteScreen.Scope);
        Assert.True(page.ShowsSuiteToolbar);

        // TST-08: Publish is a side sheet inside the frame, so the frame stays.
        await page.ShowScreenCommand.ExecuteAsync(SuiteScreen.Publish);
        Assert.True(page.ShowsSuiteToolbar);
        Assert.True(page.IsPublishSheetOpen);
        page.Publishing!.CancelCommand.Execute(null);
        Assert.Equal(SuiteScreen.Scope, page.Screen);

        await page.ShowScreenCommand.ExecuteAsync(SuiteScreen.Versions);
        Assert.False(page.ShowsSuiteToolbar);
        Assert.True(page.ShowsBreadcrumbBar);
    }

    [AvaloniaFact]
    public async Task The_designer_frame_hosts_one_screen_at_a_time_and_keeps_it_while_the_screen_stays()
    {
        using var page = PageOn(Suite("CT", withDraft: true));
        Assert.Null(page.DesignerScreen);
        Assert.True(page.ShowsPageTabs);

        await page.OpenSuiteCommand.ExecuteAsync(null);
        var outline = page.DesignerScreen;
        Assert.Equal(SuiteScreen.Outline, outline!.Screen);
        Assert.Same(outline, page.DesignerScreen);   // the same slot: the view is not built again
        Assert.False(page.ShowsPageTabs);

        await page.ShowScreenCommand.ExecuteAsync(SuiteScreen.Scope);
        Assert.Equal(SuiteScreen.Scope, page.DesignerScreen!.Screen);
        Assert.Null(page.LibraryEditScreen);

        await page.BackToListCommand.ExecuteAsync(null);
        Assert.Null(page.DesignerScreen);
        Assert.True(page.ShowsPageTabs);
    }

    [AvaloniaFact]
    public async Task The_problems_pill_names_errors_and_warnings_in_their_tone()
    {
        using var page = PageOn(Suite("CT", withDraft: true));
        await page.OpenSuiteCommand.ExecuteAsync(null);
        var draft = page.Draft!;
        draft.Revalidate();
        var expectedTone = draft.HasErrors ? "Bad" : draft.HasWarnings ? "Warn" : "Ok";
        Assert.Equal(expectedTone, draft.ProblemsTone);

        // A test id used twice is an error: the pill turns bad and leads with the errors.
        draft.Definition.Tests[1].Id = draft.Definition.Tests[0].Id;
        draft.MarkEdited(null);
        draft.Revalidate();
        Assert.True(draft.HasErrors);
        Assert.Equal("Bad", draft.ProblemsTone);
        Assert.StartsWith(draft.ErrorsText, draft.ProblemsChipText);
    }

    [AvaloniaFact]
    public async Task Add_Test_on_Edit_Test_goes_to_Tests_and_Outline_through_the_leave_check()
    {
        using var page = PageOn(Suite("CT", withDraft: true));
        await page.OpenSuiteCommand.ExecuteAsync(null);
        var first = page.Draft!.Definition.Tests[0];
        await page.OpenTestCommand.ExecuteAsync(first);
        page.Draft.Definition.Tests[0].Name += " (edited)";
        page.Draft.MarkEdited(null);
        var count = page.Draft.Definition.Tests.Count;
        var asked = 0;
        page.LeaveChooser = _ =>
        {
            asked++;
            return Task.FromResult(LeaveChoice.Stay);
        };

        // The edit is saved on leaving (TST-10): no question, then the test is added on Tests and Outline.
        await page.AddBlankTestCommand.ExecuteAsync(null);

        Assert.Equal(0, asked);

        Assert.Equal(SuiteScreen.Outline, page.Screen);
        Assert.Equal(count + 1, page.Draft!.Definition.Tests.Count);
        Assert.NotSame(first, page.Draft.SelectedTest);
    }

    [AvaloniaFact]
    public async Task Open_Suite_opens_a_draft_made_elsewhere_after_the_list_was_read()
    {
        var ct = Suite("CT", withDraft: false);
        using var page = PageOn(ct);
        var made = SuiteManager.CreateDraft(ct.Id, SuiteManager.GetLatestPublished(ct.Id)!.Id);

        await page.OpenSuiteCommand.ExecuteAsync(null);

        Assert.Equal(SuiteScreen.Outline, page.Screen);
        Assert.Equal(made.Id, page.Draft!.VersionId);
        Assert.Single(SuiteManager.GetVersions(ct.Id), v => v.State == SuiteStates.Draft);
    }

    [AvaloniaFact]
    public void Publish_opens_a_side_sheet_beside_the_draft_and_Cancel_closes_it()
    {
        using var page = PageOn(Suite("CT", withDraft: true));
        page.OpenSuiteCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        var window = new Window { Width = 1600, Height = 900, Content = page };
        window.DataTemplates.Add(new ViewLocator());
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var sheet = window.GetVisualDescendants().OfType<Olympus_2.Controls.SideSheet>().Single(s => s.Name == "PublishSheet");
        Assert.False(sheet.IsOpen);

        page.PublishCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Dispatcher.UIThread.RunJobs();
        Assert.True(sheet.IsOpen);
        Assert.Equal(SuiteScreen.Outline, page.Screen);
        Assert.NotNull(window.GetVisualDescendants().OfType<SuiteDraftPane>().SingleOrDefault());   // the draft stays in view
        Assert.Equal($"Publish v{page.Publishing!.NextVersionNumber}", sheet.PrimaryText);
        Assert.Same(page.Publishing.PublishCommand, sheet.PrimaryCommand);
        Assert.Same(page.Publishing.CancelCommand, sheet.CancelCommand);
        Assert.NotNull(sheet.GetVisualDescendants().OfType<PublishSuiteView>().SingleOrDefault());

        page.Publishing.CancelCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(sheet.IsOpen);
        Assert.Null(page.Publishing);
        window.Close();
    }

    /// <summary>Try draft on unit is a side sheet (TST-09), not a dialog card: Start trial run is its one primary, Cancel closes it.</summary>
    [AvaloniaFact]
    public void Try_draft_on_unit_opens_a_side_sheet_beside_the_draft_and_Cancel_closes_it()
    {
        using var page = PageOn(Suite("CT", withDraft: true));
        page.OpenSuiteCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        var window = new Window { Width = 1600, Height = 900, Content = page };
        window.DataTemplates.Add(new ViewLocator());
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var sheet = window.GetVisualDescendants().OfType<Olympus_2.Controls.SideSheet>().Single(s => s.Name == "TrySheet");
        Assert.False(sheet.IsOpen);

        var draft = page.Draft!;
        var dialog = new ShadUI.DialogManager();
        draft.DialogProvider = () => dialog;
        draft.TryOnUnitCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(sheet.IsOpen);
        Assert.NotNull(window.GetVisualDescendants().OfType<SuiteDraftPane>().SingleOrDefault());   // the draft stays in view
        Assert.Equal(draft.Trying!.SheetTitle, sheet.Title);
        Assert.Equal("Start trial run", sheet.PrimaryText);
        Assert.Same(draft.Trying.StartCommand, sheet.PrimaryCommand);
        Assert.Same(draft.Trying.CancelCommand, sheet.CancelCommand);
        Assert.NotNull(sheet.GetVisualDescendants().OfType<TryDraftView>().SingleOrDefault());

        draft.Trying.CancelCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(sheet.IsOpen);
        Assert.Null(draft.Trying);
        window.Close();
    }

    [AvaloniaFact]
    public void The_suite_toolbar_binds_its_actions_to_the_page_and_the_draft()
    {
        using var page = PageOn(Suite("CT", withDraft: true));
        page.OpenSuiteCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        var window = new Window { Width = 1600, Height = 900, Content = page };
        window.DataTemplates.Add(new ViewLocator());
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var toolbar = window.GetVisualDescendants().OfType<SuiteToolbar>().Single();
        Assert.True(toolbar.IsEffectivelyVisible);

        Button Named(string name) => window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name);
        // The designer frame (TST-01): Back to the list, the suite and its state pill, Publish… as the one primary (Ctrl+P).
        var frame = toolbar.GetVisualDescendants().OfType<Olympus_2.Controls.EditorFrame>().Single();
        Assert.Same(page.BackToListCommand, frame.BackCommand);
        Assert.Same(page.PublishCommand, frame.PrimaryCommand);
        Assert.Equal("Ctrl+P", frame.PrimaryKeys);
        Assert.Same(page.ActiveSaveCommand, frame.SaveCommand);
        Assert.Equal(page.List.SelectedSuite!.Name, frame.Title);
        Assert.Equal($"Draft v{page.Draft!.DraftNumber}", frame.StateText);
        Assert.Equal(page.Draft.SaveStateText, frame.SaveStateText);
        Assert.Same(page.Draft.SaveCommand, Named("SaveDraftButton").Command);
        Assert.Same(page.Draft.UndoCommand, Named("UndoButton").Command);
        Assert.Same(page.ShowScreenCommand, Named("ProblemsChip").Command);
        Assert.Equal(SuiteScreen.Problems, Named("ProblemsChip").CommandParameter);
        Assert.Equal(SuiteScreen.Preview, Named("PreviewButton").CommandParameter);
        var primaries = window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Classes.Contains("Primary")).ToList();
        Assert.Single(primaries);
        // Add test is the outline's own add, in the outline panel's head.
        var add = Named("AddTestButton");
        Assert.NotNull(add.FindAncestorOfType<SuiteDraftPane>());
        var addMenu = Assert.IsType<MenuFlyout>(add.Flyout);
        addMenu.ShowAt(add);
        Dispatcher.UIThread.RunJobs();
        var items = addMenu.Items.OfType<MenuItem>().ToList();
        Assert.Same(page.AddBlankTestCommand, items.Single(i => i.Name == "AddBlankTestItem").Command);
        Assert.Same(page.AddFromPatternCommand, items.Single(i => i.Name == "AddFromPatternItem").Command);
        Assert.Same(page.DuplicateSelectedTestCommand, items.Single(i => i.Name == "DuplicateTestItem").Command);
        addMenu.Hide();
        Assert.Contains(frame.MenuItems.OfType<MenuItem>(), i => i.Name == "TryOnUnitItem");
        // No suite home and no ribbon on the screen any more.
        var texts = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        Assert.DoesNotContain("Back To Suite Home", texts);
        Assert.DoesNotContain("Suggest From Pattern…", texts);
        window.Close();
    }
}
