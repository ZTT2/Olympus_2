using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Platform.Storage;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Views;

public partial class InputPageEntryView : UserControl
{
    private PageCellViewModel? _typedChoice;
    private string _choicePrefix = string.Empty;
    private long _choiceInputTime;

    /// <summary>The Export CSV… buttons show only in a test session (testing dialog, trial run), not in View Suite or the designer preview.</summary>
    public static readonly StyledProperty<bool> ExportAvailableProperty =
        AvaloniaProperty.Register<InputPageEntryView, bool>(nameof(ExportAvailable));
    public bool ExportAvailable { get => GetValue(ExportAvailableProperty); set => SetValue(ExportAvailableProperty, value); }

    public InputPageEntryView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnCellKeyDown, RoutingStrategies.Tunnel);
        AddHandler(TextInputEvent, OnCellTextInput, RoutingStrategies.Tunnel);
        AddHandler(LostFocusEvent, OnCellLostFocus, RoutingStrategies.Bubble);
    }
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is not InputPageViewModel page) return;
        foreach (var table in page.Tables)
        {
            table.PickImportFile = PickImportFile;
            table.ShowImportPreview = ShowImportPreview;
            table.SavePathPicker = SavePath;
        }
    }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ExportAvailable = this.GetVisualAncestors().OfType<TestSessionEditorView>().Any();
    }
    /// <summary>Shows the save dialog for one table's CSV file and returns the local path, or null when cancelled.</summary>
    private async Task<string?> SavePath(string suggestedName)
    {
        if (TopLevel.GetTopLevel(this) is not { } top) return null;
        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export CSV", SuggestedFileName = suggestedName, DefaultExtension = "csv",
            FileTypeChoices = new[] { ExportService.CsvFile }
        });
        return file?.TryGetLocalPath();
    }
    private async Task<string?> PickImportFile()
    {
        if (TopLevel.GetTopLevel(this) is not { } top) return null;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import meter file", AllowMultiple = false,
            FileTypeFilter = new[] { ExportService.CsvFile, new FilePickerFileType("Text files")
                { Patterns = new[] { "*.txt", "*.tsv" }, MimeTypes = new[] { "text/plain", "text/tab-separated-values" } } }
        });
        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }
    private Task<bool> ShowImportPreview(MeterImportPreviewViewModel preview)
    {
        var owner = this.GetVisualAncestors().OfType<TestSessionEditorView>().FirstOrDefault()?.DataContext as TestSessionEditorViewModel;
        if (owner is null) return Task.FromResult(false);
        var dialog = owner.InnerDialog;
        try { dialog.Register<MeterImportPreviewView, MeterImportPreviewViewModel>(); }
        catch (ArgumentException) { /* The session can import more than one table. */ }
        preview.Dialog = dialog;
        var completion = new TaskCompletionSource<bool>();
        dialog.CreateDialog(preview).Dismissible()
            .WithSuccessCallback(_ => completion.TrySetResult(true))
            .WithCancelCallback(() => completion.TrySetResult(false)).Show();
        return completion.Task;
    }
    private static Control? Field(object? source) => source is Visual visual
        ? visual.GetSelfAndVisualAncestors().OfType<Control>().FirstOrDefault(c => c is TextBox or ComboBox && c.DataContext is PageCellViewModel) : null;
    private void OnCellLostFocus(object? sender, RoutedEventArgs e)
    {
        if (Field(e.Source)?.DataContext is PageCellViewModel cell) cell.Leave();
    }
    private void OnCellTextInput(object? sender, TextInputEventArgs e)
    {
        if (Field(e.Source)?.DataContext is PageCellViewModel { IsChoice: true, CanEdit: true } cell && e.Text is { } prefix)
        {
            var now = Environment.TickCount64;
            _choicePrefix = ReferenceEquals(cell, _typedChoice) && now - _choiceInputTime < 1000 ? _choicePrefix + prefix : prefix;
            if (!cell.Items.Any(i => i.StartsWith(_choicePrefix, StringComparison.OrdinalIgnoreCase))) _choicePrefix = prefix;
            _typedChoice = cell; _choiceInputTime = now;
            cell.Pick(_choicePrefix); e.Handled = true;
        }
    }
    /// <summary>Reads the clipboard text; null when there is none. Replaceable so tests can simulate an unavailable clipboard.</summary>
    public Func<Task<string?>>? ClipboardTextReader { get; set; }
    /// <summary>The paste started by the last Ctrl+V; tests await it.</summary>
    internal Task LastPaste { get; private set; } = Task.CompletedTask;
    private async Task<string?> ReadClipboardText()
    {
        if (ClipboardTextReader is { } reader) return await reader();
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        return clipboard is null ? null : await clipboard.TryGetTextAsync();
    }
    /// <summary>Awaited paste. The key handler is synchronous and has already marked the event handled, so nothing here may escape to the dispatcher: a failure is logged and shown in the page message.</summary>
    private Task PasteAsync(InputPageViewModel page, PageTableViewModel? table, int? row, int column) => LastPaste = PasteCore(page, table, row, column);
    private async Task PasteCore(InputPageViewModel page, PageTableViewModel? table, int? row, int column)
    {
        try
        {
            var text = await ReadClipboardText();
            if (text is null) return;
            if (table is not null) table.PasteText(text, row!.Value, column); else page.PasteCellText(text, column);
        }
        // Broad on purpose: this is the UI entry point of an async paste and the failures come from three layers
        // (platform clipboard: COM/IO/InvalidOperation, the paste parser, the stored-value write). Any of them must
        // end here as a message rather than reach the dispatcher.
        catch (Exception ex)
        {
            LogService.Error("Paste into the input page failed", ex);
            page.Toast = "Could not paste from the clipboard.";
        }
    }
    private void OnCellKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not InputPageViewModel { IsReadOnly: false } page || Field(e.Source) is not { } field ||
            field.DataContext is not PageCellViewModel cell) return;
        var control = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        PageKeys.TryParse(cell.Key, out var key);
        var tableIndex = page.Definition.Tables.FindIndex(t => t.Id == key.Table);
        var table = tableIndex < 0 ? null : page.Tables[tableIndex];
        var column = table is null ? page.Cells.ToList().IndexOf(cell) + 1 : table.Definition.Columns.FindIndex(c => c.Id == key.Column) + 1;
        if (control && e.Key == Key.V)
        {
            e.Handled = true;
            _ = PasteAsync(page, table, key.Row, column);
            return;
        }
        if (control && e.Key == Key.Z) { page.Undo(); e.Handled = true; return; }
        if (e.Key == Key.Delete)
        {
            if (control && table is not null) table.ClearRow(key.Row!.Value); else cell.Clear();
            e.Handled = true; return;
        }
        if (cell.IsChoice && e.Key is Key.Up or Key.Down) return;
        if (e.Key is Key.Up or Key.Down && field is TextBox box &&
            (e.Key == Key.Up ? box.CaretIndex > 0 : box.CaretIndex < (box.Text?.Length ?? 0))) return;
        PageMove? move = e.Key switch
        {
            Key.Tab => shift ? PageMove.BackTab : PageMove.Tab,
            Key.Enter => control ? PageMove.NewRow : shift ? PageMove.BackEnter : PageMove.Enter,
            Key.Up => PageMove.Up,
            Key.Down => PageMove.Down,
            _ => null
        };
        if (move is null) return;
        var values = page.ToKeys();
        var shape = new PageNavigationShape(page.Tables.Select(t => new PageNavigationTable(t.Definition.Rows.Mode == PageRows.Open,
            t.Rows.Count, t.Definition.Rows.MaxRows ?? t.Rows.Count,
            PageRowRule.HighestStoredPosition(values, page.Definition.Id, t.Definition),
            t.Definition.Columns.Select((c, i) => (c, i)).Where(p => p.c.Kind != PageColumn.Calculated).Select(p => p.i + 1).ToArray())).ToArray(),
            page.Cells.Select((c, i) => (c, i)).Where(p => !p.c.IsCalculated).Select(p => p.i + 1).ToArray());
        var next = PageNavigation.Move(shape, new(tableIndex, key.Row ?? 1, column), move.Value);
        e.Handled = true;
        if (next.RowLimit) page.Toast = "row limit";
        if (next.Target is { } target)
        {
            var destination = target.Table < 0 ? page.Cells[target.Column - 1] : page.Tables[target.Table].Rows[target.Row - 1].Cells[target.Column - 1];
            Dispatcher.UIThread.Post(() => FocusCell(destination));
        }
        else if (next.NextInput || next.PreviousInput)
        {
            // Continue through following pages and then the following card's inputs.
            var root = TopLevel.GetTopLevel(this);
            var fields = root?.GetVisualDescendants().OfType<Control>().Where(c => c is TextBox or ComboBox && c.IsEffectivelyVisible && c.IsEffectivelyEnabled && c.Focusable).ToList();
            var index = fields?.IndexOf(field) ?? -1;
            var nextIndex = index + (next.PreviousInput ? -1 : 1);
            if (index >= 0 && nextIndex >= 0 && nextIndex < fields!.Count) fields[nextIndex].Focus();
        }
    }
    public void FocusCell(PageCellViewModel cell)
    {
        var target = this.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c is TextBox or ComboBox &&
            ReferenceEquals(c.DataContext, cell) && c.IsEffectivelyVisible && c.IsEffectivelyEnabled && c.Focusable);
        target?.BringIntoView(); target?.Focus();
        if (target is TextBox box) box.SelectAll();
    }
}
