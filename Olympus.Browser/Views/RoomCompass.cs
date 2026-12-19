using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Olympus.Browser.ViewModels;
using Olympus.Sync.Contracts;

namespace Olympus.Browser.Views;

/// <summary>
/// The Room View's 2D plan (B3.35): the room in the middle, each wall that names a direction drawn on that side and numbered as in the list,
/// green when verified pass, red when failed, grey when not verified. It turns with the phone's heading so what is ahead is at the top.
/// </summary>
public sealed class RoomCompass : Control
{
    public static readonly StyledProperty<IReadOnlyList<RoomWallRow>?> WallsProperty =
        AvaloniaProperty.Register<RoomCompass, IReadOnlyList<RoomWallRow>?>(nameof(Walls));

    public static readonly StyledProperty<double?> HeadingProperty = AvaloniaProperty.Register<RoomCompass, double?>(nameof(Heading));

    static RoomCompass() => AffectsRender<RoomCompass>(WallsProperty, HeadingProperty);

    public IReadOnlyList<RoomWallRow>? Walls
    {
        get => GetValue(WallsProperty);
        set => SetValue(WallsProperty, value);
    }

    public double? Heading
    {
        get => GetValue(HeadingProperty);
        set => SetValue(HeadingProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var side = Math.Min(double.IsInfinity(availableSize.Width) ? 320 : availableSize.Width, 320);
        return new Size(side, side);
    }

    private IBrush Brush(string key) => this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush ? brush : Brushes.Gray;

    public override void Render(DrawingContext context)
    {
        var side = Math.Min(Bounds.Width, Bounds.Height);
        if (side < 40) return;
        var centre = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var radius = side / 2 - 18;
        var muted = Brush("MutedForegroundColor");
        context.DrawEllipse(null, new Pen(Brush("BorderColor"), 1), centre, radius, radius);

        // North, turned with the heading.
        DrawLabel(context, "N", At(centre, radius + 9, ClientRoom.ScreenAngle(0, Heading)), muted);

        var half = radius * 0.45;
        context.DrawRectangle(null, new Pen(Brush("BorderColor"), 1, new DashStyle([3, 3], 0)), new Rect(centre.X - half, centre.Y - half, 2 * half, 2 * half));
        DrawLabel(context, "●", centre, Brush("ForegroundColor"));   // you are here

        foreach (var wall in Walls ?? [])
        {
            if (wall.Bearing is not { } bearing) continue;
            var angle = ClientRoom.ScreenAngle(bearing, Heading);
            var tone = Brush(wall.IsFail ? "ErrorColor" : wall.IsPass ? "SuccessColor" : "MutedForegroundColor");
            // A wall is a side of the room square, perpendicular to its direction.
            var mid = At(centre, half / Math.Max(Math.Abs(Math.Cos(angle * Math.PI / 180)), Math.Abs(Math.Sin(angle * Math.PI / 180))) , angle);
            var along = new Vector(Math.Cos(angle * Math.PI / 180), Math.Sin(angle * Math.PI / 180)) * (half * 0.8);
            context.DrawLine(new Pen(tone, 5, lineCap: PenLineCap.Round), mid - along, mid + along);
            // The number and, when verified, the result as a word: pass and fail never rest on colour alone.
            var label = wall.Number.ToString(CultureInfo.InvariantCulture) + (wall.ResultWord.Length > 0 ? " " + wall.ResultWord : "");
            DrawLabel(context, label, At(centre, half + 26, angle), Brush("ForegroundColor"));
        }
    }

    /// <summary>The point at <paramref name="distance"/> from the centre in the screen direction <paramref name="angle"/> (0 up, clockwise).</summary>
    private static Point At(Point centre, double distance, double angle)
    {
        var r = angle * Math.PI / 180;
        return new Point(centre.X + distance * Math.Sin(r), centre.Y - distance * Math.Cos(r));
    }

    private void DrawLabel(DrawingContext context, string text, Point at, IBrush brush)
    {
        var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(FontFamily),
            this.TryFindResource("FontSizeCaption", out var size) && size is double d ? d : 16, brush);
        context.DrawText(formatted, new Point(at.X - formatted.Width / 2, at.Y - formatted.Height / 2));
    }

    private FontFamily FontFamily => this.TryFindResource("BodyFont", out var f) && f is FontFamily family ? family : FontFamily.Default;
}
