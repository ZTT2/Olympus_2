using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Olympus_2.Services;
using Olympus_2.ViewModels.Compliance;

namespace Olympus_2.Controls;

/// <summary>
/// Shows the apron image of the defect measurement (B5.30) scaled to fit, with its marks (scale marker, apron area, thyroid and critical
/// regions, kept defects) drawn over it, and passes a click or a drag to <see cref="ApronDefectPanelViewModel.Pick"/> in image pixels.
/// </summary>
public sealed class ApronImagePicker : Control
{
    private WriteableBitmap? _bitmap;
    private ApronImage? _bitmapOf;
    private Point? _down;
    private ApronDefectPanelViewModel? _vm;

    public ApronImagePicker()
    {
        Height = 360;
        Cursor = new Cursor(StandardCursorType.Cross);
        ClipToBounds = true;
        Focusable = true;
        Avalonia.Automation.AutomationProperties.SetName(this, "Apron image: click the scale marker ends or drag the regions");
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null) _vm.PropertyChanged -= OnPanelChanged;
        _vm = DataContext as ApronDefectPanelViewModel;
        if (_vm is not null) _vm.PropertyChanged += OnPanelChanged;
        InvalidateVisual();
    }

    private void OnPanelChanged(object? sender, PropertyChangedEventArgs e) => InvalidateVisual();

    /// <summary>The image's rectangle inside the control (uniform fit, centred).</summary>
    private Rect Fit(ApronImage image)
    {
        var scale = Math.Min(Bounds.Width / image.Width, Bounds.Height / image.Height);
        var w = image.Width * scale;
        var h = image.Height * scale;
        return new Rect((Bounds.Width - w) / 2, (Bounds.Height - h) / 2, w, h);
    }

    private (double X, double Y) ToImage(Point p, ApronImage image)
    {
        var fit = Fit(image);
        return ((p.X - fit.X) / fit.Width * image.Width, (p.Y - fit.Y) / fit.Height * image.Height);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_vm?.Image is null) return;
        _down = e.GetPosition(this);
        e.Pointer.Capture(this);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        e.Pointer.Capture(null);
        if (_vm?.Image is not { } image || _down is not { } down) return;
        _down = null;
        var a = ToImage(down, image);
        var b = ToImage(e.GetPosition(this), image);
        _vm.Pick(a.X, a.Y, b.X, b.Y);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (_vm?.Image is not { } image) return;
        if (_bitmap is null || !ReferenceEquals(_bitmapOf, image))
        {
            _bitmap?.Dispose();
            _bitmap = new WriteableBitmap(new PixelSize(image.Width, image.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
            using (var buffer = _bitmap.Lock())
                System.Runtime.InteropServices.Marshal.Copy(ApronImageFile.PreviewBgra(image), 0, buffer.Address, image.Width * image.Height * 4);
            _bitmapOf = image;
        }

        var fit = Fit(image);
        context.DrawImage(_bitmap, new Rect(0, 0, image.Width, image.Height), fit);
        double sx = fit.Width / image.Width, sy = fit.Height / image.Height;
        Point P(double x, double y) => new(fit.X + x * sx, fit.Y + y * sy);
        Rect R(Olympus.PhantomQa.Xray.ApronRect r) => new(P(r.X0, r.Y0), P(r.X1, r.Y1));
        var blue = new Pen(Brushes.DeepSkyBlue, 2);
        var orange = new Pen(Brushes.Orange, 2);
        var red = new Pen(Brushes.Red, 2);
        var green = new Pen(Brushes.LimeGreen, 2);
        if (_vm.Apron is { } apron) context.DrawRectangle(null, blue, R(apron));
        if (_vm.Thyroid is { } thyroid) context.DrawRectangle(null, orange, R(thyroid));
        if (_vm.Critical is { } critical) context.DrawRectangle(null, orange, R(critical));
        if (_vm.MarkerLine is { } m) context.DrawLine(green, P(m.X1, m.Y1), P(m.X2, m.Y2));
        else if (_vm.MarkerFirst is { } first) context.DrawEllipse(Brushes.LimeGreen, null, P(first.X, first.Y), 3, 3);
        foreach (var d in _vm.KeptDefects)
        {
            var half = Math.Max(4, Math.Sqrt(d.PixelCount) / 2 + 3);
            context.DrawRectangle(null, red, new Rect(P(d.CentroidX - half, d.CentroidY - half), P(d.CentroidX + half, d.CentroidY + half)));
        }
    }
}
