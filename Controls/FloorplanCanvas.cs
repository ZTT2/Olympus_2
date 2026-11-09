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
public class FloorplanCanvas : Control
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
        None, Pan, NewWall, NewZone, MoveWall, WallStart, WallEnd, MoveZone, ZoneCorner, MoveSource,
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

        // Live crosshair for drawing tools
        if (!IsReadOnly && _hoverWorld is { } hw
                        && Tool is FloorplanTool.Wall or FloorplanTool.Door or FloorplanTool.Window or FloorplanTool.Zone or FloorplanTool.Source or FloorplanTool.Insert or FloorplanTool.SetScale
                        && _drag == DragMode.None)
        {
            var s = ToScreen(hw);
            var pen = new Pen(palette.Accent, 1);
            context.DrawLine(pen, new Point(s.X - 8, s.Y), new Point(s.X + 8, s.Y));
            context.DrawLine(pen, new Point(s.X, s.Y - 8), new Point(s.X, s.Y + 8));
        }
    }

    // ------------------------------------------------------------- input

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        // Read the position before focusing: focusing can scroll a parent ScrollViewer, which would shift it.
        var pt = e.GetCurrentPoint(this);
        Focus();
        var screen = pt.Position;
        var world = ToWorld(screen);
        _dragStartScreen = screen;
        _dragStartWorld = world;

        // Middle or right button always pans
        if (pt.Properties.IsMiddleButtonPressed || pt.Properties.IsRightButtonPressed || Tool == FloorplanTool.Pan)
        {
            BeginDrag(DragMode.Pan, e);
            return;
        }

        if (!pt.Properties.IsLeftButtonPressed || Model is null)
            return;

        if (IsReadOnly)
        {
            if (FloorplanMarkerRenderer.HitTest(Markers, new FloorplanView(_scale, _offset, Bounds.Size), screen) is { } marker)
            {
                SelectedMarkerTag = marker.Tag;
                e.Handled = true;
                return;
            }

            var pick = new FloorplanPick(world, WallAt(screen));
            if (PickCommand is { } command && command.CanExecute(pick)) command.Execute(pick);
            SelectedItem = HitTest(screen);
            BeginDrag(DragMode.Pan, e);
            return;
        }

        switch (Tool)
        {
            case FloorplanTool.Wall or FloorplanTool.Door or FloorplanTool.Window:
            {
                var p = Snap(world, null);
                var kind = Tool switch
                {
                    FloorplanTool.Door => WallKinds.Door,
                    FloorplanTool.Window => WallKinds.Window,
                    _ => WallKinds.Wall
                };
                var wall = new FloorplanWall
                {
                    X1 = p.X, Y1 = p.Y, X2 = p.X, Y2 = p.Y,
                    Kind = kind,
                    Name = WallKinds.DefaultName(kind, Model.Walls)
                };
                Model.Walls.Add(wall);
                _dragWall = wall;
                SelectedItem = wall;
                BeginDrag(DragMode.NewWall, e);
                break;
            }
            case FloorplanTool.Zone:
            {
                var p = Snap(world, null);
                var zone = new FloorplanZone { X = p.X, Y = p.Y, Name = $"Area {Model.Zones.Count + 1}" };
                Model.Zones.Add(zone);
                _dragZone = zone;
                _o1 = p.X;
                _o2 = p.Y;
                SelectedItem = zone;
                BeginDrag(DragMode.NewZone, e);
                break;
            }
            case FloorplanTool.Source:
            {
                // Clicking an existing source picks it up; anywhere else adds another source.
                if (HitTest(screen) is FloorplanSource existing)
                {
                    _dragSource = existing;
                    SelectedItem = existing;
                    _o1 = existing.X;
                    _o2 = existing.Y;
                    BeginDrag(DragMode.MoveSource, e);
                    break;
                }

                var p = Snap(world, null);
                var source = new FloorplanSource
                {
                    X = p.X, Y = p.Y, Kind = NewSourceKind,
                    Label = FloorplanSourceKinds.DisplayName(NewSourceKind) + (Model.Sources.Count > 0 ? $" {Model.Sources.Count + 1}" : "")
                };
                Model.Sources.Add(source);
                _dragSource = source;
                SelectedItem = source;
                _o1 = p.X;
                _o2 = p.Y;
                BeginDrag(DragMode.MoveSource, e);
                break;
            }
            case FloorplanTool.SetScale:
                // First click (or a click after a finished measurement) starts again; the second ends the line.
                if (_scaleA is null || _scaleB is not null)
                {
                    _scaleA = world;
                    _scaleB = null;
                    MeasuredLength = null;
                }
                else
                {
                    _scaleB = world;
                    var length = Geometry2D.Distance(_scaleA.Value, world);
                    MeasuredLength = length > 1e-6 ? length : null;
                    if (MeasuredLength is null) _scaleA = _scaleB = null;
                }

                InvalidateVisual();
                break;
            case FloorplanTool.Insert:
                PlaceItem(world, e);
                break;
            default:
                BeginSelectDrag(screen, e);
                break;
        }
    }

    private void PlaceItem(Point world, PointerPressedEventArgs e)
    {
        var symbol = FloorplanSymbols.Get(InsertKind);
        if (Model is null || symbol is null) return;

        var p = SnapGrid(world);
        var item = new FloorplanItem
        {
            Kind = symbol.Kind, X = p.X, Y = p.Y, Width = symbol.Width, Height = symbol.Height
        };

        if (symbol.Kind == FloorplanSymbols.Image)
        {
            if (string.IsNullOrWhiteSpace(InsertImagePath)) return;
            item.ImagePath = InsertImagePath;
            if (FloorplanItemRenderer.LoadImage(InsertImagePath) is { } img && img.Size.Width > 0)
                item.Height = Math.Round(item.Width * img.Size.Height / img.Size.Width, 3);
        }

        item.AutoFit = true;
        item.FitText();
        Model.Items.Add(item);
        SelectedItem = item;
        _dragItem = item;
        (_o1, _o2) = (item.X, item.Y);
        BeginDrag(DragMode.MoveItem, e);

        // Symbols can be stamped repeatedly; a text box or image is placed once, then edited.
        if (symbol.Kind is FloorplanSymbols.Text or FloorplanSymbols.Image)
            Tool = FloorplanTool.Select;
    }

    private void BeginSelectDrag(Point screen, PointerPressedEventArgs e)
    {
        var model = Model!;

        // Handles of the current selection take priority
        if (SelectedItem is FloorplanItem si)
        {
            var view = new FloorplanView(_scale, _offset, Bounds.Size);
            if (Geometry2D.Distance(screen, FloorplanItemRenderer.RotateHandle(si, view)) <= HandleRadius + 3)
            {
                _dragItem = si;
                BeginDrag(DragMode.RotateItem, e);
                return;
            }

            if (Geometry2D.Distance(screen, FloorplanItemRenderer.ResizeHandle(si, view)) <= HandleRadius + 3)
            {
                _dragItem = si;
                _itemAnchor = si.ToWorld(new Point(-si.Width / 2, -si.Height / 2));
                _itemAspect = si.Width > 0 ? si.Height / si.Width : 1;
                BeginDrag(DragMode.ResizeItem, e);
                return;
            }
        }

        var labelView = new FloorplanView(_scale, _offset, Bounds.Size);
        if (SelectedItem is FloorplanWall lw &&
            Geometry2D.Distance(screen, FloorplanRenderer.LabelRotateHandle(FloorplanRenderer.WallLabel(lw, labelView))) <= HandleRadius + 3)
        {
            _dragWall = lw;
            _labelCenter = labelView.ToWorld(FloorplanRenderer.WallLabel(lw, labelView).Center);
            BeginDrag(DragMode.RotateLabel, e);
            return;
        }

        if (SelectedItem is FloorplanWall sw)
        {
            if (Geometry2D.Distance(screen, ToScreen(sw.Start)) <= HandleRadius + 3)
            {
                _dragWall = sw;
                BeginDrag(DragMode.WallStart, e);
                return;
            }

            if (Geometry2D.Distance(screen, ToScreen(sw.End)) <= HandleRadius + 3)
            {
                _dragWall = sw;
                BeginDrag(DragMode.WallEnd, e);
                return;
            }
        }

        if (SelectedItem is FloorplanZone sz)
        {
            var corners = ZoneCorners(sz);
            for (var i = 0; i < 4; i++)
            {
                if (Geometry2D.Distance(screen, ToScreen(corners[i])) <= HandleRadius + 3)
                {
                    _dragZone = sz;
                    _dragCorner = i;
                    BeginDrag(DragMode.ZoneCorner, e);
                    return;
                }
            }
        }

        // Barrier labels can be dragged anywhere; grabbing one selects its wall.
        foreach (var w in model.Walls.Reverse())
        {
            if (!FloorplanRenderer.LabelContains(FloorplanRenderer.WallLabel(w, labelView), screen)) continue;
            SelectedItem = w;
            _dragWall = w;
            // Start from where the label is drawn; it only becomes a fixed offset once it is moved.
            var c = labelView.ToWorld(FloorplanRenderer.WallLabel(w, labelView).Center);
            _labelStartOffset = new Vector(c.X - w.Midpoint.X, c.Y - w.Midpoint.Y);
            BeginDrag(DragMode.MoveLabel, e);
            return;
        }

        var hit = HitTest(screen);
        SelectedItem = hit;
        switch (hit)
        {
            case FloorplanSource s:
                _dragSource = s;
                _o1 = s.X;
                _o2 = s.Y;
                BeginDrag(DragMode.MoveSource, e);
                break;
            case FloorplanWall w:
                _dragWall = w;
                (_o1, _o2, _o3, _o4) = (w.X1, w.Y1, w.X2, w.Y2);
                BeginDrag(DragMode.MoveWall, e);
                break;
            case FloorplanZone z:
                _dragZone = z;
                (_o1, _o2) = (z.X, z.Y);
                BeginDrag(DragMode.MoveZone, e);
                break;
            case FloorplanItem item:
                _dragItem = item;
                (_o1, _o2) = (item.X, item.Y);
                BeginDrag(DragMode.MoveItem, e);
                break;
            default:
                // Empty space: drag pans the view
                BeginDrag(DragMode.Pan, e);
                break;
        }

        _ = model;
    }

    private void BeginDrag(DragMode mode, PointerEventArgs e)
    {
        _drag = mode;
        _panStartOffset = _offset;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var screen = e.GetPosition(this);
        var world = ToWorld(screen);
        var shift = (e.KeyModifiers & KeyModifiers.Shift) != 0;
        _hoverWorld = Tool == FloorplanTool.SetScale ? world : Snap(world, null);
        if (Tool == FloorplanTool.SetScale && _scaleA is not null && _scaleB is null) InvalidateVisual();
        // More decimals once zoomed in far enough to place things to the millimetre.
        var fmt = _scale >= 400 ? "x {0:0.000} m   y {1:0.000} m   ·   {2:0} px/m" : "x {0:0.00} m   y {1:0.00} m   ·   {2:0} px/m";
        CursorText = string.Format(CultureInfo.CurrentCulture, fmt, world.X, world.Y, _scale);

        switch (_drag)
        {
            case DragMode.Pan:
                _offset = _panStartOffset + (screen - _dragStartScreen);
                break;

            case DragMode.NewWall:
            case DragMode.WallEnd when _dragWall is not null:
            {
                var w = _dragWall!;
                var p = Snap(world, w);
                if (shift) p = Orthogonal(w.Start, p);
                w.X2 = p.X;
                w.Y2 = p.Y;
                break;
            }
            case DragMode.WallStart when _dragWall is not null:
            {
                var w = _dragWall;
                var p = Snap(world, w);
                if (shift) p = Orthogonal(w.End, p);
                w.X1 = p.X;
                w.Y1 = p.Y;
                break;
            }
            case DragMode.MoveWall when _dragWall is not null:
            {
                var d = SnapDelta(world - _dragStartWorld);
                _dragWall.X1 = _o1 + d.X;
                _dragWall.Y1 = _o2 + d.Y;
                _dragWall.X2 = _o3 + d.X;
                _dragWall.Y2 = _o4 + d.Y;
                break;
            }
            case DragMode.NewZone when _dragZone is not null:
            {
                var p = Snap(world, null);
                SetZoneRect(_dragZone, _o1, _o2, p.X, p.Y);
                break;
            }
            case DragMode.ZoneCorner when _dragZone is not null:
            {
                var z = _dragZone;
                var p = Snap(world, null);
                var c = ZoneCorners(z);
                var opposite = c[(_dragCorner + 2) % 4];
                SetZoneRect(z, opposite.X, opposite.Y, p.X, p.Y);
                // Keep dragging the same visual corner after the rectangle is normalised
                _dragCorner = (p.X >= opposite.X ? 1 : 0) switch
                {
                    0 => p.Y >= opposite.Y ? 3 : 0,
                    _ => p.Y >= opposite.Y ? 2 : 1
                };
                break;
            }
            case DragMode.MoveZone when _dragZone is not null:
            {
                var d = SnapDelta(world - _dragStartWorld);
                _dragZone.X = _o1 + d.X;
                _dragZone.Y = _o2 + d.Y;
                break;
            }
            case DragMode.MoveItem when _dragItem is not null:
            {
                var d = SnapDelta(world - _dragStartWorld);
                _dragItem.X = Math.Round(_o1 + d.X, 3);
                _dragItem.Y = Math.Round(_o2 + d.Y, 3);
                break;
            }
            case DragMode.ResizeItem when _dragItem is { } it:
            {
                // The opposite corner stays put; work in the item's rotated frame.
                var p = SnapGrid(world);
                var a = it.Rotation * Math.PI / 180;
                double vx = p.X - _itemAnchor.X, vy = p.Y - _itemAnchor.Y;
                var ux = vx * Math.Cos(a) + vy * Math.Sin(a);
                var uy = -vx * Math.Sin(a) + vy * Math.Cos(a);
                var w = Math.Max(0.05, it.Mirrored ? -ux : ux);
                var h = Math.Max(0.05, uy);
                if (it.IsImage != shift) h = Math.Max(0.05, w * _itemAspect); // keep proportions
                // Millimetre precision keeps the numbers in the properties panel readable.
                it.Width = Math.Round(w, 3);
                if (!it.IsText) it.Height = Math.Round(h, 3); // a text box's height follows its text
                var lx = (it.Mirrored ? -w : w) / 2;
                var ly = it.Height / 2;
                it.X = Math.Round(_itemAnchor.X + lx * Math.Cos(a) - ly * Math.Sin(a), 3);
                it.Y = Math.Round(_itemAnchor.Y + lx * Math.Sin(a) + ly * Math.Cos(a), 3);
                break;
            }
            case DragMode.RotateItem when _dragItem is { } it:
            {
                var deg = Math.Atan2(world.X - it.X, -(world.Y - it.Y)) * 180 / Math.PI;
                var step = shift ? 1.0 : 15.0;
                deg = Math.Round(deg / step) * step;
                it.Rotation = ((deg % 360) + 360) % 360;
                break;
            }
            case DragMode.MoveLabel when _dragWall is { } lw:
            {
                var d = world - _dragStartWorld;
                if (!lw.HasCustomLabelPosition && Geometry2D.Distance(screen, _dragStartScreen) < 3)
                    break; // a click, not a drag
                lw.LabelOffsetX = Math.Round(_labelStartOffset.X + d.X, 3);
                lw.LabelOffsetY = Math.Round(_labelStartOffset.Y + d.Y, 3);
                break;
            }
            case DragMode.RotateLabel when _dragWall is { } rw:
            {
                var c = _labelCenter;
                var deg = Math.Atan2(world.X - c.X, -(world.Y - c.Y)) * 180 / Math.PI;
                var step = shift ? 1.0 : 15.0;
                deg = Math.Round(deg / step) * step;
                if (deg > 180) deg -= 360;
                if (deg <= -180) deg += 360;
                rw.LabelRotation = deg;
                break;
            }
            case DragMode.MoveSource when _dragSource is { } src:
            {
                var p = Snap(new Point(_o1, _o2) + (world - _dragStartWorld), null);
                src.X = p.X;
                src.Y = p.Y;
                // A source location linked to a symbol carries the symbol with it.
                if (src.LinkedItemId is { } id && Model?.Items.FirstOrDefault(i => i.Id == id) is { } linked)
                {
                    linked.X = p.X;
                    linked.Y = p.Y;
                }

                break;
            }
        }

        UpdateCursor(screen);
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_drag == DragMode.NewWall && _dragWall is { } w && w.Length < 0.05)
        {
            Model?.Walls.Remove(w); // a click without a drag does not create a wall
            SelectedItem = null;
        }

        if (_drag == DragMode.NewZone && _dragZone is { } z && (z.Width < 0.05 || z.Height < 0.05))
        {
            Model?.Zones.Remove(z);
            SelectedItem = null;
        }

        EndDrag(e.Pointer);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _drag = DragMode.None;
        _dragWall = null;
        _dragZone = null;
        _dragItem = null;
    }

    private void EndDrag(IPointer pointer)
    {
        _drag = DragMode.None;
        _dragWall = null;
        _dragZone = null;
        _dragItem = null;
        pointer.Capture(null);
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hoverWorld = null;
        InvalidateVisual();
    }

    private PointerWheelEventArgs? _lastWheel;

    /// <summary>
    /// Mouse-wheel zoom. Registered for the tunnel phase and for events already marked handled,
    /// because the dialog the editor sits in can claim wheel events (to stop the page behind it
    /// scrolling) before they would bubble up from the canvas.
    /// </summary>
    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        if (ReferenceEquals(e, _lastWheel) || e.Delta.Y == 0) return; // tunnel and bubble deliver the same event
        _lastWheel = e;
        // Keep the point under the cursor fixed
        ZoomBy(Math.Pow(1.15, e.Delta.Y), e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape)
        {
            Tool = FloorplanTool.Select;
            e.Handled = true;
        }
        else if ((e.Key == Key.Delete || e.Key == Key.Back) && !IsReadOnly)
        {
            DeleteSelected();
            e.Handled = true;
        }
        else if (e.Key is Key.OemPlus or Key.Add)
        {
            ZoomIn();
            e.Handled = true;
        }
        else if (e.Key is Key.OemMinus or Key.Subtract)
        {
            ZoomOut();
            e.Handled = true;
        }
        else if (e.Key is (Key.D0 or Key.NumPad0) && (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0)
        {
            ZoomToFit();
            e.Handled = true;
        }
        else if (e.Key == Key.R && !IsReadOnly && SelectedItem is FloorplanItem ri)
        {
            RotateBy(ri, (e.KeyModifiers & KeyModifiers.Shift) != 0 ? -90 : 90);
            e.Handled = true;
        }
        else if (e.Key == Key.D && (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0 && !IsReadOnly
                 && SelectedItem is FloorplanItem di)
        {
            SelectedItem = Duplicate(di);
            e.Handled = true;
        }
    }

    public static void RotateBy(FloorplanItem item, double degrees) =>
        item.Rotation = (((item.Rotation + degrees) % 360) + 360) % 360;

    /// <summary>Copies an item, offset by half a metre, and returns the copy.</summary>
    public FloorplanItem? Duplicate(FloorplanItem item)
    {
        if (Model is null) return null;
        var copy = item.Clone();
        copy.X += 0.5;
        copy.Y += 0.5;
        Model.Items.Add(copy);
        return copy;
    }

    /// <summary>Removes the selected wall, zone or source.</summary>
    public void DeleteSelected()
    {
        if (Model is null || IsReadOnly) return;
        switch (SelectedItem)
        {
            case FloorplanWall w:
                Model.Walls.Remove(w);
                break;
            case FloorplanZone z:
                Model.Zones.Remove(z);
                foreach (var wall in Model.Walls.Where(x => x.AdjacentZoneId == z.Id))
                    wall.AdjacentZoneId = null;
                break;
            case FloorplanSource src:
                Model.RemoveSource(src);
                break;
            case FloorplanItem i:
                Model.Items.Remove(i);
                break;
        }

        SelectedItem = null;
        InvalidateVisual();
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
            FloorplanTool.Wall or FloorplanTool.Door or FloorplanTool.Window or FloorplanTool.Zone or FloorplanTool.Source or FloorplanTool.Insert or FloorplanTool.SetScale when !IsReadOnly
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
                foreach (var p in ZoneCorners(z))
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

/// <summary>World-to-screen mapping used by the renderer.</summary>
public readonly record struct FloorplanView(double Scale, Vector Offset, Size Size)
{
    public Point ToScreen(Point w) => new(w.X * Scale + Offset.X, w.Y * Scale + Offset.Y);
    public Point ToWorld(Point s) => new((s.X - Offset.X) / Scale, (s.Y - Offset.Y) / Scale);
}

/// <summary>Colours for on-screen (from the theme, see <see cref="FromTheme" />) and exported (fixed, print-friendly) drawings.</summary>
public sealed class FloorplanPalette
{
    public required IBrush Background { get; init; }
    public required IBrush GridMinor { get; init; }
    public required IBrush GridMajor { get; init; }
    public required IBrush ZoneFill { get; init; }
    public required IBrush ZoneFillControlled { get; init; }
    public required IBrush ZoneBorder { get; init; }
    public required IBrush Wall { get; init; }
    public required IBrush WallPrimary { get; init; }
    public required IBrush Text { get; init; }
    public required IBrush TextMuted { get; init; }
    public required IBrush Accent { get; init; }
    public required IBrush Source { get; init; }
    public required IBrush Distance { get; init; }
    public required IBrush LabelBackground { get; init; }

    /// <summary>Default line colour and fill for symbols (doors, equipment, furniture, people).</summary>
    public required IBrush SymbolStroke { get; init; }
    public required IBrush SymbolFill { get; init; }

    /// <summary>Opacity of a zone's fill when it has its own colour (its border is drawn solid).</summary>
    public double ZoneTintOpacity { get; init; } = 0.2;

    private static IBrush B(string hex) => new SolidColorBrush(Color.Parse(hex));

    /// <summary>
    ///     The on-screen palette from the theme tokens (Styles/Theme.axaml) of <paramref name="host" />'s theme variant.
    ///     A token that cannot be found keeps its <see cref="Screen" /> colour.
    /// </summary>
    public static FloorplanPalette FromTheme(Control host)
    {
        IBrush Token(string key, IBrush fallback, double opacity = 1)
        {
            if (!host.TryFindResource(key, host.ActualThemeVariant, out var value) || value is not ISolidColorBrush brush)
                return fallback;
            return opacity >= 1 ? brush : new SolidColorBrush(brush.Color, brush.Opacity * opacity);
        }

        var s = Screen;
        return new FloorplanPalette
        {
            Background = Token("SurfaceInsetColor", s.Background),
            GridMinor = Token("BorderColor30", s.GridMinor),
            GridMajor = Token("BorderColor60", s.GridMajor),
            ZoneFill = Token("MutedColor", s.ZoneFill, 0.2),
            ZoneFillControlled = Token("PrimaryColor10", s.ZoneFillControlled),
            ZoneBorder = Token("OutlineColor", s.ZoneBorder),
            Wall = Token("ForegroundLeadColor", s.Wall),
            WallPrimary = Token("ForegroundColor", s.WallPrimary),
            Text = Token("ForegroundColor", s.Text),
            TextMuted = Token("MutedColor", s.TextMuted),
            Accent = Token("PrimaryColor", s.Accent),
            Source = Token("ForegroundColor", s.Source),
            Distance = Token("MutedColor", s.Distance),
            LabelBackground = Token("CardBackgroundColor", s.LabelBackground, 0.9),
            SymbolStroke = Token("ForegroundLeadColor", s.SymbolStroke),
            SymbolFill = Token("ForegroundColor", s.SymbolFill, 0.12)
        };
    }

    /// <summary>Fixed dark colours: the fallback when a theme token is missing.</summary>
    public static readonly FloorplanPalette Screen = new()
    {
        Background = B("#FF101011"),
        GridMinor = B("#FF19191B"),
        GridMajor = B("#FF26262A"),
        ZoneFill = B("#33A3A3A8"),
        ZoneFillControlled = B("#22E8E8E8"),
        ZoneBorder = B("#FF5A5A60"),
        Wall = B("#FFB4B4B9"),
        WallPrimary = B("#FFF2F2F2"),
        Text = B("#FFEDEDED"),
        TextMuted = B("#FF8A8A90"),
        Accent = B("#FFFFFFFF"),
        Source = B("#FFE8E8E8"),
        Distance = B("#FF7A7A80"),
        LabelBackground = B("#E6151516"),
        SymbolStroke = B("#FFC9C9CE"),
        SymbolFill = B("#1FFFFFFF")
    };

    public static readonly FloorplanPalette Print = new()
    {
        Background = B("#FFFFFFFF"),
        GridMinor = B("#FFF2F2F2"),
        GridMajor = B("#FFE2E2E4"),
        ZoneFill = B("#22000000"),
        ZoneFillControlled = B("#11000000"),
        ZoneBorder = B("#FF8A8A90"),
        Wall = B("#FF45454A"),
        WallPrimary = B("#FF000000"),
        Text = B("#FF111112"),
        TextMuted = B("#FF55555A"),
        Accent = B("#FF000000"),
        Source = B("#FF111112"),
        Distance = B("#FF8A8A90"),
        LabelBackground = B("#E6FFFFFF"),
        SymbolStroke = B("#FF2E2E33"),
        SymbolFill = B("#14000000"),
        ZoneTintOpacity = 0.16
    };
}

/// <summary>Draws a floorplan; shared by the on-screen canvas and the PNG export.</summary>
public static class FloorplanRenderer
{
    private static readonly Typeface Font = new(FontFamily.Default);

    public static Rect? ContentBounds(FloorplanModel? model, IImage? underlay)
    {
        if (model is null) return null;
        Rect? r = null;

        void Add(Rect x) => r = r is { } cur ? cur.Union(x) : x;

        foreach (var w in model.Walls)
            Add(new Rect(w.Start, w.End).Normalize());
        foreach (var z in model.Zones)
            Add(z.Bounds);
        foreach (var i in model.Items)
            Add(i.Bounds);
        foreach (var s in model.Sources)
            Add(new Rect(s.X, s.Y, 0.01, 0.01));
        if (underlay is not null && UnderlayRect(model, underlay) is { } u)
            Add(u);
        return r;
    }

    private static Rect? UnderlayRect(FloorplanModel model, IImage underlay)
    {
        var size = underlay.Size;
        if (size.Width <= 0 || model.UnderlayWidth <= 0) return null;
        return new Rect(0, 0, model.UnderlayWidth, model.UnderlayWidth * size.Height / size.Width);
    }

    public static void Render(DrawingContext ctx, FloorplanModel? model, FloorplanView view, FloorplanPalette pal,
        IImage? underlay, object? selected, bool showDistances, bool readOnly, bool drawGrid = true)
    {
        var bounds = new Rect(view.Size);
        ctx.FillRectangle(pal.Background, bounds);

        if (model is not null && underlay is not null && UnderlayRect(model, underlay) is { } ur)
        {
            using (ctx.PushOpacity(Math.Clamp(model.UnderlayOpacity, 0.05, 1)))
                ctx.DrawImage(underlay, new Rect(view.ToScreen(ur.TopLeft), view.ToScreen(ur.BottomRight)));
        }

        DrawGrid(ctx, view, pal, model?.GridSize ?? 0.25, drawGrid, model?.GridOpacity ?? 1);

        if (model is null) return;

        // Zones
        var zonePen = new Pen(pal.ZoneBorder, 1, new DashStyle(new double[] { 4, 3 }, 0));
        foreach (var z in model.Zones)
        {
            var r = new Rect(view.ToScreen(new Point(z.X, z.Y)), view.ToScreen(new Point(z.X + z.Width, z.Y + z.Height)));
            var zoneColor = ColorParser.TryParse(z.Color, out var zc) ? zc : (Color?)null;
            var fill = zoneColor is { } fc
                ? new SolidColorBrush(fc, pal.ZoneTintOpacity)
                : z.Controlled ? pal.ZoneFillControlled : pal.ZoneFill;
            var border = zoneColor is { } bc
                ? new Pen(new SolidColorBrush(bc), 1.5, new DashStyle(new double[] { 4, 3 }, 0))
                : zonePen;
            ctx.DrawRectangle(fill, ReferenceEquals(z, selected) ? new Pen(pal.Accent, 2) : border, r);

            var lines = new[]
            {
                z.Name ?? "Area",
                string.Format(CultureInfo.CurrentCulture, "T = {0:0.###}  ·  {1}", z.Occupancy, z.Controlled ? "Controlled" : "Uncontrolled"),
                z.Description ?? string.Empty
            }.Where(l => l.Length > 0).ToArray();
            DrawLabelBlock(ctx, pal, r.Center, lines, r.Width - 8, bold: true);
        }

        // Distance lines: from the selected source to every wall it is included in; otherwise from the
        // nearest included source of each wall (one line per wall keeps the plan readable).
        if (showDistances && model.Sources.Count > 0)
        {
            var distPen = new Pen(pal.Distance, 1, new DashStyle(new double[] { 3, 3 }, 0));
            var selectedSource = selected as FloorplanSource;
            foreach (var w in model.Walls)
            {
                if (w.Length < 0.01) continue;
                var src = selectedSource is not null
                    ? model.IncludedSources(w).Contains(selectedSource) ? selectedSource : null
                    : model.NearestSource(w);
                if (src is null) continue;
                var sp = new Point(src.X, src.Y);
                var c = Geometry2D.ClosestPointOnSegment(sp, w.Start, w.End);
                var a = view.ToScreen(sp);
                var b = view.ToScreen(c);
                ctx.DrawLine(distPen, a, b);
                var d = model.DistanceFor(w, src);
                var mid = new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2);
                DrawTag(ctx, pal, mid, string.Format(CultureInfo.CurrentCulture, "d = {0:0.00} m", d));
            }
        }

        // Walls first, then doors and windows over them. Each barrier is drawn as an outline whose ends
        // are mitred where it meets another barrier, so corners join cleanly instead of overlapping.
        var outlines = model.Walls.ToDictionary(w => w, w => WallOutline(w, model.Walls, view));
        DrawJunctionFills(ctx, model, view, pal, outlines);

        foreach (var w in model.Walls.OrderBy(x => x.IsOpening ? 1 : 0))
        {
            var isSel = ReferenceEquals(w, selected);
            var primary = w.BarrierType == "Primary";
            var custom = ColorParser.TryParse(w.Color, out var wc);
            var brush = custom ? new SolidColorBrush(wc) : primary ? pal.WallPrimary : pal.Wall;
            var fill = isSel && !custom ? pal.Accent : brush;
            var a = view.ToScreen(w.Start);
            var b = view.ToScreen(w.End);
            var outline = outlines[w];
            var geometry = outline is null ? null : Polygon(outline);

            if (isSel && geometry is not null)
            {
                // Selection halo, so a coloured wall keeps its colour while selected.
                ctx.DrawGeometry(null, new Pen(pal.Accent, 5, lineJoin: PenLineJoin.Miter), geometry);
                ctx.DrawGeometry(null, new Pen(pal.Background, 2, lineJoin: PenLineJoin.Miter), geometry);
            }

            if (geometry is null)
            {
                // Zero-length (still being drawn): a dot.
                var r = WallThickness(w, view) / 2;
                ctx.DrawEllipse(fill, null, a, r, r);
            }
            else if (WallKinds.Normalize(w.Kind) == WallKinds.Window)
            {
                // Window: hollow, with the glazing line down the middle.
                var line = new Pen(fill, 1.4, lineJoin: PenLineJoin.Miter);
                ctx.DrawGeometry(pal.Background, line, geometry);
                ctx.DrawLine(line, Mid(outline![0], outline[3]), Mid(outline[1], outline[2]));
            }
            else
            {
                ctx.DrawGeometry(fill, null, geometry);
            }

            if (isSel && !readOnly)
            {
                DrawHandle(ctx, pal, a);
                DrawHandle(ctx, pal, b);
            }
        }

        // Barrier labels after all walls, so a label moved over another wall stays readable.
        foreach (var w in model.Walls)
        {
            var g = WallLabel(w, view);
            if (w.HasCustomLabelPosition)
            {
                // Leader line when the label has been moved away from its wall.
                var near = view.ToScreen(Geometry2D.ClosestPointOnSegment(view.ToWorld(g.Center), w.Start, w.End));
                if (Geometry2D.Distance(near, g.Center) > Math.Max(g.Size.Width, g.Size.Height) / 2 + WallThickness(w, view))
                    ctx.DrawLine(new Pen(pal.TextMuted, 1, new DashStyle(new double[] { 2, 3 }, 0)), near, g.Center);
            }

            using (ctx.PushTransform(Matrix.CreateRotation(g.Angle * Math.PI / 180) * Matrix.CreateTranslation(g.Center.X, g.Center.Y)))
            {
                var t = Text(g.Text, 11, pal.Text, true);
                var r = new Rect(-g.Size.Width / 2, -g.Size.Height / 2, g.Size.Width, g.Size.Height);
                var isSel = ReferenceEquals(w, selected);
                ctx.DrawRectangle(pal.LabelBackground, isSel && !readOnly ? new Pen(pal.Accent, 1, new DashStyle(new double[] { 3, 2 }, 0)) : null, r, 3, 3);
                ctx.DrawText(t, new Point(r.X + 4, r.Y + 1));
            }

            if (ReferenceEquals(w, selected) && !readOnly)
            {
                var h = LabelRotateHandle(g);
                ctx.DrawLine(new Pen(pal.Accent, 1), g.Center + Rotate(new Vector(0, -g.Size.Height / 2), g.Angle), h);
                ctx.DrawEllipse(pal.Background, new Pen(pal.Accent, 1.5), h, 4.5, 4.5);
            }
        }

        // Symbols, text and images sit on top of walls (a door is drawn over its wall).
        foreach (var item in model.Items)
            FloorplanItemRenderer.Draw(ctx, item, view, pal);
        if (selected is FloorplanItem si && model.Items.Contains(si))
            FloorplanItemRenderer.DrawSelection(ctx, si, view, pal, readOnly);

        // Selected zone handles
        if (selected is FloorplanZone sz && !readOnly)
        {
            DrawHandle(ctx, pal, view.ToScreen(new Point(sz.X, sz.Y)));
            DrawHandle(ctx, pal, view.ToScreen(new Point(sz.X + sz.Width, sz.Y)));
            DrawHandle(ctx, pal, view.ToScreen(new Point(sz.X + sz.Width, sz.Y + sz.Height)));
            DrawHandle(ctx, pal, view.ToScreen(new Point(sz.X, sz.Y + sz.Height)));
        }

        // Sources
        foreach (var s in model.Sources)
        {
            var p = view.ToScreen(new Point(s.X, s.Y));
            var isSel = ReferenceEquals(s, selected);
            ctx.DrawEllipse(null, new Pen(pal.Source, 1), p, 14, 14);
            ctx.DrawEllipse(pal.Source, isSel ? new Pen(pal.Accent, 2) : null, p, 7, 7);
            var cross = new Pen(pal.Background, 1.5);
            ctx.DrawLine(cross, new Point(p.X - 4, p.Y), new Point(p.X + 4, p.Y));
            ctx.DrawLine(cross, new Point(p.X, p.Y - 4), new Point(p.X, p.Y + 4));
            DrawTag(ctx, pal, new Point(p.X, p.Y + 28), model.SourceLabel(s), bold: true);
        }
    }

    /// <summary>Grid lines (optional) and the scale bar (always).</summary>
    private static void DrawGrid(DrawingContext ctx, FloorplanView view, FloorplanPalette pal, double grid, bool drawLines,
        double opacity = 1)
    {
        if (drawLines)
            using (ctx.PushOpacity(Math.Clamp(opacity, 0.05, 1)))
                DrawGridLines(ctx, view, pal, grid);
        DrawScaleBar(ctx, view, pal);
    }

    /// <summary>Major grid spacing in metres: 1, 5, 25 … m, at least ~40 px apart; finer (0.5, 0.1, 0.05 …) when zoomed in.</summary>
    private static double MajorSpacing(double scale)
    {
        var major = 1.0;
        while (major * scale < 40) major *= 5;
        if (major * scale <= 400) return major;
        foreach (var m in new[] { 0.5, 0.1, 0.05, 0.01 })
            if (m * scale >= 40) major = m;
        return major;
    }

    private static void DrawGridLines(DrawingContext ctx, FloorplanView view, FloorplanPalette pal, double grid)
    {
        // Minor lines at the snap size, or a whole multiple of it while they would be closer than ~8 px.
        var minor = grid > 0 ? grid : 0.25;
        var step = 1;
        while (minor * step * view.Scale < 8) step *= 2;
        minor *= step;
        var major = MajorSpacing(view.Scale);

        var tl = view.ToWorld(new Point(0, 0));
        var br = view.ToWorld(new Point(view.Size.Width, view.Size.Height));
        var minorPen = new Pen(pal.GridMinor, 1);
        var majorPen = new Pen(pal.GridMajor, 1);

        // Indexed loops, so very fine grids don't accumulate rounding error.
        static bool OnMajor(double v, double m) => Math.Abs(v / m - Math.Round(v / m)) < 1e-6;
        for (var i = Math.Floor(tl.X / minor); i * minor <= br.X; i++)
        {
            var x = i * minor;
            if (OnMajor(x, major)) continue; // drawn with the major lines below
            var sx = Math.Round(view.ToScreen(new Point(x, 0)).X) + 0.5;
            ctx.DrawLine(minorPen, new Point(sx, 0), new Point(sx, view.Size.Height));
        }

        for (var i = Math.Floor(tl.Y / minor); i * minor <= br.Y; i++)
        {
            var y = i * minor;
            if (OnMajor(y, major)) continue;
            var sy = Math.Round(view.ToScreen(new Point(0, y)).Y) + 0.5;
            ctx.DrawLine(minorPen, new Point(0, sy), new Point(view.Size.Width, sy));
        }

        // Major lines (including any that fall between minor ones, e.g. a 0.3 m grid with 1 m majors).
        for (var i = Math.Floor(tl.X / major); i * major <= br.X; i++)
        {
            var sx = Math.Round(view.ToScreen(new Point(i * major, 0)).X) + 0.5;
            ctx.DrawLine(majorPen, new Point(sx, 0), new Point(sx, view.Size.Height));
        }

        for (var i = Math.Floor(tl.Y / major); i * major <= br.Y; i++)
        {
            var sy = Math.Round(view.ToScreen(new Point(0, i * major)).Y) + 0.5;
            ctx.DrawLine(majorPen, new Point(0, sy), new Point(view.Size.Width, sy));
        }
    }

    private static void DrawScaleBar(DrawingContext ctx, FloorplanView view, FloorplanPalette pal)
    {
        var major = MajorSpacing(view.Scale);
        // Scale bar, bottom-left
        var barPx = major * view.Scale;
        var origin = new Point(16, view.Size.Height - 18);
        var barPen = new Pen(pal.TextMuted, 2);
        ctx.DrawLine(barPen, origin, new Point(origin.X + barPx, origin.Y));
        ctx.DrawLine(barPen, new Point(origin.X, origin.Y - 4), new Point(origin.X, origin.Y + 4));
        ctx.DrawLine(barPen, new Point(origin.X + barPx, origin.Y - 4), new Point(origin.X + barPx, origin.Y + 4));
        var t = Text(string.Format(CultureInfo.CurrentCulture, "{0:0.##} m", major), 11, pal.TextMuted, false);
        ctx.DrawText(t, new Point(origin.X + barPx + 6, origin.Y - t.Height / 2));
    }

    private static void DrawHandle(DrawingContext ctx, FloorplanPalette pal, Point p) =>
        ctx.DrawRectangle(pal.Background, new Pen(pal.Accent, 1.5),
            new Rect(p.X - 5, p.Y - 5, 10, 10));

    /// <summary>Screen thickness of a wall line. Doors and windows are drawn thinner than walls.</summary>
    public static double WallThickness(FloorplanWall w, FloorplanView view)
    {
        var primary = w.BarrierType == "Primary";
        var wall = Math.Min(Math.Max(primary ? 6 : 4, 0.15 * view.Scale * (primary ? 1.3 : 1)), 18);
        return WallKinds.Normalize(w.Kind) switch
        {
            WallKinds.Door => Math.Max(2.5, wall * 0.45),
            WallKinds.Window => Math.Max(4, wall * 0.7),
            _ => wall
        };
    }

    private static Point Mid(Point a, Point b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);

    private static StreamGeometry Polygon(IReadOnlyList<Point> pts)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(pts[0], true);
        for (var i = 1; i < pts.Count; i++) c.LineTo(pts[i]);
        c.EndFigure(true);
        return g;
    }

    /// <summary>World distance within which two wall ends count as joined.</summary>
    private const double JoinTolerance = 0.005;

    /// <summary>
    /// The four screen corners of a barrier, in order start-left, end-left, end-right, start-right
    /// (left = the side of the start→end direction's left-hand normal), or null for a zero-length wall.
    /// <para>Each end is shaped by what it touches:</para>
    /// <list type="bullet">
    /// <item>one other barrier ending at the same point: a mitred corner, so the outer edges meet in a
    /// point and nothing overlaps (very sharp angles fall back to a square end);</item>
    /// <item>the middle of another barrier (a T): trimmed to that barrier's centre line, so the end is
    /// buried inside it rather than poking out of the far side;</item>
    /// <item>three or more barriers at one point: barriers that continue straight through keep square
    /// ends there; the others are trimmed to the centre;</item>
    /// <item>nothing: a free end. Walls get a square cap (half the thickness past the end point, as
    /// before); doors and windows end flat.</item>
    /// </list>
    /// </summary>
    public static Point[]? WallOutline(FloorplanWall w, IEnumerable<FloorplanWall> all, FloorplanView view)
    {
        var a = view.ToScreen(w.Start);
        var b = view.ToScreen(w.End);
        var d = b - a;
        var len = Math.Sqrt(d.X * d.X + d.Y * d.Y);
        if (len < 0.5) return null;
        var u = d / len;
        var t = WallThickness(w, view) / 2;
        var others = all.Where(o => !ReferenceEquals(o, w) && o.Length > 1e-6).ToList();

        var (sL, sR) = EndCorners(w, w.Start, a, u, t, others, view);
        var (eL, eR) = EndCorners(w, w.End, b, -u, t, others, view);
        // EndCorners returns (left, right) relative to the direction into the wall body; at the end
        // that direction is reversed, so its left is the wall's right.
        return new[] { sL, eR, eL, sR };
    }

    private static Vector Perp(Vector v) => new(-v.Y, v.X);
    private static double Cross(Vector a, Vector b) => a.X * b.Y - a.Y * b.X;
    private static double Dot(Vector a, Vector b) => a.X * b.X + a.Y * b.Y;

    /// <summary>
    /// Corners of one end of a barrier. <paramref name="p"/> is the end point on screen and
    /// <paramref name="e"/> the unit direction from it into the barrier; returns the corners on the
    /// left (+Perp(e)) and right sides.
    /// </summary>
    private static (Point Left, Point Right) EndCorners(FloorplanWall w, Point worldEnd, Point p, Vector e, double t,
        List<FloorplanWall> others, FloorplanView view)
    {
        var n = Perp(e);
        (Point, Point) FlatEnd(double push) => (p - e * push + n * t, p - e * push - n * t);

        // Barriers that end at this point.
        var joined = new List<(FloorplanWall Wall, Vector Dir, double Half)>();
        foreach (var o in others)
        {
            Point? far = null;
            if (Geometry2D.Distance(o.Start, worldEnd) <= JoinTolerance) far = o.End;
            else if (Geometry2D.Distance(o.End, worldEnd) <= JoinTolerance) far = o.Start;
            if (far is not { } f) continue;
            var dv = view.ToScreen(f) - p;
            var dl = Math.Sqrt(dv.X * dv.X + dv.Y * dv.Y);
            if (dl < 0.5) continue;
            joined.Add((o, dv / dl, WallThickness(o, view) / 2));
        }

        if (joined.Count == 1)
        {
            var (_, e2, t2) = joined[0];
            var sin = Cross(e, e2);
            if (Math.Abs(sin) < 0.087) // within 5° of straight on (or folded back): a flat butt joint
                return FlatEnd(0);

            // The edge of each barrier that faces the other one meets at the inner corner; the far
            // edges meet at the outer corner.
            var sw = Math.Sign(Dot(n, e2));                 // side of this barrier facing the other
            var n2 = Perp(e2);
            var so = Math.Sign(Dot(n2, e));                 // side of the other barrier facing this one
            var inner = Intersect(p + n * (t * sw), e, p + n2 * (t2 * so), e2);
            var outer = Intersect(p - n * (t * sw), e, p - n2 * (t2 * so), e2);
            if (inner is not { } ic || outer is not { } oc)
                return FlatEnd(0);

            // Very sharp angles would give long spikes: square the end off instead.
            var limit = 4 * Math.Max(t, t2);
            if (Geometry2D.Distance(oc, p) > limit || Geometry2D.Distance(ic, p) > limit)
                return FlatEnd(0);

            return sw > 0 ? (ic, oc) : (oc, ic);
        }

        // Three or more at one point: every end stops flat at the point. Barriers running straight
        // through then meet edge to edge, and a branch's end sits on their centre line, inside them.
        // (Any gap left where several branches meet is filled by a node disc; see Render.)
        if (joined.Count >= 2)
            return FlatEnd(0);

        // Ending on the middle of another barrier (a T junction): trim to its centre line.
        foreach (var o in others)
        {
            var oa = view.ToScreen(o.Start);
            var ob = view.ToScreen(o.End);
            var to = WallThickness(o, view) / 2;
            if (Geometry2D.DistanceToSegment(p, oa, ob) > Math.Max(to, 1.5)) continue;
            var od = ob - oa;
            var ol = Math.Sqrt(od.X * od.X + od.Y * od.Y);
            if (ol < 0.5) continue;
            var ou = od / ol;
            if (Math.Abs(Cross(e, ou)) < 0.087) continue; // running along it, not into it
            var left = Intersect(p + n * t, e, oa, ou);
            var right = Intersect(p - n * t, e, oa, ou);
            if (left is { } l && right is { } r
                && Geometry2D.Distance(l, p) < 4 * Math.Max(t, to) && Geometry2D.Distance(r, p) < 4 * Math.Max(t, to))
                return (l, r);
        }

        // Free end.
        return FlatEnd(w.IsOpening ? 0 : t);
    }

    /// <summary>
    /// Where three or more barriers meet at one point their ends stop flat at the point; the convex
    /// hull of those end corners fills any gap left between them (drawn under the barriers, in the colour
    /// of the thickest one).
    /// </summary>
    private static void DrawJunctionFills(DrawingContext ctx, FloorplanModel model, FloorplanView view,
        FloorplanPalette pal, IReadOnlyDictionary<FloorplanWall, Point[]?> outlines)
    {
        var ends = new List<(Point World, FloorplanWall Wall, bool AtStart)>();
        foreach (var w in model.Walls)
        {
            if (outlines[w] is null) continue;
            ends.Add((w.Start, w, true));
            ends.Add((w.End, w, false));
        }

        var done = new HashSet<int>();
        for (var i = 0; i < ends.Count; i++)
        {
            if (done.Contains(i)) continue;
            var group = new List<int> { i };
            for (var j = i + 1; j < ends.Count; j++)
                if (!done.Contains(j) && Geometry2D.Distance(ends[i].World, ends[j].World) <= JoinTolerance)
                    group.Add(j);
            foreach (var g in group) done.Add(g);
            if (group.Count < 3) continue;

            var corners = new List<Point>();
            FloorplanWall? thickest = null;
            foreach (var g in group)
            {
                var (_, wall, atStart) = ends[g];
                var o = outlines[wall]!;
                if (atStart) { corners.Add(o[0]); corners.Add(o[3]); }
                else { corners.Add(o[1]); corners.Add(o[2]); }
                if (!wall.IsOpening && (thickest is null || WallThickness(wall, view) > WallThickness(thickest, view)))
                    thickest = wall;
            }

            if (thickest is null) continue; // only doors/windows meet here: leave it open
            var hull = ConvexHull(corners);
            if (hull.Count < 3) continue;
            var brush = ColorParser.TryParse(thickest.Color, out var c)
                ? new SolidColorBrush(c)
                : thickest.BarrierType == "Primary" ? pal.WallPrimary : pal.Wall;
            ctx.DrawGeometry(brush, null, Polygon(hull));
        }
    }

    /// <summary>Convex hull (Andrew's monotone chain), counter-clockwise.</summary>
    internal static List<Point> ConvexHull(IEnumerable<Point> points)
    {
        var pts = points.Distinct().OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
        if (pts.Count < 3) return pts;
        var hull = new List<Point>();
        for (var pass = 0; pass < 2; pass++)
        {
            var start = hull.Count;
            foreach (var p in pass == 0 ? pts : Enumerable.Reverse(pts))
            {
                while (hull.Count >= start + 2 && Cross(hull[^1] - hull[^2], p - hull[^2]) <= 0)
                    hull.RemoveAt(hull.Count - 1);
                hull.Add(p);
            }
            hull.RemoveAt(hull.Count - 1);
        }
        return hull;
    }

    /// <summary>Intersection of the lines p1 + s·d1 and p2 + s·d2 (null when parallel).</summary>
    private static Point? Intersect(Point p1, Vector d1, Point p2, Vector d2)
    {
        var den = Cross(d1, d2);
        if (Math.Abs(den) < 1e-9) return null;
        var s = Cross(p2 - p1, d2) / den;
        return p1 + d1 * s;
    }

    /// <summary>A barrier label on screen: centre, size (unrotated) and clockwise angle in degrees.</summary>
    public readonly record struct LabelGeometry(string Text, Point Center, Size Size, double Angle);

    public static string WallLabelText(FloorplanWall w) =>
        (w.Name ?? "Barrier") + (string.IsNullOrWhiteSpace(w.Thickness) ? "" : $"  ({w.Thickness} {w.Material})");

    /// <summary>
    /// Where a wall's label is drawn: at its stored offset from the wall's midpoint, or by default
    /// just beside the wall on the side of its left-hand normal.
    /// </summary>
    public static LabelGeometry WallLabel(FloorplanWall w, FloorplanView view)
    {
        var text = WallLabelText(w);
        var t = Text(text, 11, Brushes.Black, true);
        var size = new Size(t.Width + 8, t.Height + 2);

        Point center;
        if (w.HasCustomLabelPosition)
        {
            center = view.ToScreen(new Point(w.Midpoint.X + w.LabelOffsetX!.Value, w.Midpoint.Y + w.LabelOffsetY!.Value));
        }
        else
        {
            var a = view.ToScreen(w.Start);
            var b = view.ToScreen(w.End);
            var mid = new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2);
            double dx = b.X - a.X, dy = b.Y - a.Y;
            var len = Math.Sqrt(dx * dx + dy * dy);
            var n = len > 0.1 ? new Vector(-dy / len, dx / len) : new Vector(0, -1);
            center = mid + n * (WallThickness(w, view) / 2 + 12);
        }

        return new LabelGeometry(text, center, size, w.LabelRotation);
    }

    /// <summary>True when a screen point is on the label (in its rotated frame, with a little slack).</summary>
    public static bool LabelContains(LabelGeometry g, Point screen, double slack = 3)
    {
        var local = Rotate(screen - g.Center, -g.Angle);
        return Math.Abs(local.X) <= g.Size.Width / 2 + slack && Math.Abs(local.Y) <= g.Size.Height / 2 + slack;
    }

    /// <summary>Screen position of a label's rotate handle (above its top edge).</summary>
    public static Point LabelRotateHandle(LabelGeometry g) =>
        g.Center + Rotate(new Vector(0, -g.Size.Height / 2 - 14), g.Angle);

    public static Vector Rotate(Vector v, double degrees)
    {
        var a = degrees * Math.PI / 180;
        return new Vector(v.X * Math.Cos(a) - v.Y * Math.Sin(a), v.X * Math.Sin(a) + v.Y * Math.Cos(a));
    }

    public static void DrawTagAt(DrawingContext ctx, FloorplanPalette pal, Point center, string text) =>
        DrawTag(ctx, pal, center, text);

    private static void DrawTag(DrawingContext ctx, FloorplanPalette pal, Point center, string text, bool bold = false)
    {
        var t = Text(text, 11, pal.Text, bold);
        var r = new Rect(center.X - t.Width / 2 - 4, center.Y - t.Height / 2 - 1, t.Width + 8, t.Height + 2);
        ctx.DrawRectangle(pal.LabelBackground, null, r, 3, 3);
        ctx.DrawText(t, new Point(r.X + 4, r.Y + 1));
    }

    private static void DrawLabelBlock(DrawingContext ctx, FloorplanPalette pal, Point center, string[] lines,
        double maxWidth, bool bold)
    {
        if (lines.Length == 0 || maxWidth < 30) return;
        var texts = lines.Select((l, i) =>
        {
            var t = Text(l, i == 0 ? 13 : 11, i == 0 ? pal.Text : pal.TextMuted, bold && i == 0);
            t.MaxTextWidth = maxWidth;
            t.Trimming = TextTrimming.CharacterEllipsis;
            t.MaxLineCount = 1;
            return t;
        }).ToArray();
        var total = texts.Sum(t => t.Height);
        var y = center.Y - total / 2;
        foreach (var t in texts)
        {
            ctx.DrawText(t, new Point(center.X - t.Width / 2, y));
            y += t.Height;
        }
    }

    private static FormattedText Text(string s, double size, IBrush brush, bool bold) =>
        new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            bold ? new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold) : Font, size, brush);

    /// <summary>
    /// Renders the floorplan to a print-friendly bitmap fitted to its content, for the design's
    /// floorplan image. Returns null when there is nothing to draw.
    /// </summary>
    public static RenderTargetBitmap? RenderToBitmap(FloorplanModel model, IImage? underlay, int width = 1800, int height = 1200,
        bool showGrid = true, IReadOnlyList<FloorplanMarker>? markers = null)
    {
        var content = ContentBounds(model, underlay);
        if (content is null) return null;
        // Render at 2x scale: the drawing is laid out on a half-size logical canvas so labels,
        // line widths and the scale bar stay legible when the image is shown or printed small.
        var c = content.Value.Inflate(1.2);
        double lw = width / 2.0, lh = height / 2.0;
        var scale = Math.Min(lw / c.Width, lh / c.Height);
        var offset = new Vector((lw - c.Width * scale) / 2 - c.X * scale, (lh - c.Height * scale) / 2 - c.Y * scale);
        var view = new FloorplanView(scale, offset, new Size(lw, lh));

        var bmp = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
        using (var ctx = bmp.CreateDrawingContext())
        using (ctx.PushTransform(Matrix.CreateScale(2, 2)))
        {
            Render(ctx, model, view, FloorplanPalette.Print, underlay, null, showDistances: true, readOnly: true, drawGrid: showGrid);
            FloorplanMarkerRenderer.Render(ctx, markers, view, FloorplanPalette.Print, null);
        }

        return bmp;
    }
}
