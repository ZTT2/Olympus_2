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

public partial class FloorplanCanvas
{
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
                if (HandleZoneDraftPress(world, e)) break;
                var p = Snap(world, null);
                var zone = new FloorplanZone { X = p.X, Y = p.Y, Name = TextTools.NextNumbered("Area", Model.Zones.Select(z => z.Name), Model.Zones.Count + 1) };
                Model.Zones.Add(zone);
                _dragZone = zone;
                _o1 = p.X;
                _o2 = p.Y;
                SelectedItem = zone;
                BeginDrag(DragMode.NewZone, e);
                break;
            }
            case FloorplanTool.ZoneFill:
                FillZoneAt(world);
                break;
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
                    Label = NewSourceLabel(Model)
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
        if (SelectedItem is FloorplanWall lw)
        {
            var selectedLabel = FloorplanRenderer.WallLabel(lw, labelView);
            if (Geometry2D.Distance(screen, FloorplanRenderer.LabelRotateHandle(selectedLabel)) <= HandleRadius + 3)
            {
                _dragWall = lw;
                _labelCenter = labelView.ToWorld(selectedLabel.Center);
                BeginDrag(DragMode.RotateLabel, e);
                return;
            }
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

        if (SelectedItem is FloorplanZone sz && BeginZoneHandleDrag(sz, screen, e))
            return;

        // Barrier labels can be dragged anywhere; grabbing one selects its wall.
        foreach (var w in model.Walls.Reverse())
        {
            var label = FloorplanRenderer.WallLabel(w, labelView);
            if (!FloorplanRenderer.LabelContains(label, screen)) continue;
            SelectedItem = w;
            _dragWall = w;
            // Start from where the label is drawn; it only becomes a fixed offset once it is moved.
            var c = labelView.ToWorld(label.Center);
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
    }

    /// <summary>The label of a new source: the kind's name, numbered from the second source on (the first free number).</summary>
    private string NewSourceLabel(FloorplanModel model)
    {
        var name = FloorplanSourceKinds.DisplayName(NewSourceKind);
        return model.Sources.Count > 0 ? TextTools.NextNumbered(name, model.Sources.Select(s => s.Label), model.Sources.Count + 1) : name;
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
            case DragMode.ZoneVertex:
                DragZoneVertex(world, shift);
                break;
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
        if (_drag == DragMode.ZoneVertex) EndZoneVertexDrag();
        DiscardStubShape(released: true);
        EndDrag(e.Pointer);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        // Capture can be lost before the release (window deactivated, Alt+Tab, a popup opening):
        // a click-sized wall or zone must not stay in the design. Moves keep the partial result,
        // which is a whole shape.
        DiscardStubShape();
        _drag = DragMode.None;
        _dragWall = null;
        _dragZone = null;
        _dragItem = null;
    }

    /// <summary>
    /// Removes the wall or zone a new-shape drag added on press when it is still click-sized. A released click
    /// with the Area tool starts drawing an area corner by corner from that point instead.
    /// </summary>
    private void DiscardStubShape(bool released = false)
    {
        if (released && _drag == DragMode.NewZone && _dragZone is { } stub && (stub.Width < 0.05 || stub.Height < 0.05)
            && Tool == FloorplanTool.Zone)
        {
            Model?.Zones.Remove(stub);
            SelectedItem = null;
            _dragZone = null;
            StartZoneDraft(new Point(_o1, _o2));
            return;
        }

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
        if (HandleZoneDraftKey(e))
        {
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && (Tool != FloorplanTool.Select || _drag != DragMode.None))
        {
            // Only a canvas that has something to cancel takes Escape; on the Select tool it goes on to the dialog's Cancel.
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
}
