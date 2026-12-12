using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Olympus_2.Models.Training;

namespace Olympus_2.Controls;

/// <summary>A circle drawn over a training image (an ROI, an allowed area): image pixels, a tone (<see cref="MiniBar.BrushKey"/>) and dashed or not.</summary>
public sealed record ImageMark(double X, double Y, double Radius, string Tone, bool Dashed = false);

/// <summary>
/// Shows a Sim Physics training image (<see cref="TrainingImage"/>) in its window, scaled to fit and kept square, with circles over it
/// (<see cref="Marks"/>). A click runs <see cref="PickCommand"/> with the point in image pixels (the ROI drill and the QC bench place ROIs
/// with it). Colours come from the theme each time it draws.
/// </summary>
public sealed class TrainingImageView : Control
{
    public static readonly StyledProperty<TrainingImage?> ImageProperty =
        AvaloniaProperty.Register<TrainingImageView, TrainingImage?>(nameof(Image));

    public static readonly StyledProperty<IReadOnlyList<ImageMark>?> MarksProperty =
        AvaloniaProperty.Register<TrainingImageView, IReadOnlyList<ImageMark>?>(nameof(Marks));

    public static readonly StyledProperty<ICommand?> PickCommandProperty =
        AvaloniaProperty.Register<TrainingImageView, ICommand?>(nameof(PickCommand));

    private WriteableBitmap? _bitmap;
    private TrainingImage? _drawn;

    static TrainingImageView()
    {
        AffectsRender<TrainingImageView>(ImageProperty, MarksProperty);
        FocusableProperty.OverrideDefaultValue<TrainingImageView>(false);
    }

    public TrainingImageView()
    {
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
        Cursor = new Cursor(StandardCursorType.Cross);
    }

    public TrainingImage? Image
    {
        get => GetValue(ImageProperty);
        set => SetValue(ImageProperty, value);
    }

    public IReadOnlyList<ImageMark>? Marks
    {
        get => GetValue(MarksProperty);
        set => SetValue(MarksProperty, value);
    }

    public ICommand? PickCommand
    {
        get => GetValue(PickCommandProperty);
        set => SetValue(PickCommandProperty, value);
    }

    /// <summary>The square the image is drawn in, centred in the control.</summary>
    private Rect ImageRect
    {
        get
        {
            var side = Math.Min(Bounds.Width, Bounds.Height);
            return new Rect((Bounds.Width - side) / 2, (Bounds.Height - side) / 2, side, side);
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var side = Math.Min(double.IsInfinity(availableSize.Width) ? 320 : availableSize.Width,
            double.IsInfinity(availableSize.Height) ? 320 : availableSize.Height);
        return new Size(side, side);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Image is not { } image || PickCommand is not { } command) return;
        var rect = ImageRect;
        var p = e.GetPosition(this);
        if (!rect.Contains(p) || rect.Width <= 0) return;
        var point = new Point((p.X - rect.X) / rect.Width * image.Size, (p.Y - rect.Y) / rect.Height * image.Size);
        if (command.CanExecute(point)) command.Execute(point);
        e.Handled = true;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (Image is not { } image || Bounds.Width < 4 || Bounds.Height < 4) return;
        var bitmap = BitmapOf(image);
        var rect = ImageRect;
        context.DrawImage(bitmap, new Rect(0, 0, image.Size, image.Size), rect);
        if (Marks is not { Count: > 0 } marks) return;
        var scale = rect.Width / image.Size;
        foreach (var mark in marks)
        {
            if (!this.TryFindResource(MiniBar.BrushKey(mark.Tone), ActualThemeVariant, out var value)) continue;
            IBrush? brush = value switch { IBrush b => b, Color c => new SolidColorBrush(c), _ => null };
            if (brush is null) continue;
            var pen = new Pen(brush, 2, mark.Dashed ? new DashStyle([3, 3], 0) : null);
            context.DrawEllipse(null, pen, new Point(rect.X + mark.X * scale, rect.Y + mark.Y * scale), mark.Radius * scale, mark.Radius * scale);
        }
    }

    private WriteableBitmap BitmapOf(TrainingImage image)
    {
        if (_bitmap is not null && ReferenceEquals(_drawn, image)) return _bitmap;
        _bitmap?.Dispose();
        var n = image.Size;
        var bitmap = new WriteableBitmap(new PixelSize(n, n), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        var bytes = new byte[n * n * 4];
        for (var i = 0; i < n * n; i++)
        {
            var g = TrainingImages.Grey(image, image.Pixels[i]);
            bytes[i * 4] = g;
            bytes[i * 4 + 1] = g;
            bytes[i * 4 + 2] = g;
            bytes[i * 4 + 3] = 255;
        }

        using (var buffer = bitmap.Lock())
        {
            for (var y = 0; y < n; y++)
                Marshal.Copy(bytes, y * n * 4, buffer.Address + y * buffer.RowBytes, n * 4);
        }

        _bitmap = bitmap;
        _drawn = image;
        return bitmap;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _bitmap?.Dispose();
        _bitmap = null;
        _drawn = null;
    }
}
