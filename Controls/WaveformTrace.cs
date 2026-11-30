using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Olympus_2.Models.SimMed;

namespace Olympus_2.Controls;

/// <summary>
/// One trace of the Sim Med patient monitor: draws a <see cref="SweepBuffer"/> across its width like a monitor's sweep,
/// with a short blank gap just ahead of the sweep cursor where the old trace is erased. Drawing only; the owner calls
/// <see cref="Visual.InvalidateVisual"/> when the buffer has moved (the patient monitor window, once per frame).
/// </summary>
public sealed class WaveformTrace : Control
{
    /// <summary>Fraction of the sweep left blank ahead of the cursor.</summary>
    public const double EraseGapFraction = 0.025;

    public static readonly StyledProperty<SweepBuffer?> BufferProperty =
        AvaloniaProperty.Register<WaveformTrace, SweepBuffer?>(nameof(Buffer));

    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<WaveformTrace, IBrush?>(nameof(Stroke));

    public static readonly StyledProperty<double> StrokeThicknessProperty =
        AvaloniaProperty.Register<WaveformTrace, double>(nameof(StrokeThickness), 2);

    public static readonly StyledProperty<double> MinimumProperty =
        AvaloniaProperty.Register<WaveformTrace, double>(nameof(Minimum));

    public static readonly StyledProperty<double> MaximumProperty =
        AvaloniaProperty.Register<WaveformTrace, double>(nameof(Maximum), 1);

    /// <summary>Draws dotted lines at the top and bottom of the range (the pressure and CO2 scales).</summary>
    public static readonly StyledProperty<bool> ShowScaleLinesProperty =
        AvaloniaProperty.Register<WaveformTrace, bool>(nameof(ShowScaleLines));

    static WaveformTrace()
    {
        AffectsRender<WaveformTrace>(BufferProperty, StrokeProperty, StrokeThicknessProperty, MinimumProperty,
            MaximumProperty, ShowScaleLinesProperty);
    }

    public SweepBuffer? Buffer { get => GetValue(BufferProperty); set => SetValue(BufferProperty, value); }
    public IBrush? Stroke { get => GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public double StrokeThickness { get => GetValue(StrokeThicknessProperty); set => SetValue(StrokeThicknessProperty, value); }
    public double Minimum { get => GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public double Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public bool ShowScaleLines { get => GetValue(ShowScaleLinesProperty); set => SetValue(ShowScaleLinesProperty, value); }

    /// <summary>
    /// True when sample <paramref name="index"/> lies in the erased gap: from the sweep cursor (<paramref name="writeIndex"/>)
    /// to <paramref name="gap"/> samples ahead of it, wrapping at the end of the sweep.
    /// </summary>
    internal static bool InGap(int index, int writeIndex, int gap, int length)
    {
        var ahead = index - writeIndex;
        if (ahead < 0) ahead += length;
        return ahead < gap;
    }

    /// <summary>The y of <paramref name="value"/> in a trace <paramref name="height"/> tall (top = maximum), clamped.</summary>
    internal static double Y(double value, double minimum, double maximum, double height)
    {
        var range = maximum - minimum;
        if (!(range > 0)) return height / 2;
        var f = Math.Clamp((value - minimum) / range, 0, 1);
        return height - f * height;
    }

    public override void Render(DrawingContext context)
    {
        var bounds = Bounds;
        if (bounds.Width <= 0 || bounds.Height <= 0) return;

        // Keep the line inside the control: half the stroke is lost at the top and bottom otherwise.
        var inset = StrokeThickness;
        var height = Math.Max(1, bounds.Height - 2 * inset);

        if (ShowScaleLines && Stroke is { } scaleBrush)
        {
            var dotted = new Pen(scaleBrush, 1, new DashStyle([2, 4], 0));
            context.DrawLine(dotted, new Point(0, inset), new Point(bounds.Width, inset));
            context.DrawLine(dotted, new Point(0, inset + height), new Point(bounds.Width, inset + height));
        }

        if (Buffer is not { } buffer || Stroke is not { } stroke) return;
        var length = buffer.Length;
        var writeIndex = buffer.WriteIndex;
        var gap = Math.Max(1, (int)(length * EraseGapFraction));
        var step = bounds.Width / (length - 1);
        double min = Minimum, max = Maximum;

        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            var open = false;
            for (var i = 0; i < length; i++)
            {
                var value = buffer[i];
                // A new figure after a gap, a blank sample, and at the sweep cursor (the newest sample never joins the oldest).
                if (float.IsNaN(value) || InGap(i, writeIndex, gap, length))
                {
                    if (open) g.EndFigure(false);
                    open = false;
                    continue;
                }
                var point = new Point(i * step, inset + Y(value, min, max, height));
                if (!open)
                {
                    g.BeginFigure(point, false);
                    open = true;
                }
                else
                {
                    g.LineTo(point);
                }
            }
            if (open) g.EndFigure(false);
        }

        var pen = new Pen(stroke, StrokeThickness, lineJoin: PenLineJoin.Round, lineCap: PenLineCap.Round);
        using (context.PushClip(new Rect(bounds.Size)))
            context.DrawGeometry(null, pen, geometry);
    }
}
