using System;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Olympus_2.Models.SimMed;

namespace Olympus_2.Controls;

/// <summary>
/// A scenario's phase map (SMD.09): phases as boxes left to right, timed triggers as dashed arrows and action triggers as solid
/// ones, each with its label. A phase no trigger reaches is outlined in the warning colour; an end phase is marked "End".
/// Drawing only, from a <see cref="PhaseMap"/>.
/// </summary>
public sealed class PhaseMapView : Control
{
    public const double BoxWidth = 150, BoxHeight = 44, ColumnGap = 90, RowGap = 26;

    public static readonly StyledProperty<PhaseMap?> MapProperty = AvaloniaProperty.Register<PhaseMapView, PhaseMap?>(nameof(Map));
    public static readonly StyledProperty<IBrush?> TextBrushProperty = AvaloniaProperty.Register<PhaseMapView, IBrush?>(nameof(TextBrush));
    public static readonly StyledProperty<IBrush?> MutedBrushProperty = AvaloniaProperty.Register<PhaseMapView, IBrush?>(nameof(MutedBrush));
    public static readonly StyledProperty<IBrush?> BoxBrushProperty = AvaloniaProperty.Register<PhaseMapView, IBrush?>(nameof(BoxBrush));
    public static readonly StyledProperty<IBrush?> LineBrushProperty = AvaloniaProperty.Register<PhaseMapView, IBrush?>(nameof(LineBrush));
    public static readonly StyledProperty<IBrush?> AccentBrushProperty = AvaloniaProperty.Register<PhaseMapView, IBrush?>(nameof(AccentBrush));
    public static readonly StyledProperty<IBrush?> WarningBrushProperty = AvaloniaProperty.Register<PhaseMapView, IBrush?>(nameof(WarningBrush));

    static PhaseMapView()
    {
        AffectsRender<PhaseMapView>(MapProperty, TextBrushProperty, MutedBrushProperty, BoxBrushProperty, LineBrushProperty, AccentBrushProperty,
            WarningBrushProperty);
        AffectsMeasure<PhaseMapView>(MapProperty);
    }

    public PhaseMap? Map { get => GetValue(MapProperty); set => SetValue(MapProperty, value); }
    public IBrush? TextBrush { get => GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }
    public IBrush? MutedBrush { get => GetValue(MutedBrushProperty); set => SetValue(MutedBrushProperty, value); }
    public IBrush? BoxBrush { get => GetValue(BoxBrushProperty); set => SetValue(BoxBrushProperty, value); }
    public IBrush? LineBrush { get => GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }
    public IBrush? AccentBrush { get => GetValue(AccentBrushProperty); set => SetValue(AccentBrushProperty, value); }
    public IBrush? WarningBrush { get => GetValue(WarningBrushProperty); set => SetValue(WarningBrushProperty, value); }

    /// <summary>The height a map needs (for the page to size the control).</summary>
    public static double HeightFor(PhaseMap map) => map.Rows == 0 ? 0 : map.Rows * (BoxHeight + RowGap) + 8;

    protected override Size MeasureOverride(Size availableSize)
    {
        var map = Map ?? PhaseMap.Empty;
        return new Size(map.Columns * (BoxWidth + ColumnGap), HeightFor(map));
    }

    private static Rect Box(PhaseMapNode n) =>
        new(n.Column * (BoxWidth + ColumnGap), 4 + n.Row * (BoxHeight + RowGap), BoxWidth, BoxHeight);

    public override void Render(DrawingContext context)
    {
        if (Map is not { } map || map.Nodes.Count == 0) return;
        var text = TextBrush ?? Brushes.Black;
        var muted = MutedBrush ?? Brushes.Gray;
        var line = LineBrush ?? Brushes.Gray;
        var accent = AccentBrush ?? line;
        var boxes = map.Nodes.ToDictionary(n => n.Phase, Box);

        foreach (var e in map.Edges)
        {
            var from = boxes[e.From];
            var to = boxes[e.To];
            var pen = new Pen(e.IsTimed ? line : accent, 1.5, e.IsTimed ? new DashStyle([4, 3], 0) : null);
            Point a, b;
            if (e.From == e.To)
            {
                // A phase that moves on to itself: a small loop over the box.
                a = new Point(from.Right - 30, from.Top);
                b = new Point(from.Right - 10, from.Top);
                var loop = new StreamGeometry();
                using (var g = loop.Open())
                {
                    g.BeginFigure(a, false);
                    g.CubicBezierTo(a + new Point(0, -18), b + new Point(0, -18), b);
                    g.EndFigure(false);
                }
                context.DrawGeometry(null, pen, loop);
                Label(context, e.Label, new Point(a.X - 10, from.Top - 30), muted, 10);
                continue;
            }

            var forward = to.Left > from.Left;
            a = forward ? new Point(from.Right, from.Center.Y) : new Point(from.Center.X, from.Bottom);
            b = forward ? new Point(to.Left, to.Center.Y) : new Point(to.Center.X, to.Bottom);
            var geometry = new StreamGeometry();
            using (var g = geometry.Open())
            {
                g.BeginFigure(a, false);
                if (forward) g.CubicBezierTo(new Point((a.X + b.X) / 2, a.Y), new Point((a.X + b.X) / 2, b.Y), b);
                else g.CubicBezierTo(a + new Point(0, 30), b + new Point(0, 30), b);
                g.EndFigure(false);
            }
            context.DrawGeometry(null, pen, geometry);
            Arrowhead(context, pen.Brush!, b, forward ? new Vector(1, 0) : new Vector(0, -1));
            var mid = forward ? new Point((a.X + b.X) / 2 - 30, (a.Y + b.Y) / 2 - 14) : new Point((a.X + b.X) / 2 - 30, Math.Max(a.Y, b.Y) + 18);
            Label(context, e.Label, mid, muted, 10);
        }

        foreach (var n in map.Nodes)
        {
            var r = boxes[n.Phase];
            var border = new Pen(n.IsReachable ? line : WarningBrush ?? line, n.IsReachable ? 1 : 2);
            context.DrawRectangle(BoxBrush, border, r, 6, 6);
            Label(context, $"{n.Phase + 1} {Trim(n.Name)}", new Point(r.Left + 8, r.Top + 6), text, 12, BoxWidth - 16);
            var note = !n.IsReachable ? "Not reached" : n.IsEnd ? "End" : "";
            if (note.Length > 0) Label(context, note, new Point(r.Left + 8, r.Top + 24), n.IsReachable ? muted : WarningBrush ?? muted, 10);
        }
    }

    private static string Trim(string s) => s.Length > 18 ? s[..17] + "…" : s;

    private static void Arrowhead(DrawingContext context, IBrush brush, Point tip, Vector direction)
    {
        var back = tip - direction * 8;
        var side = new Vector(-direction.Y, direction.X) * 4;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(tip, true);
            c.LineTo(back + side);
            c.LineTo(back - side);
            c.EndFigure(true);
        }
        context.DrawGeometry(brush, null, g);
    }

    private static void Label(DrawingContext context, string s, Point at, IBrush brush, double size, double maxWidth = 0)
    {
        var f = new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, size, brush);
        if (maxWidth > 0) f.MaxTextWidth = maxWidth;
        f.MaxLineCount = 1;
        context.DrawText(f, at);
    }
}
