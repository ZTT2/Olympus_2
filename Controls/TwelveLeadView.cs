using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Olympus_2.Models.SimMed;

namespace Olympus_2.Controls;

/// <summary>
/// A 12-lead ECG printout (SMD.03): the standard 3 × 4 layout (I, aVR, V1, V4 / II, aVL, V2, V5 / III, aVF, V3, V6), 2.5 s per lead
/// on a 1 mV grid, each lead named. Drawing only, from a <see cref="TwelveLeadEcg"/>.
/// </summary>
public sealed class TwelveLeadView : Control
{
    private static readonly string[,] Layout =
    {
        { "I", "aVR", "V1", "V4" },
        { "II", "aVL", "V2", "V5" },
        { "III", "aVF", "V3", "V6" },
    };

    public static readonly StyledProperty<TwelveLeadEcg?> EcgProperty = AvaloniaProperty.Register<TwelveLeadView, TwelveLeadEcg?>(nameof(Ecg));
    public static readonly StyledProperty<IBrush?> TraceBrushProperty = AvaloniaProperty.Register<TwelveLeadView, IBrush?>(nameof(TraceBrush));
    public static readonly StyledProperty<IBrush?> GridBrushProperty = AvaloniaProperty.Register<TwelveLeadView, IBrush?>(nameof(GridBrush));
    public static readonly StyledProperty<IBrush?> TextBrushProperty = AvaloniaProperty.Register<TwelveLeadView, IBrush?>(nameof(TextBrush));

    static TwelveLeadView()
    {
        AffectsRender<TwelveLeadView>(EcgProperty, TraceBrushProperty, GridBrushProperty, TextBrushProperty);
    }

    public TwelveLeadEcg? Ecg { get => GetValue(EcgProperty); set => SetValue(EcgProperty, value); }
    public IBrush? TraceBrush { get => GetValue(TraceBrushProperty); set => SetValue(TraceBrushProperty, value); }
    public IBrush? GridBrush { get => GetValue(GridBrushProperty); set => SetValue(GridBrushProperty, value); }
    public IBrush? TextBrush { get => GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }

    public override void Render(DrawingContext context)
    {
        var b = Bounds;
        if (Ecg is not { } ecg || b.Width < 120 || b.Height < 90) return;
        var cellW = b.Width / 4;
        var cellH = b.Height / 3;
        var grid = new Pen(GridBrush ?? Brushes.LightGray, 0.5);
        // A 0.5 mV grid (the cell is 3 mV tall) and a 0.2 s grid across.
        var mv = cellH / 3;
        for (var y = 0.0; y <= b.Height; y += mv / 2) context.DrawLine(grid, new Point(0, y), new Point(b.Width, y));
        var perSecond = cellW / TwelveLeadEcg.Seconds;
        for (var x = 0.0; x <= b.Width; x += perSecond * 0.2) context.DrawLine(grid, new Point(x, 0), new Point(x, b.Height));

        var trace = new Pen(TraceBrush ?? Brushes.Black, 1.2, lineJoin: PenLineJoin.Round);
        foreach (var lead in ecg.Leads)
        {
            var (row, column) = Place(lead.Name);
            if (row < 0) continue;
            var left = column * cellW;
            var baseline = row * cellH + cellH * 0.6;
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                for (var i = 0; i < lead.Samples.Count; i++)
                {
                    var p = new Point(left + i * perSecond / TwelveLeadEcg.SampleRate, baseline - Math.Clamp(lead.Samples[i], -1.8, 1.8) * mv);
                    if (i == 0) c.BeginFigure(p, false);
                    else c.LineTo(p);
                }
                if (lead.Samples.Count > 0) c.EndFigure(false);
            }
            context.DrawGeometry(null, trace, g);
            context.DrawText(new FormattedText(lead.Name, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 11,
                TextBrush ?? Brushes.Black), new Point(left + 4, row * cellH + 2));
        }
    }

    private static (int Row, int Column) Place(string lead)
    {
        for (var r = 0; r < 3; r++)
        for (var c = 0; c < 4; c++)
            if (Layout[r, c] == lead) return (r, c);
        return (-1, -1);
    }
}
