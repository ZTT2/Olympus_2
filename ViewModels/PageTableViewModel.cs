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
    [ObservableProperty] private string _note = string.Empty;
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
    public string? Default(int row, string column) => Definition.Rows.Mode == PageRows.Fixed
        ? PageDemoData.At(Definition.Columns.First(c => c.Id == column).Defaults, row) : null;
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
                var preview = new MeterImportPreviewViewModel(text, Definition, this, CultureInfo.CurrentCulture);
                if (!await ShowImportPreview(preview) || preview.Result is not { } writes || !CanImport) return;
                var applied = _import!(writes);
                ImportNotice = $"{applied.Written} values imported; {preview.LeftUnticked + applied.Refused} left unchanged.";
                if (preview.DroppedNote.Length > 0) ImportNotice += " " + preview.DroppedNote;
                if (applied.Refused > 0) ImportNotice += " Table text is limited to 100,000 characters.";
            }
            finally { _importEntries = null; _importSlots = null; }
        }, "Could not read the meter file.");
        if (failure is not null) ImportNotice = failure;
    }
    public void PasteText(string text, int row, int column) => _paste(text, row, column);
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
