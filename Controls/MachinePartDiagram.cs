using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Olympus_2.Models.Training;

namespace Olympus_2.Controls;

/// <summary>
/// The part picture of a Sim Physics case (SPH.16): the imaging chain drawn top to bottom (generator, X-ray tube, filter, collimator,
/// patient, anti-scatter grid, detector), each part labelled, with <see cref="Part"/> filled in the theme's primary colour so a trainee
/// learns where it sits. Calibration data is not a part: nothing is filled. Colours and the text size come from the theme.
/// </summary>
public sealed class MachinePartDiagram : Control
{
    public static readonly StyledProperty<MachinePart?> PartProperty =
        AvaloniaProperty.Register<MachinePartDiagram, MachinePart?>(nameof(Part));

    private static readonly (MachinePart? Part, string Label, double Width)[] Chain =
    [
        (MachinePart.Generator, "Generator", 0.5), (MachinePart.Tube, "X-ray tube", 0.42), (MachinePart.Filter, "Filter", 0.3),
        (MachinePart.Collimator, "Collimator", 0.36), (null, "Patient", 0.62), (MachinePart.Grid, "Anti-scatter grid", 0.7),
        (MachinePart.Detector, "Detector", 0.76)
    ];

    static MachinePartDiagram()
    {
        AffectsRender<MachinePartDiagram>(PartProperty);
        Avalonia.Automation.AutomationProperties.AccessibilityViewProperty.OverrideDefaultValue<MachinePartDiagram>(
            Avalonia.Automation.AccessibilityView.Raw);
    }

    public MachinePartDiagram()
    {
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public MachinePart? Part
    {
        get => GetValue(PartProperty);
        set => SetValue(PartProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 280 : availableSize.Width, 300);

    private IBrush Brush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var v) && v is IBrush b ? b : Brushes.Gray;

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w < 40 || h < 40) return;
        var line = new Pen(Brush("BorderColor"), 1.5);
        var fill = Brush("PrimaryColor");
        var text = Brush("ForegroundColor");
        var muted = Brush("MutedForegroundColor");
        var size = this.TryFindResource("FontSizeCaption", ActualThemeVariant, out var s) && s is double d ? d : 14;
        var rowH = h / Chain.Length;
        var boxW = w * 0.45;

        // The beam: a thin fan from the tube to the detector, behind the parts.
        var beam = new StreamGeometry();
        using (var g = beam.Open())
        {
            g.BeginFigure(new Point(boxW / 2, rowH * 1.5), true);
            g.LineTo(new Point(boxW / 2 - boxW * 0.38, rowH * 6.6));
            g.LineTo(new Point(boxW / 2 + boxW * 0.38, rowH * 6.6));
            g.EndFigure(true);
        }

        context.DrawGeometry(null, new Pen(muted, 1, new DashStyle([4, 4], 0)), beam);

        for (var i = 0; i < Chain.Length; i++)
        {
            var (part, label, width) = Chain[i];
            var top = i * rowH + rowH * 0.2;
            var height = rowH * 0.6;
            var bw = boxW * width;
            var rect = new Rect(boxW / 2 - bw / 2, top, bw, height);
            var highlighted = part is not null && part == Part;
            if (part is null) context.DrawEllipse(null, line, rect.Center, bw / 2, height / 2);
            else context.DrawRectangle(highlighted ? fill : null, line, rect, 3, 3);
            var ft = new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, size,
                highlighted ? text : muted);
            context.DrawText(ft, new Point(boxW + 12, top + height / 2 - ft.Height / 2));
            if (highlighted) context.DrawLine(new Pen(fill, 2), new Point(rect.Right + 2, rect.Center.Y), new Point(boxW + 8, rect.Center.Y));
        }

        if (Part == MachinePart.Calibration)
        {
            var note = new FormattedText("Calibration data: software, not a part", CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                Typeface.Default, size, text);
            context.DrawText(note, new Point(boxW + 12, h - note.Height));
        }
    }
}
