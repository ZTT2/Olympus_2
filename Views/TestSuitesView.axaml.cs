using Avalonia;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The Test Suites page: a Suites tab and a Releases tab. Supplies the file pickers the suite list needs and the test designer's
/// shortcuts (Ctrl+S, Ctrl+N, Ctrl+Shift+I, F2, Ctrl+D, Ctrl+P, F5, Ctrl+Z, Ctrl+Y), which are active while the Suites tab shows a draft.
/// </summary>
public partial class TestSuitesView : UserControl
{
    private static readonly FilePickerFileType SuiteFile = new("Test suite file") { Patterns = new[] { "*.json", "*.zip" } };
    private static readonly FilePickerFileType ReleaseBundleFile = new("Release bundle") { Patterns = new[] { "*.zip" } };

    /// <summary>Creates the page and listens for the designer shortcuts on the tunnel route, before a focused text box sees the key.</summary>
    public TestSuitesView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnTunnelKeyDown, RoutingStrategies.Tunnel);
        DataContextChanged += (_, _) =>
        {
            if (DataContext is not TestSuitesViewModel vm) return;
            vm.List.PickSavePath = PickSavePathAsync;
            vm.List.PickOpenPath = PickOpenPathAsync;
            vm.Releases.PickSavePath = PickBundleSavePathAsync;
            vm.Releases.PickOpenPath = PickBundleOpenPathAsync;
            vm.FocusInputPagePanelRequested += () => Avalonia.Threading.Dispatcher.UIThread.Post(FocusInputPagePanel);
        };
    }

    /// <summary>Moves the focus into the input page panel of the Edit Test screen (after Open on an owned page).</summary>
    private void FocusInputPagePanel()
    {
        var panel = this.GetVisualDescendants().OfType<InputPagePanel>().FirstOrDefault(p => p.IsEffectivelyVisible);
        panel?.GetVisualDescendants().OfType<InputElement>().FirstOrDefault(i => i.Focusable && i.IsEffectivelyVisible && i.IsEffectivelyEnabled)?.Focus();
    }

    /// <summary>
    /// Maps a designer gesture to a command of the current view models and runs it when it can execute; the event is marked
    /// handled when a command ran. Ctrl+Z and Ctrl+Y always belong to the whole-draft undo, even inside a text box (the draft
    /// changes on every keystroke, so the box's own undo would fight the snapshot undo). Nothing happens without an open draft, nor
    /// while a dialog (Publish, a Yes/No question) is open: the dialog owns the keyboard then.
    /// </summary>
    private void OnTunnelKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || DataContext is not TestSuitesViewModel page) return;
        if (DialogLayer.IsDialogActive(e.Source)) return;
        var libraryEdit = page.IsEditTestScreen && page.IsLibraryEdit;
        if (libraryEdit)
        {
            // A library test has no draft: only the save belongs to it.
            if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.S) e.Handled = page.ActiveSaveCommand.TryRun();
            return;
        }
        if (page.ShowsPageHeader)
        {
            // The page header's keys (TST-07): Ctrl+N New suite on the Suites tab, F5 Reload.
            if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.N && page.IsSuitesTab) e.Handled = page.NewSuiteCommand.TryRun();
            else if (e.KeyModifiers == KeyModifiers.None && e.Key == Key.F5) e.Handled = page.ReloadAllCommand.TryRun();
            if (e.Handled) return;
        }
        if (page.Draft is not { } draft) return;
        if (PageTabs.SelectedIndex != 0 && !page.IsEditTestScreen) return;
        var onDesigner = page.Screen is SuiteScreen.Outline or SuiteScreen.EditTest;
        if (PageViewHelpers.HandleDesignerShortcut(e, page.ActiveSaveCommand, page.PublishCommand, draft.UndoCommand, draft.RedoCommand)) return;
        var modifiers = e.KeyModifiers;
        if (modifiers == KeyModifiers.None && e.Key == Key.F5 && page.ShowsSuiteToolbar)
        {
            // F5 on the designer: Preview and try (TST-02, the designers' one key map).
            if (page.ShowScreenCommand.CanExecute(SuiteScreen.Preview)) page.ShowScreenCommand.Execute(SuiteScreen.Preview);
            e.Handled = true;
            return;
        }

        if (modifiers == KeyModifiers.Control)
        {
            switch (e.Key)
            {
                case Key.N when onDesigner: e.Handled = draft.Outline.AddTestCommand.TryRun(); return;
                case Key.D when onDesigner: e.Handled = draft.Outline.DuplicateCommand.TryRun(); return;
            }
        }
        else if (modifiers == (KeyModifiers.Control | KeyModifiers.Shift))
        {
            if (e.Key == Key.I && onDesigner && draft.Editor is { } editor) e.Handled = editor.AddInputCommand.TryRun();
        }
        else if (modifiers == KeyModifiers.None && e.Key == Key.F2 && onDesigner && draft.Editor is { CanRename: true } renaming
                 && (e.Source as Visual)?.FindAncestorOfType<OutlinePane>(includeSelf: true) == null)
        {
            // F2 inside the outline renames a group (OutlinePane); everywhere else on the designer it renames the test id.
            e.Handled = renaming.RenameCommand.TryRun();
        }
    }

    private Task<string?> PickSavePathAsync(string suggestedName) =>
        PageViewHelpers.SaveFileAsync(this, "Export suite version", suggestedName, "json", SuiteFile);

    private Task<string?> PickBundleSavePathAsync(string suggestedName) =>
        PageViewHelpers.SaveFileAsync(this, "Export release", suggestedName, "zip", ReleaseBundleFile);

    private Task<string?> PickBundleOpenPathAsync() => PageViewHelpers.OpenFileAsync(this, "Import release", ReleaseBundleFile);

    private Task<string?> PickOpenPathAsync() => PageViewHelpers.OpenFileAsync(this, "Import suite version", SuiteFile);
}
