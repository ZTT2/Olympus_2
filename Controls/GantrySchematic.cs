using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;

namespace Olympus_2.Controls;

/// <summary>
/// The Instrument console's gantry schematic (plan §3.0, step 6.12d): a 2D vector drawing, front view and side view. The front view is
/// the gantry ring with the tube, fan and detector, and around it the job's stages as a ring stepper (one arc per stage, filled as the
/// stage runs, done arcs full); the state's word sits in the bore. The side view is the table under the gantry with a z ruler that
/// slides so the scan plane (the gantry's fixed plane) sits at <see cref="ScanPlaneZ"/>, the slice thickness shaded around it. Static: it
/// redraws when a value changes, never on its own. Screen readers hear one sentence (the scan plane and the state); the job strip's
/// stage stepper announces the stages.
/// </summary>
public sealed class GantrySchematic : Control
{
    public static readonly StyledProperty<IReadOnlyList<StageStep>?> StepsProperty =
        AvaloniaProperty.Register<GantrySchematic, IReadOnlyList<StageStep>?>(nameof(Steps));

    public static readonly StyledProperty<double> ScanPlaneZProperty = AvaloniaProperty.Register<GantrySchematic, double>(nameof(ScanPlaneZ), double.NaN);

    public static readonly StyledProperty<double> SliceThicknessProperty = AvaloniaProperty.Register<GantrySchematic, double>(nameof(SliceThickness), double.NaN);

    public static readonly StyledProperty<string?> StateTextProperty = AvaloniaProperty.Register<GantrySchematic, string?>(nameof(StateText));

    public static readonly StyledProperty<IBrush?> LineBrushProperty = AvaloniaProperty.Register<GantrySchematic, IBrush?>(nameof(LineBrush));

    public static readonly StyledProperty<IBrush?> AccentBrushProperty = AvaloniaProperty.Register<GantrySchematic, IBrush?>(nameof(AccentBrush));

    public static readonly StyledProperty<IBrush?> DoneBrushProperty = AvaloniaProperty.Register<GantrySchematic, IBrush?>(nameof(DoneBrush));

    public static readonly StyledProperty<IBrush?> FailedBrushProperty = AvaloniaProperty.Register<GantrySchematic, IBrush?>(nameof(FailedBrush));

    public static readonly StyledProperty<IBrush?> TextBrushProperty = AvaloniaProperty.Register<GantrySchematic, IBrush?>(nameof(TextBrush));

    public static readonly StyledProperty<IBrush?> RangeBrushProperty = AvaloniaProperty.Register<GantrySchematic, IBrush?>(nameof(RangeBrush));

    /// <summary>The text size until the view sets the theme's (FontSizeCaption).</summary>
    private const double FallbackFontSize = 12;

    public static readonly StyledProperty<double> FontSizeProperty =
        AvaloniaProperty.Register<GantrySchematic, double>(nameof(FontSize), FallbackFontSize);

    /// <summary>Height as a share of the width (our choice: the ring and the side view side by side, each about square).</summary>
    public const double AspectRatio = 0.5;

    /// <summary>The front view takes this share of the width; the side view the rest.</summary>
    private const double FrontShare = 0.5;

    /// <summary>The z window the side view shows around the scan plane, in mm either side (our choice: a phantom module or two).</summary>
    public const double HalfWindowMm = 100;

    /// <summary>Ruler ticks every this many mm along the table.</summary>
    public const double TickMm = 20;

    /// <summary>
    /// Line widths (device-independent pixels): drawing lines, the stage arcs, and the scan plane (lead check W3: 1.5 px lines in the
    /// muted foreground read at a glance; 1 px in the border colour was too faint).
    /// </summary>
    private const double LineWidth = 1.5, ArcWidth = 4, PlaneWidth = 2;

    /// <summary>Ring radii as shares of the front view's half-size: stage arcs, gantry outer edge, bore.</summary>
    private const double StageRadius = 0.92, OuterRadius = 0.78, BoreRadius = 0.5;

    /// <summary>A gap between neighbouring stage arcs, in degrees, so each stage reads on its own.</summary>
    private const double StageGapDeg = 6;

    /// <summary>The fan's half-angle, degrees (a typical CT fan is about 50° wide).</summary>
    private const double FanHalfDeg = 25;

    /// <summary>The tube's half-width and half-height as shares of the front view's half-size.</summary>
    private const double TubeHalfWidth = 0.08, TubeHalfHeight = 0.04;

    /// <summary>Side view, as shares of its height: the table's level, the gap between slab and table, the slice band's height, tick lengths.</summary>
    private const double TableLevel = 0.7, SlabGap = 0.25, BandHeight = 0.12, MajorTick = 0.1, MinorTick = 0.05;

    /// <summary>Side view: the gantry slab's half-width as a share of the side view's width.</summary>
    private const double SlabHalfWidth = 0.06;

    /// <summary>Every this many ticks is a long one.</summary>
    private const double MajorTickEvery = 5;

    /// <summary>A tick counts as on a major position within this many mm (floating-point remainder).</summary>
    private const double TickTolerance = 1e-6;

    /// <summary>The front view's width when the control is given no width (in text heights).</summary>
    private const double FallbackWidthInText = 20;

    static GantrySchematic()
    {
        AffectsRender<GantrySchematic>(StepsProperty, ScanPlaneZProperty, SliceThicknessProperty, StateTextProperty, LineBrushProperty,
            AccentBrushProperty, DoneBrushProperty, FailedBrushProperty, TextBrushProperty, RangeBrushProperty, FontSizeProperty);
        AffectsMeasure<GantrySchematic>(FontSizeProperty);
    }

    /// <summary>The job's stages (the job strip's list); null or empty when there is no job: the ring shows only its track.</summary>
    public IReadOnlyList<StageStep>? Steps { get => GetValue(StepsProperty); set => SetValue(StepsProperty, value); }

    /// <summary>The scanner z of the scan plane, mm (the set-up's centre of the slice range); NaN when the set-up holds no number.</summary>
    public double ScanPlaneZ { get => GetValue(ScanPlaneZProperty); set => SetValue(ScanPlaneZProperty, value); }

    /// <summary>The slice thickness, mm, shaded around the scan plane on the side view; NaN: just the plane.</summary>
    public double SliceThickness { get => GetValue(SliceThicknessProperty); set => SetValue(SliceThicknessProperty, value); }

    /// <summary>The word in the bore (the status chip's: "Draft", "Running 42 %", "Done").</summary>
    public string? StateText { get => GetValue(StateTextProperty); set => SetValue(StateTextProperty, value); }

    public IBrush? LineBrush { get => GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }
    public IBrush? AccentBrush { get => GetValue(AccentBrushProperty); set => SetValue(AccentBrushProperty, value); }
    public IBrush? DoneBrush { get => GetValue(DoneBrushProperty); set => SetValue(DoneBrushProperty, value); }
    public IBrush? FailedBrush { get => GetValue(FailedBrushProperty); set => SetValue(FailedBrushProperty, value); }
    public IBrush? TextBrush { get => GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }

    /// <summary>The fill of the slice thickness on the side view.</summary>
    public IBrush? RangeBrush { get => GetValue(RangeBrushProperty); set => SetValue(RangeBrushProperty, value); }
    public double FontSize { get => GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }

    /// <summary>The scan plane as words: "Scan plane at z −60 mm", or "Scan plane not set".</summary>
    public string ScanPlaneText => double.IsFinite(ScanPlaneZ)
        ? string.Create(CultureInfo.CurrentCulture, $"Scan plane at z {ScanPlaneZ:0.#} mm")
        : "Scan plane not set";

    /// <summary>What a screen reader hears: "Gantry: scan plane at z −60 mm; Running 42 %".</summary>
    public string Description => string.IsNullOrEmpty(StateText)
        ? $"Gantry: {ScanPlaneText.ToLowerInvariant()}"
        : $"Gantry: {ScanPlaneText.ToLowerInvariant()}; {StateText}";

    /// <summary>The share of each stage's arc that is filled: done 1, running its percent, otherwise 0.</summary>
    public static double FillOf(StageStep step) => step.State switch
    {
        StageStepState.Done => 1,
        StageStepState.Running => Math.Clamp((step.Percent ?? 0) / 100.0, 0, 1),
        StageStepState.Failed => 1,
        _ => 0,
    };

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ScanPlaneZProperty || change.Property == StateTextProperty) AutomationProperties.SetName(this, Description);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new GantrySchematicAutomationPeer(this);

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : FontSize * FallbackWidthInText;
        return new Size(width, width * AspectRatio);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        var front = new Rect(0, 0, bounds.Width * FrontShare, bounds.Height);
        var side = new Rect(front.Right, 0, bounds.Width - front.Width, bounds.Height);
        DrawFront(context, front);
        DrawSide(context, side.Deflate(FontSize / 2));
    }

    private static Point On(Point centre, double radius, double degrees)
    {
        var a = degrees * Math.PI / 180;
        return new Point(centre.X + radius * Math.Sin(a), centre.Y - radius * Math.Cos(a));
    }

    private static Geometry Arc(Point centre, double radius, double fromDeg, double toDeg)
    {
        var geometry = new StreamGeometry();
        using var g = geometry.Open();
        g.BeginFigure(On(centre, radius, fromDeg), false);
        g.ArcTo(On(centre, radius, toDeg), new Size(radius, radius), 0, toDeg - fromDeg > 180, SweepDirection.Clockwise);
        g.EndFigure(false);
        return geometry;
    }

    private void DrawFront(DrawingContext context, Rect area)
    {
        var centre = area.Center;
        var half = Math.Min(area.Width, area.Height) / 2;
        var line = new Pen(LineBrush, LineWidth);
        context.DrawEllipse(null, line, centre, half * OuterRadius, half * OuterRadius);
        context.DrawEllipse(null, line, centre, half * BoreRadius, half * BoreRadius);
        // tube at the top, detector arc at the bottom, the fan between them
        var tube = On(centre, half * (OuterRadius + BoreRadius) / 2, 0);
        context.DrawRectangle(LineBrush, null, new Rect(tube.X - half * TubeHalfWidth, tube.Y - half * TubeHalfHeight, half * TubeHalfWidth * 2, half * TubeHalfHeight * 2));
        var detectorRadius = half * (OuterRadius + BoreRadius) / 2;
        context.DrawGeometry(null, new Pen(LineBrush, ArcWidth / 2), Arc(centre, detectorRadius, 180 - FanHalfDeg, 180 + FanHalfDeg));
        var fanPen = new Pen(LineBrush, LineWidth) { DashStyle = DashStyle.Dash };
        context.DrawLine(fanPen, tube, On(centre, detectorRadius, 180 - FanHalfDeg));
        context.DrawLine(fanPen, tube, On(centre, detectorRadius, 180 + FanHalfDeg));
        DrawStages(context, centre, half * StageRadius);
        if (!string.IsNullOrEmpty(StateText)) DrawText(context, StateText, centre, TextBrush, centred: true);
    }

    /// <summary>The ring stepper: one arc per stage clockwise from the top; the track in the line colour, the filled part over it.</summary>
    private void DrawStages(DrawingContext context, Point centre, double radius)
    {
        var steps = Steps;
        var track = new Pen(LineBrush, LineWidth);
        if (steps is null || steps.Count == 0)
        {
            context.DrawEllipse(null, track, centre, radius, radius);
            return;
        }
        var span = 360.0 / steps.Count;
        for (var i = 0; i < steps.Count; i++)
        {
            var from = i * span + StageGapDeg / 2;
            var to = (i + 1) * span - StageGapDeg / 2;
            context.DrawGeometry(null, track, Arc(centre, radius, from, to));
            var fill = FillOf(steps[i]);
            if (fill <= 0) continue;
            var brush = steps[i].State switch
            {
                StageStepState.Failed => FailedBrush,
                StageStepState.Done => DoneBrush,
                _ => AccentBrush,
            };
            context.DrawGeometry(null, new Pen(brush, ArcWidth), Arc(centre, radius, from, from + (to - from) * fill));
        }
    }

    /// <summary>The side view: gantry slab, table, the z ruler sliding under the fixed scan plane, the slice thickness shaded.</summary>
    private void DrawSide(DrawingContext context, Rect area)
    {
        if (area.Width <= 0 || area.Height <= 0) return;
        var line = new Pen(LineBrush, LineWidth);
        var planeX = area.Center.X;
        var tableY = area.Y + area.Height * TableLevel;
        var mmToPx = area.Width / 2 / HalfWindowMm;
        // the gantry seen from the side: a tall slab around the plane, open where the table passes
        var slabHalf = area.Width * SlabHalfWidth;
        context.DrawRectangle(null, line, new Rect(planeX - slabHalf, area.Y, slabHalf * 2, tableY - area.Y - area.Height * SlabGap));
        context.DrawLine(line, new Point(area.X, tableY), new Point(area.Right, tableY));
        var z = ScanPlaneZ;
        if (double.IsFinite(z))
        {
            if (double.IsFinite(SliceThickness) && SliceThickness > 0)
            {
                var halfRange = Math.Min(SliceThickness / 2 * mmToPx, area.Width / 2);
                context.DrawRectangle(RangeBrush, null, new Rect(planeX - halfRange, tableY - area.Height * BandHeight, halfRange * 2, area.Height * BandHeight));
            }
            // ticks: scanner z under the plane is ScanPlaneZ, so a tick at z sits (z − ScanPlaneZ) mm from it
            foreach (var t in TickPositions(z))
            {
                var x = planeX + (t - z) * mmToPx;
                var major = Math.Abs(t % (TickMm * MajorTickEvery)) < TickTolerance;
                context.DrawLine(line, new Point(x, tableY), new Point(x, tableY + area.Height * (major ? MajorTick : MinorTick)));
            }
        }
        context.DrawLine(new Pen(AccentBrush, PlaneWidth), new Point(planeX, area.Y), new Point(planeX, tableY));
        var label = double.IsFinite(z) ? string.Create(CultureInfo.CurrentCulture, $"z {z:0.#} mm") : "z —";
        DrawText(context, label, new Point(planeX, area.Bottom - FontSize), TextBrush, centred: true);
    }

    /// <summary>The scanner z of every tick within the window around <paramref name="z"/>, one every <see cref="TickMm"/>.</summary>
    internal static IEnumerable<double> TickPositions(double z)
    {
        // By index, not by adding the step: past about 4e17 mm "t + 20 == t" and an added step never reaches the end.
        var first = Math.Ceiling((z - HalfWindowMm) / TickMm) * TickMm;
        var count = (int)Math.Floor((z + HalfWindowMm - first) / TickMm) + 1;
        for (var i = 0; i < count; i++)
            yield return first + i * TickMm;
    }

    private void DrawText(DrawingContext context, string text, Point at, IBrush? brush, bool centred)
    {
        var formatted = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, FontSize, brush);
        var origin = centred ? new Point(at.X - formatted.Width / 2, at.Y - formatted.Height / 2) : at;
        context.DrawText(formatted, origin);
    }
}

/// <summary>The gantry schematic as a screen reader sees it: an image whose name says where the scan plane is and the state.</summary>
internal sealed class GantrySchematicAutomationPeer(GantrySchematic owner) : ControlAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

    protected override string? GetNameCore() => ((GantrySchematic)Owner).Description;
}
