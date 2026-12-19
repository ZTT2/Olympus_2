using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

public partial class PageTableViewModel : ViewModelBase, TableCells
{
    private readonly Func<int, PageColumn, PageCellViewModel> _cell;
    private readonly Action<string, int, int> _paste;
    private readonly Action<int> _clear;
    private readonly Func<PageEntries> _entries;
    private readonly Func<bool> _readOnly;
    private readonly Func<IReadOnlyList<CellWrite>, (int Written, int Refused)>? _import;
    private PageEntries? _importEntries;
    private TableSlots? _importSlots;
    public PageTableViewModel(PageTable definition, Func<int, PageColumn, PageCellViewModel> cell,
        Action<string, int, int> paste, Action<int> clear, Func<PageEntries>? entries = null,
        Func<IReadOnlyList<CellWrite>, (int Written, int Refused)>? import = null, Func<bool>? isReadOnly = null)
    {
        Definition = definition; _cell = cell; _paste = paste; _clear = clear;
        _entries = entries ?? (() => new PageEntries()); _import = import; _readOnly = isReadOnly ?? (() => true);
    }
    public PageTable Definition { get; }
    public string Label => Definition.Label ?? Definition.Id;
    public string RowLabel => Definition.RowLabel ?? string.Empty;
    public IReadOnlyList<PageColumn> Columns => Definition.Columns;
    public ObservableCollection<PageRowViewModel> Rows { get; } = new();

    /// <summary>"Used by: kVp accuracy, Timer accuracy": the tests whose formulas read this table (testing dialog's Data Entry tab).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasUsedBy))] private string _usedBy = string.Empty;

    /// <summary>Every test that reads this table, one per line (the Used by line's tooltip).</summary>
    [ObservableProperty] private string _usedByTip = string.Empty;

    public bool HasUsedBy => UsedBy.Length > 0;

    /// <summary>True while a test card's Edit in Data Entry points at this table.</summary>
    [ObservableProperty] private bool _isHighlighted;

    internal void SetUsedBy(IReadOnlyList<string> tests) => (UsedBy, UsedByTip) = UsedByText(tests);

    /// <summary>The Used by line (at most three names, then "+n more") and its tooltip of every name; empty for none.</summary>
    internal static (string Line, string Tip) UsedByText(IReadOnlyList<string> tests)
    {
        if (tests.Count == 0) return (string.Empty, string.Empty);
        var shown = string.Join(", ", tests.Take(3));
        var line = tests.Count > 3 ? $"Used by: {shown} +{tests.Count - 3} more" : $"Used by: {shown}";
        return (line, string.Join("\n", tests));
    }
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowNote))] private string _note = string.Empty;

    /// <summary>
    /// The note bar under the table shows a problem worth reading: nothing when there is no note, and not the "No rows entered"
    /// note of an untouched table (the result already says what is missing; an error code on a fresh form is noise).
    /// </summary>
    public bool ShowNote => !string.IsNullOrWhiteSpace(Note) && !Note.StartsWith("No rows entered", System.StringComparison.Ordinal);
    [ObservableProperty] private string _importNotice = string.Empty;
    public bool CanImport => !_readOnly() && _import is not null;
    public Func<Task<string?>>? PickImportFile { get; set; }
    public Func<string, Task<string>> ReadImportText { get; set; } = ReadFileText;
    public Func<MeterImportPreviewViewModel, Task<bool>>? ShowImportPreview { get; set; }
    private static async Task<string> ReadFileText(string path)
    {
        using var reader = new StreamReader(path);
        return await reader.ReadToEndAsync();
    }
    public string? Stored(int row, string column) => (_importEntries ?? _entries()).TableCell(Definition.Id, column, row);
    public string? Default(int row, string column) => PageGrid.ValueText(Definition, column, row);
    public bool RowUsed(int row) => (_importSlots ?? Slots(_entries())).UsedRows.Contains(row);
    private TableSlots Slots(PageEntries entries) => PageSlots.From(new SuitePage { Id = "import", Tables = new() { Definition } }, entries).Tables[Definition.Id];
    public int HighestStoredRow => (_importEntries ?? _entries()).Values
        .Where(p => p.Key.Table == Definition.Id && !string.IsNullOrEmpty(p.Value)).Select(p => p.Key.Row).DefaultIfEmpty(0).Max();
    public int RowCount => Rows.Count;
    public bool IsOpen => Definition.Rows.Mode == PageRows.Open;
    [RelayCommand(CanExecute = nameof(CanImport))]
    private async Task ImportMeterFile()
    {
        if (!CanImport || PickImportFile is null || ShowImportPreview is null) return;
        ImportNotice = string.Empty;
        var failure = await AttemptAsync(async () =>
        {
            var path = await PickImportFile();
            if (path is null || !CanImport) return;
            var text = await ReadImportText(path);
            _importEntries = _entries(); _importSlots = Slots(_importEntries);
            try
            {
                // B5.26: a display QA export (Barco QAWeb, EIZO RadiCS) is turned into this table's own columns first; any other file is read as before.
                if (DisplayQaImport.Convert(text, Definition, this) is { } display)
                {
                    if (display.Refusal is not null)
                    {
                        ImportNotice = display.Refusal + DisplayWarnings(display.Warnings);
                        return;
                    }

                    text = display.Csv;
                    ImportNotice = display.Note + DisplayWarnings(display.Warnings);
                }

                var preview = new MeterImportPreviewViewModel(text, Definition, this, CultureInfo.CurrentCulture);
                if (!await ShowImportPreview(preview) || preview.Result is not { } writes || !CanImport) return;
                var applied = _import!(writes);
                ImportNotice = (ImportNotice.StartsWith("Read as a display QA export", System.StringComparison.Ordinal) ? ImportNotice + " " : "") + $"{applied.Written} values imported; {preview.LeftUnticked + applied.Refused} left unchanged.";
                if (preview.DroppedNote.Length > 0) ImportNotice += " " + preview.DroppedNote;
                if (applied.Refused > 0) ImportNotice += " Table text is limited to 100,000 characters.";
            }
            finally { _importEntries = null; _importSlots = null; }
        }, "Could not read the meter file.");
        if (failure is not null) ImportNotice = failure;
    }
    /// <summary>All the warnings of a display QA export, counted and joined: the user needs every one of them to judge the values.</summary>
    private static string DisplayWarnings(IReadOnlyList<string> warnings) =>
        warnings.Count == 0 ? "" : $" {warnings.Count} warning{(warnings.Count == 1 ? "" : "s")}: " + string.Join(" ", warnings);
    /// <summary>The id of the test the export file name starts with; set by the session (owner test, or first reader of a shared page).</summary>
    internal string? ExportTestId { get; set; }
    /// <summary>The id of the page the export file name holds; set by the session.</summary>
    internal string? ExportPageId { get; set; }
    /// <summary>Picks the file to save to: argument = suggested file name, result = full path or null (cancel). Set by the view.</summary>
    public Func<string, Task<string?>>? SavePathPicker { get; set; }
    /// <summary>What the last CSV export did ("Saved &lt;path&gt;" or the failure); empty before.</summary>
    [ObservableProperty] private string _exportNotice = string.Empty;
    /// <summary>Writes this table to one CSV file (E§5.7). Works in a read-only session; changes no data and writes no audit row.</summary>
    [RelayCommand]
    private async Task ExportCsv()
    {
        if (SavePathPicker is null) return;
        ExportNotice = string.Empty;
        string? saved = null;
        var failure = await AttemptAsync(async () =>
        {
            var name = PageCsvFiles.FileName(ExportTestId ?? "test", ExportPageId ?? "page", Definition.Id);
            var path = await SavePathPicker(name);
            if (string.IsNullOrEmpty(path)) return;
            await File.WriteAllBytesAsync(path, PageCsvText.ToBytes(PageCsvText.Build(PageCsvRows.Table(this))));
            saved = path;
        }, "Could not save the CSV file.");
        if (failure is not null) { ExportNotice = failure; NotifyUser("Export CSV", failure, success: false); }
        else if (saved is not null) { ExportNotice = "Saved " + saved; NotifyUser("Export CSV", ExportNotice); }
    }
    public void PasteText(string text, int row, int column) => _paste(text, row, column);
    /// <summary>Enters <paramref name="writes"/> as a meter import does (one undo step); nothing on a read-only page.</summary>
    internal (int Written, int Refused) Write(IReadOnlyList<CellWrite> writes) => CanImport ? _import!(writes) : (0, 0);
    public void ClearRow(int row) => _clear(row);
    internal void Refresh(int count)
    {
        while (Rows.Count > count) Rows.RemoveAt(Rows.Count - 1);
        while (Rows.Count < count)
        {
            var position = Rows.Count + 1;
            var cells = new List<PageCellViewModel>();
            foreach (var column in Definition.Columns) cells.Add(_cell(position, column));
            Rows.Add(new PageRowViewModel(position,
                Definition.Rows.Mode == PageRows.Fixed ? Definition.Rows.Labels![position - 1] : position.ToString(System.Globalization.CultureInfo.CurrentCulture), cells));
        }
        foreach (var row in Rows) foreach (var cell in row.Cells) cell.Refresh();
        OnPropertyChanged(nameof(CanImport)); ImportMeterFileCommand.NotifyCanExecuteChanged();
    }
}
