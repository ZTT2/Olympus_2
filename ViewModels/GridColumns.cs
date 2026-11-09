using System;
using System.Linq.Expressions;
using Avalonia.Controls;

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
}
