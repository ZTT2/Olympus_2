using Avalonia;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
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

    /// <summary>
    /// Below this page width (logical px) the three side columns narrow to SideColumnMinWidth (the Compact class), so the page canvas
    /// keeps a usable width on a small screen at the minimum UI scale. A laptop at 150 % (page about 1,700 wide) keeps the full columns.
    /// </summary>
    internal const double CompactBelowWidth = 1500;

    /// <summary>True for a page width that gets the narrow side columns.</summary>
    internal static bool IsCompactWidth(double width) => width > 0 && width < CompactBelowWidth;

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Classes.Set("Compact", IsCompactWidth(e.NewSize.Width));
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
    /// Maps a designer shortcut to a command of the current view models and runs it when it can execute; the event is marked handled
    /// when a command ran. Ctrl+Z and Ctrl+Y always belong to the whole-draft undo, even inside a text box (the draft changes on every
    /// keystroke, so the box's own undo would fight the snapshot undo). Nothing happens without an open template version, nor while a
    /// dialog (Publish, a Yes/No question) is open: the dialog owns the keyboard then.
    /// </summary>
    private void OnTunnelKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || DataContext is not ReportTemplatesViewModel { Designer: { } designer } page) return;
        if (DialogLayer.IsDialogActive(e.Source)) return;
        PageViewHelpers.HandleDesignerShortcut(e, designer.SaveCommand, page.PublishCommand, designer.UndoCommand, designer.RedoCommand);
    }

    private Task<string?> PickSavePathAsync(string suggestedName) =>
        PageViewHelpers.SaveFileAsync(this, "Export template version", suggestedName, "json", TemplateFile);

    private Task<string?> PickOpenPathAsync() => PageViewHelpers.OpenFileAsync(this, "Import template version", TemplateFile);
}
