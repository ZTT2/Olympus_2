using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.Controls;

public enum FloorplanTool
{
    Select,
    Wall,
    /// <summary>Draws a barrier of kind Door (calculated like a wall, drawn thinner).</summary>
    Door,
    /// <summary>Draws a barrier of kind Window (calculated like a wall, drawn thin and hollow).</summary>
    Window,
    Zone,
    /// <summary>Click inside a space closed in by barriers to make an area that follows them.</summary>
    ZoneFill,
    Source,
    Pan,
    /// <summary>Click to place <see cref="FloorplanCanvas.InsertKind"/> (a symbol, text box or image).</summary>
    Insert,
    /// <summary>
    /// Click two points a known distance apart; the canvas reports the drawn distance in
    /// <see cref="FloorplanCanvas.MeasuredLength"/> so the editor can rescale the drawing.
    /// </summary>
    SetScale
}

/// <summary>
/// A small 2D CAD surface for shielding floorplans.
///
/// Tools: Select (move / resize / pick), Wall (drag to draw), Zone (drag a rectangle),
/// Source (click to place), Pan. Mouse wheel zooms around the cursor; middle or right drag
/// pans with any tool. Hold Shift while drawing or resizing a wall to lock it horizontal or
/// vertical. Points snap to the grid and to existing wall ends / zone corners.
/// Delete removes the selected item, Escape returns to the Select tool.
/// Insert places symbols, text boxes and images; selected items show a rotate handle (top, 15° steps,
/// Shift for free rotation) and a resize handle (corner; Shift keeps the proportions, images keep
/// them by default). R / Shift+R rotate by 90°, Ctrl+D duplicates.
/// </summary>
public partial class FloorplanCanvas : Control
{
    public static readonly StyledProperty<FloorplanModel?> ModelProperty =
        AvaloniaProperty.Register<FloorplanCanvas, FloorplanModel?>(nameof(Model));

    public static readonly StyledProperty<FloorplanTool> ToolProperty =
        AvaloniaProperty.Register<FloorplanCanvas, FloorplanTool>(nameof(Tool), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<object?> SelectedItemProperty =
        AvaloniaProperty.Register<FloorplanCanvas, object?>(nameof(SelectedItem), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<bool> IsReadOnlyProperty =
        AvaloniaProperty.Register<FloorplanCanvas, bool>(nameof(IsReadOnly));

    public static readonly StyledProperty<bool> SnapToGridProperty =
        AvaloniaProperty.Register<FloorplanCanvas, bool>(nameof(SnapToGrid), true);

    public static readonly StyledProperty<bool> ShowDistancesProperty =
        AvaloniaProperty.Register<FloorplanCanvas, bool>(nameof(ShowDistances), true);

    public static readonly StyledProperty<bool> ShowGridProperty =
        AvaloniaProperty.Register<FloorplanCanvas, bool>(nameof(ShowGrid), true);

    /// <summary>What the Insert tool places (a <see cref="FloorplanSymbols"/> kind).</summary>
    public static readonly StyledProperty<string?> InsertKindProperty =
        AvaloniaProperty.Register<FloorplanCanvas, string?>(nameof(InsertKind));

    /// <summary>
    /// Set Scale tool: the distance (in current drawing metres) between the two points clicked, or null until
    /// both are placed. Set it to null to clear the points.
    /// </summary>
    public static readonly StyledProperty<double?> MeasuredLengthProperty =
        AvaloniaProperty.Register<FloorplanCanvas, double?>(nameof(MeasuredLength), defaultBindingMode: BindingMode.TwoWay);

    public double? MeasuredLength
    {
        get => GetValue(MeasuredLengthProperty);
        set => SetValue(MeasuredLengthProperty, value);
    }

    /// <summary>The kind of source the Source tool adds (a <see cref="FloorplanSourceKinds"/> value).</summary>
    public static readonly StyledProperty<string> NewSourceKindProperty =
        AvaloniaProperty.Register<FloorplanCanvas, string>(nameof(NewSourceKind), FloorplanSourceKinds.XrayTube);

    public string NewSourceKind
    {
        get => GetValue(NewSourceKindProperty);
        set => SetValue(NewSourceKindProperty, value);
    }

    /// <summary>Asset path of the image the Insert tool places when <see cref="InsertKind"/> is Image.</summary>
    public static readonly StyledProperty<string?> InsertImagePathProperty =
        AvaloniaProperty.Register<FloorplanCanvas, string?>(nameof(InsertImagePath));

    public static readonly StyledProperty<IImage?> UnderlayProperty =
        AvaloniaProperty.Register<FloorplanCanvas, IImage?>(nameof(Underlay));

    /// <summary>Text for a status bar: cursor position in metres.</summary>
    public static readonly StyledProperty<string?> CursorTextProperty =
        AvaloniaProperty.Register<FloorplanCanvas, string?>(nameof(CursorText), defaultBindingMode: BindingMode.OneWayToSource);

    /// <summary>Markers drawn over the floorplan (shielding verification points).</summary>
    public static readonly StyledProperty<IReadOnlyList<FloorplanMarker>?> MarkersProperty =
        AvaloniaProperty.Register<FloorplanCanvas, IReadOnlyList<FloorplanMarker>?>(nameof(Markers));

    /// <summary>The <see cref="FloorplanMarker.Tag"/> of the selected marker (two-way).</summary>
    public static readonly StyledProperty<object?> SelectedMarkerTagProperty =
        AvaloniaProperty.Register<FloorplanCanvas, object?>(nameof(SelectedMarkerTag), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>
    /// Read-only canvases: run with a <see cref="FloorplanPick"/> when a click misses every marker (the verification
    /// editor adds a point where a wall is clicked).
    /// </summary>
    public static readonly StyledProperty<System.Windows.Input.ICommand?> PickCommandProperty =
        AvaloniaProperty.Register<FloorplanCanvas, System.Windows.Input.ICommand?>(nameof(PickCommand));

    public IReadOnlyList<FloorplanMarker>? Markers
    {
        get => GetValue(MarkersProperty);
        set => SetValue(MarkersProperty, value);
    }

    public object? SelectedMarkerTag
    {
        get => GetValue(SelectedMarkerTagProperty);
        set => SetValue(SelectedMarkerTagProperty, value);
    }

    public System.Windows.Input.ICommand? PickCommand
    {
        get => GetValue(PickCommandProperty);
        set => SetValue(PickCommandProperty, value);
    }

    private const double HandleRadius = 6;
    private const double HitTolerance = 7;
    private const double SnapPixels = 10;

    /// <summary>Zoom limits in pixels per metre (2 px/m shows a whole building; 4000 px/m is 0.25 mm per pixel).</summary>
    public const double MinScale = 2;
    public const double MaxScale = 4000;

    /// <summary>The scale shown as 100 % (40 px per metre).</summary>
    public const double DefaultScale = 40;

    /// <summary>Current zoom as a percentage of <see cref="DefaultScale"/> (for a zoom readout).</summary>
    public static readonly DirectProperty<FloorplanCanvas, double> ZoomPercentProperty =
        AvaloniaProperty.RegisterDirect<FloorplanCanvas, double>(nameof(ZoomPercent), c => c.ZoomPercent);

    private double _zoomPercent = 100;

    public double ZoomPercent
    {
        get => _zoomPercent;
        private set => SetAndRaise(ZoomPercentProperty, ref _zoomPercent, value);
    }

    /// <summary>Pixels per metre.</summary>
    public double Scale => _scale;

    private double _scale = 40; // pixels per metre
    private Vector _offset = new(60, 60); // screen position of the world origin
    private bool _viewInitialised;

    private FloorplanChangeTracker? _tracker;

    private enum DragMode
    {
        None, Pan, NewWall, NewZone, MoveWall, WallStart, WallEnd, MoveZone, ZoneCorner, ZoneVertex, MoveSource,
        MoveItem, ResizeItem, RotateItem, MoveLabel, RotateLabel
    }

    private DragMode _drag;
    private Point _dragStartScreen;
    private Point _dragStartWorld;
    private Vector _panStartOffset;
    private FloorplanWall? _dragWall;
    private FloorplanSource? _dragSource;
    private Point? _scaleA;
    private Point? _scaleB;
    private FloorplanZone? _dragZone;
    private FloorplanItem? _dragItem;
    private Point _itemAnchor; // opposite corner while resizing
    private double _itemAspect = 1;
    private Vector _labelStartOffset; // label offset (m) from its wall's midpoint when a label drag starts
    private Point _labelCenter;       // label centre (world) when a label rotation starts
    private int _dragCorner; // 0=TL 1=TR 2=BR 3=BL
    private double _o1, _o2, _o3, _o4; // original coordinates for move operations
    private Point? _hoverWorld;

    static FloorplanCanvas()
    {
        AffectsRender<FloorplanCanvas>(ToolProperty, SelectedItemProperty, IsReadOnlyProperty,
            ShowDistancesProperty, ShowGridProperty, UnderlayProperty, MarkersProperty, SelectedMarkerTagProperty);
        FocusableProperty.OverrideDefaultValue<FloorplanCanvas>(true);
        ClipToBoundsProperty.OverrideDefaultValue<FloorplanCanvas>(true);
    }

    public FloorplanCanvas()
    {
        AddHandler(PointerWheelChangedEvent, OnWheel, RoutingStrategies.Tunnel | RoutingStrategies.Bubble,
            handledEventsToo: true);
        // Redraw when the app switches between dark and light.
        ActualThemeVariantChanged += (_, _) => OnThemeChanged();
    }

    // Any theme change repaints, also one that keeps the variant (Dark to Nord Dark): see ThemeService.Changed,
    // subscribed while attached.
    private void OnThemeChanged()
    {
        _palette = null;
        InvalidateVisual();
    }

    public FloorplanModel? Model
    {
        get => GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    public FloorplanTool Tool
    {
        get => GetValue(ToolProperty);
        set => SetValue(ToolProperty, value);
    }

    public object? SelectedItem
    {
        get => GetValue(SelectedItemProperty);
        set => SetValue(SelectedItemProperty, value);
    }

    public bool IsReadOnly
    {
        get => GetValue(IsReadOnlyProperty);
        set => SetValue(IsReadOnlyProperty, value);
    }

    public bool SnapToGrid
    {
        get => GetValue(SnapToGridProperty);
        set => SetValue(SnapToGridProperty, value);
    }

    public bool ShowDistances
    {
        get => GetValue(ShowDistancesProperty);
        set => SetValue(ShowDistancesProperty, value);
    }

    public bool ShowGrid
    {
        get => GetValue(ShowGridProperty);
        set => SetValue(ShowGridProperty, value);
    }

    public string? InsertKind
    {
        get => GetValue(InsertKindProperty);
        set => SetValue(InsertKindProperty, value);
    }

    public string? InsertImagePath
    {
        get => GetValue(InsertImagePathProperty);
        set => SetValue(InsertImagePathProperty, value);
    }

    public IImage? Underlay
    {
        get => GetValue(UnderlayProperty);
        set => SetValue(UnderlayProperty, value);
    }

    public string? CursorText
    {
        get => GetValue(CursorTextProperty);
        set => SetValue(CursorTextProperty, value);
    }

    // ------------------------------------------------------------- view

    private Point ToScreen(Point w) => new(w.X * _scale + _offset.X, w.Y * _scale + _offset.Y);
    private Point ToWorld(Point s) => new((s.X - _offset.X) / _scale, (s.Y - _offset.Y) / _scale);

    /// <summary>Where a world point (metres) is drawn on the canvas, in canvas pixels.</summary>
    public Point WorldToScreen(Point world) => ToScreen(world);

    /// <summary>Zooms and pans so the whole drawing (or a default 12 × 8 m area) is visible.</summary>
    public void ZoomToFit()
    {
        var size = Bounds.Size;
        if (size.Width < 10 || size.Height < 10) return;
        var content = FloorplanRenderer.ContentBounds(Model, Underlay) ?? new Rect(0, 0, 12, 8);
        content = content.Inflate(1);
        _scale = Math.Clamp(Math.Min(size.Width / content.Width, size.Height / content.Height), MinScale, MaxScale);
        _offset = new Vector(
            (size.Width - content.Width * _scale) / 2 - content.X * _scale,
            (size.Height - content.Height * _scale) / 2 - content.Y * _scale);
        ViewChanged();
    }

    /// <summary>Zooms by a factor, keeping <paramref name="anchor"/> (screen; default the centre) fixed.</summary>
    public void ZoomBy(double factor, Point? anchor = null)
    {
        var screen = anchor ?? new Point(Bounds.Width / 2, Bounds.Height / 2);
        var world = ToWorld(screen);
        _scale = Math.Clamp(_scale * factor, MinScale, MaxScale);
        _offset = new Vector(screen.X - world.X * _scale, screen.Y - world.Y * _scale);
        ViewChanged();
    }

    public void ZoomIn() => ZoomBy(1.5);
    public void ZoomOut() => ZoomBy(1 / 1.5);

    /// <summary>Sets the zoom to a percentage of <see cref="DefaultScale"/>, around the centre.</summary>
    public void SetZoomPercent(double percent) => ZoomBy(DefaultScale * percent / 100 / _scale);

    private void ViewChanged()
    {
        ZoomPercent = Math.Round(_scale / DefaultScale * 100, 1);
        InvalidateVisual();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ToolProperty || change.Property == ModelProperty)
        {
            CancelZoneDraft();
            _fillNotice = null;
        }

        if (change.Property == ModelProperty)
        {
            _tracker?.Dispose();
            _tracker = null;
            if (Model is { } m)
            {
                _tracker = new FloorplanChangeTracker(m);
                _tracker.Changed += InvalidateVisual;
            }

            // Fit now if the canvas is already sized; otherwise the first size change does it. (Waiting for
            // a size change when one already happened would re-fit the view later, e.g. mid-drag when the
            // properties panel changes width.)
            _viewInitialised = Bounds.Width > 10 && Bounds.Height > 10;
            if (_viewInitialised) ZoomToFit();
            else InvalidateVisual();
        }
        else if (change.Property == BoundsProperty && !_viewInitialised && Bounds.Width > 10)
        {
            _viewInitialised = true;
            ZoomToFit();
        }
        else if ((change.Property == ToolProperty && Tool != FloorplanTool.SetScale)
                 || (change.Property == MeasuredLengthProperty && MeasuredLength is null))
        {
            if (_scaleA is not null || _scaleB is not null)
            {
                _scaleA = _scaleB = null;
                MeasuredLength = null;
                InvalidateVisual();
            }
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ThemeService.Changed -= OnThemeChanged;
        _tracker?.Dispose();
        _tracker = null;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ThemeService.Changed += OnThemeChanged;
        OnThemeChanged();
        if (_tracker is null && Model is { } m)
        {
            _tracker = new FloorplanChangeTracker(m);
            _tracker.Changed += InvalidateVisual;
        }
    }

    // ------------------------------------------------------------- rendering

    private FloorplanPalette? _palette;

    /// <summary>The Screen palette read from the current theme's tokens; cached until the theme changes.</summary>
    private FloorplanPalette Palette => _palette ??= FloorplanPalette.FromTheme(this);

    public override void Render(DrawingContext context)
    {
        var view = new FloorplanView(_scale, _offset, Bounds.Size);
        var palette = Palette;
        FloorplanRenderer.Render(context, Model, view, palette, Underlay,
            SelectedItem, ShowDistances, IsReadOnly, ShowGrid);
        FloorplanMarkerRenderer.Render(context, Markers, view, palette, SelectedMarkerTag);

        if (Tool == FloorplanTool.SetScale && _scaleA is { } a)
            DrawScaleLine(context, palette, a, _scaleB ?? _hoverWorld ?? a);

        DrawZoneDraft(context, palette);
        DrawFillNotice(context, palette);

        // Live crosshair for drawing tools
        if (!IsReadOnly && _hoverWorld is { } hw
                        && Tool is FloorplanTool.Wall or FloorplanTool.Door or FloorplanTool.Window or FloorplanTool.Zone or FloorplanTool.ZoneFill or FloorplanTool.Source or FloorplanTool.Insert or FloorplanTool.SetScale
                        && _drag == DragMode.None)
        {
            var s = ToScreen(hw);
            var pen = new Pen(palette.Accent, 1);
            context.DrawLine(pen, new Point(s.X - 8, s.Y), new Point(s.X + 8, s.Y));
            context.DrawLine(pen, new Point(s.X, s.Y - 8), new Point(s.X, s.Y + 8));
        }
    }

    // ------------------------------------------------------------- helpers

    /// <summary>The wall, door or window under <paramref name="screen"/>, ignoring symbols on top of it.</summary>
    private FloorplanWall? WallAt(Point screen) =>
        Model?.Walls.AsEnumerable().Reverse().OrderBy(x => x.IsOpening ? 0 : 1)
            .FirstOrDefault(w => Geometry2D.DistanceToSegment(screen, ToScreen(w.Start), ToScreen(w.End)) <= HitTolerance);

    private object? HitTest(Point screen)
    {
        var model = Model;
        if (model is null) return null;

        foreach (var s in model.Sources.Reverse())
            if (Geometry2D.Distance(screen, ToScreen(new Point(s.X, s.Y))) <= 14)
                return s;

        // Items sit on top of walls (a door over its wall), so they are picked first.
        var w0 = ToWorld(screen);
        foreach (var item in model.Items.Reverse())
            if (item.Contains(w0, HitTolerance / _scale))
                return item;

        // Topmost (last drawn) first; doors and windows are drawn over walls.
        foreach (var w in model.Walls.Reverse().OrderBy(x => x.IsOpening ? 0 : 1))
            if (Geometry2D.DistanceToSegment(screen, ToScreen(w.Start), ToScreen(w.End)) <= HitTolerance)
                return w;

        var world = ToWorld(screen);
        foreach (var z in model.Zones.Reverse())
            if (z.Contains(world))
                return z;

        return null;
    }

    private void UpdateCursor(Point screen)
    {
        if (_drag == DragMode.Pan)
        {
            Cursor = new Cursor(StandardCursorType.SizeAll);
            return;
        }

        Cursor = Tool switch
        {
            FloorplanTool.Pan => new Cursor(StandardCursorType.Hand),
            FloorplanTool.Wall or FloorplanTool.Door or FloorplanTool.Window or FloorplanTool.Zone or FloorplanTool.ZoneFill or FloorplanTool.Source or FloorplanTool.Insert or FloorplanTool.SetScale when !IsReadOnly
                => new Cursor(StandardCursorType.Cross),
            _ => HitTest(screen) is null ? Cursor.Default : new Cursor(StandardCursorType.Hand)
        };
    }

    /// <summary>The Set Scale measuring line with its end marks and current length.</summary>
    private void DrawScaleLine(DrawingContext ctx, FloorplanPalette pal, Point a, Point b)
    {
        var sa = ToScreen(a);
        var sb = ToScreen(b);
        var pen = new Pen(pal.Accent, 2);
        ctx.DrawLine(pen, sa, sb);
        foreach (var p in new[] { sa, sb })
        {
            ctx.DrawLine(pen, new Point(p.X - 6, p.Y - 6), new Point(p.X + 6, p.Y + 6));
            ctx.DrawLine(pen, new Point(p.X - 6, p.Y + 6), new Point(p.X + 6, p.Y - 6));
        }

        var text = new FormattedText(string.Format(CultureInfo.CurrentCulture, "{0:0.00} m on the drawing", Geometry2D.Distance(a, b)),
            CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 12, pal.Accent);
        ctx.DrawText(text, new Point((sa.X + sb.X) / 2 + 8, (sa.Y + sb.Y) / 2 - 18));
    }

    /// <summary>Snaps to nearby wall ends / zone corners first, then to the grid.</summary>
    private Point Snap(Point world, FloorplanWall? exclude)
    {
        if (Model is { } m)
        {
            var screen = ToScreen(world);
            Point? best = null;
            var bestDist = SnapPixels;
            foreach (var w in m.Walls)
            {
                if (ReferenceEquals(w, exclude)) continue;
                foreach (var p in new[] { w.Start, w.End })
                {
                    var d = Geometry2D.Distance(screen, ToScreen(p));
                    if (d < bestDist)
                    {
                        bestDist = d;
                        best = p;
                    }
                }
            }

            foreach (var z in m.Zones)
            {
                if (ReferenceEquals(z, _dragZone)) continue;
                foreach (var p in z.Corners())
                {
                    var d = Geometry2D.Distance(screen, ToScreen(p));
                    if (d < bestDist)
                    {
                        bestDist = d;
                        best = p;
                    }
                }
            }

            if (best is { } b) return b;
        }

        if (!SnapToGrid) return world;
        var g = Model is { GridSize: > 0 } gm ? gm.GridSize : 0.25;
        return new Point(Math.Round(world.X / g) * g, Math.Round(world.Y / g) * g);
    }

    /// <summary>Grid snap only (symbols are placed freely, not onto wall ends).</summary>
    private Point SnapGrid(Point world)
    {
        if (!SnapToGrid) return world;
        var g = Model is { GridSize: > 0 } gm ? gm.GridSize : 0.25;
        return new Point(Math.Round(world.X / g) * g, Math.Round(world.Y / g) * g);
    }

    private Vector SnapDelta(Vector d)
    {
        if (!SnapToGrid) return d;
        var g = Model is { GridSize: > 0 } gm ? gm.GridSize : 0.25;
        return new Vector(Math.Round(d.X / g) * g, Math.Round(d.Y / g) * g);
    }

    private static Point Orthogonal(Point anchor, Point p) =>
        Math.Abs(p.X - anchor.X) >= Math.Abs(p.Y - anchor.Y)
            ? new Point(p.X, anchor.Y)
            : new Point(anchor.X, p.Y);

    private static Point[] ZoneCorners(FloorplanZone z) =>
        new[]
        {
            new Point(z.X, z.Y), new Point(z.X + z.Width, z.Y),
            new Point(z.X + z.Width, z.Y + z.Height), new Point(z.X, z.Y + z.Height)
        };

    private static void SetZoneRect(FloorplanZone z, double ax, double ay, double bx, double by)
    {
        z.X = Math.Min(ax, bx);
        z.Y = Math.Min(ay, by);
        z.Width = Math.Abs(bx - ax);
        z.Height = Math.Abs(by - ay);
    }
}
