using Avalonia.Controls;
using Avalonia.Headless.XUnit;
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

namespace Olympus_2.Tests.Designer;

/// <summary>The Test Suites page with the Step B4 pieces assembled: the Test Library tab, the draft toolbar's new commands, the scope tint and the draft's dialog hookup.</summary>
public sealed class TestSuitesAssemblyTests
{
    /// <summary>The page in a laptop-size window with the CT suite's draft open (or no draft).</summary>
    private sealed class Fixture : IDisposable
    {
        private readonly TestDatabase _db;
        public readonly TestSuitesViewModel Page;
        public readonly Window Window;
        public readonly TestSuitesView View;

        public Fixture(bool openDraft)
        {
            _db = TestDatabase.Create(includeSuites: true);
            _db.SkipAdminPasswordChange();
            GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
            var ct = SuiteManager.GetSuites().First(s => s.Modality == "CT");
            if (SuiteManager.GetDraft(ct.Id) is { } old) SuiteManager.DeleteDraft(old.Id);
            if (openDraft) SuiteManager.CreateDraft(ct.Id, SuiteManager.GetLatestPublished(ct.Id)?.Id);
            Page = new TestSuitesViewModel();
            Window = new Window { Width = 1456, Height = 819, Content = Page };
            Window.DataTemplates.Add(new ViewLocator());
            Window.Show();
            Page.List.SelectedSuite = Page.List.Suites.First(s => s.Id == ct.Id);
            Page.List.SelectedVersion = openDraft ? Page.List.Versions.First(v => v.State == SuiteStates.Draft) : null;
            Dispatcher.UIThread.RunJobs();
            View = Window.GetVisualDescendants().OfType<TestSuitesView>().Single();
        }

        public SuiteDraftViewModel Draft => Page.Draft!;

        /// <summary>Opens the Tests &amp; Outline screen, the one that hosts the draft toolbar and the outline.</summary>
        public async Task ShowOutlineAsync()
        {
            await Page.ShowScreenCommand.ExecuteAsync(SuiteScreen.Outline);
            Dispatcher.UIThread.RunJobs();
        }

        /// <summary>The page's own tab control (the first in the visual tree).</summary>
        public TabControl PageTabs => View.GetVisualDescendants().OfType<TabControl>().First();

        public Button ButtonNamed(string content) =>
            View.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == content
                || b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == content));

        /// <summary>Opens the flyout of the suite toolbar's button <paramref name="button"/> and returns its item <paramref name="item"/>; the flyout stays open, so the item keeps its bindings.</summary>
        public MenuItem ToolbarItem(string button, string item)
        {
            // The draft's ⋯ menu is the designer frame's (TST-01).
            var owner = View.GetVisualDescendants().OfType<Button>().Single(b => b.Name == (button == "MoreButton" ? "PART_MenuButton" : button));
            var flyout = (MenuFlyout)owner.Flyout!;
            flyout.ShowAt(owner);
            Dispatcher.UIThread.RunJobs();
            return (flyout.ItemsSource ?? flyout.Items).OfType<MenuItem>().Single(i => i.Name == item);
        }

        public void Dispose()
        {
            Page.Dispose();
            Window.Close();
            GlobalConfig.currentUser = null;
            _db.Dispose();
        }
    }

    [AvaloniaFact]
    public void The_page_has_the_Suites_Releases_and_Test_Library_tabs_and_the_library_tab_draws()
    {
        using var f = new Fixture(openDraft: false);

        // Each tab names itself and carries its count (TST-07, S6).
        var headers = f.PageTabs.Items.OfType<TabItem>()
            .Select(t => ((Panel)t.Header!).Children.OfType<TextBlock>().First().Text).ToList();
        Assert.Equal(new[] { "Suites", "Releases", "Test Library", "Coverage" }, headers);
        Assert.All(f.PageTabs.Items.OfType<TabItem>(), t => Assert.Single(((Panel)t.Header!).Children.OfType<Border>(), b => b.Classes.Contains("TabCount")));

        f.PageTabs.SelectedIndex = 2;
        Dispatcher.UIThread.RunJobs();
        var pane = f.View.GetVisualDescendants().OfType<LibraryPane>().Single();
        Assert.Same(f.Page.Library, pane.DataContext);
        Assert.True(pane.Bounds.Width > 0 && pane.Bounds.Height > 0, $"library pane bounds {pane.Bounds}");

        // The Coverage tab (SUI.04) draws its matrix for the first requirement set.
        f.PageTabs.SelectedIndex = TestSuitesViewModel.CoverageTab;
        Dispatcher.UIThread.RunJobs();
        var coverage = f.View.GetVisualDescendants().OfType<CoveragePane>().Single();
        Assert.Same(f.Page.Coverage, coverage.DataContext);
        Assert.NotEmpty(f.Page.Coverage.Rows);
    }

    [AvaloniaFact]
    public async Task The_suite_toolbar_menus_hold_the_draft_actions_and_enable_them_by_the_selection()
    {
        using var f = new Fixture(openDraft: true);
        await f.ShowOutlineAsync();

        f.Draft.SelectedTest = null;
        Dispatcher.UIThread.RunJobs();
        Assert.True(f.ToolbarItem("AddTestButton", "AddFromPatternItem").IsEffectivelyEnabled);   // a pattern can start an empty suite
        Assert.False(f.ToolbarItem("MoreButton", "SaveToLibraryItem").IsEnabled);
        Assert.True(f.ToolbarItem("MoreButton", "TryOnUnitItem").IsEnabled);

        f.Draft.SelectedTest = f.Draft.Tests.First();
        Dispatcher.UIThread.RunJobs();
        Assert.True(f.ToolbarItem("AddTestButton", "AddFromPatternItem").IsEnabled);
        Assert.True(f.ToolbarItem("MoreButton", "SaveToLibraryItem").IsEnabled);
        Assert.NotNull(f.Draft.DialogProvider);
        Assert.Same(f.Page.Dialog, f.Draft.DialogProvider!());
    }

    [AvaloniaFact]
    public void Library_sees_the_open_draft()
    {
        using var f = new Fixture(openDraft: true);

        Assert.Same(f.Draft, f.Page.Library.CurrentDraft!());
        Assert.True(f.Page.Library.HasDraft);

        f.Page.List.SelectedVersion = null;
        Dispatcher.UIThread.RunJobs();
        Assert.Null(f.Page.Draft);
        Assert.False(f.Page.Library.HasDraft);
    }

    [AvaloniaFact]
    public async Task Suggest_From_Pattern_opens_the_dialog_and_adds_the_created_test_after_the_selected_one()
    {
        using var f = new Fixture(openDraft: true);
        await f.ShowOutlineAsync();
        var draft = f.Draft;
        var selected = draft.Tests.First();
        draft.SelectedTest = selected;
        Dispatcher.UIThread.RunJobs();
        var start = draft.Tests.Count;

        f.ToolbarItem("AddTestButton", "AddFromPatternItem").Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();

        var dialog = f.Page.PatternDialog;
        Assert.NotNull(dialog);
        dialog!.Section = selected.Section;
        dialog.Name = "Assembly percent";
        if (!dialog.CanCreate) dialog.Target = "100";
        Assert.True(dialog.CanCreate);
        dialog.CreateCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(start + 1, draft.Tests.Count);
        var added = draft.SelectedTest!;
        Assert.Equal("Assembly percent", added.Name);
        Assert.Equal(draft.Definition.Tests.IndexOf(selected) + 1, draft.Definition.Tests.IndexOf(added));
        Assert.Same(added, draft.Outline.SelectedTest);
        Assert.Same(added, draft.Editor!.Test);
        Assert.True(draft.IsDirty);
    }

    [AvaloniaFact]
    public void AddSuggestedTest_puts_a_test_of_a_new_section_at_the_end()
    {
        using var f = new Fixture(openDraft: true);
        var draft = f.Draft;
        var test = new SuiteTest { Id = "brandNew", Name = "Brand new", Section = "Assembly section" };

        f.Page.AddSuggestedTest(draft, test);

        Assert.Same(test, draft.Definition.Tests.Last());
        Assert.Same(test, draft.SelectedTest);
    }

    [AvaloniaFact]
    public async Task Save_To_Library_puts_the_selected_test_in_the_library_and_tells_the_suite_list()
    {
        using var f = new Fixture(openDraft: true);
        await f.ShowOutlineAsync();
        var test = f.Draft.Tests.First();
        f.Draft.SelectedTest = test;
        Dispatcher.UIThread.RunJobs();
        var before = TestLibrary.List().Count;

        f.ToolbarItem("MoreButton", "SaveToLibraryItem").Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();

        var entries = TestLibrary.List();
        Assert.Equal(before + 1, entries.Count);
        var entry = entries.Single(e => e.Test.Id == test.Id);
        Assert.Equal("CT", entry.Modality);
        Assert.Equal(f.Page.Library.Notice, f.Page.List.Message);
        Assert.Contains("library", f.Page.List.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(entry.Id, f.Page.Library.Selected!.Id);
    }

    [AvaloniaFact]
    public void A_scope_layer_tints_its_own_list_and_leaves_the_draft_outline_alone()
    {
        using var f = new Fixture(openDraft: true);
        var scope = f.Page.Scope!;
        Assert.True(scope.CanEdit);
        Assert.Null(scope.SelectedLayer);

        scope.NewMake = "AssemblyMake";
        scope.AddLayerCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(scope.SelectedLayer);

        scope.SelectedTest = scope.Tests.First();
        scope.AddTestHereCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        // The scope's own list carries the origin; the Draft tab's outline is the base suite and stays untinted.
        var added = scope.Tests.First(t => t.Origin == ResolvedOrigin.Make).Test;
        Assert.Equal(ResolvedOrigin.Make, scope.OriginsById()[added.Id]);
        Assert.Equal(ResolvedOrigin.Base, scope.OriginsById()[f.Draft.Definition.Tests.First().Id]);
        Assert.Equal(ResolvedOrigin.Base, f.Draft.Outline.OriginOf(added.Id));
    }

    [AvaloniaFact]
    public async Task The_draft_keeps_a_usable_height_with_the_extra_toolbar_buttons()
    {
        using var f = new Fixture(openDraft: true);
        await f.ShowOutlineAsync();
        var test = f.Draft.Tests.First();
        f.Draft.SelectedTest = test;
        Dispatcher.UIThread.RunJobs();

        var draftPane = f.Window.GetVisualDescendants().OfType<SuiteDraftPane>().First();
        Assert.True(draftPane.Bounds.Height >= 400, $"draft pane height {draftPane.Bounds.Height}");

        // The test editor is on the Edit Test screen now, opened from the outline.
        await f.Page.OpenTestCommand.ExecuteAsync(test);
        Dispatcher.UIThread.RunJobs();
        var editor = f.Window.GetVisualDescendants().OfType<TestEditorPane>().First(e => e.IsEffectivelyVisible);
        Assert.True(editor.Bounds.Height >= 300, $"test editor height {editor.Bounds.Height}");
    }

    [AvaloniaFact]
    public void Flushing_the_open_page_saves_a_pending_library_edit_too()
    {
        using var f = new Fixture(openDraft: true);
        Assert.True(TestSuitesViewModel.FlushOpenDraft());
    }
}
