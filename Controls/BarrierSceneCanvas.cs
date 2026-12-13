using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Olympus_2.Models.Shielding;

namespace Olympus_2.Controls;

/// <summary>
/// Draws a <see cref="BarrierScene"/> (the shielding designer's 3D Preview, SHD.19) with a simple software projection: faces turned
/// to the camera, far to near (painter's order), shaded by their direction. Drag to orbit, mouse wheel to zoom, double-click to
/// fit again; the arrow keys orbit and + / − zoom when it has focus. Read-only: nothing here changes the plan.
/// </summary>
public sealed class BarrierSceneCanvas : Control
{
    public static readonly StyledProperty<BarrierScene?> SceneProperty =
        AvaloniaProperty.Register<BarrierSceneCanvas, BarrierScene?>(nameof(Scene));

    public static readonly StyledProperty<BarrierColouring> ColouringProperty =
        AvaloniaProperty.Register<BarrierSceneCanvas, BarrierColouring>(nameof(Colouring));

    /// <summary>The scene to draw; a new scene fits the camera to it.</summary>
    public BarrierScene? Scene
    {
        get => GetValue(SceneProperty);
        set => SetValue(SceneProperty, value);
    }

    public BarrierColouring Colouring
    {
        get => GetValue(ColouringProperty);
        set => SetValue(ColouringProperty, value);
    }

    /// <summary>The current view (tests and the Reset View button read and set it).</summary>
    public OrbitCamera Camera { get; private set; }

    private Point? _dragFrom;
    private Point? _hover;

    static BarrierSceneCanvas()
    {
        AffectsRender<BarrierSceneCanvas>(SceneProperty, ColouringProperty);
        FocusableProperty.OverrideDefaultValue<BarrierSceneCanvas>(true);
        ClipToBoundsProperty.OverrideDefaultValue<BarrierSceneCanvas>(true);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SceneProperty) ResetView();
    }

    /// <summary>Fits the camera to the whole scene again.</summary>
    public void ResetView()
    {
        if (Scene is { } scene) Camera = OrbitCamera.Fit(scene);
        InvalidateVisual();
    }

    private (double Min, double Max) ZoomLimits => Scene is { } s ? (1, s.Radius * 8) : (1, 100);

    // ------------------------------------------------------------------ input

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        if (e.ClickCount == 2)
        {
            ResetView();
            e.Handled = true;
            return;
        }

        _dragFrom = e.GetPosition(this);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var at = e.GetPosition(this);
        if (_dragFrom is { } from)
        {
            Camera = Camera.Orbit(-(at.X - from.X) * 0.4, (at.Y - from.Y) * 0.3);
            _dragFrom = at;
        }

        _hover = at;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragFrom = null;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragFrom = null;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hover = null;
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var (min, max) = ZoomLimits;
        Camera = Camera.Zoom(Math.Pow(0.88, e.Delta.Y), min, max);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var (min, max) = ZoomLimits;
        OrbitCamera? next = e.Key switch
        {
            Key.Left => Camera.Orbit(10, 0),
            Key.Right => Camera.Orbit(-10, 0),
            Key.Up => Camera.Orbit(0, 5),
            Key.Down => Camera.Orbit(0, -5),
            Key.Add or Key.OemPlus => Camera.Zoom(0.85, min, max),
            Key.Subtract or Key.OemMinus => Camera.Zoom(1 / 0.85, min, max),
            Key.Home => Scene is { } s ? OrbitCamera.Fit(s) : null,
            _ => null
        };
        if (next is not { } camera) return;
        Camera = camera;
        InvalidateVisual();
        e.Handled = true;
    }

    // ------------------------------------------------------------------ drawing

    private IBrush Token(string key, IBrush fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush ? brush : fallback;

    private static Color ColorOf(IBrush brush) => brush is ISolidColorBrush s ? s.Color : Colors.Gray;

    private static Color Lerp(Color a, Color b, double t) => Color.FromArgb(
        (byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    private static Color Shade(Color c, double k, double alpha = 1) =>
        Color.FromArgb((byte)(c.A * alpha), (byte)Math.Clamp(c.R * k, 0, 255), (byte)Math.Clamp(c.G * k, 0, 255), (byte)Math.Clamp(c.B * k, 0, 255));

    /// <summary>The base colour of a box for the chosen colouring, and its opacity.</summary>
    private (Color Colour, double Alpha) ColourOf(BarrierBox3D box, double maxLead)
    {
        var plain = ColorOf(Token("MutedColor", Brushes.Gray));
        if (!box.IsShielded) return (plain, 0.35);
        if (Colouring == BarrierColouring.RequiredLead)
            return BarrierScene3D.LeadShare(box, maxLead) is { } share
                ? (Lerp(plain, ColorOf(Token("ChartSeries1", Brushes.SteelBlue)), 0.1 + 0.9 * share * share), 0.95)
                : (ColorOf(FloorplanMarkerRenderer.PendingBrush), 0.9);
        var state = box.Result?.Tone switch
        {
            BarrierResultTone.Pass => FloorplanMarkerState.Pass,
            BarrierResultTone.NeedsMore => FloorplanMarkerState.Fail,
            _ => FloorplanMarkerState.Pending
        };
        return (ColorOf(FloorplanMarkerRenderer.BrushFor(state)), 0.95);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var size = Bounds.Size;
        context.FillRectangle(Token("SurfaceInsetColor", Brushes.Black), new Rect(size));
        if (Scene is not { IsEmpty: false } scene || size.Width < 2 || size.Height < 2) return;

        var w = size.Width;
        var h = size.Height;
        Point? Screen(Point3 p) => Camera.Project(p, w, h) is { } s ? new Point(s.X, s.Y) : null;

        DrawFloor(context, scene, Screen);

        var light = new Point3(-0.4, -0.6, 0.7).Normalized();
        var edgePen = new Pen(Token("SurfaceInsetColor", Brushes.Black), 1);
        var maxLead = scene.MaxRequiredLeadMm;
        var items = new List<(double Depth, Action<DrawingContext> Draw, StreamGeometry? Shape, BarrierBox3D? Box)>();

        foreach (var box in scene.Boxes)
        {
            var (colour, alpha) = ColourOf(box, maxLead);
            var centre = box.Centre;
            foreach (var indices in BarrierBox3D.Faces)
            {
                var face = indices.Select(i => box.Corners[i]).ToArray();
                if (!Camera.Faces(face, centre)) continue;
                var projected = face.Select(p => Camera.Project(p, w, h)).ToArray();
                if (projected.Any(p => p is null)) continue;
                var normal = (face[1] - face[0]).Cross(face[2] - face[0]).Normalized();
                var faceCentre = face.Aggregate(new Point3(), (s, p) => s + p) * 0.25;
                if (normal.Dot(faceCentre - centre) < 0) normal = normal * -1;
                var brush = new SolidColorBrush(Shade(colour, 0.55 + 0.45 * Math.Abs(normal.Dot(light)), alpha));
                var geometry = Polygon(projected.Select(p => new Point(p!.Value.X, p.Value.Y)));
                var depth = projected.Average(p => p!.Value.Depth);
                items.Add((depth, ctx => ctx.DrawGeometry(brush, edgePen, geometry), geometry, box));
            }
        }

        var sourceBrush = Token("ForegroundColor", Brushes.White);
        var typeface = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);
        foreach (var source in scene.Sources)
        {
            if (Camera.Project(source.Position, w, h) is not { } s) continue;
            var floor = Screen(source.Position with { Z = 0 });
            var at = new Point(s.X, s.Y);
            items.Add((s.Depth, ctx =>
            {
                if (floor is { } f) ctx.DrawLine(new Pen(sourceBrush, 1, new DashStyle([3, 3], 0)), f, at);
                ctx.DrawEllipse(sourceBrush, edgePen, at, 5, 5);
                var text = new FormattedText(source.Label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 11, sourceBrush);
                ctx.DrawText(text, new Point(at.X + 8, at.Y - text.Height / 2));
            }, null, null));
        }

        foreach (var item in items.OrderByDescending(i => i.Depth)) item.Draw(context);

        // The barrier under the pointer: the nearest face that contains it.
        if (_dragFrom is null && _hover is { } hover &&
            items.Where(i => i.Shape is not null && i.Shape.FillContains(hover)).OrderBy(i => i.Depth).FirstOrDefault().Box is { } hit)
            DrawHoverLabel(context, hit, typeface);
    }

    private void DrawFloor(DrawingContext context, BarrierScene scene, Func<Point3, Point?> screen)
    {
        var corners = scene.Floor.Select(screen).ToArray();
        if (corners.Length == 4 && corners.All(c => c is not null))
            context.DrawGeometry(new SolidColorBrush(ColorOf(Token("MutedColor", Brushes.Gray)), 0.12), null,
                Polygon(corners.Select(c => c!.Value)));

        // A 1 m grid on the floor, for scale.
        var grid = new Pen(Token("BorderColor60", Brushes.DimGray), 1);
        var min = scene.Floor[0];
        var max = scene.Floor[2];
        for (var x = Math.Ceiling(min.X); x <= max.X; x++)
            if (screen(new Point3(x, min.Y, 0)) is { } a && screen(new Point3(x, max.Y, 0)) is { } b) context.DrawLine(grid, a, b);
        for (var y = Math.Ceiling(Math.Min(min.Y, max.Y)); y <= Math.Max(min.Y, max.Y); y++)
            if (screen(new Point3(min.X, y, 0)) is { } a && screen(new Point3(max.X, y, 0)) is { } b) context.DrawLine(grid, a, b);
    }

    private void DrawHoverLabel(DrawingContext context, BarrierBox3D box, Typeface typeface)
    {
        var result = box.Result switch
        {
            null => "not calculated",
            { Tone: BarrierResultTone.Pass } r => "pass" + Lead(r),
            { Tone: BarrierResultTone.NeedsMore } r => "needs more shielding" + Lead(r),
            var r => "not calculated" + Lead(r)
        };
        var text = new FormattedText($"{box.Name} ({box.Kind.ToLowerInvariant()}): {result}", CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight, typeface, 12, Token("ForegroundColor", Brushes.White));
        var at = new Point(10, Bounds.Height - text.Height - 10);
        context.DrawRectangle(Token("CardBackgroundColor", Brushes.Black), new Pen(Token("BorderColor", Brushes.Gray), 1),
            new Rect(at.X - 6, at.Y - 4, text.Width + 12, text.Height + 8), 4, 4);
        context.DrawText(text, at);
        return;

        static string Lead(BarrierPreviewResult r) =>
            r.RequiredLeadMm is { } mm ? $", requires {mm.ToString("0.##", CultureInfo.CurrentCulture)} mm Pb" : "";
    }

    private static StreamGeometry Polygon(IEnumerable<Point> points)
    {
        var geometry = new StreamGeometry();
        using var g = geometry.Open();
        var first = true;
        foreach (var p in points)
        {
            if (first) g.BeginFigure(p, true);
            else g.LineTo(p);
            first = false;
        }

        if (!first) g.EndFigure(true);
        return geometry;
    }
}
