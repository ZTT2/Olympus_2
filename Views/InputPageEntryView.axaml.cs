using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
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
    /// <summary>
    /// The width of an input page column from its title: the cell width (PageCellMinWidth), widened so the title's longest word
    /// fits on one line (a column title wraps between words, never inside one, e.g. "Measurement"). Header and cells bind the
    /// same column title, so every cell keeps the width of its column's title and stays under it.
    /// </summary>
    public static readonly IValueConverter ColumnWidth = new FuncValueConverter<string?, double>(PageColumnWidth);

    internal static double PageColumnWidth(string? title)
    {
        var app = Application.Current;
        var min = app?.TryFindResource("PageCellMinWidth", out var m) == true && m is double d ? d : 80;
        var size = app?.TryFindResource("FontSizeCaption", out var f) == true && f is double fs ? fs : 16;
        var longest = 0.0;
        foreach (var word in (title ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            using var layout = new TextLayout(word, new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold), size, null);
            longest = Math.Max(longest, layout.Width);
        }
        // A little room for font differences and the text block's own padding.
        return Math.Max(min, Math.Ceiling(longest * 1.1 + 6));
    }

    /// <summary>
    /// The narrowest a free-text cell is drawn: wide enough for a typical entry ("11 in x 10 in Cu") on one line, where a reading's
    /// width would show each word on its own line.
    /// </summary>
    public const double TextCellMinWidth = 340;

    /// <summary>The widest a free-text cell outside a table grows to while text is typed (then it wraps).</summary>
    public const double TextCellMaxWidth = 560;

    /// <summary>A text column's width: its title's width (<see cref="PageColumnWidth"/>), at least <see cref="TextCellMinWidth"/>.</summary>
    internal static double PageTextColumnWidth(string? title) => Math.Max(TextCellMinWidth, PageColumnWidth(title));

    /// <summary>A table header's width: a text column is wider than a reading column (<see cref="PageTextColumnWidth"/>).</summary>
    public static readonly IValueConverter HeaderWidth = new FuncValueConverter<PageColumn?, double>(c =>
        c?.Kind == PageColumn.Text ? PageTextColumnWidth(c.Label) : PageColumnWidth(c?.Label));

    /// <summary>A text cell's width: a table's text cell keeps its column's width; a page cell (outside a table) grows with its text.</summary>
    public static readonly IValueConverter TextCellWidth = new FuncValueConverter<PageCellViewModel?, double>(c =>
        c is null || !IsTableCell(c) ? double.NaN : PageTextColumnWidth(c.Label));

    /// <summary>The narrowest a text cell is drawn (its column's text width).</summary>
    public static readonly IValueConverter TextCellMin = new FuncValueConverter<string?, double>(PageTextColumnWidth);

    internal static bool IsTableCell(PageCellViewModel cell) => PageKeys.TryParse(cell.Key, out var key) && key.Table is not null;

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
        HookBlock();
        AddHandler(KeyDownEvent, OnCellKeyDown, RoutingStrategies.Tunnel);
        AddHandler(TextInputEvent, OnCellTextInput, RoutingStrategies.Tunnel);
        AddHandler(LostFocusEvent, OnCellLostFocus, RoutingStrategies.Bubble);
        HookFill();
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
    private Task<string?> SavePath(string suggestedName) =>
        PageViewHelpers.SaveFileAsync(this, "Export CSV", suggestedName, "csv", ExportService.CsvFile);
    private Task<string?> PickImportFile() =>
        PageViewHelpers.OpenFileAsync(this, "Import meter file", ExportService.CsvFile, new FilePickerFileType("Text files")
            { Patterns = new[] { "*.txt", "*.tsv" }, MimeTypes = new[] { "text/plain", "text/tab-separated-values" } });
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
    /// <summary>Paste in the right-click menu of a page cell: the same paste as Ctrl+V. False when <paramref name="field"/> is not a cell of this page.</summary>
    internal bool PasteFromMenu(Control field)
    {
        if (DataContext is not InputPageViewModel { IsReadOnly: false } page || Field(field) is not { DataContext: PageCellViewModel cell }) return false;
        var (table, row, column) = Locate(page, cell);
        _ = PasteAsync(page, table, row, column);
        return true;
    }

    /// <summary>The cell's table (null for a page cell), row and column number (from 1).</summary>
    private static (PageTableViewModel? Table, int? Row, int Column) Locate(InputPageViewModel page, PageCellViewModel cell)
    {
        PageKeys.TryParse(cell.Key, out var key);
        var tableIndex = key is null ? -1 : page.Definition.Tables.FindIndex(t => t.Id == key.Table);
        var table = tableIndex < 0 ? null : page.Tables[tableIndex];
        var column = table is null ? page.Cells.ToList().IndexOf(cell) + 1 : table.Definition.Columns.FindIndex(c => c.Id == key!.Column) + 1;
        return (table, key?.Row, column);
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
        if (control && e.Key == Key.D && TryFillDown(page, table, key, cell)) { e.Handled = true; return; }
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
        var next = PageNavigation.Move(page.NavigationShape(), new(tableIndex, key.Row ?? 1, column), move.Value);
        e.Handled = true;
        if (next.RowLimit) page.Toast = "row limit";
        if (next.Target is { } target)
        {
            var destination = page.CellAt(target);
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
