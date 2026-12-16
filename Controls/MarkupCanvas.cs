using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Olympus_2.Services;

namespace Olympus_2.Controls;

/// <summary>What a drag or click on a <see cref="MarkupCanvas"/> adds.</summary>
public enum MarkupTool
{
    /// <summary>A drag adds a ring.</summary>
    Ring,

    /// <summary>A drag adds an arrow from where it starts to where it ends.</summary>
    Arrow,

    /// <summary>A click adds <see cref="MarkupCanvas.CaptionText"/> there.</summary>
    Caption,
}

/// <summary>
/// A transparent layer over a picture that draws marks (MSG.15; generic for any picture): while <see cref="IsDrawing"/> is on, a drag
/// adds a <see cref="MarkupEllipse"/> to <see cref="Rings"/> or, with the Arrow tool, a <see cref="MarkupArrow"/> to <see cref="Arrows"/>,
/// and with the Caption tool a click adds <see cref="CaptionText"/> to <see cref="Captions"/> (DCM.17); all in parts of the layer's size,
/// drawn with the theme's error brush. Put it in the same cell as the picture so they have the same size.
/// </summary>
public sealed class MarkupCanvas : Control
{
    public static readonly StyledProperty<IList<MarkupEllipse>?> RingsProperty =
        AvaloniaProperty.Register<MarkupCanvas, IList<MarkupEllipse>?>(nameof(Rings));

    public static readonly StyledProperty<IList<MarkupArrow>?> ArrowsProperty =
        AvaloniaProperty.Register<MarkupCanvas, IList<MarkupArrow>?>(nameof(Arrows));

    public static readonly StyledProperty<IList<MarkupCaption>?> CaptionsProperty =
        AvaloniaProperty.Register<MarkupCanvas, IList<MarkupCaption>?>(nameof(Captions));

    public static readonly StyledProperty<MarkupTool> ToolProperty = AvaloniaProperty.Register<MarkupCanvas, MarkupTool>(nameof(Tool));

    public static readonly StyledProperty<string?> CaptionTextProperty = AvaloniaProperty.Register<MarkupCanvas, string?>(nameof(CaptionText));

    public static readonly StyledProperty<bool> IsDrawingProperty = AvaloniaProperty.Register<MarkupCanvas, bool>(nameof(IsDrawing));

    private Point? _start;
    private Point _now;

    static MarkupCanvas()
    {
        AffectsRender<MarkupCanvas>(RingsProperty, ArrowsProperty, CaptionsProperty);
    }

    public IList<MarkupEllipse>? Rings
    {
        get => GetValue(RingsProperty);
        set => SetValue(RingsProperty, value);
    }

    public IList<MarkupArrow>? Arrows
    {
        get => GetValue(ArrowsProperty);
        set => SetValue(ArrowsProperty, value);
    }

    public IList<MarkupCaption>? Captions
    {
        get => GetValue(CaptionsProperty);
        set => SetValue(CaptionsProperty, value);
    }

    public MarkupTool Tool
    {
        get => GetValue(ToolProperty);
        set => SetValue(ToolProperty, value);
    }

    public string? CaptionText
    {
        get => GetValue(CaptionTextProperty);
        set => SetValue(CaptionTextProperty, value);
    }

    public bool IsDrawing
    {
        get => GetValue(IsDrawingProperty);
        set => SetValue(IsDrawingProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == RingsProperty || change.Property == ArrowsProperty || change.Property == CaptionsProperty)
        {
            if (change.OldValue is INotifyCollectionChanged old) old.CollectionChanged -= MarksChanged;
            if (change.NewValue is INotifyCollectionChanged added) added.CollectionChanged += MarksChanged;
        }
        else if (change.Property == IsDrawingProperty)
            Cursor = IsDrawing ? new Cursor(StandardCursorType.Cross) : null;
    }

    private void MarksChanged(object? sender, NotifyCollectionChangedEventArgs e) => InvalidateVisual();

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
            double x1 = start.X / Bounds.Width, y1 = start.Y / Bounds.Height, x2 = end.X / Bounds.Width, y2 = end.Y / Bounds.Height;
            switch (Tool)
            {
                case MarkupTool.Ring:
                    var ring = MarkupEllipse.Between(x1, y1, x2, y2);
                    if (!ring.IsTiny) Rings?.Add(ring);
                    break;
                case MarkupTool.Arrow:
                    var arrow = MarkupArrow.Between(x1, y1, x2, y2);
                    if (!arrow.IsTiny) Arrows?.Add(arrow);
                    break;
                case MarkupTool.Caption when !string.IsNullOrWhiteSpace(CaptionText):
                    Captions?.Add(new MarkupCaption(System.Math.Clamp(x2, 0, 1), System.Math.Clamp(y2, 0, 1), CaptionText.Trim()));
                    break;
            }
        }
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        // Hit-testable everywhere while drawing.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        var brush = this.TryFindResource("ErrorColor", ActualThemeVariant, out var found) && found is IBrush b ? b : Brushes.Red;
        var pen = new Pen(brush, 3, lineCap: PenLineCap.Round);
        double w = Bounds.Width, h = Bounds.Height;
        foreach (var ring in Rings ?? [])
            context.DrawEllipse(null, pen, new Rect(ring.X * w, ring.Y * h, ring.Width * w, ring.Height * h));
        foreach (var arrow in Arrows ?? []) DrawArrow(context, pen, arrow.X1 * w, arrow.Y1 * h, arrow.X2 * w, arrow.Y2 * h);
        foreach (var caption in Captions ?? []) DrawCaption(context, brush, caption.X * w, caption.Y * h, caption.Text);
        if (_start is { } s)
        {
            if (Tool == MarkupTool.Ring) context.DrawEllipse(null, pen, new Rect(s, _now).Normalize());
            else if (Tool == MarkupTool.Arrow) DrawArrow(context, pen, s.X, s.Y, _now.X, _now.Y);
        }
    }

    private static void DrawArrow(DrawingContext context, Pen pen, double x1, double y1, double x2, double y2)
    {
        foreach (var (from, to) in ImageMarkup.ArrowLines(x1, y1, x2, y2, 14))
            context.DrawLine(pen, new Point(from.X, from.Y), new Point(to.X, to.Y));
    }

    private void DrawCaption(DrawingContext context, IBrush brush, double x, double y, string text)
    {
        var size = this.TryFindResource("FontSizeBody", ActualThemeVariant, out var fs) && fs is double d ? d : FontSize;
        var formatted = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, size, brush);
        context.DrawRectangle(CaptionBack(), null, new Rect(x, y, formatted.Width + 8, formatted.Height + 4));
        context.DrawText(formatted, new Point(x + 4, y + 2));
    }

    /// <summary>The ground behind a caption's words, so they can be read on any picture: the card's colour, because the theme's BackgroundColor is transparent.</summary>
    internal IBrush CaptionBack() => this.TryFindResource("CardBackgroundColor", ActualThemeVariant, out var found) && found is IBrush back ? back : Brushes.Black;

    private double FontSize => 14;
}
