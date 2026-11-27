using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Imaging;

namespace Olympus_2.ViewModels;

// Measurements drawn on a pane: each slice keeps its own annotations.
public sealed partial class ViewerPaneViewModel
{
    private readonly Dictionary<int, ObservableCollection<Annotation>> _bySlice = new();
    private Annotation? _drawing;
    private Annotation? _pendingAngle;

    [ObservableProperty] private ObservableCollection<Annotation> _annotations = new();

    /// <summary>The current slice has no measurements (the empty state in the Measurements tab).</summary>
    public bool HasNoAnnotations => Annotations.Count == 0;

    partial void OnAnnotationsChanged(ObservableCollection<Annotation>? oldValue, ObservableCollection<Annotation> newValue)
    {
        if (oldValue is not null) oldValue.CollectionChanged -= OnAnnotationCountChanged;
        newValue.CollectionChanged += OnAnnotationCountChanged;
        OnPropertyChanged(nameof(HasNoAnnotations));
    }

    private void OnAnnotationCountChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        OnPropertyChanged(nameof(HasNoAnnotations));
    [ObservableProperty] private Annotation? _selected;

    /// <summary>Raised when an annotation is added, moved, removed or re-measured, so the canvas redraws.</summary>
    public event EventHandler? AnnotationsChanged;

    /// <summary>Raised when the user finishes drawing an annotation (not for mirrored ones).</summary>
    public event EventHandler<Annotation>? AnnotationCompleted;

    /// <summary>Raised when the user moves an annotation.</summary>
    public event EventHandler<Annotation>? AnnotationMoved;

    /// <summary>Raised when an annotation is removed.</summary>
    public event EventHandler<Annotation>? AnnotationRemoved;

    public ProfileData? SelectedProfile => Selected?.Profile;

    public double? SelectedFwhm => Selected?.Fwhm;

    /// <summary>The annotations of slice <paramref name="index"/>.</summary>
    public ObservableCollection<Annotation> AnnotationsOf(int index)
    {
        if (!_bySlice.TryGetValue(index, out var list)) _bySlice[index] = list = new ObservableCollection<Annotation>();
        return list;
    }

    private void ShowAnnotationsOf(int index)
    {
        _pendingAngle = null;
        _drawing = null;
        Annotations = AnnotationsOf(index);
        if (Selected is not null && !Annotations.Contains(Selected)) Selected = null;
    }

    /// <summary>
    /// Removes everything when another series is loaded. Each removal is announced, so mirrors of these ROIs in
    /// other panes go too.
    /// </summary>
    private void ClearAnnotations()
    {
        var removed = _bySlice.Values.SelectMany(l => l).ToList();
        _bySlice.Clear();
        _pendingAngle = null;
        _drawing = null;
        Selected = null;
        foreach (var a in removed) AnnotationRemoved?.Invoke(this, a);
        if (removed.Count > 0) AnnotationsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Drops an angle that has only its first arm (on slice change, reload or a tool change).</summary>
    public void CancelPendingShape()
    {
        if (_pendingAngle is { } pending && pending.Points.Count < 3) Remove(pending);
        _pendingAngle = null;
    }

    partial void OnSelectedChanged(Annotation? oldValue, Annotation? newValue)
    {
        if (oldValue is not null) oldValue.IsSelected = false;
        if (newValue is not null) newValue.IsSelected = true;
        RaiseSelectedMeasures();
        AnnotationsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RaiseSelectedMeasures()
    {
        OnPropertyChanged(nameof(SelectedProfile));
        OnPropertyChanged(nameof(SelectedFwhm));
    }

    private static AnnotationKind? KindFor(ViewerTool tool) => tool switch
    {
        ViewerTool.Distance => AnnotationKind.Distance,
        ViewerTool.Angle => AnnotationKind.Angle,
        ViewerTool.Ellipse => AnnotationKind.Ellipse,
        ViewerTool.Rectangle => AnnotationKind.Rectangle,
        ViewerTool.Freehand => AnnotationKind.Freehand,
        ViewerTool.Profile => AnnotationKind.Profile,
        ViewerTool.Probe => AnnotationKind.Probe,
        ViewerTool.Text => AnnotationKind.Text,
        _ => null,
    };

    /// <summary>
    /// Starts drawing with a measurement tool at image position <paramref name="p"/>. An angle takes two
    /// strokes: the first draws one arm to the vertex, the next click places the end of the other arm.
    /// </summary>
    public Annotation? BeginShape(ViewerTool tool, PixelPoint p)
    {
        if (!IsFrameCurrent || KindFor(tool) is not { } kind) return null;
        if (kind == AnnotationKind.Angle && _pendingAngle is { Points.Count: 2 } pending && Annotations.Contains(pending))
        {
            pending.Points.Add(p);
            _drawing = pending;
            Remeasure(pending);
            return pending;
        }

        var a = new Annotation(kind);
        a.Points.Add(p);
        if (kind is not (AnnotationKind.Probe or AnnotationKind.Text or AnnotationKind.Freehand)) a.Points.Add(p);
        if (kind == AnnotationKind.Text) a.Label = "Note";
        Annotations.Add(a);
        _drawing = a;
        Selected = a;
        Remeasure(a, whileDrawing: true);
        return a;
    }

    /// <summary>Follows the mouse while drawing.</summary>
    public void UpdateShape(PixelPoint p)
    {
        if (_drawing is not { } a) return;
        switch (a.Kind)
        {
            case AnnotationKind.Freehand:
                if (ImageGeometry.DistancePixels(a.Points[^1], p) >= 1) a.Points.Add(p);
                break;
            case AnnotationKind.Probe or AnnotationKind.Text:
                a.Points[0] = p;
                break;
            default:
                a.Points[^1] = p;
                break;
        }
        Remeasure(a, whileDrawing: true);
    }

    /// <summary>Finishes the stroke. Shapes too small to measure are removed.</summary>
    public void EndShape(PixelPoint p)
    {
        if (_drawing is not { } a) return;
        UpdateShape(p);
        _drawing = null;

        if (a.Kind == AnnotationKind.Angle)
        {
            if (a.Points.Count == 2)
            {
                if (ImageGeometry.DistancePixels(a.Points[0], a.Points[1]) < 1) { Remove(a); return; }
                _pendingAngle = a;
                return;
            }
            _pendingAngle = null;
        }
        else if (TooSmall(a))
        {
            Remove(a);
            return;
        }
        Remeasure(a);
        AnnotationCompleted?.Invoke(this, a);
    }

    /// <summary>
    /// Drops the stroke in progress without finishing it (the pointer was lost before the release): a new shape is
    /// removed; an angle's second arm is taken back, so its first arm waits for the next click as before.
    /// </summary>
    public void CancelShape()
    {
        if (_drawing is not { } a) return;
        _drawing = null;
        if (a.Kind == AnnotationKind.Angle && ReferenceEquals(_pendingAngle, a) && a.Points.Count == 3)
        {
            a.Points.RemoveAt(2);
            Remeasure(a);
            return;
        }
        Remove(a);
    }

    private static bool TooSmall(Annotation a) => a.Kind switch
    {
        AnnotationKind.Distance or AnnotationKind.Profile => ImageGeometry.DistancePixels(a.Points[0], a.Points[1]) < 1,
        AnnotationKind.Ellipse or AnnotationKind.Rectangle =>
            Math.Abs(a.Points[0].X - a.Points[1].X) < 1 || Math.Abs(a.Points[0].Y - a.Points[1].Y) < 1,
        AnnotationKind.Freehand => a.Points.Count < 3,
        _ => false,
    };

    /// <summary>The topmost annotation within <paramref name="tolerance"/> image pixels of <paramref name="p"/>.</summary>
    public Annotation? HitTest(PixelPoint p, double tolerance)
    {
        for (var i = Annotations.Count - 1; i >= 0; i--)
        {
            var a = Annotations[i];
            if (Hits(a, p, tolerance)) return a;
        }
        return null;
    }

    private static bool Hits(Annotation a, PixelPoint p, double tol)
    {
        var pts = a.Points;
        if (pts.Count == 0) return false;
        switch (a.Kind)
        {
            case AnnotationKind.Distance or AnnotationKind.Profile or AnnotationKind.Angle:
                for (var i = 1; i < pts.Count; i++)
                    if (SegmentDistance(p, pts[i - 1], pts[i]) <= tol) return true;
                return false;
            case AnnotationKind.Probe or AnnotationKind.Text:
                return ImageGeometry.DistancePixels(p, pts[0]) <= tol * 3;
            default:
                return p.X >= pts.Min(q => q.X) - tol && p.X <= pts.Max(q => q.X) + tol
                       && p.Y >= pts.Min(q => q.Y) - tol && p.Y <= pts.Max(q => q.Y) + tol;
        }
    }

    private static double SegmentDistance(PixelPoint p, PixelPoint a, PixelPoint b)
    {
        var dx = b.X - a.X; var dy = b.Y - a.Y;
        var len2 = dx * dx + dy * dy;
        var t = len2 == 0 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2, 0, 1);
        return ImageGeometry.DistancePixels(p, new PixelPoint(a.X + t * dx, a.Y + t * dy));
    }

    /// <summary>
    /// Moves an annotation by (dx, dy) image pixels and measures it again. While dragging, pass
    /// <paramref name="final"/> = false and call <see cref="FinishMove"/> on release, so ROI statistics are
    /// computed once instead of on every mouse move.
    /// </summary>
    public void MoveAnnotation(Annotation a, double dx, double dy, bool final = true)
    {
        a.Offset(dx, dy);
        if (final) FinishMove(a);
        else Remeasure(a, whileDrawing: true);
    }

    /// <summary>Measures a moved annotation and updates its mirrors.</summary>
    public void FinishMove(Annotation a)
    {
        Remeasure(a);
        AnnotationMoved?.Invoke(this, a);
    }

    /// <summary>Puts a measurement whose move was cancelled back at <paramref name="from"/> (its points before the move) and measures it again.</summary>
    public void CancelMove(Annotation a, IReadOnlyList<PixelPoint> from)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(from);
        a.Points.Clear();
        a.Points.AddRange(from);
        Remeasure(a);
    }

    public void DeleteSelected()
    {
        if (Selected is { } a) Remove(a);
    }

    public void Remove(Annotation a)
    {
        foreach (var list in _bySlice.Values) list.Remove(a);
        if (ReferenceEquals(Selected, a)) Selected = null;
        if (ReferenceEquals(_pendingAngle, a)) _pendingAngle = null;
        AnnotationsChanged?.Invoke(this, EventArgs.Empty);
        AnnotationRemoved?.Invoke(this, a);
    }

    /// <summary>
    /// Measures <paramref name="a"/> against the frame shown and redraws. ROI statistics wait until drawing
    /// ends (<paramref name="whileDrawing"/>), and nothing is measured until the slice's own frame has arrived.
    /// </summary>
    public void Remeasure(Annotation a, bool whileDrawing = false)
    {
        if (!IsFrameCurrent || (whileDrawing && a.IsRoi)) a.ClearMeasurement();
        else a.Measure(Frame!);
        if (ReferenceEquals(a, Selected)) RaiseSelectedMeasures();
        AnnotationsChanged?.Invoke(this, EventArgs.Empty);
    }
}
