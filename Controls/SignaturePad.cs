using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Olympus_2.Models;

namespace Olympus_2.Controls;

/// <summary>
/// The signature draw pad (SET.04): draw with the mouse, a pen or a finger; each press-drag-release is one stroke of the bound
/// <see cref="SignatureInk"/>. It listens to the ink only while it is on screen, so a closed page holds nothing.
/// </summary>
public sealed class SignaturePad : Control
{
    public static readonly StyledProperty<SignatureInk?> InkProperty =
        AvaloniaProperty.Register<SignaturePad, SignatureInk?>(nameof(Ink));

    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<SignaturePad, IBrush?>(nameof(Stroke), Brushes.Black);

    public static readonly StyledProperty<double> StrokeThicknessProperty =
        AvaloniaProperty.Register<SignaturePad, double>(nameof(StrokeThickness), 3);

    private SignatureInk? _listening;
    private bool _drawing;

    static SignaturePad()
    {
        AffectsRender<SignaturePad>(StrokeProperty, StrokeThicknessProperty);
        FocusableProperty.OverrideDefaultValue<SignaturePad>(true);
    }

    public SignatureInk? Ink
    {
        get => GetValue(InkProperty);
        set => SetValue(InkProperty, value);
    }

    public IBrush? Stroke
    {
        get => GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public double StrokeThickness
    {
        get => GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == InkProperty) Listen();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Listen();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_listening is not null) _listening.Changed -= OnInkChanged;
        _listening = null;
    }

    private void Listen()
    {
        if (_listening is not null) _listening.Changed -= OnInkChanged;
        _listening = VisualRoot is null ? null : Ink;
        if (_listening is not null) _listening.Changed += OnInkChanged;
        InvalidateVisual();
    }

    private void OnInkChanged(object? sender, EventArgs e) => InvalidateVisual();

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Ink is not { } ink || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var p = e.GetPosition(this);
        ink.Begin(p.X, p.Y);
        _drawing = true;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_drawing || Ink is not { } ink) return;
        var p = e.GetPosition(this);
        ink.Extend(Math.Clamp(p.X, 0, Bounds.Width), Math.Clamp(p.Y, 0, Bounds.Height));
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_drawing) return;
        _drawing = false;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _drawing = false;
    }

    public override void Render(DrawingContext context)
    {
        // A transparent fill so the whole pad takes the pointer.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        if (Ink is not { } ink || Stroke is not { } brush) return;
        var pen = new Pen(brush, StrokeThickness, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        foreach (var stroke in ink.Strokes)
        {
            if (stroke.Count < 2) continue;
            var geometry = new StreamGeometry();
            using (var g = geometry.Open())
            {
                g.BeginFigure(new Point(stroke[0].X, stroke[0].Y), false);
                for (var i = 1; i < stroke.Count; i++) g.LineTo(new Point(stroke[i].X, stroke[i].Y));
                g.EndFigure(false);
            }
            context.DrawGeometry(null, pen, geometry);
        }
    }
}
