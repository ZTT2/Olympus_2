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
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Designer;

/// <summary>The test designer's shortcuts (Ctrl+S, Ctrl+N, Ctrl+Shift+I, F2, Ctrl+D, Ctrl+Z, Ctrl+Y) on the Suites tab, and the three-pane layout of the draft.</summary>
public sealed class DesignerShortcutTests
{
    /// <summary>The page in a window with the CT suite's draft open (or no draft), the way the render tests show it.</summary>
    private sealed class Fixture : IDisposable
    {
        public readonly TestDatabase Db;
        public readonly TestSuitesViewModel Page;
        public readonly Window Window;
        public readonly TestSuitesView View;

        public Fixture(bool openDraft)
        {
            Db = TestDatabase.Create(includeSuites: true);
            Db.SkipAdminPasswordChange();
            GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
            var ct = SuiteManager.GetSuites().First(s => s.Modality == "CT");
            if (SuiteManager.GetDraft(ct.Id) is { } old) SuiteManager.DeleteDraft(old.Id);
            if (openDraft) SuiteManager.CreateDraft(ct.Id, SuiteManager.GetLatestPublished(ct.Id)?.Id);
            Page = new TestSuitesViewModel();
            Window = new Window { Width = 1456, Height = 819, Content = Page };
            Window.DataTemplates.Add(new ViewLocator());
            Window.Show();
            if (openDraft) Page.List.SelectedSuite = Page.List.Suites.First(s => s.Id == ct.Id);
            Page.List.SelectedVersion = openDraft ? Page.List.Versions.First(v => v.State == SuiteStates.Draft) : null;
            Dispatcher.UIThread.RunJobs();
            View = Window.GetVisualDescendants().OfType<TestSuitesView>().Single();
        }

        public SuiteDraftViewModel Draft => Page.Draft!;

        /// <summary>Opens the suite and shows its Tests &amp; Outline screen, where the draft area and its shortcuts live.</summary>
        public async Task ShowOutlineAsync()
        {
            await Page.OpenSuiteCommand.ExecuteAsync(null);
            await Page.ShowScreenCommand.ExecuteAsync(SuiteScreen.Outline);
            Dispatcher.UIThread.RunJobs();
        }

        /// <summary>A visible text box inside the page, so a key reaches the page the way it does from a focused box.</summary>
        public Control Target => View.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(t => t.IsEffectivelyVisible) ?? (Control)View;

        /// <summary>Presses a key on the first visible text box, or on the page itself when <paramref name="onPage"/> is set (no text box takes the key).</summary>
        public KeyEventArgs Press(Key key, KeyModifiers modifiers = KeyModifiers.None, bool onPage = false)
        {
            var e = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers };
            (onPage ? View : Target).RaiseEvent(e);
            Dispatcher.UIThread.RunJobs();
            return e;
        }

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
            Window.Close();
            GlobalConfig.currentUser = null;
            Db.Dispose();
        }
    }

    [AvaloniaFact]
    public async Task New_test_duplicate_undo_redo_and_save_work_from_the_keyboard()
    {
        using var f = new Fixture(openDraft: true);
        await f.ShowOutlineAsync();
        var draft = f.Draft;
        var start = draft.Tests.Count;
        Assert.False(draft.IsDirty);

        Assert.True(f.Press(Key.N, KeyModifiers.Control).Handled);
        Assert.Equal(start + 1, draft.Tests.Count);
        Assert.StartsWith("New test", draft.SelectedTest!.Name);

        Assert.True(f.Press(Key.D, KeyModifiers.Control).Handled);
        Assert.Equal(start + 2, draft.Tests.Count);
        Assert.EndsWith("(copy)", draft.SelectedTest!.Name);

        Assert.True(f.Press(Key.Z, KeyModifiers.Control).Handled);
        Assert.Equal(start + 1, draft.Tests.Count);

        Assert.True(f.Press(Key.Y, KeyModifiers.Control).Handled);
        Assert.Equal(start + 2, draft.Tests.Count);

        Assert.True(draft.IsDirty);
        Assert.True(f.Press(Key.S, KeyModifiers.Control).Handled);
        Assert.False(draft.IsDirty);
        Assert.Equal(string.Empty, draft.SaveError);
        var stored = SuiteDefinition.FromJson(SuiteManager.GetVersion(draft.VersionId)!.Definition);
        Assert.Equal(start + 2, stored.Tests.Count);
    }

    [AvaloniaFact]
    public void Undo_belongs_to_the_draft_even_when_there_is_nothing_to_undo()
    {
        using var f = new Fixture(openDraft: true);
        var start = f.Draft.Tests.Count;

        Assert.True(f.Press(Key.Z, KeyModifiers.Control).Handled);
        Assert.True(f.Press(Key.Y, KeyModifiers.Control).Handled);
        Assert.Equal(start, f.Draft.Tests.Count);
        Assert.False(f.Draft.IsDirty);
    }

    [AvaloniaFact]
    public async Task Ctrl_Shift_I_adds_an_input_to_the_selected_test()
    {
        using var f = new Fixture(openDraft: true);
        await f.ShowOutlineAsync();
        f.Draft.SelectedTest = f.Draft.Tests.First();
        Dispatcher.UIThread.RunJobs();
        var editor = f.Draft.Editor!;
        var inputs = editor.Inputs.Count;

        Assert.True(f.Press(Key.I, KeyModifiers.Control | KeyModifiers.Shift).Handled);

        Assert.Equal(inputs + 1, editor.Inputs.Count);
    }

    [AvaloniaFact]
    public async Task F2_opens_the_rename_panel_of_a_published_test()
    {
        using var f = new Fixture(openDraft: true);
        await f.ShowOutlineAsync();
        f.Draft.SelectedTest = f.Draft.Tests.First();
        Dispatcher.UIThread.RunJobs();
        var editor = f.Draft.Editor!;
        Assert.True(editor.CanRename, "the first test of the published CT suite is published, so its id is locked");
        Assert.False(editor.IsRenaming);

        Assert.True(f.Press(Key.F2).Handled);

        Assert.True(editor.IsRenaming);
    }

    [AvaloniaFact]
    public void Without_a_draft_the_shortcuts_do_nothing_and_do_not_throw()
    {
        using var f = new Fixture(openDraft: false);
        Assert.Null(f.Page.Draft);
        var versions = SuiteManager.GetSuites().SelectMany(s => SuiteManager.GetVersions(s.Id)).Count();

        // The suite list's filter box takes focus and handles Ctrl+Z itself, so the keys go to the page.
        foreach (var (key, modifiers) in new[]
                 {
                     (Key.S, KeyModifiers.Control), (Key.D, KeyModifiers.Control),
                     (Key.Z, KeyModifiers.Control), (Key.Y, KeyModifiers.Control), (Key.P, KeyModifiers.Control),
                     (Key.I, KeyModifiers.Control | KeyModifiers.Shift), (Key.F2, KeyModifiers.None)
                 })
            Assert.False(f.Press(key, modifiers, onPage: true).Handled, $"{modifiers}+{key} was handled without a draft");

        Assert.Null(f.Page.Draft);
        Assert.Equal(versions, SuiteManager.GetSuites().SelectMany(s => SuiteManager.GetVersions(s.Id)).Count());

        // On the suite list Ctrl+N is the page header's New suite (TST-07): it opens the form and makes nothing yet.
        Assert.True(f.Press(Key.N, KeyModifiers.Control, onPage: true).Handled);
        Assert.True(f.Page.List.IsNewSuiteOpen);
        Assert.Equal(versions, SuiteManager.GetSuites().SelectMany(s => SuiteManager.GetVersions(s.Id)).Count());
    }

    [AvaloniaFact]
    public void The_shortcuts_do_nothing_while_a_dialog_is_open()
    {
        using var f = new Fixture(openDraft: true);
        var draft = f.Draft;
        draft.Outline.AddTest();
        var start = draft.Tests.Count;
        f.Page.Dialog.CreateDialog("Test Suites", "A question").WithPrimaryButton("Yes", () => { }).Show();
        Dispatcher.UIThread.RunJobs();

        // Ctrl+Z inside a focused text box is the box's own undo (it marks the event handled), so the whole-draft undo
        // is checked through the draft's state below rather than through Handled.
        foreach (var (key, modifiers) in new[]
                 {
                     (Key.N, KeyModifiers.Control), (Key.D, KeyModifiers.Control),
                     (Key.S, KeyModifiers.Control), (Key.P, KeyModifiers.Control)
                 })
            Assert.False(f.Press(key, modifiers).Handled, $"{modifiers}+{key} was handled behind the dialog");
        f.Press(Key.Z, KeyModifiers.Control);
        f.Press(Key.Y, KeyModifiers.Control);

        Assert.Equal(start, draft.Tests.Count);
        Assert.True(draft.IsDirty);
        Assert.True(draft.CanUndo);
    }

    [AvaloniaFact]
    public async Task The_Suite_Header_button_shows_the_suite_header_editor_again()
    {
        using var f = new Fixture(openDraft: true);
        await f.ShowOutlineAsync();
        f.Draft.SelectedTest = f.Draft.Tests.First();
        Dispatcher.UIThread.RunJobs();
        var pane = f.Window.GetVisualDescendants().OfType<SuiteDraftPane>().First();
        Assert.NotNull(f.Draft.SelectedTest);
        Assert.False(pane.FindControl<Control>("SuiteHeaderEditor")!.IsEffectivelyVisible);
        var item = f.ToolbarItem("MoreButton", "SuiteHeaderItem");

        item.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.Null(f.Draft.SelectedTest);
        Assert.Null(f.Draft.Editor);
        var equipment = pane.FindControl<TextBox>("EquipmentBox")!;
        Assert.True(equipment.IsEffectivelyVisible && equipment.Bounds.Width > 0 && equipment.Bounds.Height > 0, $"equipment box bounds {equipment.Bounds}");
    }

    [AvaloniaFact]
    public async Task The_draft_area_shows_the_outline_the_test_editor_and_the_suite_header_editor()
    {
        using var f = new Fixture(openDraft: true);
        await f.ShowOutlineAsync();
        f.Draft.SelectedTest = f.Draft.Tests.First();
        Dispatcher.UIThread.RunJobs();

        // The outline and the suite header editor live on Tests & Outline; the test editor is on the Edit Test screen.
        var pane = f.Window.GetVisualDescendants().OfType<SuiteDraftPane>().First();
        var outline = pane.GetVisualDescendants().OfType<OutlinePane>().First();
        Assert.True(outline.IsEffectivelyVisible && outline.Bounds.Width > 0 && outline.Bounds.Height > 0, $"outline bounds {outline.Bounds}");
        Assert.False(pane.FindControl<Control>("SuiteHeaderEditor")!.IsEffectivelyVisible);

        await f.Page.OpenTestCommand.ExecuteAsync(f.Draft.SelectedTest);
        Dispatcher.UIThread.RunJobs();
        var editor = f.Window.GetVisualDescendants().OfType<TestEditorPane>().First(e => e.IsEffectivelyVisible);
        Assert.True(editor.Bounds.Width > 0 && editor.Bounds.Height > 0, $"test editor bounds {editor.Bounds}");
        // Only the screen on view is built (TST-03): Tests and Outline is gone while Edit Test shows.
        Assert.Empty(f.Window.GetVisualDescendants().OfType<SuiteDraftPane>());

        await f.Page.ShowScreenCommand.ExecuteAsync(SuiteScreen.Outline);
        f.Draft.SelectedTest = null;
        Dispatcher.UIThread.RunJobs();
        pane = f.Window.GetVisualDescendants().OfType<SuiteDraftPane>().Single();

        var header = pane.FindControl<Control>("SuiteHeaderEditor")!;
        Assert.True(header.IsEffectivelyVisible && header.Bounds.Width > 0 && header.Bounds.Height > 0, $"header editor bounds {header.Bounds}");
        var equipment = pane.FindControl<TextBox>("EquipmentBox")!;
        Assert.True(equipment.IsEffectivelyVisible && equipment.Bounds.Width > 0 && equipment.Bounds.Height > 0, $"equipment box bounds {equipment.Bounds}");
        Assert.DoesNotContain(f.Window.GetVisualDescendants().OfType<TestEditorPane>(), e => e.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public async Task F5_on_the_designer_opens_Preview_and_try()
    {
        using var f = new Fixture(openDraft: true);
        await f.ShowOutlineAsync();

        Assert.True(f.Press(Key.F5).Handled);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(SuiteScreen.Preview, f.Page.Screen);
    }

    [AvaloniaFact]
    public void Save_is_handled_only_when_the_save_command_can_run()
    {
        using var f = new Fixture(openDraft: true);
        var canSave = f.Page.ActiveSaveCommand.CanExecute(null);

        Assert.Equal(canSave, f.Press(Key.S, KeyModifiers.Control).Handled);
    }

    [AvaloniaFact]
    public async Task Ctrl_Shift_Z_redoes_and_is_handled_even_with_nothing_to_redo()
    {
        using var f = new Fixture(openDraft: true);
        await f.ShowOutlineAsync();
        var start = f.Draft.Tests.Count;
        Assert.True(f.Press(Key.N, KeyModifiers.Control).Handled);
        Assert.True(f.Press(Key.Z, KeyModifiers.Control).Handled);
        Assert.Equal(start, f.Draft.Tests.Count);

        Assert.True(f.Press(Key.Z, KeyModifiers.Control | KeyModifiers.Shift).Handled);
        Assert.Equal(start + 1, f.Draft.Tests.Count);
        Assert.True(f.Press(Key.Z, KeyModifiers.Control | KeyModifiers.Shift).Handled);
        Assert.Equal(start + 1, f.Draft.Tests.Count);
    }

    [AvaloniaFact]
    public async Task Other_modifier_combinations_run_no_shortcut()
    {
        using var f = new Fixture(openDraft: true);
        await f.ShowOutlineAsync();
        f.Draft.Outline.AddTest();
        var count = f.Draft.Tests.Count;

        foreach (var (key, modifiers) in new[]
                 {
                     (Key.Z, KeyModifiers.Control | KeyModifiers.Alt), (Key.S, KeyModifiers.Control | KeyModifiers.Shift),
                     (Key.Y, KeyModifiers.Control | KeyModifiers.Shift), (Key.P, KeyModifiers.Control | KeyModifiers.Shift),
                     (Key.N, KeyModifiers.Control | KeyModifiers.Shift), (Key.S, KeyModifiers.None), (Key.Z, KeyModifiers.Shift)
                 })
            Assert.False(f.Press(key, modifiers, onPage: true).Handled, $"{modifiers}+{key} was handled");

        Assert.Equal(count, f.Draft.Tests.Count);
        Assert.True(f.Draft.IsDirty);
    }
}
