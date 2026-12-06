using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;

namespace Olympus_2.Controls;

/// <summary>A column's share of a <see cref="WeightedRow"/>: an item that says how wide it is relative to the others.</summary>
public interface IColumnWeight
{
    double Weight { get; }
}

/// <summary>
/// Lays its children out in one row that always fits the width it is given: each child gets a share in proportion to its
/// weight (its data's <see cref="IColumnWeight"/>, else 1). Used as an ItemsControl's panel for tables that must never
/// scroll sideways (the protocol editor's series and sequence tables): a header row and its rows with the same items line
/// up because they share the same weights.
/// </summary>
public sealed class WeightedRow : Panel
{
    public static readonly StyledProperty<double> SpacingProperty =
        AvaloniaProperty.Register<WeightedRow, double>(nameof(Spacing), 4);

    public double Spacing
    {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    static WeightedRow() => AffectsMeasure<WeightedRow>(SpacingProperty);

    internal static double WeightOf(Control child) => child.DataContext is IColumnWeight w && w.Weight > 0 ? w.Weight : 1;

    /// <summary>Each child's width when the row is <paramref name="width"/> wide.</summary>
    internal static double[] Widths(double[] weights, double width, double spacing)
    {
        if (weights.Length == 0) return Array.Empty<double>();
        var room = Math.Max(0, width - spacing * (weights.Length - 1));
        var total = weights.Sum();
        return weights.Select(w => total > 0 ? room * w / total : room / weights.Length).ToArray();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var children = Children.Where(c => c.IsVisible).ToList();
        // With no width to fit (inside a horizontal scroller), measure at a natural width of 80 per weight.
        var width = double.IsInfinity(availableSize.Width)
            ? children.Sum(c => WeightOf(c) * 80) + Spacing * Math.Max(0, children.Count - 1)
            : availableSize.Width;
        var widths = Widths(children.Select(WeightOf).ToArray(), width, Spacing);
        double height = 0;
        for (var i = 0; i < children.Count; i++)
        {
            children[i].Measure(new Size(widths[i], availableSize.Height));
            height = Math.Max(height, children[i].DesiredSize.Height);
        }

        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var children = Children.Where(c => c.IsVisible).ToList();
        var widths = Widths(children.Select(WeightOf).ToArray(), finalSize.Width, Spacing);
        double x = 0;
        for (var i = 0; i < children.Count; i++)
        {
            children[i].Arrange(new Rect(x, 0, widths[i], finalSize.Height));
            x += widths[i] + Spacing;
        }

        return finalSize;
    }
}
