using System;
using System.Linq.Expressions;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Controls.Models.TreeDataGrid;
using Avalonia.Controls.Templates;
using Olympus_2.Controls;

namespace Olympus_2.ViewModels;

/// <summary>Column helpers shared by the grid-based list pages.</summary>
public static class GridColumns
{
    /// <summary>
    /// Adds a read-only text column the user can resize and sort by.
    /// <paramref name="value"/> is an expression tree: bind plain properties (no <c>is</c> patterns, no calls on value types).
    /// </summary>
    public static FlatTreeDataGridSource<T> WithReadOnlyText<T, TValue>(
        this FlatTreeDataGridSource<T> source, string header, Expression<Func<T, TValue?>> value) where T : class
        => source.WithTextColumn(header, value, o =>
        {
            o.CanUserResize = true;
            o.IsReadOnly = true;
            o.CanUserSortColumn = true;
        });

    /// <summary>The same column for a grouped (hierarchical) grid.</summary>
    public static HierarchicalTreeDataGridSource<T> WithReadOnlyText<T, TValue>(
        this HierarchicalTreeDataGridSource<T> source, string header, Expression<Func<T, TValue?>> value) where T : class
        => source.WithTextColumn(header, value, o =>
        {
            o.CanUserResize = true;
            o.IsReadOnly = true;
            o.CanUserSortColumn = true;
        });

    /// <summary>
    /// A grouped list's grid: its first column shows the group headers ("MRI (6)") and, under them, each item's
    /// own text, with the expander. Add the other columns with <see cref="WithItemText{T,TValue}"/>.
    /// </summary>
    /// <param name="rows">The top-level rows, from <see cref="GroupedRows.Build{T}"/>.</param>
    public static HierarchicalTreeDataGridSource<GroupRow<T>> Grouped<T>(IEnumerable<GroupRow<T>> rows, string header) where T : class
    {
        var first = new TemplateColumn<GroupRow<T>>(header,
            new FuncDataTemplate<GroupRow<T>>((row, _) => GroupHeaderCell.Create(row?.Label, row?.IsHeader == true)), null!, null,
            new TemplateColumnOptions<GroupRow<T>>
            {
                CanUserResizeColumn = true,
                CanUserSortColumn = true,
                CompareAscending = (left, right) => string.Compare(left?.Label, right?.Label, StringComparison.CurrentCultureIgnoreCase),
                CompareDescending = (left, right) => string.Compare(right?.Label, left?.Label, StringComparison.CurrentCultureIgnoreCase)
            });
        return new HierarchicalTreeDataGridSource<GroupRow<T>>(rows)
        {
            Columns = { new HierarchicalExpanderColumn<GroupRow<T>>(first, row => row.Children) }
        };
    }

    /// <summary>A read-only, sortable text column of the items of a grouped list; empty on header rows.</summary>
    public static HierarchicalTreeDataGridSource<GroupRow<T>> WithItemText<T, TValue>(
        this HierarchicalTreeDataGridSource<GroupRow<T>> source, string header, Func<T, TValue?> value) where T : class
        => source.WithReadOnlyText(header, row => row.Get(value));

    /// <summary>A template column of the items of a grouped list (a status badge, say); empty on header rows.</summary>
    /// <param name="sortText">The text the column sorts by; null for a column that cannot be sorted.</param>
    public static HierarchicalTreeDataGridSource<GroupRow<T>> WithItemTemplate<T>(
        this HierarchicalTreeDataGridSource<GroupRow<T>> source, string header, Func<T, Control> cell, Func<T, string?>? sortText = null)
        where T : class
    {
        int Compare(GroupRow<T>? left, GroupRow<T>? right) =>
            string.Compare(left?.Get(sortText!), right?.Get(sortText!), StringComparison.CurrentCultureIgnoreCase);

        source.Columns.Add(new TemplateColumn<GroupRow<T>>(header,
            new FuncDataTemplate<GroupRow<T>>((row, _) => row?.Item is { } item ? cell(item) : new TextBlock()), null!, null,
            new TemplateColumnOptions<GroupRow<T>>
            {
                CanUserResizeColumn = true,
                CanUserSortColumn = sortText is not null,
                CompareAscending = sortText is null ? null : Compare,
                CompareDescending = sortText is null ? null : (left, right) => Compare(right, left)
            }));
        return source;
    }
}
