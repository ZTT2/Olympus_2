using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// Draws the formula graph of a suite (redesign C1, stage 3): four lanes (typed page values, calculated page values, tests, tests that
/// read other tests), a node per item and a curve per "is read by" edge. The selected node and its edges are drawn in the primary
/// colour, its neighbours with a primary border. A click selects a node (<see cref="SelectedId"/>, two-way).
/// </summary>
public sealed class FormulaGraphCanvas : Control
{
    /// <summary>The graph to draw.</summary>
    public static readonly StyledProperty<SuiteFormulaGraph?> GraphProperty =
        AvaloniaProperty.Register<FormulaGraphCanvas, SuiteFormulaGraph?>(nameof(Graph));

    /// <summary>The id of the selected node, or null.</summary>
    public static readonly StyledProperty<string?> SelectedIdProperty =
        AvaloniaProperty.Register<FormulaGraphCanvas, string?>(nameof(SelectedId), defaultBindingMode: BindingMode.TwoWay);

    private const double NodeHeight = 30;
    private const double NodeGap = 8;
    private const double HeaderHeight = 28;
    private const double LaneGap = 48;
    private const double MinLaneWidth = 180;
    private static readonly string[] LaneTitles = { "Typed by the physicist", "Calculated on a page", "Tests", "Tests that read tests" };

    private readonly Dictionary<string, Rect> _boxes = new(StringComparer.Ordinal);

    static FormulaGraphCanvas()
    {
        AffectsMeasure<FormulaGraphCanvas>(GraphProperty);
        AffectsRender<FormulaGraphCanvas>(GraphProperty, SelectedIdProperty);
    }

    /// <summary>Creates the canvas.</summary>
    public FormulaGraphCanvas()
    {
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    /// <inheritdoc cref="GraphProperty"/>
    public SuiteFormulaGraph? Graph { get => GetValue(GraphProperty); set => SetValue(GraphProperty, value); }

    /// <inheritdoc cref="SelectedIdProperty"/>
    public string? SelectedId { get => GetValue(SelectedIdProperty); set => SetValue(SelectedIdProperty, value); }

    /// <summary>Where each node was drawn (for tests and for scrolling a node into view).</summary>
    public IReadOnlyDictionary<string, Rect> Boxes
    {
        get
        {
            LayOut();
            return _boxes;
        }
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        var tallest = Graph?.Nodes.GroupBy(n => n.Lane).Select(g => g.Count()).DefaultIfEmpty(0).Max() ?? 0;
        // Wide enough for every lane in use; a narrow panel scrolls sideways instead of squeezing the names.
        var needed = Lanes().Count * (MinLaneWidth + LaneGap) - LaneGap;
        var width = double.IsInfinity(availableSize.Width) ? needed : Math.Max(needed, availableSize.Width);
        return new Size(width, HeaderHeight + tallest * (NodeHeight + NodeGap) + NodeGap);
    }

    /// <summary>
    /// Keyboard: Up and Down move to the node above or below in the same lane, Left and Right to the nearest node in the next lane
    /// (nothing selected: the first node), so the graph and its side panel work without a mouse.
    /// </summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.KeyModifiers != KeyModifiers.None) return;
        if (e.Key is not (Key.Up or Key.Down or Key.Left or Key.Right)) return;
        // The boxes come from the graph and the size, not from the last frame: a key that arrives before a frame is drawn still works.
        LayOut();
        if (_boxes.Count == 0) return;
        var current = SelectedId is { } id && _boxes.TryGetValue(id, out var box) ? box : (Rect?)null;
        string? next;
        if (current is not { } c) next = _boxes.OrderBy(b => b.Value.X).ThenBy(b => b.Value.Y).First().Key;
        else
        {
            var candidates = e.Key switch
            {
                Key.Up => _boxes.Where(b => Math.Abs(b.Value.X - c.X) < 1 && b.Value.Y < c.Y).OrderByDescending(b => b.Value.Y),
                Key.Down => _boxes.Where(b => Math.Abs(b.Value.X - c.X) < 1 && b.Value.Y > c.Y).OrderBy(b => b.Value.Y),
                Key.Left => _boxes.Where(b => b.Value.X < c.X - 1).OrderByDescending(b => b.Value.X).ThenBy(b => Math.Abs(b.Value.Y - c.Y)),
                _ => _boxes.Where(b => b.Value.X > c.X + 1).OrderBy(b => b.Value.X).ThenBy(b => Math.Abs(b.Value.Y - c.Y))
            };
            next = candidates.Select(b => b.Key).FirstOrDefault();
        }
        if (next is null) return;
        SetCurrentValue(SelectedIdProperty, next);
        if (_boxes.TryGetValue(next, out var target)) RaiseEvent(new RequestBringIntoViewEventArgs { RoutedEvent = RequestBringIntoViewEvent, TargetObject = this, TargetRect = target });
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        // A theme switch: the brushes are looked up while drawing, so draw again.
        if (change.Property.Name == "ActualThemeVariant") InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        LayOut();
        var at = e.GetPosition(this);
        foreach (var (id, box) in _boxes)
            if (box.Contains(at))
            {
                SetCurrentValue(SelectedIdProperty, id);
                e.Handled = true;
                return;
            }
    }

    /// <summary>
    /// Works out where each node goes from the graph and the canvas width: lanes left to right, nodes top to bottom. Drawing, the
    /// keyboard and the mouse all use it, so none of them depends on a frame having been drawn.
    /// </summary>
    private void LayOut()
    {
        _boxes.Clear();
        if (Graph is not { } graph) return;
        var lanes = Lanes();
        if (lanes.Count == 0) return;
        var laneWidth = LaneWidth(lanes.Count);
        for (var column = 0; column < lanes.Count; column++)
        {
            var x = column * (laneWidth + LaneGap);
            var y = HeaderHeight;
            foreach (var node in graph.Nodes.Where(n => n.Lane == lanes[column]))
            {
                _boxes[node.Id] = new Rect(x, y, laneWidth, NodeHeight);
                y += NodeHeight + NodeGap;
            }
        }
    }

    private double LaneWidth(int lanes) => Math.Max(MinLaneWidth, (Bounds.Width - (lanes - 1) * LaneGap) / lanes);

    /// <summary>The lanes that hold nodes, left to right (an empty lane takes no room).</summary>
    private List<int> Lanes() => Graph?.Nodes.Select(n => n.Lane).Distinct().OrderBy(l => l).ToList() ?? new List<int>();

    private IBrush Brush(string key, IBrush fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush ? brush : fallback;

    private double Number(string key, double fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is double number && number > 0 ? number : fallback;

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        LayOut();
        if (Graph is not { } graph) return;
        var ink = Brush("ForegroundColor", Brushes.Black);
        var muted = Brush("MutedForegroundColor", Brushes.Gray);
        var line = Brush("BorderColor", Brushes.LightGray);
        var primary = Brush("PrimaryColor", Brushes.Teal);
        var card = Brush("CardBackgroundColor", Brushes.White);
        var fontSize = Number("FontSizeSmall", 12);
        var typeface = new Typeface(FontFamily.Default);

        var lanes = Lanes();
        if (lanes.Count == 0) return;
        var laneWidth = LaneWidth(lanes.Count);
        for (var column = 0; column < lanes.Count; column++)
        {
            var title = new FormattedText(LaneTitles[lanes[column]], CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, fontSize, muted);
            context.DrawText(title, new Point(column * (laneWidth + LaneGap), 4));
        }

        var selected = SelectedId;
        var neighbours = selected is null ? new HashSet<string>()
            : graph.Edges.Where(e => e.From == selected || e.To == selected).Select(e => e.From == selected ? e.To : e.From).ToHashSet(StringComparer.Ordinal);
        foreach (var (from, to) in graph.Edges.OrderBy(e => e.From == selected || e.To == selected))
        {
            if (!_boxes.TryGetValue(from, out var a) || !_boxes.TryGetValue(to, out var b)) continue;
            var hot = from == selected || to == selected;
            var geometry = new StreamGeometry();
            using (var g = geometry.Open())
            {
                if (Math.Abs(a.X - b.X) < 1)
                {
                    // Same lane (a calculated value read by another, a test read by a test): a loop out to the left, not across the boxes.
                    var start = new Point(a.Left, a.Center.Y);
                    var end = new Point(b.Left, b.Center.Y);
                    var reach = Math.Min(LaneGap - 8, 16 + Math.Abs(end.Y - start.Y) / 8);
                    g.BeginFigure(start, false);
                    g.CubicBezierTo(new Point(start.X - reach, start.Y), new Point(end.X - reach, end.Y), end);
                }
                else
                {
                    var start = new Point(a.Right, a.Center.Y);
                    var end = new Point(b.Left, b.Center.Y);
                    var bend = Math.Max(24, (end.X - start.X) / 2);
                    g.BeginFigure(start, false);
                    g.CubicBezierTo(new Point(start.X + bend, start.Y), new Point(end.X - bend, end.Y), end);
                }
                g.EndFigure(false);
            }
            context.DrawGeometry(null, new Pen(hot ? primary : line, hot ? 2 : 1), geometry);
        }

        foreach (var node in graph.Nodes)
        {
            if (!_boxes.TryGetValue(node.Id, out var box)) continue;
            var isSelected = node.Id == selected;
            var border = isSelected || neighbours.Contains(node.Id) ? primary : line;
            context.DrawRectangle(card, new Pen(border, isSelected ? 2 : 1), box, 6, 6);
            var text = new FormattedText(node.Label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, fontSize,
                node.Kind == GraphNodeKind.Test ? ink : muted)
            {
                MaxTextWidth = Math.Max(10, box.Width - 16), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis
            };
            context.DrawText(text, new Point(box.X + 8, box.Y + (box.Height - text.Height) / 2));
        }

        // The focus ring: with the keyboard on the graph, a dashed ring round the selected node (or round the graph when none is).
        if (IsFocused)
        {
            var ring = selected is not null && _boxes.TryGetValue(selected, out var focused) ? focused.Inflate(4) : new Rect(Bounds.Size).Deflate(1);
            context.DrawRectangle(null, new Pen(primary, 1.5, DashStyle.Dash), ring, 8, 8);
        }
    }
}
