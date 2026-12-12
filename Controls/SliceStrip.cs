using System;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Controls;

/// <summary>
/// A thin strip beside a viewer pane (DCM.12): the whole series top to bottom, the slice shown as a bar, and ticks for slices
/// with measurements (accent), key images (selection colour, long) and phantom stations (wide). Click or drag to jump; the
/// tooltip names the slice and its marks. Colours come from the image overlay palette, as the pane's own marks do.
/// </summary>
public class SliceStrip : Control
{
    public static readonly StyledProperty<ViewerPaneViewModel?> PaneProperty =
        AvaloniaProperty.Register<SliceStrip, ViewerPaneViewModel?>(nameof(Pane));

    private bool _dragging;

    public SliceStrip()
    {
        Cursor = new Cursor(StandardCursorType.Hand);
        ClipToBounds = true;
    }

    public ViewerPaneViewModel? Pane
    {
        get => GetValue(PaneProperty);
        set => SetValue(PaneProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != PaneProperty) return;
        Watch(change.OldValue as ViewerPaneViewModel, false);
        Watch(change.NewValue as ViewerPaneViewModel, this.IsAttachedToVisualTree());
        InvalidateVisual();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Watch(Pane, true);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Watch(Pane, false);
    }

    private void Watch(ViewerPaneViewModel? pane, bool listen)
    {
        if (pane is null) return;
        pane.PropertyChanged -= OnPanePropertyChanged;
        pane.AnnotationsChanged -= OnMarksChanged;
        pane.SliceMarksChanged -= OnMarksChanged;
        if (!listen) return;
        pane.PropertyChanged += OnPanePropertyChanged;
        pane.AnnotationsChanged += OnMarksChanged;
        pane.SliceMarksChanged += OnMarksChanged;
    }

    private void OnMarksChanged(object? sender, EventArgs e) => InvalidateVisual();

    private void OnPanePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ViewerPaneViewModel.SliceIndex) or nameof(ViewerPaneViewModel.SliceCount)
            or nameof(ViewerPaneViewModel.Series) or nameof(ViewerPaneViewModel.IsKeyImage) or nameof(ViewerPaneViewModel.Annotations))
            InvalidateVisual();
    }

    /// <summary>The slice at height <paramref name="y"/> (strip coordinates).</summary>
    public int SliceAt(double y)
    {
        var count = Pane?.SliceCount ?? 0;
        if (count <= 1 || Bounds.Height <= 0) return 0;
        return Math.Clamp((int)Math.Floor(y / Bounds.Height * count), 0, count - 1);
    }

    private double YOf(int index, int count) => count <= 1 ? Bounds.Height / 2 : (index + 0.5) / count * Bounds.Height;

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.FillRectangle(OverlayPalette.Viewport, new Rect(Bounds.Size));
        if (Pane is not { Series: not null, IsMpr: false } pane || pane.SliceCount < 1) return;
        var count = pane.SliceCount;
        var w = Bounds.Width;
        foreach (var mark in pane.SliceMarks())
        {
            var y = YOf(mark.SliceIndex, count);
            var (brush, x0, x1) = mark.Kind switch
            {
                SliceMarkKind.Station => (OverlayPalette.MeasurementAccent, 0.0, w),
                SliceMarkKind.KeyImage => (OverlayPalette.SelectionAccent, w * 0.2, w),
                _ => (OverlayPalette.MeasurementAccent, w * 0.5, w),
            };
            context.DrawLine(new Pen(brush, mark.Kind == SliceMarkKind.Station ? 3 : 2), new Point(x0, y), new Point(x1, y));
        }
        var current = YOf(pane.SliceIndex, count);
        var h = Math.Max(3, Bounds.Height / count);
        context.FillRectangle(OverlayPalette.CornerText, new Rect(0, current - h / 2, w * 0.4, h));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Pane is not { Series: not null } pane || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _dragging = true;
        e.Pointer.Capture(this);
        pane.ShowSlice(SliceAt(e.GetPosition(this).Y), notify: true);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (Pane is not { Series: not null } pane) return;
        var index = SliceAt(e.GetPosition(this).Y);
        if (_dragging) { pane.ShowSlice(index, notify: true); return; }
        var marks = pane.SliceMarks().Where(m => m.SliceIndex == index).Select(m => m.Text);
        ToolTip.SetTip(this, string.Join(" · ", new[] { $"Image {index + 1} / {pane.SliceCount}" }.Concat(marks)));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = false;
        e.Pointer.Capture(null);
    }
}
