using System;
using Avalonia.Controls;
using Avalonia.Controls.Models.TreeDataGrid;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace Olympus_2.ViewModels;

/// <summary>
/// Column helpers for the list pages that need a column to share the width left over (a star width), to trim a
/// long value with an ellipsis and show it in full in a tooltip, or to hold a fixed width (a status chip).
/// The plain <see cref="GridColumns"/> helpers size every column to its content, which pushes the last column off
/// the right edge when the text columns are long.
/// </summary>
public static class TrimmedGridColumns
{
    /// <summary>Width of a status chip column: wide enough for the longest chip ("Calibration expires soon").</summary>
    public static readonly GridLength StatusChipWidth = new(320, GridUnitType.Pixel);

    /// <summary>A share of the width the fixed and content-sized columns leave over.</summary>
    public static GridLength Share(double weight = 1) => new(weight, GridUnitType.Star);

    /// <summary>A grouped list's text column that takes <paramref name="width"/>, trims long text and shows it in full in a tooltip.</summary>
    public static HierarchicalTreeDataGridSource<GroupRow<T>> WithItemTrimmedText<T>(
        this HierarchicalTreeDataGridSource<GroupRow<T>> source, string header, Func<T, string?> value, GridLength width)
        where T : class => source.AddTextColumn(header, value, width, wrap: false);

    /// <summary>A grouped list's text column that takes <paramref name="width"/> (never less than <paramref name="minWidth"/> pixels, so words are not
    /// split) and wraps long text onto more lines (nothing is cut off).</summary>
    public static HierarchicalTreeDataGridSource<GroupRow<T>> WithItemWrappedText<T>(
        this HierarchicalTreeDataGridSource<GroupRow<T>> source, string header, Func<T, string?> value, GridLength width, double minWidth = 0)
        where T : class => source.AddTextColumn(header, value, width, wrap: true, minWidth);

    private static HierarchicalTreeDataGridSource<GroupRow<T>> AddTextColumn<T>(
        this HierarchicalTreeDataGridSource<GroupRow<T>> source, string header, Func<T, string?> value, GridLength width, bool wrap, double minWidth = 0)
        where T : class
    {
        int Compare(GroupRow<T>? left, GroupRow<T>? right) =>
            string.Compare(left?.Get(value), right?.Get(value), StringComparison.CurrentCultureIgnoreCase);

        source.Columns.Add(new TemplateColumn<GroupRow<T>>(header,
            new FuncDataTemplate<GroupRow<T>>((row, _) => wrap ? WrappedCell(row?.Get(value)) : TrimmedCell(row?.Get(value))), null!, width,
            new TemplateColumnOptions<GroupRow<T>>
            {
                CanUserResizeColumn = true,
                CanUserSortColumn = true,
                MinWidth = new GridLength(Math.Max(minWidth, 30)),
                CompareAscending = Compare,
                CompareDescending = (left, right) => Compare(right, left)
            }));
        return source;
    }

    /// <summary>A grouped list's template column (a status chip, say) that takes <paramref name="width"/>.</summary>
    public static HierarchicalTreeDataGridSource<GroupRow<T>> WithItemTemplate<T>(
        this HierarchicalTreeDataGridSource<GroupRow<T>> source, string header, Func<T, Control> cell,
        Func<T, string?> sortText, GridLength width) where T : class
    {
        int Compare(GroupRow<T>? left, GroupRow<T>? right) =>
            string.Compare(left?.Get(sortText), right?.Get(sortText), StringComparison.CurrentCultureIgnoreCase);

        source.Columns.Add(new TemplateColumn<GroupRow<T>>(header,
            new FuncDataTemplate<GroupRow<T>>((row, _) => row?.Item is { } item ? cell(item) : new TextBlock()), null!, width,
            new TemplateColumnOptions<GroupRow<T>>
            {
                CanUserResizeColumn = true,
                CanUserSortColumn = true,
                CompareAscending = Compare,
                CompareDescending = (left, right) => Compare(right, left)
            }));
        return source;
    }

    /// <summary>A flat list's text column that takes <paramref name="width"/>, trims long text and shows it in full in a tooltip.</summary>
    public static FlatTreeDataGridSource<T> WithTrimmedText<T>(
        this FlatTreeDataGridSource<T> source, string header, Func<T, string?> value, GridLength width) where T : class
    {
        int Compare(T? left, T? right) =>
            string.Compare(left is null ? null : value(left), right is null ? null : value(right),
                StringComparison.CurrentCultureIgnoreCase);

        source.Columns.Add(new TemplateColumn<T>(header,
            new FuncDataTemplate<T>((item, _) => TrimmedCell(item is null ? null : value(item))), null!, width,
            new TemplateColumnOptions<T>
            {
                CanUserResizeColumn = true,
                CanUserSortColumn = true,
                CompareAscending = Compare,
                CompareDescending = (left, right) => Compare(right, left)
            }));
        return source;
    }

    private static Control WrappedCell(string? text) => new TextBlock
    {
        Text = text ?? string.Empty,
        TextWrapping = TextWrapping.Wrap,
        VerticalAlignment = VerticalAlignment.Center
    };

    private static Control TrimmedCell(string? text)
    {
        var label = new TextBlock
        {
            Text = text ?? string.Empty,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (!string.IsNullOrWhiteSpace(text)) ToolTip.SetTip(label, text);
        return label;
    }
}
