using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Olympus_2.Models;
using Olympus_2.Models.FloorMaps;

namespace Olympus_2.Controls;

/// <summary>What a click or drag on the floor map does (the tab's tool row).</summary>
public enum FloorMapTool
{
    /// <summary>Click a marker to select it, drag a marker to move it (editors), drag the drawing to pan.</summary>
    Select,

    /// <summary>Click to place the unit chosen in the unplaced tray.</summary>
    Place,

    Crop,
    BlankOut,
    SetScale,
    Measure,

    /// <summary>Drag a box: the selected unit's room outline.</summary>
    DrawOutline,

    /// <summary>Click inside a room: it is filled out to its walls (Find Room).</summary>
    FindRoom,

    Entrance,
    Lift,

    /// <summary>Click a spot: a room note there.</summary>
    Note,

    /// <summary>Drag a line: a wall added to the traced drawing; click a traced wall: it is removed.</summary>
    TraceEdit,

    /// <summary>Drag a box: an MR zone of the chosen level (B3.15); click a zone: it is taken off.</summary>
    MrZone
}

/// <summary>One unit marker as drawn (glossary: Unit marker).</summary>
public sealed record FloorMapMarkerVisual(int UnitId, MapPoint Point, PinTone Tone, string Inner, string Label, bool Dimmed, bool Selected,
    bool Portable, bool HasFollowUps, IReadOnlyList<MapPoint>? Outline, bool ShowPoint, bool ShowOutline, PinTone? Ring = null, bool Hatched = false);

/// <summary>Everything the canvas draws: the drawing as shown, its transform and the layers over it.</summary>
public sealed record FloorMapScene(
    Bitmap Picture,
    FloorMapTransform Transform,
    IReadOnlyList<FloorMapMarkerVisual> Markers,
    IReadOnlyList<MapPoint> Notes,
    IReadOnlyList<MapLine> Walls,
    IReadOnlyList<MapPoint> Route,
    IReadOnlyList<MapPoint> ToolPoints,
    MapPoint? Entrance,
    MapPoint? Lift,
    string? ToolText,
    double? MetresPerPixel,
    int PixelWidth,
    double DrawingOpacity = 1,
    IReadOnlyList<FloorMapOverlay>? Overlays = null);

/// <summary>The view model behind a <see cref="FloorMapCanvas"/>: what to draw and what the gestures do (D52: no reference back).</summary>
public interface IFloorMapCanvasHost
{
    FloorMapScene? Scene { get; }
    FloorMapTool Tool { get; }

    /// <summary>Markers can be dragged (an editor, Select tool).</summary>
    bool CanMoveMarkers { get; }

    event EventHandler? SceneChanged;

    void MarkerClicked(int unitId);

    /// <summary>A double-click on a marker: open the unit.</summary>
    void MarkerOpened(int unitId);
    void MarkerMoved(int unitId, MapPoint point);

    /// <summary>A click on the drawing (not on a marker) with the current tool.</summary>
    void DrawingClicked(MapPoint point, ViewPoint view);

    /// <summary>A drag on the drawing with a box or line tool.</summary>
    void DrawingDragged(ViewPoint from, ViewPoint to);

    void UnitDropped(int unitId, MapPoint point);

    string? TooltipFor(int unitId);
}

/// <summary>
/// A floor map (glossary: Floor map): the drawing as shown, unit markers in the Site Map colours, room outlines, notes,
/// the walking route and the tool overlays. Fits the drawing; the wheel or + / − zooms, 0 fits, dragging the drawing pans.
/// Gestures go to the <see cref="Host"/>. A unit dragged from the unplaced tray drops here (<see cref="UnitFormat"/>).
/// </summary>
public sealed class FloorMapCanvas : Control
{
    public static readonly DataFormat<string> UnitFormat = DataFormat.CreateInProcessFormat<string>("olympus.floor-map-unit");

    public static readonly StyledProperty<IFloorMapCanvasHost?> HostProperty =
        AvaloniaProperty.Register<FloorMapCanvas, IFloorMapCanvasHost?>(nameof(Host));

    private const double MarkerRadius = 13;

    private double _zoom = 1;
    private Vector _pan;
    private Size _fittedFor;
    private Point? _pressedAt;
    private Point _lastPoint;
    private bool _dragging;
    private FloorMapMarkerVisual? _pressedMarker;
    private MapPoint? _markerDrag;
    private Point? _dragEnd;
    private int? _hovered;

    static FloorMapCanvas() => AffectsRender<FloorMapCanvas>(HostProperty);

    public FloorMapCanvas()
    {
        ClipToBounds = true;
        Focusable = true;
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public IFloorMapCanvasHost? Host
    {
        get => GetValue(HostProperty);
        set => SetValue(HostProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != HostProperty) return;
        if (change.OldValue is IFloorMapCanvasHost old) old.SceneChanged -= OnSceneChanged;
        if (change.NewValue is IFloorMapCanvasHost host) host.SceneChanged += OnSceneChanged;
        Fit();
    }

    private Size _lastPictureSize;

    private void OnSceneChanged(object? sender, EventArgs e)
    {
        // A new drawing (another floor, a crop or a turn) fits again; markers and notes keep the zoom.
        var size = Host?.Scene is { } s ? new Size(s.Transform.ViewWidth, s.Transform.ViewHeight) : default;
        if (size != _lastPictureSize) Fit();
        _lastPictureSize = size;
        InvalidateVisual();
    }

    /// <summary>Shows the whole drawing.</summary>
    public void Fit()
    {
        _zoom = 1;
        _pan = default;
        _fittedFor = default;
        InvalidateVisual();
    }

    // ------------------------------------------------------------------ coordinates

    private (double Scale, Point Origin) Layout(FloorMapScene scene)
    {
        var w = Math.Max(1, Bounds.Width);
        var h = Math.Max(1, Bounds.Height);
        var fit = Math.Min((w - 24) / scene.Transform.ViewWidth, (h - 24) / scene.Transform.ViewHeight);
        var scale = Math.Max(0.01, fit * _zoom);
        var origin = new Point((w - scene.Transform.ViewWidth * scale) / 2 + _pan.X, (h - scene.Transform.ViewHeight * scale) / 2 + _pan.Y);
        return (scale, origin);
    }

    private Point Screen(FloorMapScene scene, MapPoint p)
    {
        var (scale, origin) = Layout(scene);
        var v = scene.Transform.ToView(p);
        return new Point(origin.X + v.X * scale, origin.Y + v.Y * scale);
    }

    private ViewPoint View(FloorMapScene scene, Point screen)
    {
        var (scale, origin) = Layout(scene);
        return new ViewPoint((screen.X - origin.X) / scale, (screen.Y - origin.Y) / scale);
    }

    private MapPoint Map(FloorMapScene scene, Point screen) => scene.Transform.ToOriginal(View(scene, screen));

    // ------------------------------------------------------------------ drawing

    private IBrush Brush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush ? brush : Brushes.Gray;

    private IBrush ToneBrush(PinTone tone) => Brush(tone switch
    {
        PinTone.Error => "ErrorColor",
        PinTone.Warning => "WarningColor",
        PinTone.Success => "SuccessColor",
        _ => "MutedForegroundColor"
    });

    private static IBrush Faint(IBrush brush, double opacity) =>
        brush is ISolidColorBrush s ? new SolidColorBrush(s.Color, opacity) : brush;

    private FormattedText Text(string text, IBrush brush, double size = 12, FontWeight weight = FontWeight.Normal) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(FontFamily.Default, FontStyle.Normal, weight), size, brush);

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var bounds = new Rect(Bounds.Size);
        context.DrawRectangle(Brush("SurfaceInsetColor"), null, bounds);
        if (Host?.Scene is not { } scene) return;
        if (_fittedFor != Bounds.Size)
        {
            _fittedFor = Bounds.Size;
        }

        var (scale, origin) = Layout(scene);
        var picture = new Rect(origin, new Size(scene.Transform.ViewWidth * scale, scene.Transform.ViewHeight * scale));
        using (context.PushOpacity(scene.DrawingOpacity))
            context.DrawImage(scene.Picture, picture);
        context.DrawRectangle(null, new Pen(Brush("BorderColor"), 1), picture);

        var ink = Brush("ForegroundColor");
        var wallPen = new Pen(ink, Math.Max(1.5, 2.5 * Math.Min(1, scale * 3)));
        foreach (var wall in scene.Walls)
            context.DrawLine(wallPen, Screen(scene, new MapPoint(wall.X1, wall.Y1)), Screen(scene, new MapPoint(wall.X2, wall.Y2)));

        foreach (var overlay in scene.Overlays ?? []) DrawOverlay(context, scene, overlay);

        foreach (var marker in scene.Markers.Where(m => m.ShowOutline && m.Outline is { Count: >= 3 }))
            DrawOutline(context, scene, marker);

        if (scene.Route.Count > 1)
        {
            var routePen = new Pen(Brush("InfoColor"), 3) { DashStyle = new DashStyle(new double[] { 2, 1.5 }, 0), LineCap = PenLineCap.Round };
            for (var i = 1; i < scene.Route.Count; i++) context.DrawLine(routePen, Screen(scene, scene.Route[i - 1]), Screen(scene, scene.Route[i]));
        }

        if (scene.Entrance is { } entrance) DrawTag(context, Screen(scene, entrance), "Entrance", Brush("InfoColor"));
        if (scene.Lift is { } lift) DrawTag(context, Screen(scene, lift), "Lift / stairs", Brush("InfoColor"));

        foreach (var note in scene.Notes)
        {
            var at = Screen(scene, note);
            var box = new Rect(at.X - 7, at.Y - 7, 14, 14);
            context.DrawRectangle(Brush("WarningColor"), new Pen(Brush("CardBackgroundColor"), 1.5), box, 3, 3);
            context.DrawLine(new Pen(Brush("CardBackgroundColor"), 1.2), new Point(box.X + 3, box.Y + 5), new Point(box.Right - 3, box.Y + 5));
            context.DrawLine(new Pen(Brush("CardBackgroundColor"), 1.2), new Point(box.X + 3, box.Y + 9), new Point(box.Right - 5, box.Y + 9));
        }

        foreach (var marker in scene.Markers.Where(m => m.ShowPoint && !m.Selected)) DrawMarker(context, scene, marker);
        foreach (var marker in scene.Markers.Where(m => m.ShowPoint && m.Selected)) DrawMarker(context, scene, marker);

        DrawToolOverlay(context, scene);
        DrawScaleBar(context, scene);
    }

    private void DrawOutline(DrawingContext context, FloorMapScene scene, FloorMapMarkerVisual marker)
    {
        var tone = ToneBrush(marker.Tone);
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(Screen(scene, marker.Outline![0]), true);
            foreach (var p in marker.Outline.Skip(1)) g.LineTo(Screen(scene, p));
            g.EndFigure(true);
        }

        using (context.PushOpacity(marker.Dimmed ? 0.25 : 1))
        {
            context.DrawGeometry(Faint(tone, marker.Selected ? 0.38 : 0.24), new Pen(tone, marker.Selected ? 3 : 2), geometry);
            if (marker.Hatched)
            {
                using (context.PushGeometryClip(geometry))
                {
                    var b = geometry.Bounds;
                    var hatch = new Pen(Faint(tone, 0.55), 1.5);
                    for (var x = b.X - b.Height; x < b.Right; x += 9) context.DrawLine(hatch, new Point(x, b.Bottom), new Point(x + b.Height, b.Y));
                }
            }

            if (!marker.ShowPoint)
            {
                var label = Text(marker.Label.Length > 0 ? marker.Label : marker.Inner, Brush("ForegroundColor"), 12, FontWeight.SemiBold);
                var c = Screen(scene, FloorMapGeometry.Centre(marker.Outline!));
                context.DrawText(label, new Point(c.X - label.Width / 2, c.Y - label.Height / 2));
            }
        }
    }

    private void DrawOverlay(DrawingContext context, FloorMapScene scene, FloorMapOverlay overlay)
    {
        if (overlay.Points.Count < 2) return;
        var tone = ToneBrush(overlay.Tone);
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(Screen(scene, overlay.Points[0]), overlay.Filled && overlay.Closed);
            foreach (var p in overlay.Points.Skip(1)) g.LineTo(Screen(scene, p));
            g.EndFigure(overlay.Closed);
        }

        var pen = new Pen(tone, overlay.Filled ? 1.5 : 2.5) { DashStyle = overlay.Dashed ? new DashStyle(new double[] { 4, 2.5 }, 0) : null };
        context.DrawGeometry(overlay.Filled ? Faint(tone, 0.18) : null, pen, geometry);
        if (overlay.Label is not { Length: > 0 } text) return;
        var top = overlay.Closed ? overlay.Points.OrderBy(p => Screen(scene, p).Y).First() : overlay.Points[0];
        var at = Screen(scene, top);
        var label = Text(text, Brush("ForegroundColor"), 11, FontWeight.SemiBold);
        var box = new Rect(at.X - label.Width / 2 - 5, at.Y - label.Height - 6, label.Width + 10, label.Height + 4);
        context.DrawRectangle(Brush("CardBackgroundColor"), new Pen(tone, 1), box, 4, 4);
        context.DrawText(label, new Point(box.X + 5, box.Y + 2));
    }

    private void DrawMarker(DrawingContext context, FloorMapScene scene, FloorMapMarkerVisual marker)
    {
        var point = _markerDrag is { } dragged && _pressedMarker?.UnitId == marker.UnitId ? dragged : marker.Point;
        var at = Screen(scene, point);
        var hovered = _hovered == marker.UnitId;
        var radius = MarkerRadius + (hovered ? 2 : 0);
        var card = Brush("CardBackgroundColor");
        using (context.PushOpacity(marker.Dimmed ? 0.3 : 1))
        {
            if (marker.Ring is { } ring)
                context.DrawEllipse(null, new Pen(ToneBrush(ring), 4), at, radius + 5, radius + 5);
            if (marker.Selected)
                context.DrawEllipse(null, new Pen(Brush("ForegroundColor"), 2.5), at, radius + 4, radius + 4);
            var border = marker.Portable
                ? new Pen(card, 2.5) { DashStyle = new DashStyle(new double[] { 1.6, 1.2 }, 0) }
                : new Pen(card, 2.5);
            context.DrawEllipse(marker.Portable ? Faint(ToneBrush(marker.Tone), 0.7) : ToneBrush(marker.Tone), border, at, radius, radius);
            var inner = Text(marker.Inner, card, 11, FontWeight.Bold);
            context.DrawText(inner, new Point(at.X - inner.Width / 2, at.Y - inner.Height / 2));
            if (marker.HasFollowUps)
                context.DrawEllipse(Brush("ErrorColor"), new Pen(card, 1.5), new Point(at.X + radius * 0.72, at.Y - radius * 0.72), 4.5, 4.5);
            if (marker.Label.Length > 0)
            {
                var label = Text(marker.Label, Brush("ForegroundColor"), 11.5);
                var box = new Rect(at.X - label.Width / 2 - 6, at.Y + radius + 4, label.Width + 12, label.Height + 4);
                context.DrawRectangle(card, new Pen(Brush("BorderColor"), 1), box, 4, 4);
                context.DrawText(label, new Point(box.X + 6, box.Y + 2));
            }
        }
    }

    private void DrawTag(DrawingContext context, Point at, string text, IBrush brush)
    {
        context.DrawEllipse(brush, new Pen(Brush("CardBackgroundColor"), 2), at, 6, 6);
        var label = Text(text, Brush("ForegroundColor"), 11, FontWeight.SemiBold);
        var box = new Rect(at.X + 9, at.Y - label.Height / 2 - 2, label.Width + 10, label.Height + 4);
        context.DrawRectangle(Brush("CardBackgroundColor"), new Pen(brush, 1), box, 4, 4);
        context.DrawText(label, new Point(box.X + 5, box.Y + 2));
    }

    private void DrawToolOverlay(DrawingContext context, FloorMapScene scene)
    {
        var accent = Brush("PrimaryColor");
        var pen = new Pen(accent, 2) { DashStyle = new DashStyle(new double[] { 3, 2 }, 0) };
        var points = scene.ToolPoints.Select(p => Screen(scene, p)).ToList();
        for (var i = 1; i < points.Count; i++) context.DrawLine(pen, points[i - 1], points[i]);
        foreach (var p in points) context.DrawEllipse(accent, new Pen(Brush("CardBackgroundColor"), 1.5), p, 5, 5);

        if (_pressedAt is { } start && _dragEnd is { } end && _pressedMarker is null && Host?.Tool is FloorMapTool.Crop or FloorMapTool.BlankOut or FloorMapTool.DrawOutline or FloorMapTool.MrZone)
            context.DrawRectangle(Faint(accent, 0.12), pen, new Rect(start, end));
        if (_pressedAt is { } s2 && _dragEnd is { } e2 && Host?.Tool == FloorMapTool.TraceEdit)
            context.DrawLine(new Pen(accent, 3), s2, e2);

        if (scene.ToolText is { Length: > 0 } text)
        {
            var label = Text(text, Brush("ForegroundColor"), 12.5, FontWeight.SemiBold);
            var box = new Rect((Bounds.Width - label.Width) / 2 - 10, 10, label.Width + 20, label.Height + 10);
            context.DrawRectangle(Brush("CardBackgroundColor"), new Pen(accent, 1), box, 6, 6);
            context.DrawText(label, new Point(box.X + 10, box.Y + 5));
        }
    }

    private void DrawScaleBar(DrawingContext context, FloorMapScene scene)
    {
        if (scene.MetresPerPixel is not > 0 || scene.PixelWidth <= 0) return;
        // Screen pixels per metre: the screen distance between two points a metre apart on the original drawing.
        var p0 = new MapPoint(0.5, 0.5);
        var p1 = new MapPoint(0.5 + 1 / (scene.MetresPerPixel.Value * scene.PixelWidth), 0.5);
        var a = Screen(scene, p0);
        var b = Screen(scene, p1);
        var perMetre = Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2));
        if (perMetre <= 0 || !double.IsFinite(perMetre)) return;
        var metres = new[] { 1.0, 2, 5, 10, 20, 50, 100, 200 }.FirstOrDefault(m => m * perMetre >= 80, 500);
        var length = metres * perMetre;
        var y = Bounds.Height - 18;
        var pen = new Pen(Brush("ForegroundColor"), 2);
        var bg = new Rect(10, y - 20, length + 20, 30);
        context.DrawRectangle(Brush("CardBackgroundColor"), new Pen(Brush("BorderColor"), 1), bg, 4, 4);
        context.DrawLine(pen, new Point(20, y), new Point(20 + length, y));
        context.DrawLine(pen, new Point(20, y - 5), new Point(20, y + 3));
        context.DrawLine(pen, new Point(20 + length, y - 5), new Point(20 + length, y + 3));
        var label = Text(metres.ToString("0", CultureInfo.CurrentCulture) + " m", Brush("ForegroundColor"), 11);
        context.DrawText(label, new Point(20 + length / 2 - label.Width / 2, y - 18));
    }

    // ------------------------------------------------------------------ gestures

    private FloorMapMarkerVisual? MarkerAt(FloorMapScene scene, Point point)
    {
        for (var i = scene.Markers.Count - 1; i >= 0; i--)
        {
            var m = scene.Markers[i];
            if (!m.ShowPoint) continue;
            var at = Screen(scene, m.Point);
            if (Math.Pow(point.X - at.X, 2) + Math.Pow(point.Y - at.Y, 2) <= Math.Pow(MarkerRadius + 3, 2)) return m;
        }

        // Outlines only: a click inside a room picks it.
        var map = Map(scene, point);
        return scene.Markers.LastOrDefault(m => m.ShowOutline && m.Outline is { Count: >= 3 } o && FloorMapGeometry.Contains(o, map));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Host?.Scene is not { } scene || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _pressedAt = _lastPoint = e.GetPosition(this);
        _dragging = false;
        _dragEnd = null;
        _pressedMarker = Host.Tool is FloorMapTool.Select or FloorMapTool.DrawOutline or FloorMapTool.Place ? MarkerAt(scene, _pressedAt.Value) : null;
        if (Host.Tool != FloorMapTool.Select && _pressedMarker is { ShowPoint: false }) _pressedMarker = null;
        if (e.ClickCount == 2 && _pressedMarker is { } open)
        {
            _pressedAt = null;
            _pressedMarker = null;
            Host.MarkerOpened(open.UnitId);
            e.Handled = true;
            return;
        }

        e.Pointer.Capture(this);
        Focus();
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var point = e.GetPosition(this);
        if (Host?.Scene is not { } scene) return;
        if (_pressedAt is { } start)
        {
            if (!_dragging && !DragThreshold.Exceeded(start, point)) return;
            _dragging = true;
            if (_pressedMarker is { } marker)
            {
                if (Host.CanMoveMarkers && Host.Tool == FloorMapTool.Select && marker.ShowPoint) _markerDrag = Map(scene, point);
            }
            else if (Host.Tool is FloorMapTool.Crop or FloorMapTool.BlankOut or FloorMapTool.DrawOutline or FloorMapTool.TraceEdit or FloorMapTool.MrZone)
            {
                _dragEnd = point;
            }
            else
            {
                _pan += point - _lastPoint;
            }

            _lastPoint = point;
            InvalidateVisual();
            return;
        }

        var hovered = MarkerAt(scene, point)?.UnitId;
        if (hovered == _hovered) return;
        _hovered = hovered;
        ToolTip.SetTip(this, hovered is { } id ? Host.TooltipFor(id) : null);
        ToolTip.SetIsOpen(this, hovered is not null);
        Cursor = hovered is not null ? new Cursor(StandardCursorType.Hand)
            : Host.Tool == FloorMapTool.Select ? Cursor.Default : new Cursor(StandardCursorType.Cross);
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_pressedAt is not { } start || Host?.Scene is not { } scene)
        {
            _pressedAt = null;
            return;
        }

        var end = e.GetPosition(this);
        var marker = _pressedMarker;
        var moved = _markerDrag;
        var dragged = _dragging;
        _pressedAt = null;
        _dragEnd = null;
        _dragging = false;
        _pressedMarker = null;
        _markerDrag = null;
        e.Pointer.Capture(null);
        var host = Host;

        if (marker is not null && moved is { } to) host.MarkerMoved(marker.UnitId, MapPoint.Clamp(to.X, to.Y));
        else if (marker is not null && !dragged && host.Tool is FloorMapTool.Select or FloorMapTool.Place) host.MarkerClicked(marker.UnitId);
        else if (dragged && host.Tool is FloorMapTool.Crop or FloorMapTool.BlankOut or FloorMapTool.DrawOutline or FloorMapTool.TraceEdit or FloorMapTool.MrZone)
            host.DrawingDragged(View(scene, start), View(scene, end));
        else if (!dragged && marker is null) host.DrawingClicked(Map(scene, end), View(scene, end));
        else if (!dragged && marker is not null) host.DrawingClicked(Map(scene, end), View(scene, end));
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hovered is null) return;
        _hovered = null;
        ToolTip.SetIsOpen(this, false);
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (e.Delta.Y == 0) return;
        ZoomAt(e.Delta.Y > 0 ? 1.2 : 1 / 1.2, e.GetPosition(this));
        e.Handled = true;
    }

    /// <summary>Zooms by a factor, keeping the drawing under <paramref name="at"/> in place.</summary>
    public void ZoomAt(double factor, Point? at = null)
    {
        var centre = at ?? new Point(Bounds.Width / 2, Bounds.Height / 2);
        var zoom = Math.Clamp(_zoom * factor, 0.5, 12);
        var applied = zoom / _zoom;
        var mid = new Point(Bounds.Width / 2, Bounds.Height / 2);
        // The picture's centre is at mid + pan; scaling about `centre` moves it.
        var c = mid + _pan;
        var moved = centre + (c - centre) * applied;
        _pan = moved - mid;
        _zoom = zoom;
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        const double step = 64;
        switch (e.Key)
        {
            case Key.Left: _pan += new Vector(step, 0); break;
            case Key.Right: _pan += new Vector(-step, 0); break;
            case Key.Up: _pan += new Vector(0, step); break;
            case Key.Down: _pan += new Vector(0, -step); break;
            case Key.OemPlus or Key.Add: ZoomAt(1.2); break;
            case Key.OemMinus or Key.Subtract: ZoomAt(1 / 1.2); break;
            case Key.D0 or Key.NumPad0: Fit(); break;
            default: return;
        }

        InvalidateVisual();
        e.Handled = true;
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.TryGetValue(UnitFormat) is not null && Host?.Scene is not null ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        if (Host?.Scene is not { } scene || e.DataTransfer.TryGetValue(UnitFormat) is not { } raw
            || !int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var unitId)) return;
        var p = Map(scene, e.GetPosition(this));
        Host.UnitDropped(unitId, MapPoint.Clamp(p.X, p.Y));
        e.Handled = true;
    }
}

