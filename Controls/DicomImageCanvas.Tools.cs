using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Olympus_2.Models.Imaging;
using Olympus_2.ViewModels;
using PixelPoint = Olympus_2.Models.Imaging.PixelPoint;

namespace Olympus_2.Controls;

// Measurement tools (left button) and annotation drawing for the DICOM image canvas.
public partial class DicomImageCanvas
{
    private Annotation? _moving;
    private List<PixelPoint>? _movedFrom;
    private PixelPoint _lastImagePoint;
    private bool _drawingShape;
    private Point? _zoomDrag;
    private ViewerPaneViewModel? _annotationSource;

    private void WatchAnnotations(ViewerPaneViewModel? pane)
    {
        if (_annotationSource is not null) _annotationSource.AnnotationsChanged -= OnAnnotationsChanged;
        if (pane is not null) pane.AnnotationsChanged += OnAnnotationsChanged;
        _annotationSource = pane;
    }

    private void OnAnnotationsChanged(object? sender, EventArgs e) => InvalidateVisual();

    private partial bool OnToolPressed(PointerPressedEventArgs e, Point at)
    {
        var pane = Pane;
        if (pane?.Frame is null) return false;
        var image = ScreenToImage(at);
        switch (Tool)
        {
            case ViewerTool.Pointer:
                var hit = pane.HitTest(image, 6 / Scale);
                pane.Selected = hit;
                if (hit is null) return OnMprPressed(e, at, pane);
                _moving = hit;
                _movedFrom = hit.Points.ToList();
                _lastImagePoint = image;
                e.Pointer.Capture(this);
                return true;
            case ViewerTool.Zoom:
                _zoomDrag = at;
                e.Pointer.Capture(this);
                return true;
            default:
                if (pane.BeginShape(Tool, image) is null) return false;
                _drawingShape = true;
                e.Pointer.Capture(this);
                return true;
        }
    }

    private partial void OnToolMoved(PointerEventArgs e, Point at)
    {
        var pane = Pane;
        if (pane is null) return;
        if (OnMprMoved(at, pane)) return;
        if (_moving is { } a)
        {
            var image = ScreenToImage(at);
            pane.MoveAnnotation(a, image.X - _lastImagePoint.X, image.Y - _lastImagePoint.Y, final: false);
            _lastImagePoint = image;
        }
        else if (_zoomDrag is { } z)
        {
            pane.SetZoom(pane.Zoom * Math.Exp(-(at.Y - z.Y) / 200), notify: true);
            _zoomDrag = at;
        }
        else if (_drawingShape)
        {
            pane.UpdateShape(ScreenToImage(at));
        }
    }

    private partial void OnToolReleased(PointerReleasedEventArgs e, Point at)
    {
        var pane = Pane;
        OnMprReleased();
        if (_drawingShape && pane is not null) pane.EndShape(ScreenToImage(at));
        if (_moving is { } moved && pane is not null) pane.FinishMove(moved);
        _drawingShape = false;
        _moving = null;
        _movedFrom = null;
        _zoomDrag = null;
        e.Pointer.Capture(null);
    }

    /// <summary>
    /// The pointer was taken away mid-drag (another window, a popup, a touch cancel), so no release will come: the
    /// stroke in progress is dropped and a measurement being moved goes back where it was. Finished measurements stay.
    /// A normal release clears the state first, so the capture it gives up cancels nothing.
    /// </summary>
    private partial void CancelTool()
    {
        var pane = Pane;
        OnMprReleased();
        if (_drawingShape) pane?.CancelShape();
        if (_moving is { } moved && _movedFrom is { } from) pane?.CancelMove(moved, from);
        _drawingShape = false;
        _moving = null;
        _movedFrom = null;
        _zoomDrag = null;
    }

    partial void DrawAnnotationsCore(DrawingContext context, ViewerPaneViewModel pane)
    {
        if (!ReferenceEquals(_annotationSource, pane)) WatchAnnotations(pane);
        // Shapes only (the text is drawn from the image text plan): unselected annotations first, then the selected one.
        foreach (var a in pane.Annotations)
            if (!ReferenceEquals(a, pane.Selected)) DrawShapes(context, a);
        if (pane.Selected is { } selected && pane.Annotations.Contains(selected)) DrawShapes(context, selected);
    }

    private void DrawShapes(DrawingContext context, Annotation a)
    {
        foreach (var primitive in OverlayLayout.Shapes(a))
        {
            var dashed = primitive is OverlayLine { Dashed: true } or OverlayEllipse { Dashed: true } or OverlayPolygon { Dashed: true };
            var pen = primitive.Highlighted
                ? (dashed ? OverlayPalette.SelectionDashed : OverlayPalette.Selection)
                : (dashed ? OverlayPalette.MeasurementDashed : OverlayPalette.Measurement);
            var under = primitive.Highlighted ? OverlayPalette.SelectionUnderStroke : OverlayPalette.MeasurementUnderStroke;
            switch (primitive)
            {
                case OverlayLine l:
                    context.DrawLine(under, ImageToScreen(l.A), ImageToScreen(l.B));
                    context.DrawLine(pen, ImageToScreen(l.A), ImageToScreen(l.B));
                    break;
                case OverlayEllipse el:
                    var ellipse = new Rect(ImageToScreen(el.TopLeft), ImageToScreen(el.BottomRight));
                    context.DrawEllipse(null, under, ellipse);
                    context.DrawEllipse(null, pen, ellipse);
                    break;
                case OverlayPolygon poly when poly.Points.Count > 1:
                    var geometry = new StreamGeometry();
                    using (var g = geometry.Open())
                    {
                        g.BeginFigure(ImageToScreen(poly.Points[0]), false);
                        for (var i = 1; i < poly.Points.Count; i++) g.LineTo(ImageToScreen(poly.Points[i]));
                        g.EndFigure(poly.Closed);
                    }
                    context.DrawGeometry(null, under, geometry);
                    context.DrawGeometry(null, pen, geometry);
                    break;
                case OverlayCross cross:
                    var c = ImageToScreen(cross.Centre);
                    foreach (var (dx, dy) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
                    {
                        var from = new Point(c.X + dx * 2, c.Y + dy * 2);
                        var to = new Point(c.X + dx * 8, c.Y + dy * 8);
                        context.DrawLine(under, from, to);
                        context.DrawLine(pen, from, to);
                    }
                    break;
            }
        }
    }
}
