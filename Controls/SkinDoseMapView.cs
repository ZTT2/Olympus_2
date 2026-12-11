using System;
using Avalonia;
using Avalonia.Media;
using Olympus_2.Models.Dosimetry;

namespace Olympus_2.Controls;

/// <summary>
/// The estimated skin dose map (DOS.03) on two simple body outlines, back view and front view: each map cell is drawn in the warning
/// colour with its opacity rising with the dose (the peak full), the peak cell outlined. Only draws; the map comes from
/// <see cref="SkinDoseMaps.Build"/>.
/// </summary>
public sealed class SkinDoseMapView : QcCanvas
{
    public static readonly StyledProperty<SkinDoseMap?> MapProperty = AvaloniaProperty.Register<SkinDoseMapView, SkinDoseMap?>(nameof(Map));

    static SkinDoseMapView() => AffectsRender<SkinDoseMapView>(MapProperty);

    public SkinDoseMap? Map
    {
        get => GetValue(MapProperty);
        set => SetValue(MapProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        if (Map is not { IsEmpty: false } map || Bounds.Width < 80 || Bounds.Height < 80) return;
        var p = Palette;
        var label = Text("Back", p.Caption, p.Muted);
        var top = label.Height + 4;
        var gap = 16.0;
        var figureWidth = (Bounds.Width - gap) / 2;
        var height = Bounds.Height - top;
        DrawFigure(context, map, new Rect(0, top, figureWidth, height), posterior: true);
        DrawFigure(context, map, new Rect(figureWidth + gap, top, figureWidth, height), posterior: false);
        context.DrawText(label, new Point((figureWidth - label.Width) / 2, 0));
        var front = Text("Front", p.Caption, p.Muted);
        context.DrawText(front, new Point(figureWidth + gap + (figureWidth - front.Width) / 2, 0));
    }

    /// <summary>One body outline (head and torso) with the cells that face the viewer: the back (|angle| ≤ 90°) or the front.</summary>
    private void DrawFigure(DrawingContext context, SkinDoseMap map, Rect area, bool posterior)
    {
        var p = Palette;
        var headSize = Math.Min(area.Height * 0.16, area.Width * 0.3);
        var torsoWidth = Math.Min(area.Width * 0.8, (area.Height - headSize) * 0.62);
        var torso = new Rect(area.X + (area.Width - torsoWidth) / 2, area.Y + headSize, torsoWidth, area.Height - headSize);
        var outline = new Pen(p.Line, 1.5);
        context.DrawEllipse(p.Card, outline, new Point(area.Center.X, area.Y + headSize / 2), headSize * 0.4, headSize * 0.45);
        context.DrawRectangle(p.Card, outline, torso, torsoWidth * 0.18, torsoWidth * 0.18);

        var zSpan = SkinDoseMaps.ZMaxCm - SkinDoseMaps.ZMinCm;
        var rowHeight = torso.Height * SkinDoseMaps.ZStepCm / zSpan;
        var half = SkinDoseMaps.AngleStepDeg / 2 * Math.PI / 180;
        for (var c = 0; c < map.Columns; c++)
        {
            var angle = SkinDoseMap.AngleOf(c);
            if (Math.Abs(angle) <= 90 != posterior) continue;
            var a = angle * Math.PI / 180;
            // Back view: the patient's right is on the viewer's right; front view: on the viewer's left.
            var sign = posterior ? 1 : -1;
            var x0 = sign * Math.Sin(a - half);
            var x1 = sign * Math.Sin(a + half);
            var left = torso.Center.X + Math.Min(x0, x1) * torso.Width / 2;
            var width = Math.Max(1, Math.Abs(x1 - x0) * torso.Width / 2);
            for (var r = 0; r < map.Rows; r++)
            {
                var dose = map.DoseMgy[c, r];
                if (dose <= 0) continue;
                var y = torso.Bottom - (r + 1) * rowHeight;   // towards the head is up
                var cell = new Rect(left, y, width, rowHeight);
                using (context.PushOpacity(Math.Clamp(0.15 + 0.85 * dose / map.PeakMgy, 0.15, 1)))
                    context.DrawRectangle(p.Due, null, cell);
                if (dose >= map.PeakMgy) context.DrawRectangle(null, new Pen(p.Text, 1.5), cell.Inflate(1));
            }
        }
    }
}
