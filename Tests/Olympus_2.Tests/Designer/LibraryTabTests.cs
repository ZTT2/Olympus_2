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

/// <summary>The Test Library tab: Save To Library, Add To Suite…, the library's own test editor, rename, delete and the filters (spec stage B section 8.4).</summary>
public sealed class LibraryTabTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly SuiteManager _manager = new();

    public LibraryTabTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    private static SuiteTest CoefficientTest(string id = "libcc", string name = "Coefficient of variation", string section = "Uniformity") => new()
    {
        Id = id,
        Name = name,
        Section = section,
        Formula = "{x.cov} times 100",
        Decimals = 1,
        Inputs = { new SuiteInput { Id = "x", Label = "Reading", Readings = "n" } },
        Limits = new SuiteLimits { Max = "2" }
    };

    private SuiteDraftViewModel NewDraft()
    {
        var draft = _manager.CreateDraft(_manager.GetSuiteByModality("CT")!.Id, null);
        return new SuiteDraftViewModel(_manager, draft.Id, SuiteDefinition.FromJson(draft.Definition));
    }

    private sealed class FakeTimer : IDraftTimer
    {
        public event Action? Tick;
        public bool Running;

        public void Start(TimeSpan interval) => Running = true;

        public void Stop() => Running = false;

        public void Fire() => Tick?.Invoke();
    }

    [AvaloniaFact]
    public void Save_to_library_copies_the_test_and_a_later_suite_edit_changes_no_entry()
    {
        var vm = new LibraryViewModel();
        Assert.True(vm.IsLibraryEmpty);
        var test = CoefficientTest();

        var entry = vm.SaveToLibrary(test, "CT");

        Assert.NotNull(entry);
        Assert.Equal("Coefficient of variation", entry.Name);
        Assert.Equal("CT", entry.Modality);
        Assert.Same(entry, vm.Selected);
        Assert.Contains(entry, vm.Entries);
        Assert.False(vm.IsLibraryEmpty);
        Assert.Contains("Coefficient of variation", vm.Notice);
        Assert.NotNull(vm.Editor);

        test.Formula = "{x.average}";
        test.Inputs[0].Label = "Changed";
        var stored = TestLibrary.Get(entry.Id)!;
        Assert.Equal("{x.cov} times 100", stored.Test.Formula);
        Assert.Equal("Reading", stored.Test.Inputs[0].Label);
        Assert.Equal("{x.cov} times 100", vm.Selected!.Test.Formula);
    }

    [AvaloniaFact]
    public void Add_to_suite_makes_the_id_unique_marks_the_draft_dirty_and_selects_the_copy()
    {
        var vm = new LibraryViewModel();
        var entry = vm.SaveToLibrary(CoefficientTest("libcc"), null)!;
        var draft = NewDraft();
        var existing = draft.Definition.Tests.Count;
        draft.Definition.Tests.Add(CoefficientTest("libcc", "Existing", "Uniformity"));
        draft.Tests.Add(draft.Definition.Tests[^1]);
        Assert.False(draft.IsDirty);

        var added = vm.AddToSuite(entry, draft);

        Assert.NotNull(added);
        Assert.Equal("libcc_2", added.Id);
        Assert.Contains(added, draft.Definition.Tests);
        Assert.Equal(existing + 2, draft.Definition.Tests.Count);
        Assert.Equal(draft.Definition.Tests.Select(t => t.Id), draft.Tests.Select(t => t.Id));
        Assert.True(draft.IsDirty);
        Assert.Same(added, draft.SelectedTest);
        Assert.Same(added, draft.Outline.SelectedTest);
        Assert.Contains(draft.Outline.Sections.SelectMany(s => s.Tests), t => ReferenceEquals(t, added));
        Assert.Contains("libcc_2", vm.Notice);

        // The copy in the suite and the entry share nothing.
        added.Formula = "{x.average}";
        Assert.Equal("{x.cov} times 100", TestLibrary.Get(entry.Id)!.Test.Formula);
        Assert.Equal("libcc", TestLibrary.Get(entry.Id)!.Test.Id);
    }

    [AvaloniaFact]
    public void Add_to_suite_command_adds_the_selected_entry_to_the_open_draft()
    {
        var vm = new LibraryViewModel();
        vm.SaveToLibrary(CoefficientTest("libcc"), null);
        var draft = NewDraft();
        vm.CurrentDraft = () => draft;

        Assert.True(vm.AddToSuiteCommand.CanExecute(null));
        vm.AddToSuiteCommand.Execute(null);

        Assert.Contains(draft.Definition.Tests, t => t.Id == "libcc");
        Assert.True(draft.IsDirty);
    }

    [AvaloniaFact]
    public void Add_to_suite_is_disabled_without_a_draft_or_without_a_selection()
    {
        var vm = new LibraryViewModel();
        Assert.False(vm.AddToSuiteCommand.CanExecute(null));

        vm.SaveToLibrary(CoefficientTest(), null);
        Assert.NotNull(vm.Selected);
        Assert.False(vm.HasDraft);
        Assert.False(vm.AddToSuiteCommand.CanExecute(null));

        var draft = NewDraft();
        vm.CurrentDraft = () => draft;
        Assert.True(vm.HasDraft);
        Assert.True(vm.AddToSuiteCommand.CanExecute(null));

        vm.Selected = null;
        Assert.False(vm.AddToSuiteCommand.CanExecute(null));

        vm.Selected = vm.Entries.First();
        Assert.True(vm.AddToSuiteCommand.CanExecute(null));
        vm.CurrentDraft = () => null;
        Assert.False(vm.HasDraft);
        Assert.False(vm.AddToSuiteCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public void A_library_edit_is_saved_after_the_delay_and_changes_no_suite()
    {
        var timer = new FakeTimer();
        var vm = new LibraryViewModel(timer);
        var draft = NewDraft();
        var entry = vm.SaveToLibrary(CoefficientTest("libcc"), null)!;
        var copy = vm.AddToSuite(entry, draft)!;
        Assert.Contains(copy, draft.Definition.Tests);
        vm.Selected = vm.Entries.Single();

        vm.Editor!.Formula = "{x.average}";

        Assert.True(vm.HasUnsavedChanges);
        Assert.True(timer.Running);
        Assert.Equal("{x.cov} times 100", TestLibrary.Get(entry.Id)!.Test.Formula);

        timer.Fire();

        Assert.False(vm.HasUnsavedChanges);
        Assert.Equal("{x.average}", TestLibrary.Get(entry.Id)!.Test.Formula);
        Assert.Equal("{x.cov} times 100", copy.Formula);
    }

    [AvaloniaFact]
    public void A_library_edit_is_saved_when_another_entry_is_selected_and_when_the_tab_is_left()
    {
        var vm = new LibraryViewModel();
        var first = vm.SaveToLibrary(CoefficientTest("aa", "Alpha"), null)!;
        var second = vm.SaveToLibrary(CoefficientTest("bb", "Bravo"), null)!;
        vm.Selected = vm.Entries.First(e => e.Id == first.Id);

        vm.Editor!.Formula = "{x.average}";
        vm.Selected = vm.Entries.First(e => e.Id == second.Id);

        Assert.Equal("{x.average}", TestLibrary.Get(first.Id)!.Test.Formula);
        Assert.Equal("bb", vm.Editor!.Test.Id);

        vm.Editor.Formula = "{x.max}";
        vm.Dispose();
        Assert.Equal("{x.max}", TestLibrary.Get(second.Id)!.Test.Formula);
    }

    [AvaloniaFact]
    public void A_library_edit_that_cannot_be_saved_is_kept_and_the_user_is_told()
    {
        var vm = new LibraryViewModel();
        var first = vm.SaveToLibrary(CoefficientTest("aa", "Alpha"), null)!;
        var second = vm.SaveToLibrary(CoefficientTest("bb", "Bravo"), null)!;
        vm.Selected = vm.Entries.First(e => e.Id == first.Id);
        vm.Editor!.Formula = "{x.average}";

        var notices = new List<string>();
        void Capture(string title, string message) => notices.Add(title + ": " + message);
        Olympus_2.Services.UserNotices.Raised += Capture;
        try
        {
            // The save is now refused: only an administrator may write to the library.
            GlobalConfig.currentUser = UserManager.GetUser(UserManager.AddUser(new User { Username = "phys", FirstName = "Pat", AccessLevel = AccessLevels.Physicist }, "phys-pass"));
            vm.Selected = vm.Entries.First(e => e.Id == second.Id);

            Assert.Equal(first.Id, vm.Selected!.Id);                 // stayed on the entry with the unsaved edit
            Assert.Equal("{x.average}", vm.Editor!.Test.Formula);    // the edit is still in the editor
            Assert.Single(notices);
            Assert.StartsWith("Test Library:", notices[0]);

            vm.FilterText = "zzz-matches-nothing";                   // a filter does not hide the entry either
            Assert.Contains(vm.Entries, e => e.Id == first.Id);
            vm.RefreshCommand.Execute(null);                         // nor does a reload drop the edit
            Assert.Equal("{x.average}", vm.Editor!.Test.Formula);

            GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
            vm.FilterText = string.Empty;
            vm.Selected = vm.Entries.First(e => e.Id == second.Id);  // once saving works the edit is saved and the move happens
            Assert.Equal("{x.average}", TestLibrary.Get(first.Id)!.Test.Formula);
            Assert.Equal(second.Id, vm.Selected!.Id);
        }
        finally
        {
            Olympus_2.Services.UserNotices.Raised -= Capture;
        }
    }

    [AvaloniaFact]
    public void Rename_and_delete_update_the_entries_and_delete_asks_first()
    {
        var vm = new LibraryViewModel();
        var entry = vm.SaveToLibrary(CoefficientTest("libcc", "Old name"), null)!;
        Assert.True(vm.RenameSelectedCommand.CanExecute(null));

        vm.RenameText = "New name";
        vm.RenameSelectedCommand.Execute(null);

        Assert.Equal("New name", Assert.Single(vm.Entries).Name);
        Assert.Equal("New name", TestLibrary.Get(entry.Id)!.Name);
        Assert.Equal(entry.Id, vm.Selected!.Id);

        vm.DeleteSelectedCommand.Execute(null);
        Assert.True(vm.HasConfirmation);
        Assert.NotNull(TestLibrary.Get(entry.Id));
        vm.CancelConfirmationCommand.Execute(null);
        Assert.False(vm.HasConfirmation);
        Assert.NotNull(TestLibrary.Get(entry.Id));
        Assert.Single(vm.Entries);

        vm.DeleteSelectedCommand.Execute(null);
        vm.ConfirmCommand.Execute(null);
        Assert.Empty(vm.Entries);
        Assert.Null(TestLibrary.Get(entry.Id));
        Assert.Null(vm.Selected);
        Assert.Null(vm.Editor);
        Assert.True(vm.IsLibraryEmpty);
        Assert.False(vm.DeleteSelectedCommand.CanExecute(null));
        Assert.False(vm.RenameSelectedCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public void The_filters_narrow_the_entries_by_name_id_and_modality()
    {
        TestLibrary.Save("Alpha uniformity", "CT", CoefficientTest("uni"));
        TestLibrary.Save("Bravo noise", "MRI", CoefficientTest("noise"));
        TestLibrary.Save("Charlie any", null, CoefficientTest("any"));
        var vm = new LibraryViewModel();
        Assert.Equal(3, vm.Entries.Count);
        Assert.Equal(new[] { "Alpha uniformity", "Bravo noise", "Charlie any" }, vm.Entries.Select(e => e.Name));

        vm.FilterText = "BRAVO";
        Assert.Equal("Bravo noise", Assert.Single(vm.Entries).Name);

        vm.FilterText = "uni";
        Assert.Equal("Alpha uniformity", Assert.Single(vm.Entries).Name);

        vm.FilterText = "zzz";
        Assert.Empty(vm.Entries);
        Assert.True(vm.HasNoMatches);
        Assert.False(vm.IsLibraryEmpty);

        vm.FilterText = string.Empty;
        vm.ModalityFilter = "CT";
        Assert.Equal(new[] { "Alpha uniformity", "Charlie any" }, vm.Entries.Select(e => e.Name));

        vm.ModalityFilter = LibraryViewModel.AllModalities;
        Assert.Equal(3, vm.Entries.Count);
    }

    [AvaloniaFact]
    public void A_refused_save_to_library_is_reported_and_nothing_is_added()
    {
        var vm = new LibraryViewModel();
        GlobalConfig.currentUser = new User { Username = "tech", AccessLevel = 1 };

        var entry = vm.SaveToLibrary(CoefficientTest(), null);

        Assert.Null(entry);
        Assert.NotEmpty(vm.Notice);
        Assert.Empty(vm.Entries);
    }

    private static (Window Window, LibraryPane Pane) Show(LibraryViewModel vm)
    {
        var pane = new LibraryPane { DataContext = vm };
        var window = new Window { Width = 1456, Height = 819, Content = pane };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, pane);
    }

    [AvaloniaFact]
    public void The_pane_draws_both_rows_and_offers_Edit_Test_when_a_row_is_selected()
    {
        TestLibrary.Save("Alpha uniformity", "CT", CoefficientTest("uni"));
        TestLibrary.Save("Bravo noise", null, CoefficientTest("noise"));
        var vm = new LibraryViewModel();
        var (window, pane) = Show(vm);

        Assert.True(pane.Bounds.Width > 0 && pane.Bounds.Height > 0, $"pane bounds {pane.Bounds}");
        var list = pane.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "EntryList");
        Assert.Equal(2, list.GetVisualDescendants().OfType<ListBoxItem>().Count());
        var texts = pane.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        Assert.Contains("Alpha uniformity", texts);
        Assert.Contains("Bravo noise", texts);
        Assert.Contains("Any modality", texts);
        var buttons = pane.GetVisualDescendants().OfType<Button>().ToList();
        foreach (var label in new[] { "Rename", "Delete", "Refresh" }) Assert.Contains(buttons, b => b.Content as string == label);
        Assert.Contains(buttons, b => b.Content as string == "Add To Suite…");
        Assert.DoesNotContain(pane.GetVisualDescendants().OfType<StackPanel>(), p => p.Name == "EmptyState" && p.IsEffectivelyVisible);
        Assert.DoesNotContain(pane.GetVisualDescendants().OfType<TestEditorPane>(), e => e.IsEffectivelyVisible);

        vm.Selected = vm.Entries.First();
        Dispatcher.UIThread.RunJobs();

        // The pane no longer embeds the test editor: Edit Test opens the test on the Edit Test screen (see the page test below).
        Assert.Contains(pane.GetVisualDescendants().OfType<Button>(), b => b.Content as string == "Edit Test" && b.IsEffectivelyVisible);
        Assert.DoesNotContain(pane.GetVisualDescendants().OfType<TestEditorPane>(), e => e.IsEffectivelyVisible);
        var rename = pane.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "RenameBox");
        Assert.Equal("Alpha uniformity", rename.Text);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Edit_Test_on_a_library_entry_opens_the_Edit_Test_screen_with_a_usable_editor_height()
    {
        TestLibrary.Save("Alpha uniformity", "CT", CoefficientTest("uni"));
        var page = new TestSuitesViewModel();
        var window = new Window { Width = 1456, Height = 819, Content = page };
        window.DataTemplates.Add(new ViewLocator());
        window.Show();
        Dispatcher.UIThread.RunJobs();

        await page.EditLibraryTestCommand.ExecuteAsync(page.Library.Entries.First());
        Dispatcher.UIThread.RunJobs();

        Assert.True(page.IsEditTestScreen);
        Assert.True(page.IsLibraryEdit);
        Assert.False(page.ShowSuiteLinks);
        Assert.Contains(page.Breadcrumbs, c => c.PageTab == 2);
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<Button>(), b => b.Content as string == "Preview This Test" && b.IsEffectivelyVisible);

        var editor = window.GetVisualDescendants().OfType<TestEditorPane>().First(e => e.IsEffectivelyVisible);
        Assert.True(editor.Bounds.Height >= 300, $"test editor height {editor.Bounds.Height}");
        Assert.True(editor.Bounds.Width > 0, $"test editor width {editor.Bounds.Width}");
        window.Close();
        page.Dispose();
    }

    [AvaloniaFact]
    public void The_empty_library_shows_the_empty_state_text()
    {
        var vm = new LibraryViewModel();
        var (window, pane) = Show(vm);

        var empty = pane.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "EmptyState");
        Assert.True(empty.IsEffectivelyVisible);
        Assert.True(empty.Bounds.Width > 0 && empty.Bounds.Height > 0, $"empty state bounds {empty.Bounds}");
        Assert.Contains(empty.GetVisualDescendants().OfType<TextBlock>(),
            t => t.Text == "No tests in the library yet. Use Save To Library on a test in the designer.");
        Assert.DoesNotContain(pane.GetVisualDescendants().OfType<TestEditorPane>(), e => e.IsEffectivelyVisible);
        window.Close();
    }
}
