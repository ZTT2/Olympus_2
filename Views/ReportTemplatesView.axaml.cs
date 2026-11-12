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
/// The Report Templates page: the ribbon, the Templates and Versions column and the report designer (Design and Preview tabs) of the selected template version. Supplies the file pickers
/// the template list needs, shows the canvas's refused edits in the designer's message line, and handles the designer shortcuts
/// (Ctrl+S, Ctrl+Z, Ctrl+Y, Ctrl+P), which are active while a template version is open.
/// </summary>
public partial class ReportTemplatesView : UserControl
{
    private static readonly FilePickerFileType TemplateFile = new("Report template file") { Patterns = new[] { "*.json", "*.zip" } };

    /// <summary>Creates the page and listens for the designer shortcuts on the tunnel route, before a focused text box sees the key.</summary>
    public ReportTemplatesView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnTunnelKeyDown, RoutingStrategies.Tunnel);
        DesignCanvas.EditRefused += OnEditRefused;
        DataContextChanged += (_, _) =>
        {
            if (DataContext is not ReportTemplatesViewModel vm) return;
            vm.List.PickSavePath = PickSavePathAsync;
            vm.List.PickOpenPath = PickOpenPathAsync;
        };
    }

    /// <summary>Closes the New Template flyout once a name is typed (an empty name stays open; the page then shows why it was refused).</summary>
    private void OnCreateTemplateClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ReportTemplatesViewModel page && page.List.NewName.Trim().Length > 0) NewTemplateButton.Flyout?.Hide();
    }

    /// <summary>Closes the Compare flyout; the comparison shows in the left column.</summary>
    private void OnCompareClick(object? sender, RoutedEventArgs e) => CompareButton.Flyout?.Hide();

    private void OnEditRefused(string problem)
    {
        if (DataContext is ReportTemplatesViewModel { Designer: { } designer }) designer.Message = problem;
    }

    /// <summary>
    /// True while the page's dialog host shows a dialog. ShadUI exposes no public flag, so this reads the host's visuals: an open
    /// dialog turns its overlay on, a second visible border that spans the whole host (the host's own first border always does).
    /// </summary>
    private bool IsDialogOpen() =>
        DialogLayer.GetVisualDescendants().OfType<Border>()
            .Count(b => b.IsEffectivelyVisible && b.Bounds.Width >= DialogLayer.Bounds.Width - 1 && DialogLayer.Bounds.Width > 0) > 1;

    /// <summary>
    /// Maps a designer shortcut to a command of the current view models and runs it when it can execute; the event is marked handled
    /// when a command ran. Ctrl+Z and Ctrl+Y always belong to the whole-draft undo, even inside a text box (the draft changes on every
    /// keystroke, so the box's own undo would fight the snapshot undo). Nothing happens without an open template version, nor while a
    /// dialog (Publish, a Yes/No question) is open: the dialog owns the keyboard then.
    /// </summary>
    private void OnTunnelKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || DataContext is not ReportTemplatesViewModel { Designer: { } designer } page) return;
        if (IsDialogOpen() || (e.Source as Visual)?.FindAncestorOfType<ShadUI.DialogHost>(includeSelf: true) != null) return;
        var modifiers = e.KeyModifiers;

        if (modifiers == KeyModifiers.Control)
        {
            switch (e.Key)
            {
                case Key.S: e.Handled = Run(designer.SaveCommand); return;
                case Key.P: e.Handled = Run(page.PublishCommand); return;
                case Key.Z: Run(designer.UndoCommand); e.Handled = true; return;
                case Key.Y: Run(designer.RedoCommand); e.Handled = true; return;
            }
        }
        else if (modifiers == (KeyModifiers.Control | KeyModifiers.Shift) && e.Key == Key.Z)
        {
            Run(designer.RedoCommand);
            e.Handled = true;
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
            Title = "Export template version",
            SuggestedFileName = suggestedName,
            DefaultExtension = "json",
            FileTypeChoices = new List<FilePickerFileType> { TemplateFile }
        });
        return file?.TryGetLocalPath();
    }

    private async Task<string?> PickOpenPathAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return null;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import template version",
            AllowMultiple = false,
            FileTypeFilter = new List<FilePickerFileType> { TemplateFile }
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }
}
