using System;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Imaging;
using Olympus_2.ViewModels;

namespace Olympus_2.Controls;

// Blink and swipe of the other compared pane (block #25, DCM.11) and the loupe magnifier (DCM.10).
public partial class DicomImageCanvas
{
    /// <summary>The compare of two panes this canvas takes part in (null: never draws another pane's image).</summary>
    public static readonly StyledProperty<ImageCompareViewModel?> CompareProperty =
        AvaloniaProperty.Register<DicomImageCanvas, ImageCompareViewModel?>(nameof(Compare));

    /// <summary>True while the loupe is held (key M): a 4× circle under the pointer, without changing the zoom.</summary>
    public static readonly StyledProperty<bool> ShowLoupeProperty =
        AvaloniaProperty.Register<DicomImageCanvas, bool>(nameof(ShowLoupe));

    /// <summary>The loupe's magnification and radius in screen pixels.</summary>
    public const double LoupeFactor = 4, LoupeRadius = 80;

    /// <summary>The swipe divider can be grabbed this close to it, screen pixels.</summary>
    private const double DividerGrab = 8;

    public ImageCompareViewModel? Compare
    {
        get => GetValue(CompareProperty);
        set => SetValue(CompareProperty, value);
    }

    public bool ShowLoupe
    {
        get => GetValue(ShowLoupeProperty);
        set => SetValue(ShowLoupeProperty, value);
    }

    private WriteableBitmap? _overlayBitmap;
    private (ImageFrame Frame, WindowLevel Window, bool Invert, ColourLut Lut)? _overlayKey;
    private bool _swipeDrag;
    private Point? _pointer;

    private void OnCompareOrLoupeChanged(AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == CompareProperty)
        {
            if (change.OldValue is ImageCompareViewModel old) old.Changed -= OnCompareChanged;
            if (change.NewValue is ImageCompareViewModel now) now.Changed += OnCompareChanged;
            InvalidateVisual();
        }
        else if (change.Property == ShowLoupeProperty) InvalidateVisual();
    }

    private void OnCompareChanged(object? sender, EventArgs e) => InvalidateVisual();

    /// <summary>The pane whose image this canvas draws over its own (blink, swipe), or null.</summary>
    private ViewerPaneViewModel? OverlayPane => Compare?.OverlayFor(Pane) is { Frame: not null } other ? other : null;

    /// <summary>Blink: the other image over the whole image area while it is shown. Swipe: the other image right of the divider, and the divider.</summary>
    private void DrawCompareOverlay(DrawingContext context, ViewerPaneViewModel pane, Rect dest)
    {
        if (Compare is not { } compare || OverlayPane is not { Frame: { } frame } other || !pane.IsFrameCurrent) return;
        if (compare.IsBlink && !compare.BlinkShowsSecond) return;
        var bitmap = OverlayBitmap(other, frame);
        var source = new Rect(0, 0, frame.Width, frame.Height);
        if (compare.IsBlink)
        {
            context.DrawImage(bitmap, source, dest);
            return;
        }
        var x = dest.X + dest.Width * compare.SwipeFraction;
        var right = new Rect(x, dest.Y, Math.Max(0, dest.Right - x), dest.Height);
        using (context.PushClip(right))
            context.DrawImage(bitmap, source, dest);
        context.DrawLine(OverlayPalette.ScaleBarUnderStroke, new Point(x, dest.Top), new Point(x, dest.Bottom));
        context.DrawLine(new Pen(OverlayPalette.SelectionAccent, 2), new Point(x, dest.Top), new Point(x, dest.Bottom));
    }

    private WriteableBitmap OverlayBitmap(ViewerPaneViewModel other, ImageFrame frame)
    {
        var key = (frame, other.Window, other.Invert, other.Lut);
        if (_overlayBitmap is not null && _overlayKey == key) return _overlayBitmap;
        _overlayBitmap?.Dispose();
        _overlayBitmap = DicomViewerViewModel.ToBitmap(frame.Width, frame.Height, ImageRenderer.ToBgra(frame, other.Window, other.Invert, other.Lut));
        _overlayKey = key;
        return _overlayBitmap;
    }

    /// <summary>Starts dragging the swipe divider when the press is on it; true when it did.</summary>
    private bool TryStartSwipeDrag(Point at)
    {
        if (Compare is not { IsSwipe: true } compare || OverlayPane is null || Pane?.Frame is not { } f) return false;
        var o = Origin; var s = Scale;
        var x = o.X + f.Width * s * compare.SwipeFraction;
        if (Math.Abs(at.X - x) > DividerGrab) return false;
        _swipeDrag = true;
        return true;
    }

    private bool MoveSwipe(Point at)
    {
        if (!_swipeDrag || Compare is not { } compare || Pane?.Frame is not { } f) return false;
        var o = Origin; var width = f.Width * Scale;
        if (width > 0) compare.SwipeFraction = Math.Clamp((at.X - o.X) / width, 0, 1);
        return true;
    }

    private bool EndSwipe()
    {
        if (!_swipeDrag) return false;
        _swipeDrag = false;
        return true;
    }

    /// <summary>Remembers the pointer for the loupe and redraws it while it is shown.</summary>
    private void TrackPointer(Point? at)
    {
        _pointer = at;
        if (ShowLoupe) InvalidateVisual();
    }

    /// <summary>The loupe: a circle of <see cref="LoupeRadius"/> under the pointer showing the image <see cref="LoupeFactor"/> × larger.</summary>
    private void DrawLoupe(DrawingContext context, ViewerPaneViewModel pane)
    {
        if (!ShowLoupe || _pointer is not { } p || pane.Frame is not { } frame || _bitmap is null || !Bounds.Contains(p)) return;
        var s = Scale * LoupeFactor;
        var image = ScreenToImage(p);
        var dest = new Rect(p.X - image.X * s, p.Y - image.Y * s, frame.Width * s, frame.Height * s);
        var circle = new EllipseGeometry(new Rect(p.X - LoupeRadius, p.Y - LoupeRadius, 2 * LoupeRadius, 2 * LoupeRadius));
        using (context.PushGeometryClip(circle))
        {
            context.FillRectangle(OverlayPalette.Viewport, circle.Rect);
            using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None }))
                context.DrawImage(_bitmap, new Rect(0, 0, frame.Width, frame.Height), dest);
        }
        context.DrawGeometry(null, OverlayPalette.ScaleBarUnderStroke, circle);
        context.DrawGeometry(null, new Pen(OverlayPalette.SelectionAccent, 2), circle);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        TrackPointer(null);
    }
}
