using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Models.TreeDataGrid;
using Avalonia.Controls.Selection;
using Avalonia.Controls.Templates;
using Avalonia.LogicalTree;
using Olympus_2.Models.Lists;
using Olympus_2.ViewModels;

namespace Olympus_2.Controls;

/// <summary>
///     Reads and shapes a <see cref="TreeDataGrid" />'s list without knowing its row type (QOL Q3, Q4, Q52, Q53, Q54): the
///     headers and the text of every cell, the rows shown and selected, the column filters (through the source's own
///     <c>Filter</c>) and several sort levels (through the source's own <c>SortBy</c>). One adapter per grid source.
/// </summary>
internal abstract class ListGridAdapter
{
    /// <summary>The adapter for the grid's current source (flat or grouped), or null for any other source.</summary>
    public static ListGridAdapter? For(TreeDataGrid grid)
    {
        if (grid.Source is not { } source) return null;
        var type = source.GetType();
        if (!type.IsGenericType) return null;
        var generic = type.GetGenericTypeDefinition();
        if (generic != typeof(FlatTreeDataGridSource<>) && generic != typeof(HierarchicalTreeDataGridSource<>)) return null;
        var model = type.GetGenericArguments()[0];
        return (ListGridAdapter?)Activator.CreateInstance(typeof(ListGridAdapter<>).MakeGenericType(model), source, grid);
    }

    public abstract ITreeDataGridSource Source { get; }

    /// <summary>The headers of the columns, as text.</summary>
    public abstract IReadOnlyList<string> Headers { get; }

    /// <summary>The rows shown now (a grouped list's group headers left out) as text, the selected ones when there are any and <paramref name="selectedOnly" />.</summary>
    public abstract IReadOnlyList<IReadOnlyList<string>> ShownRows(bool selectedOnly, out bool anySelected);

    /// <summary>The text of every cell of one column over all rows, filtered or not: what the column filter offers.</summary>
    public abstract IReadOnlyList<string> ColumnValues(int column);

    /// <summary>The cells of the selected rows' column, for the statistics bar.</summary>
    public abstract IReadOnlyList<string> SelectedCells(int column);

    public abstract void ApplyFilter(ColumnFilters filters);

    /// <summary>Filters again (the list's rows changed under a filter that is on).</summary>
    public abstract void RefreshFilter();

    /// <summary>The list's own rows, when they tell their changes.</summary>
    public abstract System.Collections.Specialized.INotifyCollectionChanged? ChangingItems { get; }

    /// <summary>Sorts by the levels (the first level through the source's SortBy, ties by the next levels).</summary>
    public abstract void ApplySort(MultiSort sort);

    /// <summary>The header text of the column with a sort direction now, or null.</summary>
    public abstract (string Header, ListSortDirection Direction)? CurrentSort();

    public abstract bool CanSort(string header);

    /// <summary>Raised after the source sorted (a plain click, or our own sort).</summary>
    public abstract event Action? Sorted;

    /// <summary>The row selection changed.</summary>
    public abstract event Action? SelectionChanged;

    /// <summary>True while <see cref="ApplySort" /> runs, so its own <see cref="Sorted" /> is not taken for a plain click.</summary>
    public bool Applying { get; protected set; }
}

internal sealed class ListGridAdapter<T> : ListGridAdapter where T : class
{
    private readonly ITreeDataGridSource _source;
    private readonly Control _anchor;

    public ListGridAdapter(ITreeDataGridSource source, Control anchor)
    {
        _source = source;
        _anchor = anchor;
    }

    public override ITreeDataGridSource Source => _source;

    private IEnumerable<IColumn<T>> Columns => _source.Columns.OfType<IColumn<T>>();

    public override IReadOnlyList<string> Headers => Columns.Select(c => ListHeader.TextOf(c.Header)).ToList();

    public override event Action? SelectionChanged
    {
        add
        {
            if (_source is FlatTreeDataGridSource<T> flat) flat.RowSelection!.SelectionChanged += (_, _) => value?.Invoke();
            else if (_source is HierarchicalTreeDataGridSource<T> tree) tree.RowSelection!.SelectionChanged += (_, _) => value?.Invoke();
        }
        remove { }
    }

    public override event Action? Sorted
    {
        add
        {
            if (_source is FlatTreeDataGridSource<T> flat) flat.Sorted += value;
            else if (_source is HierarchicalTreeDataGridSource<T> tree) tree.Sorted += value;
        }
        remove
        {
            if (_source is FlatTreeDataGridSource<T> flat) flat.Sorted -= value;
            else if (_source is HierarchicalTreeDataGridSource<T> tree) tree.Sorted -= value;
        }
    }

    // ------------------------------------------------------------------ text

    private string TextOf(T model, IColumn<T> column)
    {
        if (column is HierarchicalExpanderColumn<T> expander) column = expander.Inner;
        ICell cell;
        try
        {
            cell = column.CreateCell(new ProbeRow(model));
        }
        catch (Exception e) when (e is InvalidCastException or NullReferenceException or ArgumentException)
        {
            return string.Empty;
        }

        try
        {
            return cell switch
            {
                ITextCell text => text.Text ?? string.Empty,
                TemplateCell template => TemplateText(template.GetCellTemplate(_anchor), model),
                _ => cell.Value?.ToString() ?? string.Empty
            };
        }
        finally
        {
            (cell as IDisposable)?.Dispose();
        }
    }

    /// <summary>The text of what a cell template builds for a model: its text blocks, in order.</summary>
    private static string TemplateText(IDataTemplate? template, T model)
    {
        if (template is null) return string.Empty;
        Control? built;
        try
        {
            built = template.Build(model);
        }
        catch (InvalidCastException)
        {
            return string.Empty;
        }

        if (built is null) return string.Empty;
        built.DataContext = model;
        var parts = new List<string>();
        foreach (var node in built.GetSelfAndLogicalDescendants())
        {
            var text = node switch
            {
                TextBlock block => block.Text,
                ContentControl { Content: string content } => content,
                _ => null
            };
            if (!string.IsNullOrWhiteSpace(text)) parts.Add(text.Trim());
        }

        return string.Join(" ", parts.Distinct());
    }

    /// <summary>A row holding one model, to make a column's cell for it without the grid.</summary>
    private sealed class ProbeRow(T model) : IRow<T>
    {
        public T Model { get; } = model;
        object IRow.Model => Model;
        public object? Header => null;
        public int ModelIndex => 0;
        public IndexPath ModelIndexPath => new(0);
        public GridLength Height { get; set; } = GridLength.Auto;
        public void UpdateModelIndex(int delta)
        {
        }
    }

    private static bool IsHeader(object? model) => model is IGroupRow { IsHeader: true };

    // ------------------------------------------------------------------ rows

    private IEnumerable<T> AllModels()
    {
        if (_source is FlatTreeDataGridSource<T> flat) return flat.Items ?? [];
        var tree = (HierarchicalTreeDataGridSource<T>)_source;
        var expander = tree.Columns.OfType<IExpanderColumn<T>>().FirstOrDefault();
        return Walk(tree.Items ?? [], expander);
    }

    private static IEnumerable<T> Walk(IEnumerable<T> models, IExpanderColumn<T>? expander)
    {
        foreach (var model in models)
        {
            yield return model;
            if (expander is null) continue;
            foreach (var child in Walk(expander.GetChildModels(model) ?? [], expander))
                yield return child;
        }
    }

    public override IReadOnlyList<IReadOnlyList<string>> ShownRows(bool selectedOnly, out bool anySelected)
    {
        var columns = Columns.ToList();
        var rows = _source.Rows;
        var selection = _source.Selection as ITreeDataGridSelectionInteraction;
        var all = new List<IReadOnlyList<string>>();
        var chosen = new List<IReadOnlyList<string>>();
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].Model is not T model || IsHeader(model)) continue;
            var cells = columns.Select(c => TextOf(model, c)).ToList();
            all.Add(cells);
            if (selection?.IsRowSelected(i) == true) chosen.Add(cells);
        }

        anySelected = chosen.Count > 0;
        return selectedOnly && anySelected ? chosen : all;
    }

    public override IReadOnlyList<string> SelectedCells(int column)
    {
        var columns = Columns.ToList();
        if (column < 0 || column >= columns.Count) return [];
        var rows = _source.Rows;
        var selection = _source.Selection as ITreeDataGridSelectionInteraction;
        var cells = new List<string>();
        for (var i = 0; i < rows.Count; i++)
            if (selection?.IsRowSelected(i) == true && rows[i].Model is T model && !IsHeader(model))
                cells.Add(TextOf(model, columns[column]));
        return cells;
    }

    public override IReadOnlyList<string> ColumnValues(int column)
    {
        var columns = Columns.ToList();
        if (column < 0 || column >= columns.Count) return [];
        return AllModels().Where(m => !IsHeader(m)).Select(m => TextOf(m, columns[column])).ToList();
    }

    // ------------------------------------------------------------------ filter

    public override System.Collections.Specialized.INotifyCollectionChanged? ChangingItems => (_source.Items as System.Collections.Specialized.INotifyCollectionChanged);

    public override void RefreshFilter()
    {
        if (_source is FlatTreeDataGridSource<T> flat) flat.RefreshFilter();
        else if (_source is HierarchicalTreeDataGridSource<T> tree) tree.RefreshFilter();
    }

    public override void ApplyFilter(ColumnFilters filters)
    {
        var columns = Columns.ToList();
        var index = new Dictionary<string, IColumn<T>>(StringComparer.Ordinal);
        foreach (var column in columns) index[ListHeader.TextOf(column.Header)] = column;
        var expander = (_source as HierarchicalTreeDataGridSource<T>)?.Columns.OfType<IExpanderColumn<T>>().FirstOrDefault();

        bool Keeps(T model)
        {
            if (IsHeader(model))
                return expander is not null && (expander.GetChildModels(model) ?? []).Any(Keeps);
            return filters.Keeps(name => index.TryGetValue(name, out var column) ? TextOf(model, column) : string.Empty);
        }

        Func<T, bool>? predicate = filters.IsActive ? Keeps : null;
        if (_source is FlatTreeDataGridSource<T> flat) flat.Filter(predicate!);
        else if (_source is HierarchicalTreeDataGridSource<T> tree)
        {
            tree.Filter(predicate!);
            if (filters.IsActive) tree.ExpandAll();
        }
    }

    // ------------------------------------------------------------------ sort
    public override bool CanSort(string header)
    {
        var column = Columns.FirstOrDefault(c => ListHeader.TextOf(c.Header) == header);
        return column is not null && column.GetComparison(ListSortDirection.Ascending) is not null;
    }

    public override (string Header, ListSortDirection Direction)? CurrentSort()
    {
        foreach (var column in Columns)
            if (column.SortDirection is { } direction)
                return (ListHeader.TextOf(column.Header), direction);
        return null;
    }

    public override void ApplySort(MultiSort sort)
    {
        var columns = Columns.ToList();
        var levels = sort.Levels
            .Select(l => (Column: columns.FirstOrDefault(c => ListHeader.TextOf(c.Header) == l.Key), l.Direction))
            .Where(l => l.Column is not null && l.Column.GetComparison(l.Direction) is not null)
            .Select(l => (Column: l.Column!, l.Direction)).ToList();
        if (levels.Count == 0) return;
        Applying = true;
        try
        {
            // The source sorts by the first level (its arrow and its own record of the sort); the rows are then put in the order of
            // all the levels. A column's comparison cannot be replaced after the column is made, so the chain is given to the rows.
            _source.SortBy(levels[0].Column, levels[0].Direction);
            if (levels.Count > 1)
            {
                var steps = levels.Select(l => l.Column.GetComparison(l.Direction)!).ToList();
                Comparison<T> chain = (a, b) =>
                {
                    foreach (var step in steps)
                        if (step(a, b) is var result and not 0)
                            return result;
                    return 0;
                };
                if (_source is FlatTreeDataGridSource<T> && _source.Rows is AnonymousSortableRows<T> rows) rows.Sort(Comparer<T>.Create(chain));
                else if (_source is HierarchicalTreeDataGridSource<T> tree) tree.Sort(chain);
                // SortBy gave the first level's arrow only; the later levels show theirs.
                foreach (var level in levels.Skip(1)) level.Column.SortDirection = level.Direction;
            }
        }
        finally
        {
            Applying = false;
        }
    }
}
