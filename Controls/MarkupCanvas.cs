using System.Collections.Generic;
using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Olympus_2.Services;

namespace Olympus_2.Controls;

/// <summary>
/// A transparent layer over a picture that draws rings (MSG.15; generic for any picture): while <see cref="IsDrawing"/> is on, a drag
/// adds a <see cref="MarkupEllipse"/> (in parts of the layer's size) to <see cref="Rings"/>; the rings are drawn with the theme's
/// error brush. Put it in the same cell as the picture so they have the same size.
/// </summary>
public sealed class MarkupCanvas : Control
{
    public static readonly StyledProperty<IList<MarkupEllipse>?> RingsProperty =
        AvaloniaProperty.Register<MarkupCanvas, IList<MarkupEllipse>?>(nameof(Rings));

    public static readonly StyledProperty<bool> IsDrawingProperty = AvaloniaProperty.Register<MarkupCanvas, bool>(nameof(IsDrawing));

    private Point? _start;
    private Point _now;

    static MarkupCanvas()
    {
        AffectsRender<MarkupCanvas>(RingsProperty);
    }

    public IList<MarkupEllipse>? Rings
    {
        get => GetValue(RingsProperty);
        set => SetValue(RingsProperty, value);
    }

    public bool IsDrawing
    {
        get => GetValue(IsDrawingProperty);
        set => SetValue(IsDrawingProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == RingsProperty)
        {
            if (change.OldValue is INotifyCollectionChanged old) old.CollectionChanged -= RingsChanged;
            if (change.NewValue is INotifyCollectionChanged added) added.CollectionChanged += RingsChanged;
        }
        else if (change.Property == IsDrawingProperty)
            Cursor = IsDrawing ? new Cursor(StandardCursorType.Cross) : null;
    }

    private void RingsChanged(object? sender, NotifyCollectionChangedEventArgs e) => InvalidateVisual();

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!IsDrawing || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _start = _now = e.GetPosition(this);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_start is null) return;
        _now = e.GetPosition(this);
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_start is not { } start) return;
        _start = null;
        e.Pointer.Capture(null);
        var end = e.GetPosition(this);
        if (Bounds.Width > 0 && Bounds.Height > 0)
        {
            var ring = MarkupEllipse.Between(start.X / Bounds.Width, start.Y / Bounds.Height, end.X / Bounds.Width, end.Y / Bounds.Height);
            if (!ring.IsTiny) Rings?.Add(ring);
        }
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        // Hit-testable everywhere while drawing.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        var brush = this.TryFindResource("ErrorColor", ActualThemeVariant, out var found) && found is IBrush b ? b : Brushes.Red;
        var pen = new Pen(brush, 3);
        foreach (var ring in Rings ?? [])
            context.DrawEllipse(null, pen, new Rect(ring.X * Bounds.Width, ring.Y * Bounds.Height, ring.Width * Bounds.Width, ring.Height * Bounds.Height));
        if (_start is { } s) context.DrawEllipse(null, pen, new Rect(s, _now).Normalize());
    }
}
