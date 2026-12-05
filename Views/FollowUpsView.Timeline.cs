using System;
using Avalonia;
using Avalonia.Controls;

namespace Olympus_2.Views;

/// <summary>
/// The Follow-ups timeline's lane panel: places each child by share of the width (<see cref="StartProperty"/> to
/// <see cref="EndProperty"/>, 0 to 1). A child with no width (Start = End) keeps its own width and starts there, or is
/// centred there when <see cref="CentredProperty"/> is set (marks and lines). Children take the full height and align
/// themselves inside it.
/// </summary>
public sealed class FollowUpTimelinePanel : Panel
{
    public static readonly AttachedProperty<double> StartProperty =
        AvaloniaProperty.RegisterAttached<FollowUpTimelinePanel, Control, double>("Start");

    public static readonly AttachedProperty<double> EndProperty =
        AvaloniaProperty.RegisterAttached<FollowUpTimelinePanel, Control, double>("End");

    public static readonly AttachedProperty<bool> CentredProperty =
        AvaloniaProperty.RegisterAttached<FollowUpTimelinePanel, Control, bool>("Centred");

    /// <summary>A zero-width child that ends at Start instead of starting there (a label before a bar near the right edge).</summary>
    public static readonly AttachedProperty<bool> BeforeProperty =
        AvaloniaProperty.RegisterAttached<FollowUpTimelinePanel, Control, bool>("Before");

    static FollowUpTimelinePanel()
    {
        AffectsParentArrange<FollowUpTimelinePanel>(StartProperty, EndProperty, CentredProperty, BeforeProperty);
        AffectsParentMeasure<FollowUpTimelinePanel>(StartProperty, EndProperty);
    }

    public static double GetStart(Control c) => c.GetValue(StartProperty);
    public static void SetStart(Control c, double value) => c.SetValue(StartProperty, value);
    public static double GetEnd(Control c) => c.GetValue(EndProperty);
    public static void SetEnd(Control c, double value) => c.SetValue(EndProperty, value);
    public static bool GetCentred(Control c) => c.GetValue(CentredProperty);
    public static void SetCentred(Control c, bool value) => c.SetValue(CentredProperty, value);
    public static bool GetBefore(Control c) => c.GetValue(BeforeProperty);
    public static void SetBefore(Control c, bool value) => c.SetValue(BeforeProperty, value);

    // The panel's ItemsControl wraps each item in a ContentPresenter: the attached values sit on that presenter.
    private static (double Start, double End, bool Centred) Place(Control child) =>
        (Math.Clamp(GetStart(child), 0, 1), Math.Clamp(GetEnd(child), 0, 1), GetCentred(child));

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width;
        var height = 0.0;
        foreach (var child in Children)
        {
            // A bar gets its share; a label after a bar may use the rest of the lane (and trims); a mark keeps its own size.
            var (start, end, centred) = Place(child);
            var childWidth = width <= 0 ? double.PositiveInfinity
                : end > start ? (end - start) * width
                : centred ? double.PositiveInfinity
                : GetBefore(child) ? Math.Max(0, start * width) : Math.Max(0, (1 - start) * width);
            child.Measure(new Size(childWidth, availableSize.Height));
            height = Math.Max(height, child.DesiredSize.Height);
        }

        return new Size(width, double.IsInfinity(availableSize.Height) ? height : Math.Min(height, availableSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var width = finalSize.Width;
        foreach (var child in Children)
        {
            var (start, end, centred) = Place(child);
            var x = start * width;
            var w = end > start ? (end - start) * width : child.DesiredSize.Width;
            if (centred) x -= w / 2;
            else if (end <= start && GetBefore(child)) x -= w;
            x = Math.Max(0, Math.Min(x, Math.Max(0, width - w)));
            child.Arrange(new Rect(x, 0, Math.Min(w, width), finalSize.Height));
        }

        return finalSize;
    }
}
