using System;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Olympus_2.Models.SimMed;

namespace Olympus_2.Controls;

/// <summary>
/// The Sim Med score: one lane per <see cref="SimEventLane"/> (phase, A to E, drugs, bleeding, decisions) running left
/// to right past a "now" line. Events of the run sit behind it (assessed findings as open diamonds, team decisions as
/// squares, the rest as dots), scheduled steps and the next timed phase change ahead of it. Compact (the score strip)
/// draws no text beside the marks. Drawing only; the owner bumps <see cref="Version"/> to redraw.
/// </summary>
public sealed class SimScoreView : Control
{
    /// <summary>Seconds shown behind and ahead of the now line.</summary>
    public const double PastSeconds = 360, FutureSeconds = 240;

    public static readonly StyledProperty<PatientPhysiology?> PhysiologyProperty =
        AvaloniaProperty.Register<SimScoreView, PatientPhysiology?>(nameof(Physiology));
    public static readonly StyledProperty<long> VersionProperty = AvaloniaProperty.Register<SimScoreView, long>(nameof(Version));
    public static readonly StyledProperty<bool> CompactProperty = AvaloniaProperty.Register<SimScoreView, bool>(nameof(Compact));
    public static readonly StyledProperty<IBrush?> LaneBrushProperty = AvaloniaProperty.Register<SimScoreView, IBrush?>(nameof(LaneBrush));
    public static readonly StyledProperty<IBrush?> TextBrushProperty = AvaloniaProperty.Register<SimScoreView, IBrush?>(nameof(TextBrush));
    public static readonly StyledProperty<IBrush?> AccentBrushProperty = AvaloniaProperty.Register<SimScoreView, IBrush?>(nameof(AccentBrush));
    public static readonly StyledProperty<IBrush?> WarningBrushProperty = AvaloniaProperty.Register<SimScoreView, IBrush?>(nameof(WarningBrush));
    public static readonly StyledProperty<IBrush?> DangerBrushProperty = AvaloniaProperty.Register<SimScoreView, IBrush?>(nameof(DangerBrush));

    static SimScoreView()
    {
        AffectsRender<SimScoreView>(PhysiologyProperty, VersionProperty, CompactProperty, LaneBrushProperty, TextBrushProperty,
            AccentBrushProperty, WarningBrushProperty, DangerBrushProperty);
    }

    public PatientPhysiology? Physiology { get => GetValue(PhysiologyProperty); set => SetValue(PhysiologyProperty, value); }
    public long Version { get => GetValue(VersionProperty); set => SetValue(VersionProperty, value); }
    public bool Compact { get => GetValue(CompactProperty); set => SetValue(CompactProperty, value); }
    public IBrush? LaneBrush { get => GetValue(LaneBrushProperty); set => SetValue(LaneBrushProperty, value); }
    public IBrush? TextBrush { get => GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }
    public IBrush? AccentBrush { get => GetValue(AccentBrushProperty); set => SetValue(AccentBrushProperty, value); }
    public IBrush? WarningBrush { get => GetValue(WarningBrushProperty); set => SetValue(WarningBrushProperty, value); }
    public IBrush? DangerBrush { get => GetValue(DangerBrushProperty); set => SetValue(DangerBrushProperty, value); }

    private static readonly SimEventLane[] Lanes =
    [
        SimEventLane.Phase, SimEventLane.A, SimEventLane.B, SimEventLane.C, SimEventLane.D, SimEventLane.E,
        SimEventLane.Drugs, SimEventLane.Bleeding, SimEventLane.Decisions,
    ];

    private static string LaneName(SimEventLane lane) => lane switch
    {
        SimEventLane.Phase => "Phase",
        SimEventLane.Drugs => "Drugs",
        SimEventLane.Bleeding => "Bleeding",
        SimEventLane.Decisions => "Decisions",
        _ => lane.ToString(),
    };

    /// <summary>The x of <paramref name="seconds"/> with the now line at <paramref name="nowX"/>.</summary>
    internal static double X(double seconds, double now, double nowX, double pixelsPerSecond) => nowX + (seconds - now) * pixelsPerSecond;

    public override void Render(DrawingContext context)
    {
        var b = Bounds;
        if (b.Width < 80 || b.Height < 40) return;
        var text = TextBrush ?? Brushes.Gray;
        var accent = AccentBrush ?? Brushes.Teal;
        var compact = Compact;
        var top = compact ? 2 : 18.0;
        var labelWidth = compact ? 64 : 84.0;
        var laneHeight = (b.Height - top - 2) / Lanes.Length;
        var nowX = labelWidth + (b.Width - labelWidth) * PastSeconds / (PastSeconds + FutureSeconds);
        var pps = (nowX - labelWidth) / PastSeconds;
        var fontSize = compact ? Math.Clamp(laneHeight - 4, 9, 11) : 12;

        for (var i = 0; i < Lanes.Length; i++)
        {
            var y = top + i * laneHeight;
            if (i % 2 == 0 && LaneBrush is { } lane) context.FillRectangle(lane, new Rect(0, y, b.Width, laneHeight));
            Text(context, LaneName(Lanes[i]), new Point(6, y + (laneHeight - fontSize) / 2 - 2), fontSize, text);
        }

        if (Physiology is not { } p) return;
        var now = p.Seconds;
        var grid = new Pen(text, 0.5, new DashStyle([2, 4], 0));
        if (!compact)
            for (var m = -6; m <= 4; m++)
            {
                var x = nowX + m * 60 * pps;
                if (x < labelWidth || x > b.Width) continue;
                context.DrawLine(grid, new Point(x, top), new Point(x, b.Height));
                Text(context, m == 0 ? "now" : (m > 0 ? "+" : "") + m + " min", new Point(x + 3, 1), 11, text);
            }

        using (context.PushClip(new Rect(labelWidth, 0, b.Width - labelWidth, b.Height)))
        {
            // One label per stretch of a lane: a mark close after a labelled one keeps its dot but not its text.
            var labelEnds = new double[Lanes.Length];
            Array.Fill(labelEnds, double.NegativeInfinity);
            foreach (var e in p.Events)
            {
                var x = X(e.Seconds, now, nowX, pps);
                if (x < labelWidth - 8) continue;
                var i = Array.IndexOf(Lanes, e.Lane);
                if (i < 0) continue;
                var y = top + i * laneHeight + laneHeight / 2;
                var brush = e.Kind switch
                {
                    SimEventKind.Danger => DangerBrush ?? Brushes.Red,
                    SimEventKind.Warning => WarningBrush ?? Brushes.Orange,
                    _ => accent,
                };
                var r = compact ? Math.Min(3.5, laneHeight / 3) : 5;
                switch (e.Kind)
                {
                    case SimEventKind.Assessed:
                        var diamond = new StreamGeometry();
                        using (var g = diamond.Open())
                        {
                            g.BeginFigure(new Point(x, y - r), false);
                            g.LineTo(new Point(x + r, y));
                            g.LineTo(new Point(x, y + r));
                            g.LineTo(new Point(x - r, y));
                            g.EndFigure(true);
                        }
                        context.DrawGeometry(null, new Pen(brush, 1.5), diamond);
                        break;
                    case SimEventKind.TeamDecision:
                        context.FillRectangle(brush, new Rect(x - r, y - r, 2 * r, 2 * r));
                        break;
                    default:
                        context.DrawEllipse(brush, null, new Point(x, y), r, r);
                        break;
                }
                if (!compact && x > labelEnds[i])
                {
                    Text(context, Short(e.Text), new Point(x + 8, y - 8), 11, text);
                    labelEnds[i] = x + 160;
                }
            }

            var dashed = new Pen(accent, 1.5, new DashStyle([2, 2], 0));
            foreach (var s in p.Scheduled)
            {
                var x = X(s.At, now, nowX, pps);
                if (x > b.Width) continue;
                var lane = s.Label.StartsWith("Complication", StringComparison.Ordinal) ? SimEventLane.C
                    : s.Label.StartsWith("Rhythm", StringComparison.Ordinal) ? SimEventLane.C : SimEventLane.Phase;
                var y = top + Array.IndexOf(Lanes, lane) * laneHeight + laneHeight / 2;
                context.DrawRectangle(null, dashed, new Rect(x - 5, y - 5, 10, 10));
                if (!compact) Text(context, Short(s.Label), new Point(x + 8, y - 8), 11, accent);
            }

            if (p.Scenario is { } run && run.NextTimedTrigger(now) is { } next)
            {
                var x = X(now + next.InSeconds, now, nowX, pps);
                var y = top + laneHeight / 2;
                var warn = WarningBrush ?? Brushes.Orange;
                context.DrawLine(new Pen(warn, 1.5), new Point(x, y - 6), new Point(x, y + 6));
                if (!compact) Text(context, "auto: " + next.PhaseName, new Point(x + 6, y - 8), 11, warn);
            }
        }
        context.DrawLine(new Pen(accent, 2), new Point(nowX, top), new Point(nowX, b.Height));
    }

    private static string Short(string s) => s.Length > 26 ? s[..25] + "…" : s;

    private static void Text(DrawingContext context, string s, Point at, double size, IBrush brush)
    {
        var ft = new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, size, brush);
        context.DrawText(ft, at);
    }
}
