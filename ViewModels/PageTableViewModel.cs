using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

public partial class PageTableViewModel : ViewModelBase
{
    private readonly Func<int, PageColumn, PageCellViewModel> _cell;
    private readonly Action<string, int, int> _paste;
    private readonly Action<int> _clear;
    public PageTableViewModel(PageTable definition, Func<int, PageColumn, PageCellViewModel> cell,
        Action<string, int, int> paste, Action<int> clear)
    { Definition = definition; _cell = cell; _paste = paste; _clear = clear; }
    public PageTable Definition { get; }
    public string Label => Definition.Label ?? Definition.Id;
    public string RowLabel => Definition.RowLabel ?? string.Empty;
    public IReadOnlyList<PageColumn> Columns => Definition.Columns;
    public ObservableCollection<PageRowViewModel> Rows { get; } = new();
    [ObservableProperty] private string _note = string.Empty;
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
    }
}
