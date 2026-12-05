using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.ViewModels;

/// <summary>
/// The input page docked under a test's formula (redesign C1, stage 2): one input page of the suite, read-only, with its sample values.
/// With Pick From Page on, a click on a column heading, a table cell or a page cell raises <see cref="ReferencePicked"/> with its
/// reference (<c>{data.page.table.col}</c>, <c>{data.page.table.col.n}</c>, <c>{data.page.cell}</c>); the view inserts it at the
/// formula's caret. Holds no Avalonia type.
/// </summary>
public sealed partial class PagePickerViewModel : ObservableObject
{
    private readonly SuiteDefinition _definition;
    private readonly SuiteTest _test;

    /// <summary>Builds the dock for <paramref name="test"/>: it opens on the page the test owns, else the first page it reads, else the first page.</summary>
    public PagePickerViewModel(SuiteDefinition definition, SuiteTest test)
    {
        _definition = definition;
        _test = test;
        Refresh();
    }

    /// <summary>The suite's input pages, by name.</summary>
    public ObservableCollection<SuitePage> Pages { get; } = new();

    /// <summary>The page shown.</summary>
    [ObservableProperty] private SuitePage? _selectedPage;

    /// <summary>The tables of the page shown.</summary>
    public ObservableCollection<PickTable> Tables { get; } = new();

    /// <summary>The page cells of the page shown.</summary>
    public ObservableCollection<PickItem> Cells { get; } = new();

    /// <summary>True while a click on the page inserts a reference into the formula.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(StatusText))] private bool _isPicking;

    /// <summary>True when the suite has input pages (else the dock says so).</summary>
    public bool HasPages => Pages.Count > 0;

    /// <summary>True when the page shown has page cells.</summary>
    public bool HasCells => Cells.Count > 0;

    /// <summary>The line under the page: what a click does now.</summary>
    public string StatusText => IsPicking
        ? "Click a column heading, a cell or a page cell: its reference goes in at the formula's caret."
        : "Read-only, with sample values. Turn on Pick From Page to click references into the formula.";

    /// <summary>Raised with the reference of a clicked item while <see cref="IsPicking"/> is on.</summary>
    public event Action<string>? ReferencePicked;

    /// <summary>Reads the suite's pages again (after a page edit) and keeps the page shown when it still exists.</summary>
    public void Refresh()
    {
        var keep = SelectedPage?.Id;
        Pages.Clear();
        // A page owned by another test cannot be read by this one (the validator says so), so it is not offered.
        foreach (var page in _definition.Pages.Where(p => string.IsNullOrEmpty(p.Test) || string.Equals(p.Test, _test.Id, StringComparison.OrdinalIgnoreCase))
                     .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)) Pages.Add(page);
        var read = ReadPageIds();
        SelectedPage = Pages.FirstOrDefault(p => p.Id == keep)
                       ?? Pages.FirstOrDefault(p => string.Equals(p.Test, _test.Id, StringComparison.OrdinalIgnoreCase))
                       ?? Pages.FirstOrDefault(p => read.Contains(p.Id))
                       ?? Pages.FirstOrDefault();
        OnPropertyChanged(nameof(HasPages));
        Fill();
    }

    partial void OnSelectedPageChanged(SuitePage? value) => Fill();

    /// <summary>The ids of the pages the test's formula and limits read.</summary>
    private HashSet<string> ReadPageIds()
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var text in new[] { _test.Formula, _test.Limits?.Min, _test.Limits?.Max, _test.Limits?.Pass })
        {
            if (string.IsNullOrEmpty(text)) continue;
            var at = 0;
            while ((at = text.IndexOf("{data.", at, StringComparison.Ordinal)) >= 0)
            {
                at += 6;
                var end = text.IndexOfAny(new[] { '.', '}' }, at);
                if (end > at) ids.Add(text[at..end]);
            }
        }
        return ids;
    }

    private void Fill()
    {
        Tables.Clear();
        Cells.Clear();
        if (SelectedPage is { } page)
        {
            var samples = PageDemoData.Fill(page);
            foreach (var table in page.Tables) Tables.Add(PickTable.From(page, table, samples, Pick));
            foreach (var cell in page.Cells)
            {
                samples.TryGetValue(PageKeys.Cell(page.Id, cell.Id), out var value);
                Cells.Add(new PickItem($"{{data.{page.Id}.{cell.Id}}}", cell.Label ?? cell.Id, cell.Kind == PageColumn.Calculated ? "calculated" : value ?? string.Empty,
                    PickRules.Readable(cell.Kind, cell.Formula, whole: false), cell.Kind == PageColumn.Calculated, Pick));
            }
        }
        OnPropertyChanged(nameof(HasCells));
    }

    private void Pick(PickItem item)
    {
        if (!IsPicking || !item.IsUsable) return;
        ReferencePicked?.Invoke(item.Reference);
    }
}

/// <summary>One clickable item of the docked page: a column heading, a table cell or a page cell.</summary>
public sealed partial class PickItem
{
    private readonly Action<PickItem> _pick;

    /// <summary>Creates the item.</summary>
    public PickItem(string reference, string label, string value, bool usable, bool calculated, Action<PickItem> pick)
    {
        Reference = reference;
        Label = label;
        Value = value;
        IsUsable = usable;
        IsCalculated = calculated;
        _pick = pick;
    }

    /// <summary>The reference a click inserts, with its braces.</summary>
    public string Reference { get; }

    /// <summary>The heading, row label or cell label.</summary>
    public string Label { get; }

    /// <summary>The sample value ("calculated" for a calculated cell; empty for a heading).</summary>
    public string Value { get; }

    /// <summary>False for an item a formula cannot read (a text column or cell).</summary>
    public bool IsUsable { get; }

    /// <summary>True for a calculated column or cell (shown in the accent colour).</summary>
    public bool IsCalculated { get; }

    /// <summary>The tooltip: the reference, or why it cannot be picked.</summary>
    public string Tip => IsUsable ? Reference : "A formula cannot read this item as a number (text, yes/no or a choice; compare a choice cell with = \"item\" by typing it)";

    /// <summary>Inserts the reference when Pick From Page is on.</summary>
    [RelayCommand]
    private void Pick() => _pick(this);
}

/// <summary>One table of the docked page: its column headings and its rows of cells.</summary>
public sealed class PickTable
{
    private PickTable(string title, IReadOnlyList<PickItem> headings, IReadOnlyList<PickRow> rows)
    {
        Title = title;
        Headings = headings;
        Rows = rows;
    }

    /// <summary>The table's label (or id).</summary>
    public string Title { get; }

    /// <summary>A heading per column: a click inserts the whole column.</summary>
    public IReadOnlyList<PickItem> Headings { get; }

    /// <summary>The rows: label and one cell per column.</summary>
    public IReadOnlyList<PickRow> Rows { get; }

    /// <summary>Builds the table from the page's sample values (<see cref="PageDemoData"/>).</summary>
    public static PickTable From(SuitePage page, PageTable table, IReadOnlyDictionary<string, string?> samples, Action<PickItem> pick)
    {
        var headings = table.Columns.Select(c => new PickItem($"{{data.{page.Id}.{table.Id}.{c.Id}}}",
            string.IsNullOrWhiteSpace(c.Unit) ? c.Label ?? c.Id : $"{c.Label ?? c.Id} ({c.Unit})", string.Empty, PickRules.Readable(c.Kind, c.Formula, whole: true), c.Kind == PageColumn.Calculated, pick)).ToList();
        // Open tables show their starting rows, never more than the table allows (the validator's row limit).
        var count = table.Rows.Mode == PageRows.Fixed ? table.Rows.Labels?.Count ?? 0 : Math.Min(table.Rows.Start ?? 3, table.Rows.MaxRows ?? 50);
        var rows = new List<PickRow>();
        for (var row = 1; row <= count; row++)
        {
            var label = table.Rows.Labels is { } labels && row <= labels.Count ? labels[row - 1] : $"{table.RowLabel ?? "Row"} {row}";
            var cells = table.Columns.Select(c =>
            {
                samples.TryGetValue(PageKeys.TableCell(page.Id, table.Id, c.Id, row), out var value);
                return new PickItem($"{{data.{page.Id}.{table.Id}.{c.Id}.{row}}}", label, c.Kind == PageColumn.Calculated ? "calc" : value ?? string.Empty,
                    PickRules.Readable(c.Kind, c.Formula, whole: false), c.Kind == PageColumn.Calculated, pick);
            }).ToList();
            rows.Add(new PickRow(label, cells));
        }
        return new PickTable(string.IsNullOrWhiteSpace(table.Label) ? table.Id : table.Label!, headings, rows);
    }
}

/// <summary>What Pick From Page may insert: the items a formula reads as numbers (as the formula completions offer them).</summary>
internal static class PickRules
{
    /// <summary>
    /// False for text, for a calculated yes/no or text item, and for a choice item (a choice is compared with <c>= "item"</c>, and a whole
    /// choice column never can be): the validator refuses those in a plain reference.
    /// </summary>
    public static bool Readable(string kind, string? formula, bool whole) => kind switch
    {
        PageColumn.Text => false,
        PageColumn.Choice => false,
        PageColumn.Calculated => !PageEvaluator.IsYesNo(formula) && !PageEvaluator.IsText(formula),
        _ => true
    };
}

/// <summary>One row of a docked table.</summary>
/// <param name="Label">The row label.</param>
/// <param name="Cells">One item per column.</param>
public sealed record PickRow(string Label, IReadOnlyList<PickItem> Cells);
