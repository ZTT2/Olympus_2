using Avalonia;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The Test Suites page: a Suites tab and a Releases tab. Supplies the file pickers the suite list needs and the test designer's
/// shortcuts (Ctrl+S, Ctrl+N, Ctrl+Shift+I, F2, Ctrl+D, Ctrl+P, Ctrl+Z, Ctrl+Y), which are active while the Suites tab shows a draft.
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
    /// True while the page's dialog host shows a dialog. ShadUI exposes no public flag, so this reads the host's visuals: an open
    /// dialog turns its overlay on, a second visible border that spans the whole host (the host's own first border always does).
    /// </summary>
    private bool IsDialogOpen() =>
        DialogLayer.GetVisualDescendants().OfType<Border>()
            .Count(b => b.IsEffectivelyVisible && b.Bounds.Width >= DialogLayer.Bounds.Width - 1 && DialogLayer.Bounds.Width > 0) > 1;

    /// <summary>
    /// Maps a designer gesture to a command of the current view models and runs it when it can execute; the event is marked
    /// handled when a command ran. Ctrl+Z and Ctrl+Y always belong to the whole-draft undo, even inside a text box (the draft
    /// changes on every keystroke, so the box's own undo would fight the snapshot undo). Nothing happens without an open draft, nor
    /// while a dialog (Publish, a Yes/No question) is open: the dialog owns the keyboard then.
    /// </summary>
    private void OnTunnelKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || DataContext is not TestSuitesViewModel page) return;
        if (IsDialogOpen() || (e.Source as Visual)?.FindAncestorOfType<ShadUI.DialogHost>(includeSelf: true) != null) return;
        var libraryEdit = page.IsEditTestScreen && page.IsLibraryEdit;
        if (libraryEdit)
        {
            // A library test has no draft: only the save belongs to it.
            if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.S) e.Handled = Run(page.ActiveSaveCommand);
            return;
        }
        if (page.Draft is not { } draft) return;
        if (PageTabs.SelectedIndex != 0 && !page.IsEditTestScreen) return;
        var onDesigner = page.Screen is SuiteScreen.Outline or SuiteScreen.EditTest;
        var modifiers = e.KeyModifiers;

        if (modifiers == KeyModifiers.Control)
        {
            switch (e.Key)
            {
                case Key.S: e.Handled = Run(page.ActiveSaveCommand); return;
                case Key.P: e.Handled = Run(page.PublishCommand); return;
                case Key.Z: Run(draft.UndoCommand); e.Handled = true; return;
                case Key.Y: Run(draft.RedoCommand); e.Handled = true; return;
                case Key.N when onDesigner: e.Handled = Run(draft.Outline.AddTestCommand); return;
                case Key.D when onDesigner: e.Handled = Run(draft.Outline.DuplicateCommand); return;
            }
        }
        else if (modifiers == (KeyModifiers.Control | KeyModifiers.Shift))
        {
            if (e.Key == Key.Z) { Run(draft.RedoCommand); e.Handled = true; }
            else if (e.Key == Key.I && onDesigner && draft.Editor is { } editor) e.Handled = Run(editor.AddInputCommand);
        }
        else if (modifiers == KeyModifiers.None && e.Key == Key.F2 && onDesigner && draft.Editor is { CanRename: true } renaming
                 && (e.Source as Visual)?.FindAncestorOfType<OutlinePane>(includeSelf: true) == null)
        {
            // F2 inside the outline renames a group (OutlinePane); everywhere else on the designer it renames the test id.
            e.Handled = Run(renaming.RenameCommand);
        }
    }

    /// <summary>Runs the command when it can execute; returns whether it ran.</summary>
    private static bool Run(IRelayCommand command)
    {
        if (!command.CanExecute(null)) return false;
        command.Execute(null);
        return true;
    }

    private async Task<string?> PickSavePathAsync(string suggestedName)
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return null;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export suite version",
            SuggestedFileName = suggestedName,
            DefaultExtension = "json",
            FileTypeChoices = new List<FilePickerFileType> { SuiteFile }
        });
        return file?.TryGetLocalPath();
    }

    private async Task<string?> PickBundleSavePathAsync(string suggestedName)
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return null;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export release",
            SuggestedFileName = suggestedName,
            DefaultExtension = "zip",
            FileTypeChoices = new List<FilePickerFileType> { ReleaseBundleFile }
        });
        return file?.TryGetLocalPath();
    }

    private async Task<string?> PickBundleOpenPathAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return null;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import release",
            AllowMultiple = false,
            FileTypeFilter = new List<FilePickerFileType> { ReleaseBundleFile }
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    private async Task<string?> PickOpenPathAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return null;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import suite version",
            AllowMultiple = false,
            FileTypeFilter = new List<FilePickerFileType> { SuiteFile }
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }
}
