using System;
using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Imaging;
using Olympus_2.ViewModels;

using PixelPoint = Olympus_2.Models.Imaging.PixelPoint;

namespace Olympus_2.Controls;

/// <summary>
/// Draws one viewer pane: the frame at its window/level, scaled to fit × zoom and panned, with corner text and
/// the slice's annotations. Mouse: wheel = slice, Ctrl+wheel = zoom, right-drag = window/level,
/// middle-drag = pan, left = the current tool.
/// </summary>
public partial class DicomImageCanvas : Control
{
    public static readonly StyledProperty<ViewerPaneViewModel?> PaneProperty =
        AvaloniaProperty.Register<DicomImageCanvas, ViewerPaneViewModel?>(nameof(Pane));

    public static readonly StyledProperty<ViewerTool> ToolProperty =
        AvaloniaProperty.Register<DicomImageCanvas, ViewerTool>(nameof(Tool));

    /// <summary>True while a series from the series list is dragged over this pane; the pane then shows the drop target.</summary>
    public static readonly StyledProperty<bool> IsDropTargetProperty =
        AvaloniaProperty.Register<DicomImageCanvas, bool>(nameof(IsDropTarget));

    static DicomImageCanvas() =>
        IsDropTargetProperty.Changed.AddClassHandler<DicomImageCanvas>((canvas, _) => canvas.InvalidateVisual());

    private static readonly IBrush CornerBrush = OverlayPalette.CornerText;
    private static readonly Typeface Face = new(FontFamily.Default);

    private WriteableBitmap? _bitmap;
    private ImageFrame? _bitmapFrame;
    private bool _bitmapStale = true;
    private Point? _rightDrag, _middleDrag;

    public DicomImageCanvas()
    {
        Focusable = true;
        ClipToBounds = true;
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragEnterEvent, OnSeriesDragEnter);
        AddHandler(DragDrop.DragOverEvent, OnSeriesDragOver);
        AddHandler(DragDrop.DragLeaveEvent, OnSeriesDragLeave);
        AddHandler(DragDrop.DropEvent, OnSeriesDrop);
    }

    public ViewerPaneViewModel? Pane
    {
        get => GetValue(PaneProperty);
        set => SetValue(PaneProperty, value);
    }

    public ViewerTool Tool
    {
        get => GetValue(ToolProperty);
        set => SetValue(ToolProperty, value);
    }

    public bool IsDropTarget
    {
        get => GetValue(IsDropTargetProperty);
        set => SetValue(IsDropTargetProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PaneProperty)
        {
            if (change.OldValue is ViewerPaneViewModel old) old.PropertyChanged -= OnPanePropertyChanged;
            if (change.NewValue is ViewerPaneViewModel pane) pane.PropertyChanged += OnPanePropertyChanged;
            WatchAnnotations(change.NewValue as ViewerPaneViewModel);
            _bitmapStale = true;
            InvalidateVisual();
        }
    }

    private void OnPanePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ViewerPaneViewModel.Frame) or nameof(ViewerPaneViewModel.Window) or nameof(ViewerPaneViewModel.Invert):
                _bitmapStale = true;
                InvalidateVisual();
                break;
            case nameof(ViewerPaneViewModel.Zoom) or nameof(ViewerPaneViewModel.PanX) or nameof(ViewerPaneViewModel.PanY)
                or nameof(ViewerPaneViewModel.FrameError) or nameof(ViewerPaneViewModel.SliceText) or nameof(ViewerPaneViewModel.IsActive)
                or nameof(ViewerPaneViewModel.Annotations) or nameof(ViewerPaneViewModel.IsFrameCurrent)
                or nameof(ViewerPaneViewModel.BlackoutPreview) or nameof(ViewerPaneViewModel.BlackoutFill):
                InvalidateVisual();
                break;
        }
    }

    // ------------------------------------------------------------------ coordinates

    /// <summary>Screen pixels per image pixel.</summary>
    public double Scale
    {
        get
        {
            if (Pane?.Frame is not { } f || Bounds.Width <= 0 || Bounds.Height <= 0) return 1;
            var fit = Math.Min(Bounds.Width / f.Width, Bounds.Height / f.Height);
            return fit * Pane.Zoom;
        }
    }

    /// <summary>Screen position of the image's top-left corner.</summary>
    public Point Origin
    {
        get
        {
            if (Pane?.Frame is not { } f) return default;
            var s = Scale;
            return new Point((Bounds.Width - f.Width * s) / 2 + Pane.PanX, (Bounds.Height - f.Height * s) / 2 + Pane.PanY);
        }
    }

    public PixelPoint ScreenToImage(Point p)
    {
        var o = Origin; var s = Scale;
        return new PixelPoint((p.X - o.X) / s, (p.Y - o.Y) / s);
    }

    public Point ImageToScreen(PixelPoint p)
    {
        var o = Origin; var s = Scale;
        return new Point(o.X + p.X * s, o.Y + p.Y * s);
    }

    // ------------------------------------------------------------------ drawing

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(OverlayPalette.Viewport, new Rect(Bounds.Size));
        var pane = Pane;
        if (pane is null) return;

        if (pane.Frame is { } frame)
        {
            EnsureBitmap(pane, frame);
            var s = Scale; var o = Origin;
            var dest = new Rect(o.X, o.Y, frame.Width * s, frame.Height * s);
            // Magnified: show pixels as they are. Reduced: smooth, so fine detail doesn't alias.
            var interpolation = s >= 1 ? BitmapInterpolationMode.None : BitmapInterpolationMode.HighQuality;
            using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = interpolation }))
                context.DrawImage(_bitmap!, new Rect(0, 0, frame.Width, frame.Height), dest);
            DrawBlackout(context, pane);
            if (pane.IsFrameCurrent)
            {
                DrawAnnotations(context, pane);
            }
            else
            {
                // The new slice is still decoding: dim the previous image and hide measurements so nothing on screen is mislabelled.
                context.FillRectangle(OverlayPalette.Dimmer, dest);
                DrawCenteredMessage(context, "Loading slice…", OverlayPalette.CornerText);
            }
        }
        else if (pane.FrameError is { } error)
        {
            DrawCenteredMessage(context, error, OverlayPalette.ErrorText);
        }
        else if (pane.Series is null)
        {
            DrawCenteredMessage(context, "Drag a series here, or double-click it in the list.", OverlayPalette.HintText);
        }

        if (IsDropTarget)
        {
            context.FillRectangle(OverlayPalette.DropTargetWash, new Rect(Bounds.Size));
            context.DrawRectangle(null, OverlayPalette.DropTargetBorder, new Rect(Bounds.Size).Deflate(1));
            DrawCenteredMessage(context, "Drop to open here", OverlayPalette.CornerText);
        }

        DrawCorners(context, pane);
        if (pane.IsActive)
            context.DrawRectangle(null, OverlayPalette.ActivePaneBorder, new Rect(Bounds.Size).Deflate(1));
    }

    private void EnsureBitmap(ViewerPaneViewModel pane, ImageFrame frame)
    {
        if (!_bitmapStale && ReferenceEquals(_bitmapFrame, frame) && _bitmap is not null) return;
        var bgra = ImageRenderer.ToBgra(frame, pane.Window, pane.Invert);
        if (_bitmap is null || _bitmap.PixelSize.Width != frame.Width || _bitmap.PixelSize.Height != frame.Height)
        {
            _bitmap?.Dispose();
            _bitmap = DicomViewerViewModel.ToBitmap(frame.Width, frame.Height, bgra);
        }
        else
        {
            using var fb = _bitmap.Lock();
            for (var y = 0; y < frame.Height; y++)
                System.Runtime.InteropServices.Marshal.Copy(bgra, y * frame.Width * 4, fb.Address + y * fb.RowBytes, frame.Width * 4);
        }
        _bitmapFrame = frame;
        _bitmapStale = false;
    }

    /// <summary>Black-out editor: fills (or outlines) the rectangles in image pixel coordinates, after window/level.</summary>
    private void DrawBlackout(DrawingContext context, ViewerPaneViewModel pane)
    {
        if (pane.BlackoutPreview is not { Count: > 0 } rects) return;
        foreach (var r in rects)
        {
            var area = new Rect(ImageToScreen(new PixelPoint(r.X, r.Y)), ImageToScreen(new PixelPoint(r.X + r.Width, r.Y + r.Height)));
            if (pane.BlackoutFill) context.FillRectangle(OverlayPalette.BlackoutFill, area);
            else context.DrawRectangle(null, OverlayPalette.BlackoutOutline, area);
        }
    }

    private void DrawCorners(DrawingContext context, ViewerPaneViewModel pane)
    {
        if (pane.Series is null) return;
        DrawText(context, pane.Title, new Point(8, 6), CornerBrush, 12);
        DrawText(context, pane.SliceText + (pane.PositionText.Length > 0 ? "   " + pane.PositionText : string.Empty), new Point(8, 24), CornerBrush, 12);
        DrawText(context, pane.WindowText + $"   Zoom {(pane.Zoom * 100).ToString("0", CultureInfo.CurrentCulture)} %", new Point(8, Bounds.Height - 22), CornerBrush, 12);
        if (pane.TechniqueText.Length > 0)
            DrawText(context, pane.TechniqueText, new Point(8, Bounds.Height - 40), CornerBrush, 11);
    }

    /// <summary>Corner text, on the label box so it reads over bright image areas.</summary>
    private static void DrawText(DrawingContext context, string text, Point at, IBrush brush, double size)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, size, brush);
        context.FillRectangle(OverlayPalette.LabelBackground, new Rect(at.X - 3, at.Y - 1, ft.Width + 6, ft.Height + 2), 3);
        context.DrawText(ft, at);
    }

    /// <summary>A status or error message: wrapped to the pane width (minus 12 px each side), centered, on the label box.</summary>
    private void DrawCenteredMessage(DrawingContext context, string text, IBrush brush)
    {
        var maxWidth = Math.Max(1, Bounds.Width - 24);
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, 13, brush)
        {
            MaxTextWidth = maxWidth,
            MaxTextHeight = Math.Max(1, Bounds.Height - 24),
            TextAlignment = TextAlignment.Center,
        };
        var x = (Bounds.Width - maxWidth) / 2;
        var y = Math.Max(12, (Bounds.Height - ft.Height) / 2);
        context.FillRectangle(OverlayPalette.LabelBackground, new Rect(x - 4, y - 3, maxWidth + 8, ft.Height + 6), 3);
        context.DrawText(ft, new Point(x, y));
    }

    partial void DrawAnnotationsCore(DrawingContext context, ViewerPaneViewModel pane);

    private void DrawAnnotations(DrawingContext context, ViewerPaneViewModel pane) => DrawAnnotationsCore(context, pane);

    // ------------------------------------------------------------------ input

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var pane = Pane;
        if (pane?.Series is null) return;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            var at = e.GetPosition(this);
            var before = ScreenToImage(at);
            pane.SetZoom(pane.Zoom * (e.Delta.Y > 0 ? 1.15 : 1 / 1.15), notify: true);
            var after = ImageToScreen(before);
            pane.Pan(at.X - after.X, at.Y - after.Y, notify: true);
        }
        else if (e.Delta.Y != 0)
        {
            pane.Step(e.Delta.Y < 0 ? 1 : -1);
        }
        e.Handled = true;
    }

    // ------------------------------------------------------------------ series drop target

    /// <summary>The page's view model, which opens a dropped series.</summary>
    private DicomViewerViewModel? Viewer => this.FindAncestorOfType<UserControl>()?.DataContext as DicomViewerViewModel;

    private void OnSeriesDragEnter(object? sender, DragEventArgs e) =>
        IsDropTarget = SeriesDrag.TryGet(e.DataTransfer) is not null;

    /// <summary>
    /// Offers a copy for a series and claims the event, so the page does not change the effect. It runs on every mouse
    /// move, so it does not redraw.
    /// </summary>
    private void OnSeriesDragOver(object? sender, DragEventArgs e)
    {
        if (SeriesDrag.TryGet(e.DataTransfer) is null) return;
        e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private void OnSeriesDragLeave(object? sender, DragEventArgs e) => IsDropTarget = false;

    private void OnSeriesDrop(object? sender, DragEventArgs e)
    {
        IsDropTarget = false;
        if (SeriesDrag.TryGet(e.DataTransfer) is not { } item || Pane is not { } pane) return;
        e.Handled = true;
        Viewer?.DropSeries(item, pane);
        Focus();   // so the wheel and the keys act on the new series at once
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        var point = e.GetCurrentPoint(this);
        if (point.Properties.IsRightButtonPressed) { _rightDrag = point.Position; e.Handled = true; return; }
        if (point.Properties.IsMiddleButtonPressed || (point.Properties.IsLeftButtonPressed && Tool == ViewerTool.Pan))
        {
            _middleDrag = point.Position; e.Handled = true; return;
        }
        if (point.Properties.IsLeftButtonPressed) e.Handled = OnToolPressed(e, point.Position);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var pane = Pane;
        if (pane is null) return;
        var p = e.GetPosition(this);
        if (_rightDrag is { } r)
        {
            pane.AdjustWindow(p.X - r.X, p.Y - r.Y);
            _rightDrag = p;
            return;
        }
        if (_middleDrag is { } m)
        {
            pane.Pan(p.X - m.X, p.Y - m.Y, notify: true);
            _middleDrag = p;
            return;
        }
        OnToolMoved(e, p);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_rightDrag is not null || _middleDrag is not null)
        {
            _rightDrag = null; _middleDrag = null;
            return;
        }
        OnToolReleased(e, e.GetPosition(this));
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _rightDrag = null; _middleDrag = null;
    }

    private partial bool OnToolPressed(PointerPressedEventArgs e, Point at);
    private partial void OnToolMoved(PointerEventArgs e, Point at);
    private partial void OnToolReleased(PointerReleasedEventArgs e, Point at);
}
