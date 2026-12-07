using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.Controls;

/// <summary>
/// Occupied areas of any shape. The Area tool drags a rectangle, or clicks corner by corner (click the first
/// corner, double-click or press Enter to finish; Backspace takes a corner back, Esc cancels). A selected area
/// shows its corners and a "+" on every edge: drag a corner to move it (a rectangle's corners resize it; hold
/// Alt to move just that corner), drag a "+" to add a corner, double-click a corner or drop it on a neighbour to
/// remove it.
/// </summary>
public partial class FloorplanCanvas
{
    private List<Point>? _zoneDraft;   // corners of an area being drawn by clicks
    private int _dragVertex;           // corner of _dragZone being dragged (DragMode.ZoneVertex)

    /// <summary>True while an area is being drawn corner by corner.</summary>
    public bool IsDrawingZone => _zoneDraft is not null;

    /// <summary>The corners placed so far while drawing an area by clicks (empty otherwise).</summary>
    public IReadOnlyList<Point> ZoneDraftCorners => _zoneDraft ?? (IReadOnlyList<Point>)System.Array.Empty<Point>();

    /// <summary>A click with the Area tool while drawing: adds a corner, or finishes on the first corner or a double-click.</summary>
    private bool HandleZoneDraftPress(Point world, PointerPressedEventArgs e)
    {
        if (_zoneDraft is not { } draft) return false;
        var p = Snap(world, null);
        if (e.ClickCount >= 2 || (draft.Count >= 3 && NearScreen(draft[0], ToScreen(world), HandleRadius + 4)))
        {
            FinishZoneDraft();
        }
        else if (draft.Count == 0 || Geometry2D.Distance(draft[^1], p) > 1e-6)
        {
            draft.Add(p);
        }

        e.Handled = true;
        InvalidateVisual();
        return true;
    }

    private void StartZoneDraft(Point first)
    {
        _zoneDraft = new List<Point> { first };
        InvalidateVisual();
    }

    /// <summary>Makes the area from the corners clicked so far (three or more, enclosing some floor); otherwise drops them.</summary>
    public void FinishZoneDraft()
    {
        var draft = _zoneDraft;
        _zoneDraft = null;
        InvalidateVisual();
        if (Model is null || draft is null || draft.Count < 3 || Polygon2D.Area(draft) < 0.01) return;

        var zone = new FloorplanZone { Name = TextTools.NextNumbered("Area", Model.Zones.Select(z => z.Name), Model.Zones.Count + 1) };
        zone.SetCorners(draft);
        Model.Zones.Add(zone);
        SelectedItem = zone;
    }

    public void CancelZoneDraft()
    {
        if (_zoneDraft is null) return;
        _zoneDraft = null;
        InvalidateVisual();
    }

    /// <summary>Enter finishes the area being drawn, Esc cancels it, Backspace takes back the last corner.</summary>
    private bool HandleZoneDraftKey(KeyEventArgs e)
    {
        if (_zoneDraft is not { } draft) return false;
        switch (e.Key)
        {
            case Key.Enter:
                FinishZoneDraft();
                return true;
            case Key.Escape:
                CancelZoneDraft();
                return true;
            case Key.Back or Key.Delete:
                draft.RemoveAt(draft.Count - 1);
                if (draft.Count == 0) _zoneDraft = null;
                InvalidateVisual();
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Presses on the selected area's handles: corners (move, or resize a rectangle) and the "+" on each edge
    /// (add a corner). A double-click on a corner of a shaped area removes it.
    /// </summary>
    private bool BeginZoneHandleDrag(FloorplanZone z, Point screen, PointerPressedEventArgs e)
    {
        var corners = z.Corners();
        for (var i = 0; i < corners.Length; i++)
        {
            if (!NearScreen(corners[i], screen, HandleRadius + 3)) continue;
            _dragZone = z;
            if (e.ClickCount >= 2 && z.IsPolygon)
            {
                RemoveZoneCorner(z, i);
                _dragZone = null;
                e.Handled = true;
                InvalidateVisual();
                return true;
            }

            if (!z.IsPolygon && (e.KeyModifiers & KeyModifiers.Alt) == 0)
            {
                _dragCorner = i;
                BeginDrag(DragMode.ZoneCorner, e);
                return true;
            }

            if (!z.IsPolygon) z.SetCorners(corners);
            _dragVertex = i;
            BeginDrag(DragMode.ZoneVertex, e);
            return true;
        }

        var mids = FloorplanRenderer.ZoneEdgeMidpoints(z);
        for (var i = 0; i < mids.Length; i++)
        {
            if (!NearScreen(mids[i], screen, HandleRadius + 2)) continue;
            var list = corners.ToList();
            list.Insert(i + 1, mids[i]);
            z.SetCorners(list);
            _dragZone = z;
            _dragVertex = i + 1;
            BeginDrag(DragMode.ZoneVertex, e);
            return true;
        }

        return false;
    }

    /// <summary>Moves the dragged corner, snapping to wall ends, other areas' corners and the grid. Shift keeps the edge from the previous corner square or at 45°.</summary>
    private void DragZoneVertex(Point world, bool shift)
    {
        if (_dragZone is not { } z) return;
        var corners = z.Corners();
        if (_dragVertex < 0 || _dragVertex >= corners.Length) return;
        var p = Snap(world, null);
        if (shift) p = Orthogonal(corners[(_dragVertex - 1 + corners.Length) % corners.Length], p);
        corners[_dragVertex] = p;
        z.SetCorners(corners);
    }

    /// <summary>A corner dropped onto a neighbour, or into a straight line with its neighbours, is removed.</summary>
    private void EndZoneVertexDrag()
    {
        if (_dragZone is not { IsPolygon: true } z) return;
        var c = z.Corners();
        if (c.Length <= 3 || _dragVertex < 0 || _dragVertex >= c.Length) return;
        var p = c[_dragVertex];
        var prev = c[(_dragVertex - 1 + c.Length) % c.Length];
        var next = c[(_dragVertex + 1) % c.Length];
        if (NearScreen(prev, ToScreen(p), 4) || NearScreen(next, ToScreen(p), 4)
            || Geometry2D.DistanceToSegment(p, prev, next) < 0.005)
            RemoveZoneCorner(z, _dragVertex);
    }

    private static void RemoveZoneCorner(FloorplanZone z, int index)
    {
        var list = z.Corners().ToList();
        if (list.Count <= 3) return;
        list.RemoveAt(index);
        z.SetCorners(list);
    }

    /// <summary>The Fill tool: an area following the barriers around the clicked point, or a note on the plan when it isn't closed in.</summary>
    private void FillZoneAt(Point world)
    {
        if (Model is null) return;
        _fillNotice = null;
        if (FloorplanZoneFill.Trace(Model, world) is not { } outline)
        {
            _fillNotice = (world, Model.Walls.Count == 0
                ? "Draw the barriers first: Fill follows the walls around the point you click."
                : "No closed room here: the fill would leak through a gap in the barriers. Close the gap, or draw the corners with the Area tool.");
            InvalidateVisual();
            return;
        }

        var zone = new FloorplanZone { Name = TextTools.NextNumbered("Area", Model.Zones.Select(z => z.Name), Model.Zones.Count + 1) };
        zone.SetCorners(outline);
        Model.Zones.Add(zone);
        SelectedItem = zone;
        InvalidateVisual();
    }

    private (Point At, string Text)? _fillNotice;

    private void DrawFillNotice(DrawingContext ctx, FloorplanPalette palette)
    {
        if (_fillNotice is not { } n || Tool != FloorplanTool.ZoneFill) return;
        var text = new FormattedText(n.Text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            Typeface.Default, 12, palette.Text) { MaxTextWidth = 280 };
        var s = ToScreen(n.At);
        var box = new Rect(s.X + 12, s.Y + 12, text.Width + 16, text.Height + 10);
        ctx.DrawRectangle(palette.Background, new Pen(palette.Accent, 1), box, 4, 4);
        ctx.DrawText(text, new Point(box.X + 8, box.Y + 5));
    }

    private bool NearScreen(Point world, Point screen, double pixels) => Geometry2D.Distance(ToScreen(world), screen) <= pixels;

    private void DrawZoneDraft(DrawingContext ctx, FloorplanPalette palette)
    {
        if (_zoneDraft is not { Count: > 0 } draft) return;
        var closing = draft.Count >= 3 && _hoverWorld is { } h && NearScreen(draft[0], ToScreen(h), HandleRadius + 4);
        FloorplanRenderer.DrawZoneDraft(ctx, palette, new FloorplanView(_scale, _offset, Bounds.Size), draft, _hoverWorld, closing);
    }
}
