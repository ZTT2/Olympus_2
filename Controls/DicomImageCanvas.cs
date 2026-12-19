using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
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
/// the slice's annotations. Mouse: wheel = slice, Ctrl+wheel = zoom, middle-drag = window/level,
/// right-drag = pan, right click = the viewer context menu, left = the current tool.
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

    /// <summary>True (the default) when the pane draws its image text; the black-out editor turns it off.</summary>
    public static readonly StyledProperty<bool> ShowImageTextProperty =
        AvaloniaProperty.Register<DicomImageCanvas, bool>(nameof(ShowImageText), true);

    /// <summary>
    /// True (the default): the wheel steps slices and Ctrl+wheel zooms. False where the viewer sits in a scrolling page (the Simulation
    /// Notebook's image cell): the wheel is left to the page and Ctrl+wheel steps slices. A host sets it on the viewer's slot; the canvas
    /// reads it from its ancestors when the wheel turns (not an inherited value, which would tie the moved viewer to an old slot).
    /// </summary>
    public static readonly AttachedProperty<bool> WheelStepsSlicesProperty =
        AvaloniaProperty.RegisterAttached<DicomImageCanvas, Control, bool>("WheelStepsSlices", true);

    public static bool GetWheelStepsSlices(Control control) => control.GetValue(WheelStepsSlicesProperty);

    public static void SetWheelStepsSlices(Control control, bool value) => control.SetValue(WheelStepsSlicesProperty, value);

    /// <summary>False when <paramref name="control"/> or one of its ancestors sets <see cref="WheelStepsSlicesProperty"/> to false.</summary>
    public static bool WheelStepsSlicesAt(Control control) =>
        control.GetSelfAndVisualAncestors().OfType<Control>().All(GetWheelStepsSlices);

    static DicomImageCanvas()
    {
        IsDropTargetProperty.Changed.AddClassHandler<DicomImageCanvas>((canvas, _) => canvas.InvalidateVisual());
        ShowImageTextProperty.Changed.AddClassHandler<DicomImageCanvas>((canvas, _) => canvas.InvalidateVisual());
    }

    private static readonly Typeface Face = new(FontFamily.Default);
    private static readonly Typeface SemiboldFace = new(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);

    private WriteableBitmap? _bitmap;
    private ImageFrame? _bitmapFrame;
    private bool _bitmapStale = true;
    private Point? _windowDrag, _panDrag;

    /// <summary>Where the right button went down, while that press can still be a click (not yet a drag).</summary>
    private Point? _rightPress;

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

    public bool ShowImageText
    {
        get => GetValue(ShowImageTextProperty);
        set => SetValue(ShowImageTextProperty, value);
    }

    public bool IsDropTarget
    {
        get => GetValue(IsDropTargetProperty);
        set => SetValue(IsDropTargetProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        OnCompareOrLoupeChanged(change);
        if (change.Property == PaneProperty)
        {
            Watch(change.OldValue as ViewerPaneViewModel, listen: false);
            Watch(change.NewValue as ViewerPaneViewModel, listen: this.IsAttachedToVisualTree());
            _bitmapStale = true;
            InvalidateVisual();
        }
    }

    // The canvas listens to its pane only while it is on screen: a pane outlives the window or tab that showed it.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Watch(Pane, listen: true);
        _bitmapStale = true;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Watch(Pane, listen: false);
        _bitmap?.Dispose();
        _bitmap = null;
        _bitmapFrame = null;
        _overlayBitmap?.Dispose(); _overlayBitmap = null; _overlayKey = null;
        _bitmapStale = true;
    }

    private void Watch(ViewerPaneViewModel? pane, bool listen)
    {
        if (pane is null) return;
        pane.PropertyChanged -= OnPanePropertyChanged;
        if (listen) pane.PropertyChanged += OnPanePropertyChanged;
        WatchAnnotations(listen ? pane : null);
    }

    private void OnPanePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ViewerPaneViewModel.Frame) or nameof(ViewerPaneViewModel.Window) or nameof(ViewerPaneViewModel.Invert) or nameof(ViewerPaneViewModel.Lut):
                _bitmapStale = true;
                InvalidateVisual();
                break;
            case nameof(ViewerPaneViewModel.EmptyText):
                InvalidateVisual();
                break;
            case nameof(ViewerPaneViewModel.Zoom) or nameof(ViewerPaneViewModel.PanX) or nameof(ViewerPaneViewModel.PanY)
                or nameof(ViewerPaneViewModel.FrameError) or nameof(ViewerPaneViewModel.SliceText) or nameof(ViewerPaneViewModel.IsActive)
                or nameof(ViewerPaneViewModel.Annotations) or nameof(ViewerPaneViewModel.IsFrameCurrent)
                or nameof(ViewerPaneViewModel.ImageText) or nameof(ViewerPaneViewModel.BlackoutPreview) or nameof(ViewerPaneViewModel.BlackoutFill):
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
            DrawCompareOverlay(context, pane, dest);
            if (pane.IsFrameCurrent)
            {
                DrawMprOverlay(context, pane);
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
            DrawCenteredMessage(context, pane.EmptyText, OverlayPalette.HintText, 16);   // the empty pane's hint reads at a glance
        }

        DrawImageText(context, pane);

        if (IsDropTarget)
        {
            context.FillRectangle(OverlayPalette.DropTargetWash, new Rect(Bounds.Size));
            context.DrawRectangle(null, OverlayPalette.DropTargetBorder, new Rect(Bounds.Size).Deflate(1));
            DrawCenteredMessage(context, "Drop to open here", OverlayPalette.CornerText);
        }

        DrawLoupe(context, pane);

        if (pane.IsActive)
            context.DrawRectangle(null, OverlayPalette.ActivePaneBorder, new Rect(Bounds.Size).Deflate(1));
    }

    /// <summary>The BGRA pixels of the shown frame, kept between redraws (<see cref="EnsureBitmap"/>).</summary>
    private byte[]? _bgra;

    private void EnsureBitmap(ViewerPaneViewModel pane, ImageFrame frame)
    {
        if (!_bitmapStale && ReferenceEquals(_bitmapFrame, frame) && _bitmap is not null) return;
        // One buffer per canvas, reused while the frame size stays the same (a window/level drag redraws many times a second).
        var size = frame.Width * frame.Height * 4;
        if (_bgra is null || _bgra.Length != size) _bgra = new byte[size];
        var bgra = _bgra;
        ImageRenderer.FillBgra(frame, pane.Window, pane.Invert, pane.Lut, bgra);
        if (_bitmap is null || _bitmap.PixelSize.Width != frame.Width || _bitmap.PixelSize.Height != frame.Height)
        {
            _bitmap?.Dispose();
            _bitmap = DicomViewerViewModel.ToBitmap(frame.Width, frame.Height, bgra);
        }
        else
        {
            using var fb = _bitmap.Lock();
            if (fb.RowBytes == frame.Width * 4)
                System.Runtime.InteropServices.Marshal.Copy(bgra, 0, fb.Address, size);
            else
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

    private readonly Dictionary<(string, double, bool), (double, double)> _measureCache = new();

    private (double Width, double Height) Measure(string text, double size, bool semibold)
    {
        var key = (text, size, semibold);
        if (_measureCache.TryGetValue(key, out var hit)) return hit;
        if (_measureCache.Count > 512) _measureCache.Clear();
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, semibold ? SemiboldFace : Face, size, Brushes.White);
        var size2 = (ft.Width, ft.Height);
        _measureCache[key] = size2;
        return size2;
    }

    /// <summary>The label requests of the annotations (in order, skipping those without a label) and the annotation of each.</summary>
    private List<LabelRequest> BuildLabelRequests(ViewerPaneViewModel pane)
    {
        var requests = new List<LabelRequest>();
        if (!pane.IsFrameCurrent) return requests;
        foreach (var a in pane.Annotations)
        {
            if (OverlayLayout.LabelRequestFor(a, p => { var s = ImageToScreen(p); return (s.X, s.Y); }) is { } request)
                requests.Add(request);
        }
        return requests;
    }

    /// <summary>The caption size that the image text mirrors, used when the theme token cannot be found (the Caption token of Styles/Theme.axaml).</summary>
    private const double FallbackCaptionSize = 16;

    /// <summary>
    /// The unit that the image text layout multiplies its sizes (12 px text, 8 px insets) by on screen: the theme's
    /// <c>FontSizeCaption</c> over the layout's reference text size, so the text is as large as the Caption style.
    /// PNG exports keep their own unit (their scale).
    /// </summary>
    private double ImageTextUnit()
    {
        var caption = this.FindResource("FontSizeCaption") is double size && size > 0 ? size : FallbackCaptionSize;
        return caption / ImageTextLayout.ReferenceTextSize;
    }

    /// <summary>Draws the image text plan: corner text, orientation letters, the scale bar, then the measurement labels with their leaders.</summary>
    private void DrawImageText(DrawingContext context, ViewerPaneViewModel pane)
    {
        if (pane.Series is null) return;
        var requests = BuildLabelRequests(pane);
        var content = (pane.ImageText with { ShowText = ShowImageText })
            .WithColourBar(pane.Lut, pane.Window, pane.Frame?.Rgb is not null);
        var plan = ImageTextLayout.Arrange(content, requests,
            Bounds.Width, Bounds.Height, Scale, ImageTextUnit(), Measure);

        // Corner text, orientation letters and the scale bar first; then the leaders and labels of unselected
        // annotations; the selected annotation's leader and label last, so nothing covers them.
        DrawBlock(context, plan.TopLeft);
        DrawBlock(context, plan.TopRight);
        DrawBlock(context, plan.BottomLeft);
        DrawBlock(context, plan.BottomRight);
        foreach (var letter in plan.Letters) DrawBlock(context, letter);
        if (plan.ScaleBar is { } bar)
        {
            var top = bar.Y - bar.TickHeight;
            var bottom = bar.Y + bar.TickHeight;
            foreach (var pen in new[] { OverlayPalette.ScaleBarUnderStroke, OverlayPalette.ScaleBar })
            {
                context.DrawLine(pen, new Point(bar.X1, bar.Y), new Point(bar.X2, bar.Y));
                context.DrawLine(pen, new Point(bar.X1, top), new Point(bar.X1, bottom));
                context.DrawLine(pen, new Point(bar.X2, top), new Point(bar.X2, bottom));
            }
        }
        DrawBlock(context, plan.ScaleBarLabel);
        if (plan.ColourBar is { } colourBar)
        {
            var x = Math.Round(colourBar.Strip.X);
            var w = Math.Round(colourBar.Strip.Width);
            for (var r = 0; r < colourBar.RowCount; r++)
            {
                var brush = new SolidColorBrush(Color.FromUInt32(colourBar.ColourAtRow(r) | 0xFF000000u));
                context.FillRectangle(brush, new Rect(x, colourBar.FirstRow + r, w, 1));
            }
            DrawBlock(context, colourBar.TopLabel);
            DrawBlock(context, colourBar.BottomLabel);
        }

        foreach (var selected in new[] { false, true })
        {
            foreach (var leader in plan.Leaders)
            {
                if ((leader.Accent == TextAccent.Selection) != selected) continue;
                var accent = selected ? OverlayPalette.SelectionAccent : OverlayPalette.MeasurementAccent;
                var from = new Point(leader.X1, leader.Y1);
                var to = new Point(leader.X2, leader.Y2);
                context.DrawLine(OverlayPalette.LeaderUnderStroke, from, to);
                context.DrawLine(new Pen(accent, 1), from, to);
            }
            // Each label request is for one annotation; the request says whether that annotation is the selected one.
            for (var i = 0; i < plan.Labels.Count && i < requests.Count; i++)
                if (requests[i].Selected == selected) DrawBlock(context, plan.Labels[i]);
        }
    }

    /// <summary>One block of image text: its box, the accent edge when it has one, then its runs.</summary>
    private static void DrawBlock(DrawingContext context, TextBlockPlan? block)
    {
        if (block is null) return;
        var box = block.Box;
        // Measurement labels (accented) have radius 3, corner blocks, letters and the scale label radius 4.
        context.FillRectangle(OverlayPalette.LabelBackground, new Rect(box.X, box.Y, box.Width, box.Height), block.Accent == TextAccent.None ? 4 : 3);
        if (block.Accent != TextAccent.None)
        {
            var accent = block.Accent == TextAccent.Selection ? OverlayPalette.SelectionAccent : OverlayPalette.MeasurementAccent;
            context.FillRectangle(accent, new Rect(box.X, box.Y, 2, box.Height));
        }
        foreach (var run in block.Runs)
        {
            var ft = new FormattedText(run.Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                run.Semibold ? SemiboldFace : Face, run.FontSize, run.Dim ? OverlayPalette.LabelDimText : OverlayPalette.LabelText);
            context.DrawText(ft, new Point(run.X, run.Y));
        }
    }

    /// <summary>A status or error message: wrapped to the pane width (minus 12 px each side), centered, on the label box.</summary>
    private void DrawCenteredMessage(DrawingContext context, string text, IBrush brush, double size = 13)
    {
        var maxWidth = Math.Max(1, Bounds.Width - 24);
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, size, brush)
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
        if (!WheelStepsSlicesAt(this))
        {
            // In a scrolling page: the plain wheel scrolls the page; Ctrl+wheel steps slices.
            if (!e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.Delta.Y == 0) return;
            pane.Step(e.Delta.Y < 0 ? 1 : -1);
            e.Handled = true;
            return;
        }
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            var at = e.GetPosition(this);
            var before = ScreenToImage(at);
            if (e.Delta.Y == 0) return;   // a sideways wheel is not a zoom (and the event stays unhandled)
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
        if (point.Properties.IsRightButtonPressed)
        {
            // A click (released within the drag threshold) opens the context menu; a drag pans.
            _panDrag = point.Position;
            _rightPress = point.Position;
            e.Handled = true;
            return;
        }
        if (point.Properties.IsMiddleButtonPressed) { _windowDrag = point.Position; e.Handled = true; return; }
        if (point.Properties.IsLeftButtonPressed && TryStartSwipeDrag(point.Position)) { e.Handled = true; return; }
        if (point.Properties.IsLeftButtonPressed && Tool == ViewerTool.Pan) { _panDrag = point.Position; e.Handled = true; return; }
        if (point.Properties.IsLeftButtonPressed) e.Handled = OnToolPressed(e, point.Position);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var pane = Pane;
        if (pane is null) return;
        var p = e.GetPosition(this);
        TrackPointer(p);
        if (MoveSwipe(p)) return;
        if (_windowDrag is { } w)
        {
            pane.AdjustWindow(p.X - w.X, p.Y - w.Y);
            _windowDrag = p;
            return;
        }
        if (_panDrag is { } m)
        {
            if (_rightPress is { } pressed)
            {
                if (!DragThreshold.Exceeded(pressed, p)) return;   // still a click
                _rightPress = null;
            }
            pane.Pan(p.X - m.X, p.Y - m.Y, notify: true);
            _panDrag = p;
            return;
        }
        OnToolMoved(e, p);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (EndSwipe()) return;
        if (_windowDrag is not null || _panDrag is not null)
        {
            var clicked = _rightPress;
            _windowDrag = null; _panDrag = null; _rightPress = null; _swipeDrag = false;
            if (clicked is { } at) OpenContextMenu(at);
            return;
        }
        OnToolReleased(e, e.GetPosition(this));
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _windowDrag = null; _panDrag = null; _rightPress = null; _swipeDrag = false;
        CancelTool();
    }

    private partial bool OnToolPressed(PointerPressedEventArgs e, Point at);
    private partial void OnToolMoved(PointerEventArgs e, Point at);
    private partial void OnToolReleased(PointerReleasedEventArgs e, Point at);
    private partial void CancelTool();
}
