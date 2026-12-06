using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Olympus.Simulation.Geometry.Scanner;
using Olympus_2.ViewModels.Scanner;

namespace Olympus_2.Controls;

/// <summary>
/// The scanner console's planning view (D260, D279): the AP or lateral topogram with a ruler in mm from the landmark and the scan range as a box to drag
/// (its head or foot edge, or the middle to move it). A scene with its own fixed palette, like the image canvases.
/// </summary>
public sealed class TopogramPlanView : Control
{
    public static readonly StyledProperty<ScannerConsoleViewModel?> ConsoleProperty =
        AvaloniaProperty.Register<TopogramPlanView, ScannerConsoleViewModel?>(nameof(Console));

    /// <summary>Shows the lateral topogram taken beside the AP one (D279) instead of the console's main topogram.</summary>
    public static readonly StyledProperty<bool> LateralProperty = AvaloniaProperty.Register<TopogramPlanView, bool>(nameof(Lateral));

    static TopogramPlanView() => AffectsRender<TopogramPlanView>(ConsoleProperty, LateralProperty);

    public bool Lateral
    {
        get => GetValue(LateralProperty);
        set => SetValue(LateralProperty, value);
    }

    private TopogramImage? Image(ScannerConsoleViewModel c) => Lateral ? c.LateralTopogram : c.Topogram;

    public ScannerConsoleViewModel? Console
    {
        get => GetValue(ConsoleProperty);
        set => SetValue(ConsoleProperty, value);
    }

    private static readonly IBrush Background = Brushes.Black;
    private static readonly IBrush Range = new SolidColorBrush(Color.FromArgb(0x30, 0x3F, 0xB6, 0xC6));
    private static readonly Pen RangePen = new(new SolidColorBrush(Color.FromRgb(0x3F, 0xB6, 0xC6)), 2);
    private static readonly IBrush Handle = new SolidColorBrush(Color.FromRgb(0x3F, 0xB6, 0xC6));
    private static readonly Pen Landmark = new(new SolidColorBrush(Color.FromRgb(0x46, 0xD3, 0x6A)), 1) { DashStyle = new DashStyle(new double[] { 5, 4 }, 0) };
    private static readonly IBrush Label = new SolidColorBrush(Color.FromRgb(0x9F, 0xD0, 0xD8));
    private static readonly Pen Tick = new(new SolidColorBrush(Color.FromRgb(0x9F, 0xB3, 0xBD)), 1);

    private WriteableBitmap? _bitmap;
    private TopogramImage? _bitmapOf;
    private enum Drag { None, Head, Foot, Move }
    private Drag _drag;
    private double _dragFromMm;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != ConsoleProperty) return;
        if (change.OldValue is ScannerConsoleViewModel old) old.PropertyChanged -= OnConsoleChanged;
        if (change.NewValue is ScannerConsoleViewModel now) now.PropertyChanged += OnConsoleChanged;
    }

    private void OnConsoleChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => InvalidateVisual();

    /// <summary>Screen pixels per topogram pixel, and the image's top-left on screen.</summary>
    private (double Scale, Point Origin) Layout(TopogramImage t)
    {
        var s = Math.Min((Bounds.Width - 70) / t.Width, Bounds.Height / t.Height);
        var w = t.Width * s;
        return (s, new Point(60 + (Bounds.Width - 70 - w) / 2, (Bounds.Height - t.Height * s) / 2));
    }

    private double YOf(ScannerConsoleViewModel c, double fromVertexMm, TopogramImage t)
    {
        var (s, o) = Layout(t);
        return o.Y + (c.RowOf(fromVertexMm) + 0.5) * s;
    }

    private double MmOfY(ScannerConsoleViewModel c, double y, TopogramImage t)
    {
        var (s, o) = Layout(t);
        return c.FromVertexOfRow((y - o.Y) / s - 0.5);
    }

    public override void Render(DrawingContext g)
    {
        var b = new Rect(Bounds.Size);
        g.FillRectangle(Background, b);
        if (Console is not { } c || Image(c) is not { } t)
        {
            if (Console is not null && !Lateral)
                g.DrawText(Text("No topogram yet. Set Zero at the landmark, then Take topogram.", 13, Label), new Point(16, 16));
            return;
        }
        EnsureBitmap(t);
        var (s, o) = Layout(t);
        using (g.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
            g.DrawImage(_bitmap!, new Rect(0, 0, t.Width, t.Height), new Rect(o.X, o.Y, t.Width * s, t.Height * s));

        // Ruler: mm from the landmark, + toward the head, every 100 mm.
        if (c.LandmarkFromVertexMm is { } landmark)
        {
            var ly = YOf(c, landmark, t);
            g.DrawLine(Landmark, new Point(o.X, ly), new Point(o.X + t.Width * s, ly));
            for (var mm = -2000; mm <= 2000; mm += 100)
            {
                var y = YOf(c, landmark - mm, t);
                if (y < o.Y || y > o.Y + t.Height * s) continue;
                g.DrawLine(Tick, new Point(46, y), new Point(56, y));
                var ft = Text((mm > 0 ? "+" : "") + mm.ToString(CultureInfo.CurrentCulture), 11, Label);
                g.DrawText(ft, new Point(42 - ft.Width, y - ft.Height / 2));
            }
        }

        // The range.
        var top = YOf(c, c.RangeHeadMm, t);
        var bottom = YOf(c, c.RangeFootMm, t);
        var box = new Rect(o.X, top, t.Width * s, Math.Max(1, bottom - top));
        g.FillRectangle(Range, box);
        g.DrawRectangle(null, RangePen, box);
        foreach (var y in new[] { top, bottom })
            g.FillRectangle(Handle, new Rect(o.X + t.Width * s / 2 - 18, y - 4, 36, 8), 2);
        g.DrawText(Text(Lateral || c.TopogramIsLateral ? "Topogram lateral" : "Topogram AP", 12, Label), new Point(o.X + 6, o.Y + 4));
    }

    private void EnsureBitmap(TopogramImage t)
    {
        if (ReferenceEquals(_bitmapOf, t) && _bitmap is not null) return;
        _bitmap?.Dispose();
        _bitmap = new WriteableBitmap(new PixelSize(t.Width, t.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        var max = 0f;
        foreach (var v in t.LineIntegral) max = Math.Max(max, v);
        var px = new byte[t.Width * t.Height * 4];
        for (var i = 0; i < t.LineIntegral.Length; i++)
        {
            // Denser is whiter, as on a radiograph; a gentle curve so bone stands out of soft tissue.
            var f = max > 0 ? t.LineIntegral[i] / max : 0;
            var grey = (byte)Math.Clamp(255 * Math.Pow(f, 0.8), 0, 255);
            px[i * 4] = px[i * 4 + 1] = px[i * 4 + 2] = grey;
            px[i * 4 + 3] = 255;
        }
        using (var fb = _bitmap.Lock())
            for (var y = 0; y < t.Height; y++)
                System.Runtime.InteropServices.Marshal.Copy(px, y * t.Width * 4, fb.Address + y * fb.RowBytes, t.Width * 4);
        _bitmapOf = t;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Console is not { } c || Image(c) is not { } t) return;
        var y = e.GetPosition(this).Y;
        var top = YOf(c, c.RangeHeadMm, t);
        var bottom = YOf(c, c.RangeFootMm, t);
        _drag = Math.Abs(y - top) <= 8 ? Drag.Head : Math.Abs(y - bottom) <= 8 ? Drag.Foot : y > top && y < bottom ? Drag.Move : Drag.None;
        if (_drag == Drag.None) return;
        _dragFromMm = MmOfY(c, y, t);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (Console is not { } c || Image(c) is not { } t) return;
        var y = e.GetPosition(this).Y;
        if (_drag == Drag.None)
        {
            var top = YOf(c, c.RangeHeadMm, t);
            var bottom = YOf(c, c.RangeFootMm, t);
            Cursor = Math.Abs(y - top) <= 8 || Math.Abs(y - bottom) <= 8 ? new Cursor(StandardCursorType.SizeNorthSouth)
                : y > top && y < bottom ? new Cursor(StandardCursorType.SizeAll) : Cursor.Default;
            return;
        }
        var mm = MmOfY(c, y, t);
        switch (_drag)
        {
            case Drag.Head: c.SetRangeEnd(true, mm); break;
            case Drag.Foot: c.SetRangeEnd(false, mm); break;
            default: c.MoveRange(mm - _dragFromMm); _dragFromMm = mm; break;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _drag = Drag.None;
        e.Pointer.Capture(null);
    }

    private static FormattedText Text(string s, double size, IBrush brush) =>
        new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Inter"), size, brush);
}
