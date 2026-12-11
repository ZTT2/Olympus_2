using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Comparison;

namespace Olympus_2.ViewModels;

/// <summary>
/// A side-by-side compare table (shared block #5) for <c>Views/Shared/CompareTableView</c>: items as columns, fields as rows, cells
/// that differ from the first item marked, and "Only differences" to hide the rows where every item agrees. Any page can show one.
/// </summary>
public sealed partial class CompareTableViewModel : ObservableObject
{
    public CompareTableViewModel(IReadOnlyList<CompareItem> items, IReadOnlyList<CompareField> fields)
    {
        Items = items;
        Fields = fields;
        Rebuild();
    }

    public IReadOnlyList<CompareItem> Items { get; }

    public IReadOnlyList<CompareField> Fields { get; }

    /// <summary>The header: an empty corner, then each item's name.</summary>
    public IReadOnlyList<string> Headers => Items.Select(i => i.Name).ToList();

    /// <summary>The number of item columns (the cell grid's column count).</summary>
    public int ItemCount => Items.Count;

    /// <summary>Only the rows where an item differs.</summary>
    [ObservableProperty] private bool _onlyDifferences;

    partial void OnOnlyDifferencesChanged(bool value) => Rebuild();

    [ObservableProperty] private IReadOnlyList<CompareRow> _rows = [];

    [ObservableProperty] private string _summary = string.Empty;

    private void Rebuild()
    {
        var all = CompareTable.Build(Items, Fields);
        Summary = CompareTable.Summary(all);
        Rows = OnlyDifferences ? all.Where(r => r.IsDifferent).ToList() : all;
    }

    /// <summary>The whole table (every row) as CSV.</summary>
    public string ToCsv() => CompareTable.ToCsv(Items, CompareTable.Build(Items, Fields));
}
